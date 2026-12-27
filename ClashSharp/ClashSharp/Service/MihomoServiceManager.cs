using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Processes;
using ClashSharp.Model;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Service;

/// <summary>Observes and controls the runtime state of the Installer-provisioned mihomo service.</summary>
/// <remarks>
/// Invariants: Service registration is owned exclusively by the Installer; this type can only query
/// SCM state, stop a failed host as a safety fallback, and use authenticated IPC for child lifecycle.
/// Thread safety: Cached status access is synchronized; concurrent process operations still depend on the injected runner.
/// Side effects: Runtime stop fallback may start an elevated <c>sc.exe stop</c> process.
/// </remarks>
public sealed partial class MihomoServiceManager
{
    /// <summary>Windows service name.</summary>
    public const string ServiceName = "ClashSharpMihomo";

    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan StopOperationTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan ServiceStateTransitionTimeout = TimeSpan.FromSeconds(10);

    private static readonly TimeSpan ServiceStatePollInterval = TimeSpan.FromMilliseconds(100);

    private readonly IProcessRunner _processRunner;

    private readonly Func<string, string> _getString;

    private ServiceConnection _connection;

    private readonly Func<(MihomoServiceIpcEndpoint Endpoint, IMihomoServiceIpcClient Client)>? _reloadConnection;

    private readonly object _provisioningLock = new();

    private MihomoServiceIpcEndpoint IpcEndpoint => Volatile.Read(ref _connection).Endpoint;

    private readonly object _statusLock = new();

    private readonly SemaphoreSlim _operationGate = new(1, 1);

    private MihomoServiceStatus _latestStatus;

    private string _latestStatusMessageKey = "MihomoService.Status.Unknown";

    /// <summary>Initializes the service manager.</summary>
    internal MihomoServiceManager(
        IProcessRunner processRunner,
        MihomoServiceIpcEndpoint ipcEndpoint,
        IMihomoServiceIpcClient ipcClient,
        Func<string, string> getString,
        Func<(MihomoServiceIpcEndpoint Endpoint, IMihomoServiceIpcClient Client)>? reloadConnection = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _connection = new(
            ipcEndpoint ?? throw new ArgumentNullException(nameof(ipcEndpoint)),
            ipcClient ?? throw new ArgumentNullException(nameof(ipcClient)));
        _reloadConnection = reloadConnection;
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
        if (ipcEndpoint.ProvisioningFailureCode == MihomoServiceIpcEndpoint.StoreEditionCode)
        {
            _latestStatusMessageKey = "MihomoService.Status.StoreEdition";
            _latestStatus = new MihomoServiceStatus(false, false, GetString(_latestStatusMessageKey));
            return;
        }
        _latestStatus = ipcEndpoint.IsProvisioned
            ? MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown"))
            : CreateProvisioningFailureStatus(ipcEndpoint);
    }

