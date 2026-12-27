using ClashSharp.ApplicationModel.Processes;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Unit tests for mihomo Windows service management.</summary>
public sealed class MihomoServiceManagerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestartAsync_RequiresExactDataGenerationAcknowledgement(bool ignoreIdentity)
    {
        Guid identity = Guid.NewGuid();
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        runner.Results.Enqueue(Completed(0));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        FakeMihomoServiceIpcClient ipc = new() { IgnoreDataGeneration = ignoreIdentity };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus result = await manager.RestartAsync(Generation, ConfigurationHash, CancellationToken.None, identity);

        Assert.Equal(identity, Assert.Single(ipc.Requests, request => request.Command == MihomoServiceIpcCommand.Reload).DataGenerationId);
        Assert.Equal(!ignoreIdentity, result.IsReady);
        if (ignoreIdentity)
        {
            Assert.Equal("service.ipc.protocol_invalid", result.IpcFailureCode);
            Assert.Equal(["query", "stop", "query"], runner.Requests.Select(request => request.Arguments[0]));
        }
        else
        {
            Assert.Equal(identity, result.ActiveDataGenerationId);
            Assert.Equal(identity, manager.GetLatestStatus().ActiveDataGenerationId);
            Assert.Single(runner.Requests);
        }
    }

    private const long Generation = 17;

    private const string ConfigurationHash =
        "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private const string IpcToken =
        "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789";

    [Fact]
    public async Task GetStatusAsync_WhenInitialAssociationRecovers_PublishesMatchingTransportAndCredential()
    {
        FakeProcessRunner runner = new();
        // The missing association is checked against SCM first: the service is installed, so it stays a failure.
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        FakeMihomoServiceIpcClient sentinel = new();
        FakeMihomoServiceIpcClient recovered = new();
        MihomoServiceIpcEndpoint endpoint = MihomoServiceIpcEndpoint.Create("S-1-5-21-100-200-300-1001", IpcToken);
        int loads = 0;
        MihomoServiceManager manager = CreateManager(runner, ipcClient: sentinel,
            endpoint: MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationInvalidCode),
            reloadConnection: () => ++loads == 1
                ? (MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationMissingCode), sentinel)
                : (endpoint, recovered));

        Assert.False(manager.GetLatestStatus().IsKnown);
        Assert.Equal(0, loads);
        MihomoServiceStatus unavailable = await manager.GetStatusAsync(CancellationToken.None);
        Assert.Equal(MihomoServiceIpcEndpoint.AssociationMissingCode, unavailable.ProvisioningFailureCode);
        Assert.Single(runner.Requests);
        Assert.Empty(sentinel.Requests);

        MihomoServiceStatus ready = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(ready.IsReady);
        Assert.Null(ready.ProvisioningFailureCode);
        Assert.Equal(ready with { MessageResourceKey = "MihomoService.Status.DeployedRunning" }, manager.GetLatestStatus());
        Assert.Equal(2, loads);
        Assert.Empty(sentinel.Requests);
        Assert.Collection(recovered.Requests,
            request => Assert.Equal(MihomoServiceIpcCommand.Hello, request.Command),
            request => Assert.Equal(MihomoServiceIpcCommand.Status, request.Command));
        Assert.All(recovered.Requests, request => Assert.Equal(endpoint.AuthenticationToken, request.AuthenticationToken));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LifecycleOperations_WhenAssociationRecovers_RetainAuthenticatedOwnershipChecks(bool restart)
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        FakeMihomoServiceIpcClient sentinel = new();
        FakeMihomoServiceIpcClient recovered = new();
        MihomoServiceIpcEndpoint endpoint = MihomoServiceIpcEndpoint.Create("S-1-5-21-100-200-300-1001", IpcToken);
        MihomoServiceManager manager = CreateManager(runner, ipcClient: sentinel,
            endpoint: MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationInvalidCode),
            reloadConnection: () => (endpoint, recovered));

        MihomoServiceStatus result = restart
            ? await manager.RestartAsync(Generation, ConfigurationHash, CancellationToken.None)
            : await manager.StopAsync(CancellationToken.None);

        Assert.True(result.IsKnown);
        Assert.Null(result.ProvisioningFailureCode);
        Assert.Equal(restart, result.IsReady);
        Assert.Contains(recovered.Requests, request => request.Command == (restart ? MihomoServiceIpcCommand.Reload : MihomoServiceIpcCommand.Stop));
        Assert.All(recovered.Requests, request => Assert.Equal(endpoint.AuthenticationToken, request.AuthenticationToken));
        Assert.Empty(sentinel.Requests);
        Assert.Single(runner.Requests);
    }

    [Fact]
    public async Task GetStatusAsync_AfterProvisioningSucceeds_DoesNotRebindDeployment()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceIpcEndpoint endpoint = MihomoServiceIpcEndpoint.Create("S-1-5-21-100-200-300-1001", IpcToken);
        int loads = 0;
        MihomoServiceManager manager = CreateManager(runner,
            endpoint: MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationInvalidCode),
            reloadConnection: () => { loads++; return (endpoint, ipc); });

        await manager.GetStatusAsync(CancellationToken.None);
        await manager.GetStatusAsync(CancellationToken.None);

        Assert.Equal(1, loads);
        Assert.Equal(4, ipc.Requests.Count);
        Assert.All(ipc.Requests, request => Assert.Equal(endpoint.AuthenticationToken, request.AuthenticationToken));
    }

    /// <summary>Simulates a machine installed without the transparent proxy service: no association and no service.</summary>
    /// <remarks>
    /// The App used to report a provisioning failure here, and every network transition, even one that only
    /// makes sure the service is stopped, failed with it, so the App could not start after such an install.
    /// </remarks>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutAssociation_WhenScmHasNoService_ReportsNotDeployedInsteadOfAFailure(bool stop)
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(1060));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc,
            endpoint: MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationMissingCode),
            reloadConnection: () => (MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationMissingCode), ipc));

        MihomoServiceStatus status = stop
            ? await manager.StopAsync(CancellationToken.None)
            : await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.False(status.IsInstalled);
        Assert.Null(status.ProvisioningFailureCode);
        Assert.False(manager.GetLatestStatus().IsInstalled);
        Assert.Single(runner.Requests);
        Assert.Empty(ipc.Requests);
    }

    [Fact]
    public async Task GetStatusAsync_WhenReloadStillRejectsOwner_DoesNotQueryOrConnect()
    {
        FakeProcessRunner runner = new();
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner,
            endpoint: MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationInvalidCode),
            reloadConnection: () => (MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.OwnerMismatchCode), ipc));

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.False(status.IsKnown);
        Assert.Equal(MihomoServiceIpcEndpoint.OwnerMismatchCode, status.ProvisioningFailureCode);
        Assert.Empty(runner.Requests);
        Assert.Empty(ipc.Requests);
    }

    [Fact]
    public async Task GetStatusAsync_WhenCancelled_DoesNotReloadAssociation()
    {
        int loads = 0;
        MihomoServiceIpcEndpoint endpoint = MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationInvalidCode);
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(new(), endpoint: endpoint,
            reloadConnection: () => { loads++; return (endpoint, ipc); });
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.GetStatusAsync(cancelled.Token));

        Assert.Equal(0, loads);
        Assert.Empty(ipc.Requests);
    }

    [Fact]
    public async Task GetLatestStatus_WhileAssociationReloadIsBlocked_RemainsAnIoFreeObservation()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        MihomoServiceIpcEndpoint endpoint = MihomoServiceIpcEndpoint.Create("S-1-5-21-100-200-300-1001", IpcToken);
        using ManualResetEventSlim release = new();
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MihomoServiceManager manager = CreateManager(runner,
            endpoint: MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.AssociationInvalidCode),
            reloadConnection: () =>
            {
                entered.SetResult();
                if (!release.Wait(TimeSpan.FromSeconds(10))) { throw new TimeoutException("Association test barrier expired."); }
                return (endpoint, new FakeMihomoServiceIpcClient());
            });
        Task<MihomoServiceStatus> refresh = Task.Run(() => manager.GetStatusAsync(CancellationToken.None));
        try
        {
            await entered.Task.WaitAsync(TestTimeouts.Completion);
            MihomoServiceStatus cached = await Task.Run(manager.GetLatestStatus).WaitAsync(TestTimeouts.Completion);

            Assert.False(cached.IsKnown);
            Assert.Equal(MihomoServiceIpcEndpoint.AssociationInvalidCode, cached.ProvisioningFailureCode);
            Assert.Empty(runner.Requests);
        }
        finally
        {
            release.Set();
            await refresh;
        }

        Assert.True(manager.GetLatestStatus().IsReady);
    }

    /// <summary>Verifies a manager does not report service absence before SCM has been queried.</summary>
    [Fact]
    public void GetLatestStatus_BeforeFirstQuery_ReturnsUnknownStatus()
    {
        FakeProcessRunner runner = new();
        MihomoServiceManager manager = CreateManager(runner);

        MihomoServiceStatus status = manager.GetLatestStatus();

        Assert.False(status.IsKnown);
        Assert.False(status.IsInstalled);
        Assert.False(status.IsRunning);
        Assert.Equal("unknown", status.Message);
        Assert.Empty(runner.Requests);
    }

    /// <summary>Changing display language updates cached text without repeating SCM/IPC or changing its facts.</summary>
    [Theory]
    [InlineData("STATE : 4 RUNNING", 0, "MihomoService.Status.DeployedRunning")]
    [InlineData("STATE : 1 STOPPED", 0, "MihomoService.Status.Deployed")]
    [InlineData("", 1060, "MihomoService.Status.NotDeployed")]
    [InlineData("", 5, "MihomoService.Status.Unknown")]
    public async Task GetLatestStatus_AfterLanguageChange_RelocalizesSameObservationWithoutIo(
        string scmOutput, int exitCode, string expectedKey)
    {
        string language = "zh-CN";
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(exitCode, standardOutput: scmOutput));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc,
            getString: key => language + ":" + key);
        MihomoServiceStatus observed = await manager.GetStatusAsync(CancellationToken.None);
        int processRequests = runner.Requests.Count;
        int ipcRequests = ipc.Requests.Count;

        language = "de-DE";
        Assert.Equal(observed with { Message = "de-DE:" + expectedKey, MessageResourceKey = expectedKey }, manager.GetLatestStatus());
        language = "fa-IR";
        Assert.Equal(observed with { Message = "fa-IR:" + expectedKey, MessageResourceKey = expectedKey }, manager.GetLatestStatus());
        language = "zh-CN";
        Assert.Equal(observed with { MessageResourceKey = expectedKey }, manager.GetLatestStatus());
        Assert.Equal(processRequests, runner.Requests.Count);
        Assert.Equal(ipcRequests, ipc.Requests.Count);
    }

    /// <summary>A live host with a confirmed stopped child retains the deployed message and ownership evidence.</summary>
    [Fact]
    public async Task GetLatestStatus_AfterStoppedChildLanguageChange_PreservesAuthenticatedIdleFacts()
    {
        string language = "zh-CN";
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc,
            getString: key => language + ":" + key);
        MihomoServiceStatus stopped = await manager.StopAsync(CancellationToken.None);
        int ipcRequests = ipc.Requests.Count;
        Assert.True(stopped.IsScmRunning);
        Assert.False(stopped.IsRunning);
        Assert.True(stopped.HasReleasedChildOwnership);

        language = "de-DE";
        Assert.Equal(stopped with { Message = "de-DE:MihomoService.Status.Deployed", MessageResourceKey = "MihomoService.Status.Deployed" }, manager.GetLatestStatus());
        Assert.Single(runner.Requests);
        Assert.Equal(ipcRequests, ipc.Requests.Count);
    }

    /// <summary>Relocalizing a failed authenticated probe must preserve its failure code and known SCM facts.</summary>
    [Fact]
    public async Task GetLatestStatus_AfterIpcFailureLanguageChange_PreservesFailureObservation()
    {
        string language = "zh-CN";
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE : 4 RUNNING"));
        FakeMihomoServiceIpcClient ipc = new() { Failure = new InvalidDataException("invalid handshake") };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc,
            getString: key => language + ":" + key);
        MihomoServiceStatus failed = await manager.GetStatusAsync(CancellationToken.None);
        int ipcRequests = ipc.Requests.Count;
        Assert.True(failed.IsScmRunning);
        Assert.False(failed.IsReady);
        Assert.NotNull(failed.IpcFailureCode);

        language = "fa-IR";
        Assert.Equal(failed with { Message = "fa-IR:MihomoService.Status.Unknown", MessageResourceKey = "MihomoService.Status.Unknown" }, manager.GetLatestStatus());
        Assert.Single(runner.Requests);
        Assert.Equal(ipcRequests, ipc.Requests.Count);
    }

    /// <summary>Verifies a failed sc.exe query maps to a localized not-deployed status.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenScQueryFails_ReturnsLocalizedNotDeployedStatus()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(1060, standardOutput: "service does not exist"));
        MihomoServiceManager manager = CreateManager(runner);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.False(status.IsInstalled);
        Assert.False(status.IsRunning);
        Assert.Equal("not deployed", status.Message);
        ProcessRequest request = Assert.Single(runner.Requests);
        Assert.Equal("sc.exe", request.FileName);
        Assert.Equal(["query", MihomoServiceManager.ServiceName], request.Arguments);
        Assert.False(request.RunElevated);
    }

    /// <summary>Verifies an invalid Installer association blocks every App-owned runtime entry point.</summary>
    [Fact]
    public async Task LifecycleOperations_WhenAssociationIsInvalid_FailClosedWithoutScmOrIpc()
    {
        FakeProcessRunner runner = new();
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceIpcEndpoint endpoint = MihomoServiceIpcEndpoint.Unprovisioned(
            MihomoServiceIpcEndpoint.AssociationInvalidCode);
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc, endpoint: endpoint);

        MihomoServiceStatus initial = manager.GetLatestStatus();
        MihomoServiceStatus queried = await manager.GetStatusAsync(CancellationToken.None);
        MihomoServiceStatus restarted = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);
        MihomoServiceStatus stopped = await manager.StopAsync(CancellationToken.None);

        Assert.All(
            new[] { initial, queried, restarted, stopped },
            status =>
            {
                Assert.False(status.IsKnown);
                Assert.Equal(
                    MihomoServiceIpcEndpoint.AssociationInvalidCode,
                    status.ProvisioningFailureCode);
            });
        Assert.Empty(runner.Requests);
        Assert.Empty(ipc.Requests);
    }

    /// <summary>Verifies diagnostics and typed controller capabilities cannot reach the sentinel pipe.</summary>
    [Fact]
    public async Task IpcCapabilities_WhenAssociationOwnerMismatches_FailClosedWithoutTransport()
    {
        FakeProcessRunner runner = new();
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceIpcEndpoint endpoint = MihomoServiceIpcEndpoint.Unprovisioned(
            MihomoServiceIpcEndpoint.OwnerMismatchCode);
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc, endpoint: endpoint);
        MihomoServiceIpcControllerBinding binding = new()
        {
            ServiceSessionId = Guid.NewGuid(),
            Generation = Generation,
            ConfigurationHash = ConfigurationHash,
        };

        InvalidOperationException logsFailure = await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => manager.ReadHostLogsAsync(CancellationToken.None));
        InvalidOperationException controllerFailure = await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => manager.SendControllerIpcAsync(
                MihomoServiceIpcCommand.GetConnections,
                binding,
                connectionId: null,
                proxySelection: null,
                runtimeLogQuery: null,
                CancellationToken.None));
        InvalidOperationException providerFailure = await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => manager.UpdateProviderIpcAsync(
                binding,
                new MihomoServiceIpcProviderUpdate
                {
                    Kind = MihomoServiceIpcProviderKind.Proxy,
                    Name = "provider-a",
                },
                CancellationToken.None));

        Assert.Equal(MihomoServiceIpcEndpoint.OwnerMismatchCode, logsFailure.Message);
        Assert.Equal(MihomoServiceIpcEndpoint.OwnerMismatchCode, controllerFailure.Message);
        Assert.Equal(MihomoServiceIpcEndpoint.OwnerMismatchCode, providerFailure.Message);
        Assert.Empty(runner.Requests);
        Assert.Empty(ipc.Requests);
    }

    /// <summary>Verifies an inconclusive query cannot be cached as a confirmed missing service.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenScQueryTimesOut_ReturnsAndCachesUnknownStatus()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Result(ProcessRunOutcome.TimedOut));
        MihomoServiceManager manager = CreateManager(runner);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);
        MihomoServiceStatus cachedStatus = manager.GetLatestStatus();

        Assert.False(status.IsKnown);
        Assert.Equal("unknown", status.Message);
        Assert.Equal(status with { MessageResourceKey = "MihomoService.Status.Unknown" }, cachedStatus);
    }

    /// <summary>Verifies a running service query maps to a localized running status.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenScQueryReportsRunning_ReturnsLocalizedRunningStatus()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsInstalled);
        Assert.True(status.IsScmRunning);
        Assert.True(status.IsRunning);
        Assert.True(status.HasRunningChild);
        Assert.Equal(MihomoServiceIpcProtocol.CurrentVersion, status.ProtocolVersion);
        Assert.NotNull(status.ServiceSessionId);
        Assert.Equal(MihomoServiceChildState.Running, status.ChildState);
        Assert.Equal(1, status.ActiveGeneration);
        Assert.Equal(new string('a', 64), status.ActiveConfigurationHash);
        Assert.Equal("running", status.Message);
        Assert.Equal(
            [MihomoServiceIpcCommand.Hello, MihomoServiceIpcCommand.Status],
            ipc.Requests.Select(request => request.Command));
    }

    /// <summary>Verifies query cancellation is propagated instead of being misreported as service absence.</summary>
    [Fact]
    public async Task GetStatusAsync_WhenRunnerReturnsCancellation_PropagatesCancellation()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Result(ProcessRunOutcome.Cancelled));
        MihomoServiceManager manager = CreateManager(runner);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => manager.GetStatusAsync(cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task RestartAsync_WhenServiceHostIsRunning_ReloadsExactGenerationWithoutScmBounce()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.True(status.IsInstalled);
        Assert.True(status.IsRunning);
        Assert.Equal(["query"], runner.Requests.Select(request => request.Arguments[0]));
        Assert.Equal(
            [MihomoServiceIpcCommand.Hello, MihomoServiceIpcCommand.Status, MihomoServiceIpcCommand.Reload],
            ipc.Requests.Select(request => request.Command));
        MihomoServiceIpcRequest reload = ipc.Requests[2];
        Assert.Equal(Generation, reload.Generation);
        Assert.Equal(ConfigurationHash, reload.ConfigurationHash);
    }

    [Fact]
    public async Task RestartAsync_WhenServiceIsStopped_RequiresInstallerRepairWithoutElevation()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.True(status.IsInstalled);
        Assert.False(status.IsRunning);
        Assert.False(status.IsScmRunning);
        Assert.Equal(RuntimeFailureDiagnostics.ServiceUnavailable, status.IpcFailureCode);
        Assert.Equal(["query"], runner.Requests.Select(request => request.Arguments[0]));
        Assert.DoesNotContain(runner.Requests, request => request.RunElevated);
        Assert.Empty(ipc.Requests);
    }

    [Fact]
    public async Task StopAsync_WhenServiceIsRunning_StopsChildAndKeepsHostAvailable()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new();
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.StopAsync(CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.True(status.IsInstalled);
        Assert.False(status.IsRunning);
        Assert.True(status.IsScmRunning);
        Assert.Equal(["query"], runner.Requests.Select(request => request.Arguments[0]));
        Assert.Equal(
            [MihomoServiceIpcCommand.Hello, MihomoServiceIpcCommand.Status, MihomoServiceIpcCommand.Stop],
            ipc.Requests.Select(request => request.Command));
        Assert.DoesNotContain(runner.Requests, request => request.RunElevated);
    }

    [Fact]
    public async Task StopAsync_WhenScmStatusIsUnknown_DoesNotMutateService()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Result(ProcessRunOutcome.TimedOut));
        MihomoServiceManager manager = CreateManager(runner);

        MihomoServiceStatus status = await manager.StopAsync(CancellationToken.None);

        Assert.False(status.IsKnown);
        Assert.Single(runner.Requests);
        Assert.False(runner.Requests[0].RunElevated);
    }

    [Fact]
    public async Task RestartAsync_WaitsForExistingStartPendingBeforeReloading()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 2  START_PENDING"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        MihomoServiceManager manager = CreateManager(runner);

        MihomoServiceStatus status = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);

        Assert.True(status.IsRunning);
        Assert.Equal(
            ["query", "query"],
            runner.Requests.Select(request => request.Arguments[0]));
        Assert.DoesNotContain(runner.Requests, request => request.RunElevated);
    }

    [Fact]
    public async Task StopAsync_WhenIpcFails_WaitsForScmStopPendingBeforeReleasingServiceOwner()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        runner.Results.Enqueue(Completed(0));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 3  STOP_PENDING"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        FakeMihomoServiceIpcClient ipc = new() { Failure = new TimeoutException("pipe timeout") };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.StopAsync(CancellationToken.None);

        Assert.False(status.IsRunning);
        Assert.Equal(
            ["query", "stop", "query", "query"],
            runner.Requests.Select(request => request.Arguments[0]));
    }

    [Fact]
    public async Task GetStatusAsync_WhenStartIsAlreadyPending_WaitsForTerminalOwnerState()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 2  START_PENDING"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        MihomoServiceManager manager = CreateManager(runner);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.True(status.IsRunning);
        Assert.Equal(["query", "query"], runner.Requests.Select(request => request.Arguments[0]));
    }

    [Fact]
    public async Task RestartAsync_WhenStopIsAlreadyPending_WaitsThenRequiresInstallerRepair()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 3  STOP_PENDING"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        MihomoServiceManager manager = CreateManager(runner);

        MihomoServiceStatus status = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.False(status.IsRunning);
        Assert.Equal(RuntimeFailureDiagnostics.ServiceUnavailable, status.IpcFailureCode);
        Assert.Equal(
            ["query", "query"],
            runner.Requests.Select(request => request.Arguments[0]));
        Assert.DoesNotContain(runner.Requests, request => request.RunElevated);
    }

    [Fact]
    public async Task GetStatusAsync_WhenIpcTimesOut_PreservesScmObservationButFailsClosed()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new() { Failure = new TimeoutException("pipe timeout") };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.True(status.IsInstalled);
        Assert.True(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.ipc.timeout", status.IpcFailureCode);
        Assert.Equal(MihomoServiceIpcCommand.Hello, Assert.Single(ipc.Requests).Command);
    }

    [Fact]
    public async Task GetStatusAsync_WhenPipeBelongsToWrongProcess_ReportsEndpointOccupied()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new()
        {
            Failure = new MihomoServicePipeServerIdentityException(),
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.ipc.endpoint_occupied", status.IpcFailureCode);
    }

    [Fact]
    public async Task ReadHostLogsAsync_RequestsMaximumBoundedRedactedSnapshot()
    {
        FakeProcessRunner runner = new();
        FakeMihomoServiceIpcClient ipc = new()
        {
            ResponseFactory = request => CreateIpcResponse(request, Guid.NewGuid()) with
            {
                Logs = ["redacted service entry"],
            },
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        IReadOnlyList<string> logs = await manager.ReadHostLogsAsync(CancellationToken.None);

        Assert.Equal(["redacted service entry"], logs);
        MihomoServiceIpcRequest request = Assert.Single(ipc.Requests);
        Assert.Equal(MihomoServiceIpcCommand.Logs, request.Command);
        Assert.Equal(MihomoServiceIpcProtocol.MaximumLogEntries, request.MaximumLogEntries);
    }

    [Fact]
    public async Task GetStatusAsync_WhenProtocolClientRejectsVersion_PreservesScmObservationButFailsClosed()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new()
        {
            Failure = new InvalidDataException("incompatible protocol"),
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.ipc.protocol_invalid", status.IpcFailureCode);
    }

    [Fact]
    public async Task GetStatusAsync_WhenSessionChangesDuringHandshake_FailsClosed()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        Guid helloSession = Guid.NewGuid();
        Guid statusSession = Guid.NewGuid();
        int responseCount = 0;
        FakeMihomoServiceIpcClient ipc = new()
        {
            ResponseFactory = request => CreateIpcResponse(
                request,
                responseCount++ == 0 ? helloSession : statusSession),
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.ipc.protocol_invalid", status.IpcFailureCode);
        Assert.Equal(2, ipc.Requests.Count);
    }

    [Fact]
    public async Task GetStatusAsync_WhenAuthenticationIsRejected_FailsClosedWithServiceError()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new()
        {
            ResponseFactory = request => new MihomoServiceIpcResponse
            {
                ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
                RequestId = request.RequestId,
                Succeeded = false,
                ErrorCode = "service.ipc.authentication_failed",
            },
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.GetStatusAsync(CancellationToken.None);

        Assert.True(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.ipc.authentication_failed", status.IpcFailureCode);
    }

    [Fact]
    public async Task RestartAsync_WhenReturnedHashDiffers_StopsScmAndFailsClosed()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        runner.Results.Enqueue(Completed(0));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        Guid session = Guid.NewGuid();
        FakeMihomoServiceIpcClient ipc = new()
        {
            ResponseFactory = request => CreateIpcResponse(
                request,
                session,
                generation: request.Command is MihomoServiceIpcCommand.Start or MihomoServiceIpcCommand.Reload
                    ? request.Generation
                    : 1,
                configurationHash: request.Command is MihomoServiceIpcCommand.Start or MihomoServiceIpcCommand.Reload
                    ? new string('b', 64)
                    : new string('a', 64)),
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.False(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.ipc.protocol_invalid", status.IpcFailureCode);
        Assert.Null(status.CleanupFailureCode);
        Assert.Equal(["query", "stop", "query"], runner.Requests.Select(request => request.Arguments[0]));
    }

    [Fact]
    public async Task RestartAsync_WhenCleanupCannotStopScm_ReportsCleanupFailureAndNeverReady()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        runner.Results.Enqueue(Completed(5, standardError: "access denied"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        Guid session = Guid.NewGuid();
        FakeMihomoServiceIpcClient ipc = new()
        {
            ResponseFactory = request => CreateIpcResponse(
                request,
                session,
                generation: request.Command is MihomoServiceIpcCommand.Start or MihomoServiceIpcCommand.Reload
                    ? request.Generation
                    : 1,
                configurationHash: new string('a', 64)),
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);

        Assert.True(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.ipc.scm_stop_not_confirmed", status.CleanupFailureCode);
    }

    [Fact]
    public async Task RestartAsync_WhenServiceReturnsError_StopsScmAndPreservesErrorCode()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        runner.Results.Enqueue(Completed(0));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        Guid session = Guid.NewGuid();
        FakeMihomoServiceIpcClient ipc = new()
        {
            ResponseFactory = request => request.Command == MihomoServiceIpcCommand.Reload
                ? new MihomoServiceIpcResponse
                {
                    ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
                    RequestId = request.RequestId,
                    Succeeded = false,
                    ErrorCode = "service.child.start_failed",
                }
                : CreateIpcResponse(request, session),
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.RestartAsync(
            Generation,
            ConfigurationHash,
            CancellationToken.None);

        Assert.False(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal("service.child.start_failed", status.IpcFailureCode);
        Assert.Null(status.CleanupFailureCode);
    }

    [Fact]
    public async Task StopAsync_WhenIpcFails_StillStopsScmAndReleasesOnlyAfterStoppedObservation()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        runner.Results.Enqueue(Completed(0));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        FakeMihomoServiceIpcClient ipc = new() { Failure = new TimeoutException("pipe timeout") };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.StopAsync(CancellationToken.None);

        Assert.False(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal(["query", "stop", "query"], runner.Requests.Select(request => request.Arguments[0]));
        Assert.Equal(MihomoServiceIpcCommand.Hello, Assert.Single(ipc.Requests).Command);
    }

    [Fact]
    public async Task StopAsync_WhenCallerCancelsAfterIpcCommit_ConfirmsChildStopBeforePropagatingCancellation()
    {
        using CancellationTokenSource cancellation = new();
        FakeProcessRunner runner = new() { ObserveCancellation = true };
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new()
        {
            OnRequest = request =>
            {
                if (request.Command == MihomoServiceIpcCommand.Stop)
                {
                    cancellation.Cancel();
                }
            },
        };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            manager.StopAsync(cancellation.Token));

        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.Equal(["query"], runner.Requests.Select(request => request.Arguments[0]));
        Assert.DoesNotContain(runner.Requests, request => request.RunElevated);
        Assert.True(manager.GetLatestStatus().IsScmRunning);
        Assert.False(manager.GetLatestStatus().IsRunning);
    }

    [Fact]
    public async Task StopAsync_WhenScmLeavesStopPendingAndReturnsRunning_DoesNotReleaseOwner()
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        runner.Results.Enqueue(Completed(0));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 3  STOP_PENDING"));
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        FakeMihomoServiceIpcClient ipc = new() { Failure = new TimeoutException("pipe timeout") };
        MihomoServiceManager manager = CreateManager(runner, ipcClient: ipc);

        MihomoServiceStatus status = await manager.StopAsync(CancellationToken.None);

        Assert.True(status.IsKnown);
        Assert.True(status.IsInstalled);
        Assert.True(status.IsScmRunning);
        Assert.False(status.IsReady);
        Assert.Equal(
            ["query", "stop", "query", "query"],
            runner.Requests.Select(request => request.Arguments[0]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestartAsync_TrustedRejectionRequiresSameSessionStoppedProofToAvoidElevation(bool sessionChanged)
    {
        FakeProcessRunner runner = new();
        runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 4  RUNNING"));
        if (sessionChanged)
        {
            runner.Results.Enqueue(Completed(0));
            runner.Results.Enqueue(Completed(0, standardOutput: "STATE              : 1  STOPPED"));
        }
        Guid originalSession = Guid.NewGuid();
        Guid replacementSession = Guid.NewGuid();
        bool rejected = false;
        FakeMihomoServiceIpcClient ipc = new()
        {
            ResponseFactory = request =>
            {
                if (request.Command == MihomoServiceIpcCommand.Reload)
                {
                    rejected = true;
                    return new MihomoServiceIpcResponse
                    {
                        ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
                        RequestId = request.RequestId,
                        Succeeded = false,
                        ErrorCode = "service.config.untrusted",
                    };
                }

                return new MihomoServiceIpcResponse
                {
                    ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
                    RequestId = request.RequestId,
                    Succeeded = true,
                    Snapshot = new MihomoServiceIpcSnapshot
                    {
                        SessionId = rejected && sessionChanged ? replacementSession : originalSession,
                        ServiceVersion = "test-service",
                        ChildState = MihomoServiceChildState.Stopped,
                    },
                };
            },
        };

        MihomoServiceStatus status = await CreateManager(runner, ipcClient: ipc).RestartAsync(
            Generation, ConfigurationHash, CancellationToken.None);

        Assert.False(status.IsReady);
        Assert.True(status.HasReleasedChildOwnership);
        Assert.Equal("service.config.untrusted", status.IpcFailureCode);
        Assert.Null(status.CleanupFailureCode);
        Assert.Equal(!sessionChanged, status.IsScmRunning);
        if (sessionChanged)
        {
            Assert.Equal(["query", "stop", "query"], runner.Requests.Select(request => request.Arguments[0]));
        }
        else
        {
            Assert.Equal("query", Assert.Single(runner.Requests).Arguments[0]);
        }
    }

    [Fact]
    public async Task StoreEndpointNeverQueriesStopsConnectsOrReloadsAStandaloneService()
    {
        var runner = new FakeProcessRunner();
        var ipc = new FakeMihomoServiceIpcClient();
        var endpoint = MihomoServiceIpcEndpoint.Unprovisioned(MihomoServiceIpcEndpoint.StoreEditionCode);
        MihomoServiceManager manager = CreateManager(runner, ipc, endpoint, reloadConnection: () =>
            throw new InvalidOperationException("A Store runtime cannot read standalone credentials."));

        MihomoServiceStatus[] observations = [
            manager.GetLatestStatus(),
            await manager.GetStatusAsync(CancellationToken.None),
            await manager.StopAsync(CancellationToken.None),
            await manager.RestartAsync(Generation, ConfigurationHash, CancellationToken.None),
        ];
        Assert.All(observations, status =>
        {
            Assert.True(status.IsKnown);
            Assert.False(status.IsInstalled);
            Assert.False(status.IsRunning);
            Assert.Equal("MihomoService.Status.StoreEdition", status.MessageResourceKey);
        });
        InvalidOperationException denied = await Assert.ThrowsAnyAsync<InvalidOperationException>(() =>
            manager.SendControllerIpcAsync(MihomoServiceIpcCommand.GetConnections, null!, null, null, null, CancellationToken.None));
        Assert.Equal(MihomoServiceIpcEndpoint.StoreEditionCode, denied.Message);
        Assert.Empty(runner.Requests);
        Assert.Empty(ipc.Requests);
    }

    private static MihomoServiceIpcResponse CreateIpcResponse(
        MihomoServiceIpcRequest request,
        Guid sessionId,
        long? generation = 1,
        string? configurationHash = null)
    {
        return new MihomoServiceIpcResponse
        {
            ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
            RequestId = request.RequestId,
            Succeeded = true,
            Snapshot = new MihomoServiceIpcSnapshot
            {
                SessionId = sessionId,
                ServiceVersion = "test-service",
                ChildState = MihomoServiceChildState.Running,
                ChildProcessId = 4242,
                ActiveGeneration = generation,
                ActiveConfigurationHash = configurationHash ?? new string('a', 64),
            },
        };
    }

    private static MihomoServiceManager CreateManager(
        FakeProcessRunner runner,
        FakeMihomoServiceIpcClient? ipcClient = null,
        MihomoServiceIpcEndpoint? endpoint = null,
        Func<string, string>? getString = null,
        Func<(MihomoServiceIpcEndpoint Endpoint, IMihomoServiceIpcClient Client)>? reloadConnection = null)
    {
        endpoint ??= MihomoServiceIpcEndpoint.Create(
            "S-1-5-21-100-200-300-1001",
            IpcToken);
        return new MihomoServiceManager(
            runner,
            endpoint,
            ipcClient ?? new FakeMihomoServiceIpcClient(),
            getString ?? (key => key switch
            {
                "MihomoService.Status.NotDeployed" => "not deployed",
                "MihomoService.Status.Unknown" => "unknown",
                "MihomoService.Status.DeployedRunning" => "running",
                "MihomoService.Status.Deployed" => "deployed",
                _ => key,
            }), reloadConnection);
    }

    private static ProcessRunResult Completed(
        int exitCode,
        string standardOutput = "",
        string standardError = "")
    {
        return new ProcessRunResult(
            ProcessRunOutcome.Completed,
            exitCode,
            42,
            standardOutput,
            standardError,
            null);
    }

    private static ProcessRunResult Result(ProcessRunOutcome outcome)
    {
        return new ProcessRunResult(outcome, null, 42, string.Empty, string.Empty, null);
    }

    private sealed class FakeProcessRunner : IProcessRunner
    {
        public bool ObserveCancellation { get; init; }

        public Action<int>? OnRequest { get; set; }

        public Queue<ProcessRunResult> Results { get; } = [];

        public List<ProcessRequest> Requests { get; } = [];

        public Task<ProcessRunResult> RunAsync(ProcessRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            OnRequest?.Invoke(Requests.Count);
            if (ObserveCancellation && cancellationToken.IsCancellationRequested)
            {
                return Task.FromResult(Result(ProcessRunOutcome.Cancelled));
            }

            return Task.FromResult(Results.Dequeue());
        }
    }

    private sealed class FakeMihomoServiceIpcClient : IMihomoServiceIpcClient
    {
        private readonly Guid _sessionId = Guid.NewGuid();

        private MihomoServiceChildState _childState = MihomoServiceChildState.Running;

        private long? _generation = 1;
        private Guid? _dataGenerationId;

        public bool IgnoreDataGeneration { get; init; }

        private string? _configurationHash = new('a', 64);

        public List<MihomoServiceIpcRequest> Requests { get; } = [];

        public Func<MihomoServiceIpcRequest, MihomoServiceIpcResponse>? ResponseFactory { get; init; }

        public Exception? Failure { get; init; }

        public Action<MihomoServiceIpcRequest>? OnRequest { get; init; }

        public Task<MihomoServiceIpcResponse> SendAsync(
            MihomoServiceIpcRequest request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Requests.Add(request);
            OnRequest?.Invoke(request);
            if (Failure is not null)
            {
                return Task.FromException<MihomoServiceIpcResponse>(Failure);
            }

            if (ResponseFactory is not null)
            {
                return Task.FromResult(ResponseFactory(request));
            }

            switch (request.Command)
            {
                case MihomoServiceIpcCommand.Start:
                case MihomoServiceIpcCommand.Reload:
                    _childState = MihomoServiceChildState.Running;
                    _generation = request.Generation;
                    _dataGenerationId = IgnoreDataGeneration ? null : request.DataGenerationId;
                    _configurationHash = request.ConfigurationHash;
                    break;
                case MihomoServiceIpcCommand.Stop:
                    _childState = MihomoServiceChildState.Stopped;
                    _generation = null;
                    _dataGenerationId = null;
                    _configurationHash = null;
                    break;
            }

            return Task.FromResult(CreateResponse(request));
        }

        private MihomoServiceIpcResponse CreateResponse(MihomoServiceIpcRequest request)
        {
            return new MihomoServiceIpcResponse
            {
                ProtocolVersion = MihomoServiceIpcProtocol.CurrentVersion,
                RequestId = request.RequestId,
                Succeeded = true,
                Snapshot = new MihomoServiceIpcSnapshot
                {
                    SessionId = _sessionId,
                    ServiceVersion = "test-service",
                    ChildState = _childState,
                    ChildProcessId = _childState == MihomoServiceChildState.Running ? 4242 : null,
                    ActiveGeneration = _generation,
                    ActiveDataGenerationId = _dataGenerationId,
                    ActiveConfigurationHash = _configurationHash,
                },
            };
        }
    }

}
