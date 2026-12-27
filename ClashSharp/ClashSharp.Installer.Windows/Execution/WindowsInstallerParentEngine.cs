using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Execution;
using ClashSharp.Installer.Ownership;
using ClashSharp.Installer.Packages;
using ClashSharp.Installer.Payloads;
using ClashSharp.Installer.Transactions;
using ClashSharp.Installer.Windows.Certificates;
using ClashSharp.Installer.Windows.Files;
using ClashSharp.Installer.Windows.Machines;
using ClashSharp.Installer.Windows.Packages;
using ClashSharp.Installer.Windows.Retirement;
using ClashSharp.Installer.Windows.Transactions;

namespace ClashSharp.Installer.Windows.Execution;

internal interface IWindowsInstallerExecutionSession : IAsyncDisposable
{
    Task<InstallerExecutionResult> ExecuteAsync(
        InstallerRequest request,
        IProgress<InstallerProgress>? progress,
        CancellationToken cancellationToken);
}

internal interface IWindowsInstallerExecutionSessionFactory
{
    Task<IWindowsInstallerExecutionSession> CreateAsync(
        CancellationToken cancellationToken);
}

internal interface IWindowsInstallerOriginalRestorationSessionFactory : IWindowsInstallerExecutionSessionFactory
{
}

internal interface IWindowsInstallerOriginalRestorationSession
{
    Task<InstallerExecutionResult> RestoreOriginalAsync(InstallerRequest request,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken);
}

internal interface IWindowsInstallerOwnerTransferSessionFactory
{
    Task<InstallerExecutionResult> TransferAndExecuteAsync(
        Func<InstallerOwnerTransferOffer, CancellationToken, Task<bool>> confirm,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken);
}

internal interface IWindowsInstallerRetiredUninstallSessionFactory
{
    Task<InstallerExecutionResult> UninstallRetiredAccountAsync(
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken);
}

internal interface IWindowsInstallerParentInspector
{
    Task<InstallerRuntimeInspection> InspectAsync(
        InstallerRequest request,
        CancellationToken cancellationToken);
}