    /// <summary>Gets current Windows service status.</summary>
    /// <returns>Service deployment status.</returns>
    public async Task<MihomoServiceStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetProvisionedConnection(out ServiceConnection connection))
        {
            if (await TryObserveUndeployedServiceAsync(connection, cancellationToken).ConfigureAwait(false)
                is { } undeployed)
            {
                return undeployed;
            }

            MihomoServiceStatus status = CreateProvisioningFailureStatus(connection.Endpoint);
            CacheLatestStatus(status, "MihomoService.Status.Unknown");
            return status;
        }

        ServiceQueryResult query = await QueryStatusAsync(cancellationToken).ConfigureAwait(false);
        query = await ObservePendingTransitionAsync(query, cancellationToken).ConfigureAwait(false);
        if (!query.IsConclusive)
        {
            return MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown"));
        }

        return query.State == ServiceControllerState.Running
            ? await ObserveIpcStatusAsync(query.Status, cancellationToken).ConfigureAwait(false)
            : query.Status;
    }

    /// <summary>Gets the latest observed status without performing process I/O.</summary>
    public MihomoServiceStatus GetLatestStatus()
    {
        MihomoServiceStatus status;
        string messageKey;
        lock (_statusLock)
        {
            status = _latestStatus;
            messageKey = _latestStatusMessageKey;
        }

        // Keep the observation, but resolve its text in the current display language.
        // Localization runs outside the cache lock and never performs another service query.
        return status with { Message = GetString(messageKey), MessageResourceKey = messageKey };
    }

    private async Task<ServiceQueryResult> QueryStatusAsync(CancellationToken cancellationToken)
    {
        ProcessRunResult result = await RunScQueryAsync(cancellationToken).ConfigureAwait(false);
        if (result.Outcome == ProcessRunOutcome.Cancelled)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        ServiceQueryResult queryResult;
        if (result.Outcome == ProcessRunOutcome.Completed && result.ExitCode == 1060)
        {
            queryResult = new ServiceQueryResult(
                new MihomoServiceStatus(false, false, GetString("MihomoService.Status.NotDeployed")),
                ServiceControllerState.NotInstalled);
        }
        else if (result.Outcome != ProcessRunOutcome.Completed || result.ExitCode != 0)
        {
            queryResult = new ServiceQueryResult(
                MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown")),
                ServiceControllerState.Unknown);
        }
        else
        {
            ServiceControllerState state = ParseServiceControllerState(result.CombinedOutput);
            if (state == ServiceControllerState.Other)
            {
                queryResult = new ServiceQueryResult(
                    MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown")),
                    state);
            }
            else
            {
                bool isRunning = state == ServiceControllerState.Running;
                queryResult = new ServiceQueryResult(
                    new MihomoServiceStatus(
                        true,
                        false,
                        isRunning
                            ? GetString("MihomoService.Status.DeployedRunning")
                            : GetString("MihomoService.Status.Deployed"))
                    {
                        IsScmRunning = isRunning,
                    },
                    state);
            }
        }

        CacheLatestStatus(queryResult.IsPending || !queryResult.IsConclusive
            ? MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown"))
            : queryResult.Status,
            queryResult.IsPending ? "MihomoService.Status.Unknown" : GetScmStatusMessageKey(queryResult.Status));

        return queryResult;
    }

    /// <summary>Polls SCM until a requested running/stopped terminal state is confirmed.</summary>
    private async Task<ServiceQueryResult> ObserveTerminalStateAsync(
        bool shouldBeRunning,
        CancellationToken cancellationToken)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (true)
        {
            ServiceQueryResult observed = await QueryStatusAsync(cancellationToken).ConfigureAwait(false);
            if (!observed.IsConclusive || !observed.Status.IsInstalled)
            {
                return observed;
            }

            bool reachedTerminalState = shouldBeRunning
                ? observed.State == ServiceControllerState.Running
                : observed.State == ServiceControllerState.Stopped;
            if (reachedTerminalState)
            {
                return observed;
            }

            if (!observed.IsPending || stopwatch.Elapsed >= ServiceStateTransitionTimeout)
            {
                return observed.IsPending
                    ? CacheUnknownQueryResult()
                    : observed;
            }

            await Task.Delay(ServiceStatePollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Waits for an already-pending SCM transition before issuing another control command.</summary>
    private Task<ServiceQueryResult> ObservePendingTransitionAsync(
        ServiceQueryResult query,
        CancellationToken cancellationToken)
    {
        return query.State switch
        {
            ServiceControllerState.StartPending => ObserveTerminalStateAsync(
                shouldBeRunning: true,
                cancellationToken),
            ServiceControllerState.StopPending => ObserveTerminalStateAsync(
                shouldBeRunning: false,
                cancellationToken),
            _ => Task.FromResult(query),
        };
    }

    /// <summary>Activates an exact promoted generation in the installed service.</summary>
    /// <param name="generation">Promoted runtime generation.</param>
    /// <param name="configurationHash">Exact lowercase SHA-256 of the promoted configuration bytes.</param>
    /// <param name="cancellationToken">Cancels waiting for service-control operations.</param>
    /// <param name="dataGenerationId">Immutable user-data generation, or null for the legacy root.</param>
    /// <returns>The authenticated child state observed after the activation attempt.</returns>
    public async Task<MihomoServiceStatus> RestartAsync(
        long generation,
        string configurationHash,
        CancellationToken cancellationToken,
        Guid? dataGenerationId = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(generation, 1);
        if (dataGenerationId == Guid.Empty) { throw new ArgumentException("A data generation identity must not be empty.", nameof(dataGenerationId)); }

        if (!MihomoServiceIpcProtocol.IsCanonicalSha256(configurationHash))
        {
            throw new ArgumentException(
                "The runtime configuration hash must be canonical lowercase SHA-256 text.",
                nameof(configurationHash));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetProvisionedConnection(out ServiceConnection connection))
        {
            if (connection.Endpoint.ProvisioningFailureCode == MihomoServiceIpcEndpoint.StoreEditionCode)
            {
                return GetLatestStatus();
            }
            MihomoServiceStatus status = CreateProvisioningFailureStatus(connection.Endpoint);
            CacheLatestStatus(status, "MihomoService.Status.Unknown");
            return status;
        }

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ServiceQueryResult currentQuery = await QueryStatusAsync(cancellationToken).ConfigureAwait(false);
            currentQuery = await ObservePendingTransitionAsync(currentQuery, cancellationToken).ConfigureAwait(false);
            if (!currentQuery.IsConclusive || !currentQuery.Status.IsInstalled)
            {
                return currentQuery.Status;
            }

            if (currentQuery.State != ServiceControllerState.Running)
            {
                MihomoServiceStatus unavailable = currentQuery.Status with
                {
                    IpcFailureCode = RuntimeFailureDiagnostics.ServiceUnavailable,
                };
                CacheLatestStatus(unavailable, GetScmStatusMessageKey(unavailable));
                return unavailable;
            }

            IpcSessionObservation? activationSession = null;
            try
            {
                IpcSessionObservation session = await ObserveIpcSessionAsync(cancellationToken)
                    .ConfigureAwait(false);
                activationSession = session;
                MihomoServiceIpcResponse response = await SendIpcAsync(
                    MihomoServiceIpcCommand.Reload,
                    generation,
                    configurationHash,
                    cancellationToken,
                    dataGenerationId).ConfigureAwait(false);
                MihomoServiceIpcSnapshot snapshot = RequireSuccessfulSnapshot(response);
                EnsureSameSession(session.Snapshot, snapshot);
                EnsureActivatedSnapshot(snapshot, generation, configurationHash, dataGenerationId);

                MihomoServiceStatus status = CreateReadyStatus(response.ProtocolVersion, snapshot);
                CacheLatestStatus(status, GetReadyStatusMessageKey(status));
                return status;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                _ = await CleanupFailedActivationAsync(
                    currentQuery.Status,
                    "service.ipc.activation_cancelled").ConfigureAwait(false);
                throw;
            }
            catch (Exception exception) when (!IsProcessFatal(exception))
            {
                if (exception is MihomoServiceCommandException && activationSession is { } rejectedSession)
                {
                    MihomoServiceStatus? released = await ObserveRejectedActivationAsync(
                        rejectedSession, GetIpcFailureCode(exception)).ConfigureAwait(false);
                    if (released is { } confirmedReleased)
                    {
                        return confirmedReleased;
                    }
                }

                return await CleanupFailedActivationAsync(
                    currentQuery.Status,
                    GetIpcFailureCode(exception)).ConfigureAwait(false);
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    /// <summary>Stops the service-owned child while keeping the authenticated host available.</summary>
    /// <param name="cancellationToken">Cancels waiting for the service-control operation.</param>
    /// <returns>The final status observed after the stop attempt.</returns>
    public async Task<MihomoServiceStatus> StopAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetProvisionedConnection(out ServiceConnection connection))
        {
            if (await TryObserveUndeployedServiceAsync(connection, cancellationToken).ConfigureAwait(false)
                is { } undeployed)
            {
                return undeployed;
            }

            MihomoServiceStatus status = CreateProvisioningFailureStatus(connection.Endpoint);
            CacheLatestStatus(status, "MihomoService.Status.Unknown");
            return status;
        }

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ServiceQueryResult currentQuery = await QueryStatusAsync(cancellationToken).ConfigureAwait(false);
            currentQuery = await ObservePendingTransitionAsync(currentQuery, cancellationToken).ConfigureAwait(false);
            if (!currentQuery.IsConclusive
                || !currentQuery.Status.IsInstalled
                || currentQuery.State != ServiceControllerState.Running)
            {
                return currentQuery.Status;
            }

            // Releasing the only service-owned core is a commit point. Caller
            // cancellation is honored before it, then deferred until IPC has
            // supplied a terminal ownership observation.
            cancellationToken.ThrowIfCancellationRequested();

            // Normal operation keeps the Installer-managed host alive so later
            // TUN transitions do not require elevation. SCM stop remains the
            // fail-closed fallback when authenticated IPC cannot prove that the
            // service-owned child released its network ownership.
            MihomoServiceStatus? ipcStoppedStatus = null;
            try
            {
                IpcSessionObservation session = await ObserveIpcSessionAsync(CancellationToken.None)
                    .ConfigureAwait(false);
                MihomoServiceIpcResponse response = await SendIpcAsync(
                    MihomoServiceIpcCommand.Stop,
                    generation: null,
                    configurationHash: null,
                    CancellationToken.None).ConfigureAwait(false);
                MihomoServiceIpcSnapshot snapshot = RequireSuccessfulSnapshot(response);
                EnsureSameSession(session.Snapshot, snapshot);
                if (snapshot.ChildState != MihomoServiceChildState.Stopped)
                {
                    throw new InvalidDataException(
                        "The mihomo service did not confirm that its child stopped.");
                }

                ipcStoppedStatus = CreateReadyStatus(
                    response.ProtocolVersion,
                    snapshot);
            }
            catch (Exception exception) when (!IsProcessFatal(exception))
            {
                // IPC failure must never prevent the authoritative SCM fallback.
            }

            if (ipcStoppedStatus is { } confirmedStoppedStatus)
            {
                CacheLatestStatus(confirmedStoppedStatus, GetReadyStatusMessageKey(confirmedStoppedStatus));
                cancellationToken.ThrowIfCancellationRequested();
                return confirmedStoppedStatus;
            }

            _ = await RunScStopElevatedAsync(CancellationToken.None).ConfigureAwait(false);
            ServiceQueryResult stoppedQuery = await ObserveTerminalStateAsync(
                shouldBeRunning: false,
                CancellationToken.None)
                .ConfigureAwait(false);
            MihomoServiceStatus status = stoppedQuery.IsConclusive
                ? stoppedQuery.Status
                : MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown"));
            CacheLatestStatus(status, GetScmStatusMessageKey(status));
            cancellationToken.ThrowIfCancellationRequested();
            return status;
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private Task<ProcessRunResult> RunScQueryAsync(CancellationToken cancellationToken)
    {
        ProcessRequest request = new("sc.exe", ["query", ServiceName], QueryTimeout);
        return _processRunner.RunAsync(request, cancellationToken);
    }

    private Task<ProcessRunResult> RunScStopElevatedAsync(CancellationToken cancellationToken)
    {
        ProcessRequest request = new(
            "sc.exe",
            ["stop", ServiceName],
            StopOperationTimeout,
            runElevated: true);
        return _processRunner.RunAsync(request, cancellationToken);
    }

    /// <summary>Retries an initially unavailable association without rebinding an established deployment.</summary>
    private bool TryGetProvisionedConnection(out ServiceConnection connection)
    {
        connection = Volatile.Read(ref _connection);
        if (connection.Endpoint.ProvisioningFailureCode == MihomoServiceIpcEndpoint.StoreEditionCode)
        {
            return false;
        }
        if (connection.Endpoint.IsProvisioned || _reloadConnection is null)
        {
            return connection.Endpoint.IsProvisioned;
        }

        lock (_provisioningLock)
        {
            connection = Volatile.Read(ref _connection);
            if (!connection.Endpoint.IsProvisioned)
            {
                // The production loader repeats the strict owner/schema/file checks. Publish
                // credentials and transport together; a validated deployment is never replaced.
                var reloaded = _reloadConnection();
                connection = new(
                    reloaded.Endpoint ?? throw new InvalidOperationException("The service association loader returned no endpoint."),
                    reloaded.Client ?? throw new InvalidOperationException("The service association loader returned no transport."));
                Volatile.Write(ref _connection, connection);
            }
        }

        return connection.Endpoint.IsProvisioned;
    }

    private sealed record ServiceConnection(MihomoServiceIpcEndpoint Endpoint, IMihomoServiceIpcClient Client);

    /// <summary>Reports a service that was never deployed as a known state rather than a provisioning failure.</summary>
    /// <remarks>
    /// Setup writes the service association only when it installs the transparent proxy service, so a machine
    /// installed without that service has neither, and every network transition, even one that only makes sure
    /// the service is stopped, used to fail with service.provisioning.association_missing: the App could not start
    /// at all. Only a missing association is checked this way, and only with a read-only SCM query; an
    /// association that exists but is invalid or names another user still fails without touching SCM.
    /// </remarks>
    /// <returns>The not-deployed status when SCM confirms the service is absent; otherwise null.</returns>
    private async Task<MihomoServiceStatus?> TryObserveUndeployedServiceAsync(
        ServiceConnection connection,
        CancellationToken cancellationToken)
    {
        if (connection.Endpoint.ProvisioningFailureCode == MihomoServiceIpcEndpoint.StoreEditionCode)
        {
            return GetLatestStatus();
        }
        if (!string.Equals(
                connection.Endpoint.ProvisioningFailureCode,
                MihomoServiceIpcEndpoint.AssociationMissingCode,
                StringComparison.Ordinal))
        {
            return null;
        }

        ServiceQueryResult query = await QueryStatusAsync(cancellationToken).ConfigureAwait(false);
        if (query.State != ServiceControllerState.NotInstalled)
        {
            return null;
        }

        CacheLatestStatus(query.Status, "MihomoService.Status.NotDeployed");
        return query.Status;
    }

    private MihomoServiceStatus CreateProvisioningFailureStatus(MihomoServiceIpcEndpoint endpoint)
    {
        string failureCode = endpoint.ProvisioningFailureCode
            ?? throw new InvalidOperationException(
                "A provisioned service endpoint has no provisioning failure status.");
        return MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown")) with
        {
            ProvisioningFailureCode = failureCode,
        };
    }

    private string GetString(string key)
    {
        return _getString(key);
    }

    private static string GetScmStatusMessageKey(MihomoServiceStatus status) =>
        !status.IsKnown ? "MihomoService.Status.Unknown"
        : !status.IsInstalled ? "MihomoService.Status.NotDeployed"
        : status.IsScmRunning ? "MihomoService.Status.DeployedRunning"
        : "MihomoService.Status.Deployed";

    private static string GetReadyStatusMessageKey(MihomoServiceStatus status) =>
        status.IsRunning ? "MihomoService.Status.DeployedRunning" : "MihomoService.Status.Deployed";

    private void CacheLatestStatus(MihomoServiceStatus status, string messageKey)
    {
        lock (_statusLock)
        {
            _latestStatus = status;
            _latestStatusMessageKey = messageKey;
        }
    }

    private ServiceQueryResult CacheUnknownQueryResult()
    {
        MihomoServiceStatus status = MihomoServiceStatus.Unknown(GetString("MihomoService.Status.Unknown"));
        CacheLatestStatus(status, "MihomoService.Status.Unknown");
        return new ServiceQueryResult(status, ServiceControllerState.Unknown);
    }

    private static ServiceControllerState ParseServiceControllerState(string output)
    {
        if (output.Contains("START_PENDING", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceControllerState.StartPending;
        }

        if (output.Contains("STOP_PENDING", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceControllerState.StopPending;
        }

        if (output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceControllerState.Running;
        }

        if (output.Contains("STOPPED", StringComparison.OrdinalIgnoreCase))
        {
            return ServiceControllerState.Stopped;
        }

        return ServiceControllerState.Other;
    }

    private readonly record struct ServiceQueryResult(
        MihomoServiceStatus Status,
        ServiceControllerState State)
    {
        public bool IsConclusive => Status.IsKnown && State is not (
            ServiceControllerState.Unknown or ServiceControllerState.Other);

        public bool IsPending => State is ServiceControllerState.StartPending
            or ServiceControllerState.StopPending;
    }

    private enum ServiceControllerState
    {
        Unknown,
        NotInstalled,
        Stopped,
        Running,
        StartPending,
        StopPending,
        Other,
    }
}
