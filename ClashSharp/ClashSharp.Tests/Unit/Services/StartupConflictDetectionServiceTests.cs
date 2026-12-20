using System.Net;
using System.Net.Sockets;
using System.Reflection;
using ClashSharp.Model;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Tests startup conflict detection and repair routing.</summary>
public sealed class StartupConflictDetectionServiceTests
{
    [Theory]
    [InlineData(ProtocolType.Tcp)]
    [InlineData(ProtocolType.Udp)]
    public void MixedPortProbe_RejectsEitherProtocolEvenWhenTheOtherOneIsAvailable(ProtocolType occupied)
    {
        DefaultStartupConflictEnvironment environment = new();
        using Socket blocker = new(AddressFamily.InterNetwork,
            occupied == ProtocolType.Tcp ? SocketType.Stream : SocketType.Dgram, occupied);
        blocker.ExclusiveAddressUse = true;
        blocker.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)blocker.LocalEndPoint!).Port;
        Assert.True(environment.IsMixedPortInUse(port));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunningCore_ExcludesOnlyItsOwnProcessAndItsExactListener(bool serviceOwned)
    {
        FakeStartupConflictEnvironment environment = new()
        {
            Owners = serviceOwned ? new(null, 40, true) : new(40, null, true),
            Processes = [new StartupConflictProcess(40, "mihomo")],
            ListenerPid = 40,
            IsPortInUse = true,
        };
        StartupConflictDetectionService detector = new(environment);
        Assert.Empty(await detector.CheckConflictsAsync(10000, CancellationToken.None));

        environment.ListenerPid = 41;
        StartupConflictIssue occupied = Assert.Single(await detector.CheckConflictsAsync(10000, CancellationToken.None));
        Assert.Equal(StartupConflictKind.MixedPortOccupied, occupied.Kind);
        environment.ListenerPid = 40;
        Assert.True((await occupied.RepairAsync(CancellationToken.None)).Succeeded);
    }

    [Fact]
    public async Task ForeignCoreAlongsideOurCore_OnlyTheForeignProcessIsRepairable()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            Owners = new(40, null, true),
            Processes = [new StartupConflictProcess(40, "mihomo"), new StartupConflictProcess(41, "mihomo")],
        };
        StartupConflictDetectionService detector = new(environment);
        StartupConflictIssue issue = Assert.Single(await detector.CheckConflictsAsync(10000, CancellationToken.None));
        Assert.True((await issue.RepairAsync(CancellationToken.None)).Succeeded);
        Assert.Equal([41], environment.TerminatedProcessIds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProcessRepair_RechecksOwnershipAndRefusesUncertainOrManagedProcesses(bool nowOwned)
    {
        FakeStartupConflictEnvironment environment = new()
        {
            Processes = [new StartupConflictProcess(40, "mihomo")],
        };
        StartupConflictDetectionService detector = new(environment);
        StartupConflictIssue issue = Assert.Single(await detector.CheckConflictsAsync(10000, CancellationToken.None));
        environment.Owners = nowOwned ? new(null, 40, true) : default;
        Assert.False((await issue.RepairAsync(CancellationToken.None)).Succeeded);
        Assert.Empty(environment.TerminatedProcessIds);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ProxyRepair_RejectsAStaleDialogOrIgnoredWrite(bool replaceBeforeClick)
    {
        FakeStartupConflictEnvironment environment = new()
        {
            ProxyState = new WindowsProxyState(true, "127.0.0.1:18080"),
            IgnoreProxyWrite = true,
        };
        StartupConflictIssue issue = Assert.Single(await new StartupConflictDetectionService(environment).CheckConflictsAsync(10000, CancellationToken.None));
        if (replaceBeforeClick)
        {
            environment.ProxyState = new WindowsProxyState(true, "127.0.0.1:18081");
        }

        StartupConflictRepairResult result = await issue.RepairAsync(CancellationToken.None);
        Assert.False(result.Succeeded);
        Assert.Equal("StartupConflict.Status.Failed", result.Message);
        Assert.Equal(!replaceBeforeClick, environment.ProxyDisabled);
        Assert.True(environment.ProxyState.IsEnabled);
    }

    [Fact]
    public async Task PortRecheck_AfterExternalOwnerReleasesPort_ReportsFreshStateWithoutTerminatingProcesses()
    {
        FakeStartupConflictEnvironment environment = new() { IsPortInUse = true };
        StartupConflictDetectionService service = new(environment);
        StartupConflictIssue issue = Assert.Single(await service.CheckConflictsAsync(10000, CancellationToken.None));

        StartupConflictRepairResult occupied = await issue.RepairAsync(CancellationToken.None);
        Assert.False(occupied.Succeeded);
        Assert.Equal("StartupConflict.Port.RepairFailed", occupied.Message);

        environment.IsPortInUse = false;
        StartupConflictRepairResult available = await issue.RepairAsync(CancellationToken.None);
        Assert.True(available.Succeeded);
        Assert.Equal("StartupConflict.Port.Available", available.Message);
        Assert.Equal(3, environment.PortProbeCount);
        Assert.Empty(environment.TerminatedProcessIds);
        Assert.False(environment.ProxyDisabled);
    }

    [Fact]
    public async Task PortRecheck_PreCanceled_DoesNotProbeAgain()
    {
        FakeStartupConflictEnvironment environment = new() { IsPortInUse = true };
        StartupConflictIssue issue = Assert.Single(await new StartupConflictDetectionService(environment).CheckConflictsAsync(10000, CancellationToken.None));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => issue.RepairAsync(cancellation.Token));
        Assert.Equal(1, environment.PortProbeCount);
    }

    /// <summary>Verifies startup checks report external cores, occupied ports, and wrong manual proxy ports.</summary>
    [Fact]
    public async Task CheckConflicts_ReportsEveryDetectedProblem()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            Processes = [new StartupConflictProcess(42, "mihomo")],
            IsPortInUse = true,
            ProxyState = new WindowsProxyState(true, "127.0.0.1:7890"),
        };
        StartupConflictDetectionService service = new(environment);

        IReadOnlyList<StartupConflictIssue> issues = await service.CheckConflictsAsync(10000, CancellationToken.None);

        Assert.Collection(
            issues,
            issue => Assert.Equal(StartupConflictKind.ExternalMihomoProcess, issue.Kind),
            issue => Assert.Equal(StartupConflictKind.MixedPortOccupied, issue.Kind),
            issue => Assert.Equal(StartupConflictKind.WindowsProxyWrongPort, issue.Kind));
    }

    /// <summary>Verifies a matching manual proxy port is not treated as a conflict.</summary>
    [Fact]
    public async Task CheckConflicts_AllowsManualProxyUsingTargetPort()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            ProxyState = new WindowsProxyState(true, "127.0.0.1:10000"),
        };
        StartupConflictDetectionService service = new(environment);

        IReadOnlyList<StartupConflictIssue> issues = await service.CheckConflictsAsync(10000, CancellationToken.None);

        Assert.Empty(issues);
    }

    /// <summary>Verifies active known TUN interfaces are reported without an automatic repair.</summary>
    [Fact]
    public async Task CheckConflicts_ActiveTunInterfaces_AreInformationalAndBoundedToOneIssue()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            TunInterfaces = ["WireGuard Tunnel", "Tailscale"],
        };
        StartupConflictDetectionService service = CreateService(environment, key => key switch
        {
            "StartupConflict.Tun.Title" => "TUN title",
            "StartupConflict.Tun.Description" => "Review: {0}",
            _ => key,
        });

        StartupConflictIssue issue = Assert.Single(await service.CheckConflictsAsync(10000, CancellationToken.None));

        Assert.Equal(StartupConflictKind.ActiveTunInterface, issue.Kind);
        Assert.Equal("TUN title", issue.Title);
        Assert.Equal("Review: WireGuard Tunnel, Tailscale", issue.Description);
        Assert.False(issue.HasRepairAction);
        Assert.Empty(issue.RepairText);
        Assert.Equal(RuntimeFailureDiagnostics.TunConflict, issue.DiagnosticCode);
    }

    [Fact]
    public void ProcessRepairIdentity_RejectsPidReuseAndIncompleteSnapshots()
    {
        StartupConflictProcess expected = new(42, "mihomo", 638900000000000000);

        Assert.True(DefaultStartupConflictEnvironment.MatchesProcessIdentity(
            expected,
            "MIHOMO",
            expected.StartTimeUtcTicks));
        Assert.False(DefaultStartupConflictEnvironment.MatchesProcessIdentity(
            expected,
            "unrelated",
            expected.StartTimeUtcTicks));
        Assert.False(DefaultStartupConflictEnvironment.MatchesProcessIdentity(
            expected,
            "mihomo",
            expected.StartTimeUtcTicks + 1));
        Assert.False(DefaultStartupConflictEnvironment.MatchesProcessIdentity(
            expected with { StartTimeUtcTicks = 0 },
            "mihomo",
            expected.StartTimeUtcTicks));
    }

    /// <summary>Verifies loopback and target port must belong to the same endpoint before treating a proxy as Clash# owned.</summary>
    [Fact]
    public async Task CheckConflicts_WhenLoopbackAndTargetPortAreOnDifferentEndpoints_ReportsWrongManualProxy()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            ProxyState = new WindowsProxyState(true, "http=127.0.0.1:18080;https=corp-proxy:10000"),
        };
        StartupConflictDetectionService service = new(environment);

        IReadOnlyList<StartupConflictIssue> issues = await service.CheckConflictsAsync(10000, CancellationToken.None);

        StartupConflictIssue issue = Assert.Single(issues);
        Assert.Equal(StartupConflictKind.WindowsProxyWrongPort, issue.Kind);
    }

    /// <summary>Verifies synchronous host probes do not occupy the startup caller while they run.</summary>
    [Fact]
    public async Task CheckConflictsAsync_BlockingHostProbe_ReturnsPendingTaskToCaller()
    {
        int callerThreadId = Environment.CurrentManagedThreadId;
        int? probeThreadId = null;
        using ManualResetEventSlim probeEntered = new();
        using ManualResetEventSlim releaseProbe = new();
        FakeStartupConflictEnvironment environment = new()
        {
            OnGetProcesses = () =>
            {
                probeThreadId = Environment.CurrentManagedThreadId;
                probeEntered.Set();
                releaseProbe.Wait();
            },
        };
        StartupConflictDetectionService service = new(environment);

        Task<IReadOnlyList<StartupConflictIssue>> probe =
            service.CheckConflictsAsync(10000, CancellationToken.None);
        Assert.True(probeEntered.Wait(TimeSpan.FromSeconds(5)));

        try
        {
            Assert.False(probe.IsCompleted);
        }
        finally
        {
            releaseProbe.Set();
        }

        Assert.Empty(await probe);
        Assert.NotEqual(callerThreadId, probeThreadId);
    }

    /// <summary>Verifies cancellation before scheduling prevents every host probe.</summary>
    [Fact]
    public async Task CheckConflictsAsync_PreCanceled_DoesNotTouchHostEnvironment()
    {
        int probeCalls = 0;
        FakeStartupConflictEnvironment environment = new()
        {
            OnGetProcesses = () => probeCalls++,
        };
        StartupConflictDetectionService service = new(environment);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.CheckConflictsAsync(10000, cancellation.Token));

        Assert.Equal(0, probeCalls);
    }

    /// <summary>Verifies cancellation releases the caller while a non-cancellable host probe is still blocked.</summary>
    [Fact]
    public async Task CheckConflictsAsync_CanceledDuringBlockingProbe_ReleasesCallerImmediately()
    {
        using ManualResetEventSlim probeEntered = new();
        using ManualResetEventSlim releaseProbe = new();
        FakeStartupConflictEnvironment environment = new()
        {
            OnGetProcesses = () =>
            {
                probeEntered.Set();
                releaseProbe.Wait();
            },
        };
        StartupConflictDetectionService service = new(environment);
        using CancellationTokenSource cancellation = new();
        Task<IReadOnlyList<StartupConflictIssue>> probe =
            service.CheckConflictsAsync(10000, cancellation.Token);
        Assert.True(probeEntered.Wait(TimeSpan.FromSeconds(5)));

        cancellation.Cancel();
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => probe);
        }
        finally
        {
            releaseProbe.Set();
        }
    }

    /// <summary>Verifies per-issue repair actions update host state and report success or failure.</summary>
    [Fact]
    public async Task RepairAsync_PerIssueActionReportsStatus()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            Processes = [new StartupConflictProcess(42, "mihomo")],
            IsPortInUse = true,
            ProxyState = new WindowsProxyState(true, "127.0.0.1:7890"),
        };
        StartupConflictDetectionService service = new(environment);
        IReadOnlyList<StartupConflictIssue> issues = await service.CheckConflictsAsync(10000, CancellationToken.None);

        StartupConflictRepairResult processResult = await issues[0].RepairAsync(CancellationToken.None);
        StartupConflictRepairResult portResult = await issues[1].RepairAsync(CancellationToken.None);
        StartupConflictRepairResult proxyResult = await issues[2].RepairAsync(CancellationToken.None);

        Assert.True(processResult.Succeeded);
        Assert.Contains(42, environment.TerminatedProcessIds);
        Assert.False(portResult.Succeeded);
        Assert.True(proxyResult.Succeeded);
        Assert.True(environment.ProxyDisabled);
    }

    /// <summary>Verifies a canceled dialog lifetime cannot begin a process or proxy repair.</summary>
    [Fact]
    public async Task RepairAsync_PreCanceled_DoesNotMutateHostState()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            Processes = [new StartupConflictProcess(42, "mihomo")],
            ProxyState = new WindowsProxyState(true, "127.0.0.1:7890"),
        };
        StartupConflictDetectionService service = new(environment);
        IReadOnlyList<StartupConflictIssue> issues = await service.CheckConflictsAsync(10000, CancellationToken.None);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => issues[0].RepairAsync(cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => issues[1].RepairAsync(cancellation.Token));

        Assert.Empty(environment.TerminatedProcessIds);
        Assert.False(environment.ProxyDisabled);
    }

    /// <summary>Verifies user-facing issue text is resolved through an injected localizer.</summary>
    [Fact]
    public async Task CheckConflicts_UsesInjectedLocalizerForIssueTextAndRepairResults()
    {
        FakeStartupConflictEnvironment environment = new()
        {
            Processes = [new StartupConflictProcess(42, "mihomo")],
            IsPortInUse = true,
            ProxyState = new WindowsProxyState(true, "127.0.0.1:7890"),
        };
        StartupConflictDetectionService service = CreateService(environment, key => key switch
        {
            "StartupConflict.Mihomo.Title" => "mihomo title",
            "StartupConflict.Mihomo.Description" => "mihomo count {0}",
            "StartupConflict.Mihomo.Repair" => "mihomo repair",
            "StartupConflict.Mihomo.RepairSucceeded" => "mihomo repaired",
            "StartupConflict.Port.Title" => "port title",
            "StartupConflict.Port.Description" => "port {0}",
            "StartupConflict.Port.Repair" => "port repair",
            "StartupConflict.Port.RepairFailed" => "port failed",
            "StartupConflict.Proxy.Title" => "proxy title",
            "StartupConflict.Proxy.Description" => "proxy {0} {1}",
            "StartupConflict.Proxy.Repair" => "proxy repair",
            "StartupConflict.Proxy.RepairSucceeded" => "proxy repaired",
            _ => key,
        });

        IReadOnlyList<StartupConflictIssue> issues = await service.CheckConflictsAsync(10000, CancellationToken.None);

        Assert.Equal("mihomo title", issues[0].Title);
        Assert.Equal("mihomo count 1", issues[0].Description);
        Assert.Equal("mihomo repair", issues[0].RepairText);
        Assert.Equal("port title", issues[1].Title);
        Assert.Equal("port 10000", issues[1].Description);
        Assert.Equal("proxy title", issues[2].Title);
        Assert.Equal("proxy 127.0.0.1:7890 10000", issues[2].Description);
        Assert.Equal("mihomo repaired", (await issues[0].RepairAsync(CancellationToken.None)).Message);
        Assert.Equal("port failed", (await issues[1].RepairAsync(CancellationToken.None)).Message);
        Assert.Equal("proxy repaired", (await issues[2].RepairAsync(CancellationToken.None)).Message);
    }

    /// <summary>Verifies host failure details are not exposed through repair status text.</summary>
    [Fact]
    public async Task RepairAsync_HostFailure_ReturnsLocalizedGenericStatus()
    {
        const string privateFailureDetail = "private host failure detail";
        FakeStartupConflictEnvironment environment = new()
        {
            Processes = [new StartupConflictProcess(42, "mihomo")],
            ProxyState = new WindowsProxyState(true, "127.0.0.1:7890"),
            TerminateProcessException = new InvalidOperationException(privateFailureDetail),
            DisableProxyException = new UnauthorizedAccessException(privateFailureDetail),
        };
        StartupConflictDetectionService service = CreateService(
            environment,
            key => key == "StartupConflict.Status.Failed" ? "localized failure" : key);
        IReadOnlyList<StartupConflictIssue> issues = await service.CheckConflictsAsync(10000, CancellationToken.None);

        StartupConflictRepairResult processResult =
            await issues[0].RepairAsync(CancellationToken.None);
        StartupConflictRepairResult proxyResult =
            await issues[1].RepairAsync(CancellationToken.None);

        Assert.False(processResult.Succeeded);
        Assert.Equal("localized failure", processResult.Message);
        Assert.DoesNotContain(privateFailureDetail, processResult.Message, StringComparison.Ordinal);
        Assert.False(proxyResult.Succeeded);
        Assert.Equal("localized failure", proxyResult.Message);
        Assert.DoesNotContain(privateFailureDetail, proxyResult.Message, StringComparison.Ordinal);
    }

    private static StartupConflictDetectionService CreateService(
        IStartupConflictEnvironment environment,
        Func<string, string> getString)
    {
        ConstructorInfo? constructor = typeof(StartupConflictDetectionService).GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            binder: null,
            types:
            [
                typeof(IStartupConflictEnvironment),
                typeof(Func<string, string>),
            ],
            modifiers: null);
        Assert.NotNull(constructor);
        return Assert.IsType<StartupConflictDetectionService>(constructor.Invoke([environment, getString]));
    }

    private sealed class FakeStartupConflictEnvironment : IStartupConflictEnvironment
    {
        public StartupCoreOwners Owners { get; set; } = new(null, null, true);
        public int? ListenerPid { get; set; }

        public Task<StartupCoreOwners> ObserveCoreOwnersAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Owners);

        public bool IsLoopbackListenerOwnedBy(int port, int processId) =>
            port == 10000 && processId == ListenerPid;

        public Action? OnGetProcesses { get; init; }

        public IReadOnlyList<StartupConflictProcess> Processes { get; init; } = [];

        public IReadOnlyList<string> TunInterfaces { get; init; } = [];

        public bool IsPortInUse { get; set; }

        public int PortProbeCount { get; private set; }

        public WindowsProxyState ProxyState { get; set; } = new(false, string.Empty);

        public bool IgnoreProxyWrite { get; init; }

        public List<int> TerminatedProcessIds { get; } = [];

        public bool ProxyDisabled { get; private set; }

        public Exception? TerminateProcessException { get; init; }

        public Exception? DisableProxyException { get; init; }

        public IReadOnlyList<StartupConflictProcess> GetMihomoProcesses()
        {
            OnGetProcesses?.Invoke();
            return Processes;
        }

        public IReadOnlyList<string> GetActiveTunInterfaces()
        {
            return TunInterfaces;
        }

        public bool IsMixedPortInUse(int port)
        {
            PortProbeCount++;
            return IsPortInUse;
        }

        public WindowsProxyState GetWindowsProxyState()
        {
            return ProxyState;
        }

        public Task TerminateProcessAsync(
            StartupConflictProcess process,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TerminateProcessException is not null)
            {
                return Task.FromException(TerminateProcessException);
            }

            TerminatedProcessIds.Add(process.ProcessId);
            return Task.CompletedTask;
        }

        public Task DisableWindowsProxyAsync(string confirmedServer, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (DisableProxyException is not null)
            {
                return Task.FromException(DisableProxyException);
            }

            ProxyDisabled = true;
            Assert.Equal(ProxyState.ProxyServer, confirmedServer);
            if (!IgnoreProxyWrite)
            {
                ProxyState = ProxyState with { IsEnabled = false };
            }
            return Task.CompletedTask;
        }
    }
}