/// <summary>
/// Owns trusted request construction for the unelevated Installer parent and creates one bounded
/// coordinator/helper session per operation.
/// </summary>
public sealed class WindowsInstallerParentEngine : IInstallerRuntimeBackend, IInstallerOwnerTransferRuntimeBackend,
    IInstallerRetiredUninstallRuntimeBackend, IInstallerOriginalRestorationRuntimeBackend, IInstallerPreferencesRuntimeBackend,
    IInstallerApplicationLaunchBackend, IInstallerCertificateRetention
{
    private readonly object _lifetimeSync = new();
    private readonly InstallerReleaseManifest _manifest;
    private readonly string _targetSid;
    private readonly IWindowsInstallerExecutionSessionFactory _sessionFactory;
    private readonly IWindowsInstallerParentInspector _inspector;
    private readonly IWindowsInstallerApplicationLock _applicationLock;
    private readonly WindowsInstallerPreferencesCoordinator? _preferences;
    private readonly IWindowsPackagedApplicationLauncher _applicationLauncher;
    private bool _usesServiceProfile = true;
    private bool _active;
    private bool _disposed;

    private WindowsInstallerParentEngine(
        InstallerReleaseManifest manifest,
        string targetSid,
        IWindowsInstallerExecutionSessionFactory sessionFactory,
        IWindowsInstallerParentInspector inspector,
        IWindowsInstallerApplicationLock applicationLock,
        WindowsInstallerPreferencesCoordinator? preferences = null,
        IWindowsPackagedApplicationLauncher? applicationLauncher = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(sessionFactory);
        ArgumentNullException.ThrowIfNull(inspector);
        ArgumentNullException.ThrowIfNull(applicationLock);
        manifest.Validate();
        InstallerProtocolValidation.ValidateTargetSid(targetSid);
        _manifest = manifest;
        _applicationLauncher = applicationLauncher ?? new WindowsPackagedSetupLauncher();
        _targetSid = targetSid;
        _sessionFactory = sessionFactory;
        _inspector = inspector;
        _applicationLock = applicationLock;
        _preferences = preferences;
    }

    /// <summary>
    /// Creates the parent engine from the exact embedded manifest bytes and current Installer path.
    /// No package, certificate, service, UAC, or protected-state mutation occurs during creation.
    /// </summary>
    /// <param name="embeddedManifestBytes">Exact signed-resource manifest bytes.</param>
    /// <param name="installerExecutablePath">Path of the currently running Installer executable.</param>
    public static WindowsInstallerParentEngine CreateDefault(
        ReadOnlyMemory<byte> embeddedManifestBytes,
        string installerExecutablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installerExecutablePath);
        if (embeddedManifestBytes.IsEmpty)
        {
            throw new InstallerProtocolException("installer.release.manifest_missing");
        }

        byte[] manifestBytes = embeddedManifestBytes.ToArray();
        InstallerReleaseManifest manifest = InstallerReleaseManifestCodec.Parse(manifestBytes);
        string targetSid = WindowsInstallerCurrentUser.GetSid();
        var sessionFactory = new WindowsInstallerExecutionSessionFactory(
            manifestBytes,
            manifest,
            installerExecutablePath,
            targetSid,
            WindowsInstallerCurrentUser.GetSid);
        var inspector = new WindowsInstallerParentInspector(
            manifest,
            targetSid,
            installerExecutablePath,
            new WindowsInstallerExecutableTrustVerifier(manifest));
        return new WindowsInstallerParentEngine(
            manifest,
            targetSid,
            sessionFactory,
            inspector,
            WindowsInstallerApplicationLock.CreateCurrentUser(),
            new WindowsInstallerPreferencesCoordinator(manifest, targetSid));
    }

    /// <summary>Gets the release version derived from the embedded manifest.</summary>
    public string ReleaseVersion => _manifest.ExpectedPackageVersion;

    /// <inheritdoc />
    public bool SupportsApplicationLaunch => true;

    /// <inheritdoc />
    public async Task LaunchApplicationAsync(CancellationToken cancellationToken)
    {
        if (!TryEnter()) { throw new InstallerProtocolException("installer.concurrent_action_rejected"); }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (WindowsInstallerCurrentUser.GetSid() != _targetSid) { throw new InstallerProtocolException("installer.launch.target_user_mismatch"); }
            var packages = new WindowsPackageManagerFacade();
            WindowsStoreRegistrationInspector.RequireStandalone(packages, _targetSid, cancellationToken);
            InstallerInstalledPackage? installed = WindowsPackageRegistrationInspector.Inspect(packages, _targetSid, _manifest);
            if (installed is not { IsHealthy: true } || installed.Version != _manifest.ExpectedPackageVersion)
            {
                throw new InstallerProtocolException("installer.launch.installed_release_unconfirmed");
            }
            await _applicationLauncher.LaunchAsync(_manifest.PackageIdentity.PackageFamilyName + "!App", cancellationToken).ConfigureAwait(false);
        }
        finally { Exit(); }
    }

    /// <inheritdoc />
    public bool SupportsOwnerTransfer => _usesServiceProfile && _sessionFactory is IWindowsInstallerOwnerTransferSessionFactory;

    /// <inheritdoc />
    public bool SupportsRetiredUninstall => _sessionFactory is IWindowsInstallerRetiredUninstallSessionFactory;

    /// <inheritdoc />
    public bool SupportsOriginalRestoration => _sessionFactory is IWindowsInstallerOriginalRestorationSessionFactory;

    /// <inheritdoc />
    public bool SupportsInstallPreferences => _preferences is not null;

    /// <inheritdoc />
    public async Task<InstallerExecutionResult> RestoreOriginalAsync(IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        if (!SupportsOriginalRestoration) { throw new InstallerProtocolException("installer.recovery.capability_unavailable"); }
        if (!TryEnter()) { return new(InstallerExecutionOutcome.Blocked, "installer.concurrent_action_rejected", null, false); }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var request = new InstallerRequest(InstallerOperation.Repair, _targetSid, false,
                _manifest.ExpectedPackageVersion, _manifest.InstallerPayloadSha256);
            request.Validate();
            using IDisposable applicationLease = _applicationLock.Acquire(_targetSid, cancellationToken)
                ?? throw new InstallerProtocolException("installer.application_lock.lease_missing");
            if (_preferences is not null)
            {
                InstallerRuntimeInspection inspection = await _inspector.InspectAsync(request, cancellationToken).ConfigureAwait(false);
                ValidateInspection(inspection);
                if (inspection.Environment.DistributionBlock(request.Operation) is { } channel)
                {
                    return new(InstallerExecutionOutcome.Blocked, channel, null, false);
                }
            }
            await using IWindowsInstallerExecutionSession session = await _sessionFactory.CreateAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new InstallerProtocolException("installer.runtime.execution_session_missing");
            if (session is not IWindowsInstallerOriginalRestorationSession recovery)
            {
                throw new InstallerProtocolException("installer.recovery.capability_unavailable");
            }
            return await recovery.RestoreOriginalAsync(request, progress, cancellationToken).ConfigureAwait(false);
        }
        finally { Exit(); }
    }

    /// <inheritdoc />
    public async Task<InstallerExecutionResult> UninstallRetiredAccountAsync(
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        if (_sessionFactory is not IWindowsInstallerRetiredUninstallSessionFactory retired)
        {
            throw new InstallerProtocolException("installer.retired_uninstall.unavailable");
        }
        if (!TryEnter())
        {
            return new(InstallerExecutionOutcome.Blocked, "installer.concurrent_action_rejected", null, false);
        }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using IDisposable applicationLease = _applicationLock.Acquire(_targetSid, cancellationToken)
                ?? throw new InstallerProtocolException("installer.application_lock.lease_missing");
            if (_preferences is not null)
            {
                var request = new InstallerRequest(InstallerOperation.Uninstall, _targetSid, false,
                    _manifest.ExpectedPackageVersion, _manifest.InstallerPayloadSha256);
                InstallerRuntimeInspection inspection = await _inspector.InspectAsync(request, cancellationToken).ConfigureAwait(false);
                ValidateInspection(inspection);
                if (inspection.Environment.DistributionBlock(request.Operation,
                    inspection.DurableTransaction?.Journal.Operation == InstallerOperation.Uninstall) is { } channel)
                {
                    return new(InstallerExecutionOutcome.Blocked, channel, null, false);
                }
                if (inspection.Environment.IsApplicationRunning)
                {
                    return new(InstallerExecutionOutcome.Blocked, "installer.application_running", null, false);
                }
                if (inspection.Environment.Store is not null)
                {
                    return new(InstallerExecutionOutcome.Blocked, "installer.package.channels_conflict", null, false);
                }
                if (await PrepareNetworkRemovalAsync(inspection, cancellationToken).ConfigureAwait(false) is { } blocked) { return blocked; }
            }
            WindowsInstallerPreferencesPlan? preferences = _preferences?.Prepare(InstallerOperation.Uninstall, null, null);
            InstallerExecutionResult result = await retired.UninstallRetiredAccountAsync(progress, cancellationToken).ConfigureAwait(false);
            if (result.Outcome == InstallerExecutionOutcome.Succeeded && _preferences is not null && preferences is not null)
            {
                try { await _preferences.RemoveAsync(preferences, cancellationToken).ConfigureAwait(false); }
                catch (Exception exception) when (!InstallerExceptionPolicy.IsProcessFatal(exception))
                {
                    result = result with { PreferencesWarnings = InstallerPreferencesWarnings.UserSetupPending };
                }
            }
            return result;
        }
        catch (InstallerUserCancelledException exception)
        {
            return new(InstallerExecutionOutcome.Cancelled, exception.DiagnosticCode, null, false);
        }
        finally { Exit(); }
    }

    /// <inheritdoc />
    public Task<InstallerExecutionResult> TransferAndExecuteAsync(
        Func<InstallerOwnerTransferOffer, CancellationToken, Task<bool>> confirm,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken) =>
        TransferCoreAsync(null, confirm, progress, cancellationToken);

    /// <inheritdoc />
    public Task<InstallerExecutionResult> TransferWithPreferencesAsync(InstallerPreferences preferences,
        Func<InstallerOwnerTransferOffer, CancellationToken, Task<bool>> confirm,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        preferences.Validate();
        if (_preferences is null) { throw new InstallerProtocolException("installer.preferences.unavailable"); }
        return TransferCoreAsync(preferences, confirm, progress, cancellationToken);
    }

    private async Task<InstallerExecutionResult> TransferCoreAsync(InstallerPreferences? selected,
        Func<InstallerOwnerTransferOffer, CancellationToken, Task<bool>> confirm,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(confirm);
        if (_sessionFactory is not IWindowsInstallerOwnerTransferSessionFactory transfer)
        {
            throw new InstallerProtocolException("installer.owner_transfer.unavailable");
        }
        if (!TryEnter())
        {
            return new(InstallerExecutionOutcome.Blocked, "installer.concurrent_action_rejected", null, false);
        }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using IDisposable applicationLease = _applicationLock.Acquire(_targetSid, cancellationToken)
                ?? throw new InstallerProtocolException("installer.application_lock.lease_missing");
            if (selected is { InstallTransparentProxyService: false }
                || selected is null && _preferences is not null && !_preferences.UsesService)
            {
                return new(InstallerExecutionOutcome.Blocked, "installer.preferences.service_not_selected", null, false);
            }
            WindowsInstallerPreferencesPlan? plan = null;
            InstallerOperation operation = InstallerOperation.Install;
            if (_preferences is not null)
            {
                var request = new InstallerRequest(operation, _targetSid, false, _manifest.ExpectedPackageVersion, _manifest.InstallerPayloadSha256);
                InstallerRuntimeInspection inspection = await _inspector.InspectAsync(request, cancellationToken).ConfigureAwait(false);
                ValidateInspection(inspection);
                if (inspection.Environment.DistributionBlock(request.Operation,
                    inspection.DurableTransaction?.Journal.Operation == InstallerOperation.Uninstall) is { } channel)
                {
                    return new(InstallerExecutionOutcome.Blocked, channel, null, false);
                }
                if (inspection.Environment.IsApplicationRunning)
                {
                    return new(InstallerExecutionOutcome.Blocked, "installer.application_running", null, false);
                }
                operation = inspection.Environment.InstalledPackageVersion is null ? InstallerOperation.Install : InstallerOperation.Repair;
                plan = _preferences.Prepare(operation, selected, inspection.DurableTransaction?.Journal);
            }
            InstallerExecutionResult result = await transfer.TransferAndExecuteAsync(confirm, progress, cancellationToken).ConfigureAwait(false);
            return await CompletePreferencesAfterCoreAsync(result, operation, plan, cancellationToken).ConfigureAwait(false);
        }
        catch (InstallerUserCancelledException exception)
        {
            return new(InstallerExecutionOutcome.Cancelled, exception.DiagnosticCode, null, false);
        }
        finally
        {
            Exit();
        }
    }

    /// <summary>
    /// Reads platform, exact current-user package/process state, and the protected recovery journal
    /// without creating a helper or acquiring mutation authority.
    /// </summary>
    /// <param name="cancellationToken">Cancels the bounded read-only inspection.</param>
    public async Task<InstallerRuntimeInspection> InspectAsync(
        CancellationToken cancellationToken)
    {
        EnterOrThrow();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var request = new InstallerRequest(
                InstallerOperation.Uninstall,
                _targetSid,
                AllowReassociation: false,
                _manifest.ExpectedPackageVersion,
                _manifest.InstallerPayloadSha256);
            // Authenticode and Windows package inspection contain synchronous native calls.
            // Own and await their worker inside this generation, including cancellation cleanup.
            InstallerRuntimeInspection inspection = await Task.Run(
                () => _inspector.InspectAsync(request, cancellationToken),
                cancellationToken)
                .ConfigureAwait(false)
                ?? throw new InstallerProtocolException(
                    "installer.runtime.inspection_result_missing");
            ValidateInspection(inspection);
            if (_preferences is not null)
            {
                _usesServiceProfile = inspection.Environment.Store is null && _preferences.UsesService;
                inspection = inspection with
                {
                    PendingUserPreferences = inspection.Environment.Store is null
                        && inspection.DurableTransaction is null && _preferences.HasPending,
                };
            }
            return inspection;
        }
        finally
        {
            Exit();
        }
    }

    /// <summary>
    /// Executes one exact operation. Concurrent calls are rejected before creating a helper or
    /// touching any package or machine capability.
    /// </summary>
    /// <param name="operation">Install, Repair, or Uninstall.</param>
    /// <param name="progress">Optional best-effort progress observer.</param>
    /// <param name="cancellationToken">Cancels before durable intent or requests safe recovery.</param>
    public Task<InstallerExecutionResult> ExecuteAsync(
        InstallerOperation operation,
        IProgress<InstallerProgress>? progress,
        CancellationToken cancellationToken) => ExecuteCoreAsync(operation, null, progress, cancellationToken);

    /// <inheritdoc />
    public Task<InstallerExecutionResult> InstallWithPreferencesAsync(InstallerPreferences preferences,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        preferences.Validate();
        if (_preferences is null) { throw new InstallerProtocolException("installer.preferences.unavailable"); }
        return ExecuteCoreAsync(InstallerOperation.Install, preferences, progress, cancellationToken);
    }

    /// <inheritdoc />
    public bool SupportsCertificateRetention => true;

    /// <inheritdoc />
    public Task<InstallerExecutionResult> UninstallKeepingCertificatesAsync(
        IProgress<InstallerProgress> progress, CancellationToken cancellationToken) =>
        ExecuteCoreAsync(InstallerOperation.Uninstall, null, progress, keepCertificates: true, cancellationToken);

    private Task<InstallerExecutionResult> ExecuteCoreAsync(InstallerOperation operation, InstallerPreferences? selected,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken) =>
        ExecuteCoreAsync(operation, selected, progress, keepCertificates: false, cancellationToken);

    private async Task<InstallerExecutionResult> ExecuteCoreAsync(InstallerOperation operation, InstallerPreferences? selected,
        IProgress<InstallerProgress>? progress, bool keepCertificates, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(operation))
        {
            throw new InstallerProtocolException(
                "installer.request.operation_invalid");
        }

        if (!TryEnter())
        {
            return new InstallerExecutionResult(
                InstallerExecutionOutcome.Blocked,
                "installer.concurrent_action_rejected",
                LastDurablePhase: null,
                RecoveryPending: false);
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var request = new InstallerRequest(
                operation,
                _targetSid,
                AllowReassociation: false,
                _manifest.ExpectedPackageVersion,
                _manifest.InstallerPayloadSha256)
            {
                KeepPackageCertificates = keepCertificates,
            };
            request.Validate();
            using IDisposable applicationLease = _applicationLock.Acquire(_targetSid, cancellationToken)
                ?? throw new InstallerProtocolException("installer.application_lock.lease_missing");
            WindowsInstallerPreferencesPlan? preferencePlan = null;
            if (_preferences is not null)
            {
                InstallerRuntimeInspection inspection = await _inspector.InspectAsync(request, cancellationToken).ConfigureAwait(false);
                ValidateInspection(inspection);
                if (inspection.Environment.DistributionBlock(request.Operation,
                    inspection.DurableTransaction?.Journal.Operation == InstallerOperation.Uninstall) is { } channel)
                {
                    return new(InstallerExecutionOutcome.Blocked, channel, null, false);
                }
                if (inspection.Environment.IsApplicationRunning)
                {
                    return new(InstallerExecutionOutcome.Blocked, "installer.application_running", null, false);
                }
                if (operation == InstallerOperation.Uninstall
                    && await PrepareNetworkRemovalAsync(inspection, cancellationToken).ConfigureAwait(false) is { } blocked)
                {
                    return blocked;
                }
                preferencePlan = _preferences.Prepare(operation, selected, inspection.DurableTransaction?.Journal);
                // An interrupted uninstall must finish with the original user's choice.
                request = request with
                {
                    InstallTransparentProxyService = preferencePlan.IncludeService,
                    KeepPackageCertificates = operation == InstallerOperation.Uninstall
                        && (inspection.DurableTransaction?.Journal.KeepPackageCertificates ?? keepCertificates),
                };
            }
            InstallerExecutionResult result;
            await using (IWindowsInstallerExecutionSession session =
                await _sessionFactory
                    .CreateAsync(cancellationToken)
                    .ConfigureAwait(false)
                ?? throw new InstallerProtocolException(
                    "installer.runtime.execution_session_missing"))
            {
                result = await session.ExecuteAsync(request, progress, cancellationToken).ConfigureAwait(false);
            }
            return await CompletePreferencesAfterCoreAsync(result, operation, preferencePlan, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Exit();
        }
    }

    // Privileged execution has ended before this boundary. A user-only failure retains
    // the verified intent and can never trigger another package or service mutation.
    private async Task<InstallerExecutionResult> CompletePreferencesAfterCoreAsync(InstallerExecutionResult result,
        InstallerOperation operation, WindowsInstallerPreferencesPlan? preferencePlan, CancellationToken cancellationToken)
    {
        if (result.Outcome == InstallerExecutionOutcome.Succeeded && _preferences is not null && preferencePlan is not null)
        {
            try
            {
                if (operation == InstallerOperation.Uninstall)
                {
                    await _preferences.RemoveAsync(preferencePlan, cancellationToken).ConfigureAwait(false);
                }
                else if (preferencePlan.Document is { } document)
                {
                    WindowsInstallerPreferencesDocument verified = _preferences.ConfirmCore(document);
                    InstallerPreferencesWarnings warnings = await _preferences.ApplyAsync(verified, cancellationToken).ConfigureAwait(false);
                    result = result with { PreferencesWarnings = warnings };
                }
            }
            catch (Exception exception) when (!InstallerExceptionPolicy.IsProcessFatal(exception))
            {
                // Core state is already verified. Keep the user-only intent and offer a
                // separate retry instead of rolling back or rerunning privileged mutation.
                result = result with
                {
                    DiagnosticCode = exception is InstallerProtocolException protocol ? protocol.DiagnosticCode : "installer.preferences.pending",
                    PreferencesWarnings = InstallerPreferencesWarnings.UserSetupPending,
                };
            }
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<InstallerExecutionResult> CompletePreferencesAsync(IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        if (_preferences is null) { throw new InstallerProtocolException("installer.preferences.unavailable"); }
        if (!TryEnter()) { return new(InstallerExecutionOutcome.Blocked, "installer.concurrent_action_rejected", null, false); }
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using IDisposable applicationLease = _applicationLock.Acquire(_targetSid, cancellationToken)
                ?? throw new InstallerProtocolException("installer.application_lock.lease_missing");
            var request = new InstallerRequest(InstallerOperation.Install, _targetSid, false,
                _manifest.ExpectedPackageVersion, _manifest.InstallerPayloadSha256);
            InstallerRuntimeInspection inspection = await _inspector.InspectAsync(request, cancellationToken).ConfigureAwait(false);
            ValidateInspection(inspection);
            if (inspection.Environment.DistributionBlock(request.Operation) is { } channel)
            {
                return new(InstallerExecutionOutcome.Blocked, channel, null, false);
            }
            if (inspection.DurableTransaction is not null || inspection.Environment.IsApplicationRunning
                || inspection.Environment.InstalledPackageVersion != _manifest.ExpectedPackageVersion)
            {
                return new(InstallerExecutionOutcome.Blocked, "installer.preferences.core_verification_required", null, false);
            }
            WindowsInstallerPreferencesDocument document = _preferences.RequirePending();
            try
            {
                InstallerPreferencesWarnings warnings = await _preferences.ApplyAsync(document, cancellationToken).ConfigureAwait(false);
                return new(InstallerExecutionOutcome.Succeeded, "installer.completed", InstallerTransactionPhase.Verified, false)
                { PreferencesWarnings = warnings };
            }
            catch (Exception exception) when (!InstallerExceptionPolicy.IsProcessFatal(exception))
            {
                return new(InstallerExecutionOutcome.Succeeded, "installer.preferences.pending", InstallerTransactionPhase.Verified, false)
                { PreferencesWarnings = InstallerPreferencesWarnings.UserSetupPending };
            }
        }
        finally { Exit(); }
    }

    private bool TryEnter()
    {
        lock (_lifetimeSync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_active)
            {
                return false;
            }

            _active = true;
            return true;
        }
    }

    private void EnterOrThrow()
    {
        if (!TryEnter())
        {
            throw new InstallerProtocolException(
                "installer.concurrent_action_rejected");
        }
    }

    private void Exit()
    {
        lock (_lifetimeSync)
        {
            _active = false;
        }
    }

    /// <summary>Runs under the application lease before either removal session can erase the current user's LocalState.</summary>
    private async Task<InstallerExecutionResult?> PrepareNetworkRemovalAsync(InstallerRuntimeInspection inspection, CancellationToken cancellationToken)
    {
        if (_preferences is null || inspection.Environment is not { IsSupported: true, InstalledPackageVersion: not null }) { return null; }
        try
        {
            await _preferences.RestoreNetworkBeforeRemovalAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception failure) when (!InstallerExceptionPolicy.IsProcessFatal(failure) && !cancellationToken.IsCancellationRequested)
        {
            return new(InstallerExecutionOutcome.Blocked, "installer.preferences.network_restore_unconfirmed",
                null, inspection.DurableTransaction is not null);
        }
    }

    private void ValidateInspection(InstallerRuntimeInspection inspection)
    {
        inspection.Validate();
        if (!string.Equals(
                inspection.ReleaseVersion,
                _manifest.ExpectedPackageVersion,
                StringComparison.Ordinal))
        {
            throw new InstallerProtocolException(
                "installer.runtime.inspection_result_invalid");
        }
    }

    /// <summary>Prevents new sessions; an already-running bounded session is allowed to finish.</summary>
    public void Dispose()
    {
        lock (_lifetimeSync)
        {
            _disposed = true;
        }
    }

    internal static WindowsInstallerParentEngine CreateForTesting(
        InstallerReleaseManifest manifest,
        string targetSid,
        IWindowsInstallerExecutionSessionFactory sessionFactory,
        IWindowsInstallerApplicationLock applicationLock,
        IWindowsInstallerParentInspector? inspector = null,
        WindowsInstallerPreferencesCoordinator? preferences = null) =>
        new(
            manifest,
            targetSid,
            sessionFactory,
            inspector ?? UnavailableWindowsInstallerParentInspector.Instance,
            applicationLock,
            preferences);
}

internal sealed class WindowsInstallerParentInspector : IWindowsInstallerParentInspector
{
    private readonly InstallerReleaseManifest _manifest;
    private readonly string _targetSid;
    private readonly string _installerExecutablePath;
    private readonly IWindowsInstallerExecutableTrustVerifier _trustVerifier;

    internal WindowsInstallerParentInspector(
        InstallerReleaseManifest manifest,
        string targetSid,
        string installerExecutablePath,
        IWindowsInstallerExecutableTrustVerifier trustVerifier)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(installerExecutablePath);
        ArgumentNullException.ThrowIfNull(trustVerifier);
        manifest.Validate();
        InstallerProtocolValidation.ValidateTargetSid(targetSid);
        _manifest = manifest;
        _targetSid = targetSid;
        _installerExecutablePath = installerExecutablePath;
        _trustVerifier = trustVerifier;
    }

    public async Task<InstallerRuntimeInspection> InspectAsync(
        InstallerRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        request.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(request.TargetSid, _targetSid, StringComparison.Ordinal)
            || !string.Equals(
                request.ExpectedPackageVersion,
                _manifest.ExpectedPackageVersion,
                StringComparison.Ordinal)
            || !string.Equals(
                request.InstallerPayloadSha256,
                _manifest.InstallerPayloadSha256,
                StringComparison.Ordinal))
        {
            throw new InstallerProtocolException(
                "installer.runtime.inspection_request_mismatch");
        }

        using IWindowsInstallerExecutableTrustLease trustLease = await _trustVerifier
            .VerifyAsync(_installerExecutablePath, cancellationToken)
            .ConfigureAwait(false);
        var environment = new WindowsInstallerEnvironment(_manifest);
        using WindowsInstallerProtectedTransactionReader transactionReader =
            WindowsInstallerProtectedTransactionReader.CreateDefault(_targetSid);
        InstallerEnvironmentSnapshot environmentSnapshot = await environment
            .InspectAsync(request, cancellationToken)
            .ConfigureAwait(false);
        InstallerTransactionSnapshot? durable = await transactionReader
            .LoadAsync(cancellationToken)
            .ConfigureAwait(false);
        durable?.Validate();
        if (durable is { } pending
            && (!string.Equals(
                    pending.Journal.TargetSid,
                    request.TargetSid,
                    StringComparison.Ordinal)
                || !string.Equals(
                    pending.Journal.ExpectedPackageVersion,
                    request.ExpectedPackageVersion,
                    StringComparison.Ordinal)
                || !string.Equals(
                    pending.Journal.InstallerPayloadSha256,
                    request.InstallerPayloadSha256,
                    StringComparison.Ordinal)))
        {
            throw new InstallerProtocolException(
                "installer.transaction.release_conflict");
        }

        var inspection = new InstallerRuntimeInspection(
            environmentSnapshot,
            durable,
            _manifest.ExpectedPackageVersion);
        inspection.Validate();
        return inspection;
    }
}

internal sealed class UnavailableWindowsInstallerParentInspector
    : IWindowsInstallerParentInspector
{
    internal static UnavailableWindowsInstallerParentInspector Instance { get; } = new();

    private UnavailableWindowsInstallerParentInspector()
    {
    }

    public Task<InstallerRuntimeInspection> InspectAsync(
        InstallerRequest request,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}

internal sealed class WindowsInstallerExecutionSessionFactory
    : IWindowsInstallerExecutionSessionFactory, IWindowsInstallerOwnerTransferSessionFactory, IWindowsInstallerRetiredUninstallSessionFactory,
        IWindowsInstallerOriginalRestorationSessionFactory
{
    private readonly byte[] _embeddedManifestBytes;
    private readonly InstallerReleaseManifest _manifest;
    private readonly string _installerExecutablePath;
    private readonly string _targetSid;
    private readonly Func<string?> _currentSid;

    internal WindowsInstallerExecutionSessionFactory(
        ReadOnlyMemory<byte> embeddedManifestBytes,
        InstallerReleaseManifest manifest,
        string installerExecutablePath,
        string targetSid,
        Func<string?> currentSid)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentException.ThrowIfNullOrWhiteSpace(installerExecutablePath);
        ArgumentNullException.ThrowIfNull(currentSid);
        if (embeddedManifestBytes.IsEmpty)
        {
            throw new InstallerProtocolException("installer.release.manifest_missing");
        }

        manifest.Validate();
        InstallerProtocolValidation.ValidateTargetSid(targetSid);
        _embeddedManifestBytes = embeddedManifestBytes.ToArray();
        _manifest = manifest;
        _installerExecutablePath = installerExecutablePath;
        _targetSid = targetSid;
        _currentSid = currentSid;
    }

    public Task<IWindowsInstallerExecutionSession> CreateAsync(CancellationToken cancellationToken) =>
        CreateAsync(null, cancellationToken);

    public async Task<InstallerExecutionResult> UninstallRetiredAccountAsync(
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        var request = new InstallerRequest(InstallerOperation.Uninstall, _targetSid, false,
            _manifest.ExpectedPackageVersion, _manifest.InstallerPayloadSha256);
        var environment = new WindowsInstallerEnvironment(_manifest);
        InstallerEnvironmentSnapshot inspection = await environment.InspectAsync(request, cancellationToken).ConfigureAwait(false);
        if (inspection.Store is not null)
        {
            return new(InstallerExecutionOutcome.Blocked, "installer.package.store_managed", null, false);
        }
        if (inspection.IsApplicationRunning)
        {
            return new(InstallerExecutionOutcome.Blocked, "installer.application_running", null, false);
        }
        WindowsRetiredUninstallParentHandoff handoff = await WindowsRetiredUninstallBroker.CreateDefault(
            _installerExecutablePath, _manifest, _targetSid).StartAsync(cancellationToken).ConfigureAwait(false);
        await using WindowsMachineHelperBroker broker = handoff.Broker;
        var receipts = new WindowsRetiredUninstallReceipts(handoff.Ready, broker);
        var machine = new WindowsElevatedMachineAdapter(receipts, _currentSid);
        var coordinator = new InstallerCoordinator(environment,
            new WindowsInstallerReleaseVerifier(_embeddedManifestBytes, _installerExecutablePath), receipts,
            new VerifiedInstallerPackageMutation(new WindowsCurrentUserPackageStoreAdapter()),
            machine, machine, receipts);
        return await coordinator.ExecuteAsync(request, progress, cancellationToken).ConfigureAwait(false);
    }

    public async Task<InstallerExecutionResult> TransferAndExecuteAsync(
        Func<InstallerOwnerTransferOffer, CancellationToken, Task<bool>> confirm,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        var request = new InstallerRequest(InstallerOperation.Install, _targetSid, false,
            _manifest.ExpectedPackageVersion, _manifest.InstallerPayloadSha256);
        InstallerEnvironmentSnapshot environment = await new WindowsInstallerEnvironment(_manifest)
            .InspectAsync(request, cancellationToken).ConfigureAwait(false);
        string? blocked = environment.Store is not null ? "installer.package.store_managed"
            : !environment.IsSupported ? environment.BlockingDiagnosticCode ?? "installer.platform.unsupported"
            : environment.IsApplicationRunning ? "installer.application_running"
            : environment.InstalledPackageVersion is { } installed
                && InstallerProtocolValidation.ParsePackageVersion(installed) > InstallerProtocolValidation.ParsePackageVersion(_manifest.ExpectedPackageVersion)
                ? "installer.package.downgrade_rejected" : null;
        if (blocked is not null)
        {
            return new(InstallerExecutionOutcome.Blocked, blocked, null, false);
        }
        InstallerOperation operation = environment.InstalledPackageVersion is null ? InstallerOperation.Install : InstallerOperation.Repair;
        WindowsOwnerTransferParentHandoff handoff = await WindowsOwnerTransferBroker.CreateDefault(
            _installerExecutablePath, _manifest, _targetSid).StartAsync(operation, confirm, cancellationToken).ConfigureAwait(false);
        // CreateAsync takes broker ownership even when cancellation or reader construction fails.
        await using IWindowsInstallerExecutionSession session = await CreateAsync(handoff.Broker, cancellationToken).ConfigureAwait(false);
        return await session.ExecuteAsync(request with { Operation = handoff.Continuation.Journal.Operation },
            progress, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IWindowsInstallerExecutionSession> CreateAsync(
        WindowsMachineHelperBroker? adoptedBroker, CancellationToken cancellationToken)
    {
        WindowsInstallerProtectedTransactionReader? transactionReader = null;
        WindowsMachineHelperBroker? broker = adoptedBroker;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var environment = new WindowsInstallerEnvironment(_manifest);
            var releaseVerifier = new WindowsInstallerReleaseVerifier(
                _embeddedManifestBytes,
                _installerExecutablePath);
            var certificatePostcondition = new WindowsInstallerCertificatePostcondition();
            transactionReader = WindowsInstallerProtectedTransactionReader.CreateDefault(
                _targetSid);
            var packageMutation = new VerifiedInstallerPackageMutation(
                new WindowsCurrentUserPackageStoreAdapter(), transactionReader);
            broker ??= WindowsMachineHelperBroker.CreateDefault(
                _installerExecutablePath,
                _manifest);
            var elevatedMachine = new WindowsElevatedMachineAdapter(broker, _currentSid);
            var coordinator = new InstallerCoordinator(
                environment,
                releaseVerifier,
                certificatePostcondition,
                packageMutation,
                elevatedMachine,
                elevatedMachine,
                transactionReader);
            IWindowsInstallerExecutionSession session =
                new WindowsInstallerExecutionSession(
                    coordinator,
                    transactionReader,
                    broker);
            return session;
        }
        catch
        {
            transactionReader?.Dispose();
            if (broker is not null)
            {
                await broker.DisposeAsync().ConfigureAwait(false);
            }

            throw;
        }
    }
}

internal sealed class WindowsInstallerExecutionSession : IWindowsInstallerExecutionSession, IWindowsInstallerOriginalRestorationSession
{
    private readonly InstallerCoordinator _coordinator;
    private readonly WindowsInstallerProtectedTransactionReader _transactionReader;
    private readonly WindowsMachineHelperBroker _broker;
    private bool _disposed;

    internal WindowsInstallerExecutionSession(
        InstallerCoordinator coordinator,
        WindowsInstallerProtectedTransactionReader transactionReader,
        WindowsMachineHelperBroker broker)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        ArgumentNullException.ThrowIfNull(transactionReader);
        ArgumentNullException.ThrowIfNull(broker);
        _coordinator = coordinator;
        _transactionReader = transactionReader;
        _broker = broker;
    }

    public Task<InstallerExecutionResult> ExecuteAsync(
        InstallerRequest request,
        IProgress<InstallerProgress>? progress,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _coordinator.ExecuteAsync(request, progress, cancellationToken);
    }

    public Task<InstallerExecutionResult> RestoreOriginalAsync(InstallerRequest request,
        IProgress<InstallerProgress>? progress, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _coordinator.RestoreOriginalAsync(request, progress, cancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _coordinator.Dispose();
        try
        {
            await _broker.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _transactionReader.Dispose();
            _disposed = true;
        }
    }
}
