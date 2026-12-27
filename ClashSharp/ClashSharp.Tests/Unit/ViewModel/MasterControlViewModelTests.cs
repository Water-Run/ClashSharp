using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Diagnostics;
using ClashSharp.Infrastructure.Networking;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Settings;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

/// <summary>Unit tests for the master control view model.</summary>
public sealed partial class MasterControlViewModelTests
{
    [Fact]
    public void Constructor_DefersPersistedStateAndLayoutReads()
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.RuleTakeover };
        FakeMasterHeroStatusLayoutService heroLayout = new();
        FakeMasterInfoTileLayoutService infoLayout = new();

        MasterControlViewModel viewModel = CreateViewModel(
            settings: settings,
            heroStatusLayout: heroLayout,
            infoTileLayout: infoLayout);

        Assert.Equal(ClashSharpMode.Faulted, viewModel.SelectedMode);
        Assert.Empty(viewModel.HeroStatusItems);
        Assert.Empty(viewModel.InfoTiles);
        Assert.Equal(0, heroLayout.GetLayoutCount);
        Assert.Equal(0, heroLayout.GetCandidatesCount);
        Assert.Equal(0, infoLayout.GetLayoutCount);
    }

    /// <summary>Verifies loading uses localized labels and independently observed mode state.</summary>
    [Fact]
    public async Task LoadAsync_LoadsLocalizedLabelsAndSelectedMode()
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.RuleTakeover };

        MasterControlViewModel viewModel = CreateViewModel(settings: settings,
            runtime: new FakeMasterRuntime { Snapshot = ObservedNetwork(ClashSharpMode.RuleTakeover) });
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("Master", viewModel.PageTitleText);
        Assert.Equal("Status title", viewModel.StatusControlTitleText);
        Assert.True(viewModel.IsRuleTakeoverModeSelected);
        Assert.False(viewModel.IsDisabledModeSelected);
    }

    [Fact]
    public async Task LoadAsync_WhenRepeated_DoesNotRebuildLayoutCollections()
    {
        FakeMasterHeroStatusLayoutService heroLayout = new();
        FakeMasterInfoTileLayoutService infoLayout = new();
        MasterControlViewModel viewModel = CreateViewModel(
            heroStatusLayout: heroLayout,
            infoTileLayout: infoLayout);

        await viewModel.LoadAsync(CancellationToken.None);
        MasterControlInfoTileViewModel firstTile = viewModel.InfoTiles[0];
        MasterHeroStatusItemViewModel firstHeroItem = viewModel.HeroStatusItems[0];

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Same(firstTile, viewModel.InfoTiles[0]);
        Assert.Same(firstHeroItem, viewModel.HeroStatusItems[0]);
        Assert.Equal(0, heroLayout.GetLayoutCount);
        Assert.Equal(1, heroLayout.GetDefaultLayoutCount);
        Assert.Equal(1, heroLayout.GetCandidatesCount);
        Assert.Equal(1, infoLayout.GetLayoutCount);
    }

    /// <summary>Verifies loading probes core version and visible proxy status.</summary>
    [Fact]
    public async Task LoadAsync_WhenServicesSucceed_UpdatesStatusText()
    {
        FakeMasterCore core = new() { VersionText = "Mihomo Meta v1.19.11 windows amd64 with go1.24.4" };
        FakeMasterWindowsProxy proxy = new() { CurrentState = new WindowsProxyState(true, "127.0.0.1:7890") };
        FakeMasterSettings settings = new() { TransparentProxyEnabled = true };
        FakeMasterTrayStatus trayStatus = new() { Snapshot = new TrayStatusSnapshot("HK-01", 82) };
        MasterControlViewModel viewModel = CreateViewModel(core, proxy, settings, trayStatus: trayStatus,
            runtime: new FakeMasterRuntime { Snapshot = ObservedNetwork(ClashSharpMode.Disabled) });

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("Core ready: v1.19.11", viewModel.CoreStatusText);
        Assert.Equal("On", viewModel.SystemProxyStatusText);
        Assert.Equal("Off", viewModel.TransparentProxyStatusText);
        Assert.Equal("Ready", viewModel.BasicStatusText);
        Assert.Equal("HK-01", viewModel.CurrentNodeText);
        Assert.Equal("82 ms", viewModel.LatencySummaryText);
        Assert.DoesNotContain("v1.19.11", viewModel.InfoTiles.Single(tile => tile.Id == "core").Detail);
        Assert.Equal("v1.19.11", viewModel.InfoTiles.Single(tile => tile.Id == "mihomo-version").Value);
    }

    [Theory]
    [InlineData(false, MihomoCoreOwner.None, "Unavailable")]
    [InlineData(true, MihomoCoreOwner.None, "Not running")]
    [InlineData(true, MihomoCoreOwner.App, "Running")]
    [InlineData(true, MihomoCoreOwner.Service, "Running")]
    public async Task CoreTileReportsVerifiedNetworkStateRatherThanExecutableAvailability(
        bool ownershipKnown, MihomoCoreOwner owner, string expected)
    {
        FakeMasterRuntime runtime = new()
        {
            Snapshot = MasterControlRuntimeSnapshot.Unavailable with
            {
                IsAvailable = true,
                RuntimeOwnershipKnown = ownershipKnown,
                EffectiveOwner = owner,
                NetworkState = new NetworkStateSnapshot(owner == MihomoCoreOwner.None ? ClashSharpMode.Disabled
                    : owner == MihomoCoreOwner.Service ? ClashSharpMode.RuleTakeover : ClashSharpMode.Standby,
                    owner != MihomoCoreOwner.None, false, owner == MihomoCoreOwner.Service, 7890, "observed", IsKnown: ownershipKnown),
            },
        };
        MasterControlViewModel viewModel = CreateViewModel(runtime: runtime);

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(expected, viewModel.InfoTiles.Single(tile => tile.Id == "core").Value);
        Assert.Equal(expected, viewModel.HeroStatusItems.Single(item => item.Kind == MasterHeroStatusItemKind.CoreStatus).Value);
    }

    [Fact]
    public async Task LoadAsync_WhenCatalogResolvesActiveProfile_ShowsNameAcrossDashboard()
    {
        FakeMasterSettings settings = new() { ActiveProfileId = "local-123" };
        FakeMasterRuntime runtime = new()
        {
            Snapshot = MasterControlRuntimeSnapshot.Unavailable with
            {
                IsAvailable = true,
                ActiveProfileId = "local-123",
                ActiveProfileName = "Office profile",
            },
        };
        MasterControlViewModel viewModel = CreateViewModel(settings: settings, runtime: runtime);

        await viewModel.LoadAsync(CancellationToken.None);
        await viewModel.SetHeroStatusSlotAsync(0, MasterHeroStatusItemKind.ActiveProfile, CancellationToken.None);

        Assert.Equal("Office profile", viewModel.InfoTiles.Single(tile => tile.Id == "active-profile").Value);
        Assert.Equal("Office profile", viewModel.InfoTiles.Single(tile => tile.Id == "profile-count").Detail);
        Assert.Equal("Office profile", viewModel.HeroStatusItems[0].Value);

        settings.ActiveProfileId = "local-456";
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("Office profile", viewModel.InfoTiles.Single(tile => tile.Id == "active-profile").Value);
    }

    [Fact]
    public async Task ApplyModeAsync_WhilePending_ShowsBusyAndRejectsAnotherSelection()
    {
        TaskCompletionSource<NetworkTakeoverResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeMasterTakeover takeover = new() { PendingResult = completion.Task };
        MasterControlViewModel viewModel = CreateViewModel(takeover: takeover);

        Task change = viewModel.ApplyModeAsync(ClashSharpMode.Standby, CancellationToken.None);
        Assert.True(viewModel.IsApplyingMode);
        Assert.False(viewModel.IsModeSelectionEnabled);
        await viewModel.ApplyModeAsync(ClashSharpMode.RuleTakeover, CancellationToken.None);
        Assert.Equal(1, takeover.ApplyCount);
        completion.SetResult(new NetworkTakeoverResult(ClashSharpMode.Standby, true, false, false, "standby"));
        await change;

        Assert.False(viewModel.IsApplyingMode);
        Assert.True(viewModel.IsModeSelectionEnabled);
        Assert.Equal(ClashSharpMode.Standby, viewModel.SelectedMode);
    }

    [Fact]
    public async Task LoadAsync_BuildsEightFixedHeroStatusItemsAndIgnoresLegacyCustomization()
    {
        FakeMasterHeroStatusLayoutService layoutService = new();
        MasterHeroStatusItemKind[] legacy = MasterHeroStatusLayoutService.DefaultLayout.Reverse().ToArray();
        await layoutService.SaveLayoutAsync(legacy, CancellationToken.None);
        MasterControlViewModel viewModel = CreateViewModel(heroStatusLayout: layoutService);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(
            [
                MasterHeroStatusItemKind.CoreStatus,
                MasterHeroStatusItemKind.SystemProxy,
                MasterHeroStatusItemKind.TransparentProxy,
                MasterHeroStatusItemKind.CurrentNode,
                MasterHeroStatusItemKind.UploadRate,
                MasterHeroStatusItemKind.DownloadRate,
                MasterHeroStatusItemKind.TotalTraffic,
                MasterHeroStatusItemKind.Availability,
            ],
            viewModel.HeroStatusItems.Select(item => item.Kind));
        Assert.Equal(8, viewModel.HeroStatusSlots.Count);
        Assert.Equal(14, viewModel.HeroStatusOptions.Select(option => option.Kind).Distinct().Count());
        Assert.Equal("Set display", viewModel.SetHeroStatusDisplayText);
        Assert.Equal("Restore default", viewModel.RestoreDefaultHeroStatusLayoutText);
        Assert.Equal(legacy, layoutService.SavedLayout);
        Assert.Equal(0, layoutService.GetLayoutCount);
    }

    [Fact]
    public async Task SetHeroStatusSlot_UpdatesLayoutThroughService()
    {
        FakeMasterHeroStatusLayoutService layoutService = new();
        MasterControlViewModel viewModel = CreateViewModel(heroStatusLayout: layoutService);
        await viewModel.LoadAsync(CancellationToken.None);

        await viewModel.SetHeroStatusSlotAsync(4, MasterHeroStatusItemKind.ActiveConnections, CancellationToken.None);

        Assert.Equal(MasterHeroStatusItemKind.ActiveConnections, viewModel.HeroStatusItems[4].Kind);
        Assert.Equal(MasterHeroStatusItemKind.ActiveConnections, layoutService.SavedLayout[4]);
    }

    [Fact]
    public async Task SetHeroStatusSlot_WhenKindIsAlreadyDisplayed_SwapsSlotsWithoutCompactingLayout()
    {
        FakeMasterHeroStatusLayoutService layoutService = new();
        MasterControlViewModel viewModel = CreateViewModel(heroStatusLayout: layoutService);
        await viewModel.LoadAsync(CancellationToken.None);

        await viewModel.SetHeroStatusSlotAsync(0, MasterHeroStatusItemKind.CurrentNode, CancellationToken.None);

        Assert.Equal(
            [
                MasterHeroStatusItemKind.CurrentNode,
                MasterHeroStatusItemKind.SystemProxy,
                MasterHeroStatusItemKind.TransparentProxy,
                MasterHeroStatusItemKind.CoreStatus,
                MasterHeroStatusItemKind.UploadRate,
                MasterHeroStatusItemKind.DownloadRate,
                MasterHeroStatusItemKind.TotalTraffic,
                MasterHeroStatusItemKind.Availability,
            ],
            layoutService.SavedLayout);
        Assert.Equal(
            layoutService.SavedLayout,
            viewModel.HeroStatusItems.Select(static item => item.Kind));
        Assert.Equal(
            layoutService.SavedLayout,
            viewModel.HeroStatusSlots.Select(static slot => slot.SelectedKind));
        Assert.All(viewModel.HeroStatusSlots, slot =>
            Assert.Equal(slot.SelectedKind, slot.Options[slot.SelectedOptionIndex].Kind));

        await viewModel.ResetHeroStatusLayoutAsync(CancellationToken.None);
        Assert.All(viewModel.HeroStatusSlots, slot =>
            Assert.Equal(slot.SelectedKind, slot.Options[slot.SelectedOptionIndex].Kind));
    }

    [Fact]
    public async Task LoadAsync_WhenLoadedRecently_SkipsHeavyRefresh()
    {
        FakeMasterCore core = new();
        FakeMasterRuntime runtime = new();
        DateTimeOffset now = new(2026, 6, 29, 10, 0, 0, TimeSpan.Zero);
        MasterControlViewModel viewModel = CreateViewModel(core: core, runtime: runtime, getNow: () => now);

        await viewModel.LoadAsync(CancellationToken.None);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(1, core.VersionProbeCount);
        Assert.Equal(1, runtime.SnapshotCount);
    }

    [Fact]
    public async Task LoadAsync_RefreshesLiveTrafficWithoutRepeatingStorageOrVersionProbes()
    {
        FakeMasterCore core = new();
        FakeMasterRuntime runtime = new();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        RuntimeTrafficRateSnapshot traffic = default;
        MasterControlViewModel viewModel = CreateViewModel(
            core: core, runtime: runtime, getNow: () => now, getRuntimeTrafficAsync: _ => Task.FromResult(traffic));
        await viewModel.LoadAsync(CancellationToken.None);

        now += TimeSpan.FromSeconds(1);
        traffic = new RuntimeTrafficRateSnapshot(1024, 4096, 2, 1024, 4096);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("4 KB/s", viewModel.InfoTiles.Single(tile => tile.Id == "download-rate").Value);
        Assert.Equal("2", viewModel.InfoTiles.Single(tile => tile.Id == "active-connections").Value);
        Assert.Equal(1, runtime.SnapshotCount);
        Assert.Equal(1, core.VersionProbeCount);

        now += TimeSpan.FromSeconds(5);
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal(2, runtime.SnapshotCount);
        Assert.Equal(1, core.VersionProbeCount);

        now += TimeSpan.FromMinutes(1);
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal(2, core.VersionProbeCount);
    }

    [Fact]
    public async Task ApplyModeAsync_NextVisibleRefreshUpdatesNodeWithinThrottleWindow()
    {
        FakeMasterTrayStatus tray = new();
        MasterControlViewModel viewModel = CreateViewModel(trayStatus: tray);
        await viewModel.LoadAsync(CancellationToken.None);

        await viewModel.ApplyModeAsync(ClashSharpMode.RuleTakeover, CancellationToken.None);
        tray.Snapshot = new TrayStatusSnapshot("Acceptance HTTP", 25);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("Acceptance HTTP", viewModel.CurrentNodeText);
        Assert.Equal("25 ms", viewModel.LatencySummaryText);
    }

    [Fact]
    public async Task LoadAsync_SamplesControllerWithoutTriggerEvaluation()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        DashboardTrafficConnections connections = new();
        RuntimeTrafficRateService sampler = new(connections, () => now);
        MasterControlViewModel viewModel = CreateViewModel(
            getNow: () => now, getRuntimeTrafficAsync: sampler.GetSnapshotAsync);
        await viewModel.LoadAsync(CancellationToken.None);

        now += TimeSpan.FromSeconds(1);
        connections.Connections = [new ActiveConnection(
            "download", string.Empty, "localhost", "MATCH", string.Empty, "Acceptance HTTP",
            0, 4096, now)];
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(2, connections.ReadCount);
        Assert.Equal("4 KB/s", viewModel.InfoTiles.Single(tile => tile.Id == "download-rate").Value);
        Assert.Equal("1", viewModel.InfoTiles.Single(tile => tile.Id == "active-connections").Value);

        now += TimeSpan.FromSeconds(1);
        connections.Connections = [];
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("0 B/s", viewModel.InfoTiles.Single(tile => tile.Id == "download-rate").Value);
        Assert.Equal("0", viewModel.InfoTiles.Single(tile => tile.Id == "active-connections").Value);
    }

    [Fact]
    public async Task LoadAsync_WhenTrafficUnavailable_ClearsStaleLiveCounters()
    {
        bool unavailable = false;
        MasterControlViewModel viewModel = CreateViewModel(getRuntimeTrafficAsync: _ => unavailable
            ? Task.FromException<RuntimeTrafficRateSnapshot>(new System.Net.Http.HttpRequestException("offline"))
            : Task.FromResult(new RuntimeTrafficRateSnapshot(0, 4096, 1, 0, 4096)));
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("1", viewModel.InfoTiles.Single(tile => tile.Id == "active-connections").Value);

        unavailable = true;
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("0 B/s", viewModel.InfoTiles.Single(tile => tile.Id == "download-rate").Value);
        Assert.Equal("0", viewModel.InfoTiles.Single(tile => tile.Id == "active-connections").Value);
        Assert.Equal("4 KB", viewModel.InfoTiles.Single(tile => tile.Id == "session-traffic").Value);
    }

    [Fact]
    public async Task LoadAsync_NewPageWithStoppedCore_RetainsSharedSessionTotalsWithoutStaleLiveData()
    {
        FakeMasterRuntime runtime = new()
        {
            Snapshot = MasterControlRuntimeSnapshot.Unavailable with
            {
                IsAvailable = true,
                RuntimeTraffic = new RuntimeTrafficRateSnapshot(1024, 4096, 2, 1024, 4096, 5000, DateTimeOffset.UtcNow),
            },
        };
        MasterControlViewModel viewModel = CreateViewModel(runtime: runtime,
            getRuntimeTrafficAsync: _ => Task.FromException<RuntimeTrafficRateSnapshot>(
                new InvalidOperationException("controller.owner_unavailable")));

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("5 KB", viewModel.InfoTiles.Single(tile => tile.Id == "session-traffic").Value);
        Assert.Equal("0 B/s", viewModel.InfoTiles.Single(tile => tile.Id == "download-rate").Value);
        Assert.Equal("0", viewModel.InfoTiles.Single(tile => tile.Id == "active-connections").Value);
        Assert.Equal("Unavailable", viewModel.InfoTiles.Single(tile => tile.Id == "core-memory").Value);
        Assert.Equal("Unavailable", viewModel.InfoTiles.Single(tile => tile.Id == "core-uptime").Value);

        runtime.Snapshot = MasterControlRuntimeSnapshot.Unavailable;
        viewModel.InvalidateAfterAction();
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("5 KB", viewModel.InfoTiles.Single(tile => tile.Id == "session-traffic").Value);
    }

    [Fact]
    public async Task LoadAsync_WhenTrafficReadOutlivesPageCancellation_DiscardsSample()
    {
        using CancellationTokenSource lifetime = new();
        TaskCompletionSource<RuntimeTrafficRateSnapshot> completion = new();
        MasterControlViewModel viewModel = CreateViewModel(getRuntimeTrafficAsync: _ => completion.Task);
        Task load = viewModel.LoadAsync(lifetime.Token);
        lifetime.Cancel();
        completion.SetResult(new RuntimeTrafficRateSnapshot(0, 4096, 2, 0, 4096));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
        Assert.Equal("0", viewModel.InfoTiles.Single(tile => tile.Id == "active-connections").Value);
    }

    [Fact]
    public async Task LoadAsync_DiscardsReadsStartedBeforeModeChangeAndRefreshesAgain()
    {
        TaskCompletionSource<MasterControlRuntimeSnapshot> runtimeResult = new();
        TaskCompletionSource<TrayStatusSnapshot> trayResult = new();
        FakeMasterRuntime runtime = new() { SnapshotTask = runtimeResult.Task };
        FakeMasterTrayStatus tray = new() { GetSnapshotAsyncHandler = _ => trayResult.Task };
        MasterControlViewModel viewModel = CreateViewModel(runtime: runtime, trayStatus: tray);
        Task load = viewModel.LoadAsync(CancellationToken.None);

        await viewModel.ApplyModeAsync(ClashSharpMode.RuleTakeover, CancellationToken.None);
        string appliedTunStatus = viewModel.TransparentProxyStatusText;
        runtimeResult.SetResult(MasterControlRuntimeSnapshot.Unavailable);
        trayResult.SetResult(new TrayStatusSnapshot("Old node", 100));
        await load;

        Assert.Equal(appliedTunStatus, viewModel.TransparentProxyStatusText);
        Assert.NotEqual("Old node", viewModel.CurrentNodeText);
        runtime.SnapshotTask = null;
        tray.GetSnapshotAsyncHandler = null;
        tray.Snapshot = new TrayStatusSnapshot("New node", 20);
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("New node", viewModel.CurrentNodeText);
        Assert.Equal(2, runtime.SnapshotCount);
    }

    [Fact]
    public async Task LoadAsync_DoesNotProbeDuringPendingModeChange()
    {
        TaskCompletionSource<NetworkTakeoverResult> completion = new();
        FakeMasterTakeover takeover = new() { PendingResult = completion.Task };
        FakeMasterRuntime runtime = new();
        MasterControlViewModel viewModel = CreateViewModel(takeover: takeover, runtime: runtime);
        Task change = viewModel.ApplyModeAsync(ClashSharpMode.Standby, CancellationToken.None);

        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal(0, runtime.SnapshotCount);

        completion.SetResult(new NetworkTakeoverResult(ClashSharpMode.Standby, true, false, false, "applied"));
        await change;
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal(1, runtime.SnapshotCount);
    }

    /// <summary>Verifies applying a mode updates presentation state without persisting from the view model.</summary>
    [Fact]
    public async Task ApplyModeAsync_WhenTakeoverSucceeds_UpdatesStateAndLogs()
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.Disabled };
        FakeMasterTakeover takeover = new()
        {
            Result = new NetworkTakeoverResult(ClashSharpMode.FullTakeover, true, true, false, "applied"),
        };
        FakeMasterLog log = new();
        MasterControlViewModel viewModel = CreateViewModel(takeover: takeover, settings: settings, log: log);

        await viewModel.ApplyModeAsync(ClashSharpMode.FullTakeover, CancellationToken.None);

        Assert.Equal(ClashSharpMode.Disabled, settings.CurrentMode);
        Assert.True(viewModel.IsFullTakeoverModeSelected);
        Assert.Equal("Running", viewModel.CoreStatusText);
        Assert.Equal("On", viewModel.SystemProxyStatusText);
        Assert.Equal("Off", viewModel.TransparentProxyStatusText);
        Assert.Contains(log.Entries, entry => entry.Level == "Info" && entry.Message == "applied");
        Assert.Equal("Active", viewModel.BasicStatusText);
    }

    /// <summary>Verifies takeover fallback results update selection without a second settings write.</summary>
    [Fact]
    public async Task ApplyModeAsync_WhenTakeoverReturnsDifferentMode_UsesVerifiedResultMode()
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.Disabled };
        FakeMasterTakeover takeover = new()
        {
            Result = new NetworkTakeoverResult(ClashSharpMode.Standby, true, false, false, "fallback"),
        };
        ClashSharpMode? notifiedMode = null;
        MasterControlViewModel viewModel = new(
            new FakeMasterLocalization(),
            new FakeMasterCore(),
            new FakeMasterWindowsProxy(),
            settings,
            takeover,
            new FakeMasterLog(),
            new FakeMasterInfoTileLayoutService(),
            new FakeMasterHeroStatusLayoutService(),
            new FakeApplicationErrorSink(),
            (_, _) => Task.CompletedTask,
            (operation, token) => operation(token),
            new FakeMasterTrayStatus(),
            modeApplied: mode =>
            {
                notifiedMode = mode;
                return Task.CompletedTask;
            });

        await viewModel.ApplyModeAsync(ClashSharpMode.FullTakeover, CancellationToken.None);

        Assert.Equal(ClashSharpMode.Disabled, settings.CurrentMode);
        Assert.Equal(ClashSharpMode.Standby, viewModel.SelectedMode);
        Assert.Equal(ClashSharpMode.Standby, notifiedMode);
    }

    /// <summary>Verifies selecting Disabled again leaves runtime services untouched.</summary>
    [Fact]
    public async Task ApplyModeAsync_WhenDisabledAlreadySelected_DoesNotApplyOrNotify()
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.Disabled };
        FakeMasterTakeover takeover = new();
        FakeMasterLog log = new();
        int notifiedCount = 0;
        MasterControlViewModel viewModel = new(
            new FakeMasterLocalization(),
            new FakeMasterCore(),
            new FakeMasterWindowsProxy(),
            settings,
            takeover,
            log,
            new FakeMasterInfoTileLayoutService(),
            new FakeMasterHeroStatusLayoutService(),
            new FakeApplicationErrorSink(),
            (_, _) => Task.CompletedTask,
            (operation, token) => operation(token),
            new FakeMasterTrayStatus(),
            runtime: new FakeMasterRuntime { Snapshot = ObservedNetwork(ClashSharpMode.Disabled) },
            modeApplied: _ =>
            {
                notifiedCount++;
                return Task.CompletedTask;
            });

        await viewModel.LoadAsync(CancellationToken.None);
        await viewModel.ApplyModeAsync(ClashSharpMode.Disabled, CancellationToken.None);

        Assert.Equal(0, takeover.ApplyCount);
        Assert.Equal(0, notifiedCount);
        Assert.Empty(log.Entries);
        Assert.True(viewModel.IsDisabledModeSelected);
    }

    /// <summary>Verifies a failed transition is not presented as a confirmed rollback.</summary>
    [Fact]
    public async Task ApplyModeAsync_WhenTakeoverFails_RequiresObservationAndLogs()
    {
        FakeMasterTakeover takeover = new()
        {
            ExceptionToThrow = new InvalidOperationException("missing core"),
        };
        FakeMasterLog log = new();
        MasterControlViewModel viewModel = CreateViewModel(takeover: takeover, log: log);

        await viewModel.ApplyModeAsync(ClashSharpMode.Standby, CancellationToken.None);

        Assert.Equal(ClashSharpMode.Faulted, viewModel.SelectedMode);
        Assert.Equal("Unavailable", viewModel.CoreStatusText);
        Assert.Equal("Mode failed", viewModel.OperationErrorText);
        Assert.Contains(log.Entries, entry => entry.Level == "Error" && entry.Detail == nameof(InvalidOperationException));
    }

    [Fact]
    public async Task ApplyModeAsync_WhenTakeoverHasStableCode_ShowsActionableDiagnostic()
    {
        FakeMasterTakeover takeover = new()
        {
            ExceptionToThrow = new TestStableRuntimeDiagnosticException(
                RuntimeFailureDiagnostics.GeoAssetsMissing),
        };
        MasterControlViewModel viewModel = CreateViewModel(takeover: takeover);

        await viewModel.ApplyModeAsync(ClashSharpMode.Standby, CancellationToken.None);

        Assert.Equal(
            "Geo data unavailable [geo.assets_missing]",
            viewModel.OperationErrorText);
    }

    /// <summary>Verifies post-apply publication failures cannot leave optimistic mode presentation behind.</summary>
    [Fact]
    public async Task ModeCommand_WhenResultPublicationFails_InvalidatesPresentationAndReportsError()
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.Disabled };
        FakeMasterTakeover takeover = new()
        {
            Result = new NetworkTakeoverResult(ClashSharpMode.FullTakeover, true, true, true, "applied"),
        };
        HttpRequestException failure = new("publication failed");
        FakeApplicationErrorSink errorSink = new();
        MasterControlViewModel viewModel = CreateViewModel(
            settings: settings,
            takeover: takeover,
            modeApplied: _ => Task.FromException(failure),
            errorSink: errorSink);

        viewModel.FullTakeoverModeCommand.Execute(null);
        await Assert.IsAssignableFrom<Task>(viewModel.FullTakeoverModeCommand.ExecutionTask);

        Assert.Equal(ClashSharpMode.Faulted, viewModel.SelectedMode);
        Assert.Equal("Unavailable", viewModel.CoreStatusText);
        Assert.Equal("Unavailable", viewModel.SystemProxyStatusText);
        Assert.Equal("Unavailable", viewModel.TransparentProxyStatusText);
        Assert.Equal("Unexpected error", viewModel.OperationErrorText);
        ApplicationError error = Assert.Single(errorSink.Errors);
        Assert.Equal("master-mode-full-takeover", error.OperationName);
        Assert.Same(failure, error.Exception);
    }

    /// <summary>Verifies the redesigned master control exposes information tiles without mixing in editor commands.</summary>
    [Fact]
    public async Task LoadAsync_BuildsCompleteInfoTiles()
    {
        FakeMasterSettings settings = new()
        {
            LaunchAtStartupEnabled = true,
            ConnectionSamplingEnabled = true,
            MainlandChinaUrlBlockingEnabled = true,
            ActiveProfileId = "profile-a",
            TransparentProxyEnabled = true,
            MixedPort = 12000,
            ConnectionSamplingIntervalSeconds = 45,
            DisplayLanguage = AppLanguage.English,
            AppThemeMode = AppThemeMode.Dark,
            StartupBehaviorMode = StartupBehaviorMode.StartRuleProxy,
            TriggersEnabled = true,
            TriggerNotificationsEnabled = false,
            CloseBehaviorMode = CloseBehaviorMode.ConfirmExit,
            TrayUseMonochromeInactiveIcon = false,
            TrayVisibleFeatureIds = "status,mode,pages,settings",
            NotificationEnabled = true,
            NotificationLevel = NotificationLevel.More,
            RestoreProxyOnExit = true,
            CheckStaleProxyOnStartup = true,
            StartupConflictCheckEnabled = true,
            ShowStartupGuideOnStartup = false,
            MainlandChinaFeatureMode = MainlandChinaFeatureMode.FlagTextCompletionAndKeywordFilter,
            AppAccentColorMode = AppAccentColorMode.Custom,
            AppAccentColorValue = "#FF112233",
            ConnectionTestProxyUrl1 = "https://google.com",
            ConnectionTestProxyUrl2 = "https://github.com",
            ConnectionTestDirectUrl = "https://baidu.com",
        };

        MasterControlViewModel viewModel = CreateViewModel(settings: settings);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.True(viewModel.InfoTiles.Count >= 49);
        Assert.Equal(viewModel.InfoTiles.Count, viewModel.InfoTiles.Select(static tile => tile.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(
            ["upload-rate", "download-rate", "session-traffic", "current-node", "latency", "active-connections",
                "active-profile", "subscription-usage", "subscription-expiry", "system-proxy", "transparent-proxy", "connection-test"],
            viewModel.VisibleInfoTiles.Select(tile => tile.Id));
        Assert.DoesNotContain(viewModel.InfoTiles, tile => tile.Id == "edit-tiles");
        Assert.DoesNotContain(viewModel.InfoTiles, tile => tile.Id == "backup");
        Assert.Equal("core", viewModel.InfoTiles[0].Id);
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "mihomo-version" && tile.Value == "mihomo");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "transparent-proxy" && tile.IsToggleVisible && tile.IsToggleOn);
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "connection-test-proxy-url-1" && tile.Value == "google.com");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "connection-test-proxy-url-2" && tile.Value == "github.com");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "connection-test-direct-url" && tile.Value == "baidu.com");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "startup-prompt" && tile.TileCommand is not null);
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "startup-conflicts" && tile.TileCommand is not null);
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "startup-launch" && tile.Value == "On");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "connection-sampling" && tile.Value == "On");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "blocked-url" && tile.Value == "On");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "active-profile" && tile.Value == "Unavailable");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "port" && tile.Value == "12000");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "app-name" && tile.Value == "Clash#");
        string stampedVersion = typeof(ApplicationVersion).Assembly.GetName().Version!.ToString(3);
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "app-version" && tile.Value == $"Version {stampedVersion}");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "app-runtime" && tile.Value == ".NET 10 + WinUI 3");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "notification-level" && tile.Value == "More");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "triggers-enabled" && tile.Value == "On");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "trigger-notifications" && tile.Value == "Off");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "tray-visible-features" && tile.Value == "4 features enabled");
        Assert.DoesNotContain(viewModel.InfoTiles, tile => tile.Id == "tray-fade-icon");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "close-behavior" && tile.Value == "Exit with confirmation");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "startup-behavior" && tile.Value == "Start proxy");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "app-theme" && tile.Value == "Dark");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "display-language" && tile.Value == "English");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "sampling-interval" && tile.Value == "45 s");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "app-accent" && tile.Value == "Custom");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "restore-proxy-on-exit" && tile.Value == "On");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "stale-proxy-check" && tile.Value == "On");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "startup-conflict-check" && tile.Value == "On");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "startup-guide" && tile.Value == "Off");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "mainland-feature-mode" && tile.Value == "Keyword filter");
        Assert.All(viewModel.InfoTiles, tile => Assert.False(string.IsNullOrWhiteSpace(tile.Description)));
        Assert.Equal("Search tiles", viewModel.SearchInfoTilesPlaceholderText);
    }

    [Theory]
    [InlineData(ClashSharpMode.Disabled, "Disabled description")]
    [InlineData(ClashSharpMode.Standby, "Standby description")]
    [InlineData(ClashSharpMode.RuleTakeover, "Rule description")]
    [InlineData(ClashSharpMode.FullTakeover, "Full description")]
    [InlineData(ClashSharpMode.Faulted, "Unconfirmed")]
    public async Task CurrentModeTileDescriptionFollowsTheAppliedMode(
        ClashSharpMode mode, string expectedDescription)
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.RuleTakeover };
        MasterControlViewModel viewModel = CreateViewModel(settings: settings,
            runtime: new FakeMasterRuntime { Snapshot = ObservedNetwork(ClashSharpMode.RuleTakeover) });
        await viewModel.LoadAsync(CancellationToken.None);
        MasterControlInfoTileViewModel tile = viewModel.InfoTiles.Single(item => item.Id == "current-mode");
        Assert.Equal("Rule description", tile.Description);
        List<string?> changes = [];
        tile.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        await viewModel.ApplyModeAsync(mode, CancellationToken.None);

        Assert.Same(tile, viewModel.InfoTiles.Single(item => item.Id == "current-mode"));
        Assert.Equal(expectedDescription, tile.Description);
        if (mode != ClashSharpMode.RuleTakeover)
        {
            Assert.Contains(nameof(MasterControlInfoTileViewModel.Description), changes);
        }
    }

    [Fact]
    public async Task LoadAsync_UnavailableRuntimeDoesNotClaimMihomoServiceIsMissing()
    {
        MasterControlViewModel viewModel = CreateViewModel();
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(
            "Unknown",
            viewModel.InfoTiles.Single(static tile => tile.Id == "mihomo-service").Value);
    }

    [Fact]
    public async Task LoadAsync_UsesPersistedInfoTileVisibilityAndOrder()
    {
        FakeMasterInfoTileLayoutService infoTileLayout = new()
        {
            SavedLayout = ["memory-usage", "core", "latency"],
        };

        MasterControlViewModel viewModel = CreateViewModel(infoTileLayout: infoTileLayout);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(
            ["memory-usage", "core", "latency"],
            viewModel.VisibleInfoTiles.Select(static tile => tile.Id));
        Assert.All(
            viewModel.InfoTiles,
            tile => Assert.Equal(
                infoTileLayout.SavedLayout.Contains(tile.Id, StringComparer.Ordinal),
                tile.IsVisible));
    }

    [Fact]
    public async Task InfoTileCatalog_AllVisibleTilesFitPersistedLayoutValidation()
    {
        MasterControlViewModel viewModel = CreateViewModel();
        await viewModel.LoadAsync(CancellationToken.None);
        string allTileIds = string.Join(",", viewModel.InfoTiles.Select(static tile => tile.Id));

        SettingNormalizationResult result = SettingsRegistry.Default
            .Get(SettingsRegistry.Keys.MasterInfoTileLayout.Value)
            .Normalize(allTileIds);

        Assert.True(result.IsSuccess);
        Assert.Equal(allTileIds, result.Value!.CanonicalText);
    }

    [Fact]
    public async Task SetVisibleInfoTileIds_PersistsOneCanonicalLayoutAndUpdatesChecks()
    {
        FakeMasterInfoTileLayoutService infoTileLayout = new();
        MasterControlViewModel viewModel = CreateViewModel(infoTileLayout: infoTileLayout);
        await viewModel.LoadAsync(CancellationToken.None);

        await viewModel.SetVisibleInfoTileIdsAsync(["latency", "core", "memory-usage", "unknown"], CancellationToken.None);

        Assert.Equal(1, infoTileLayout.SaveCount);
        Assert.Equal(["latency", "core", "memory-usage"], infoTileLayout.SavedLayout);
        Assert.Equal(
            ["latency", "core", "memory-usage"],
            viewModel.VisibleInfoTiles.Select(static tile => tile.Id));
        Assert.True(viewModel.InfoTiles.Single(static tile => tile.Id == "latency").IsVisible);
        Assert.False(viewModel.InfoTiles.Single(static tile => tile.Id == "active-profile").IsVisible);
    }

    [Fact]
    public async Task LoadAsync_RefreshesRuntimeInfoTiles()
    {
        FakeMasterRuntime runtime = new()
        {
            Snapshot = new MasterControlRuntimeSnapshot(
                new CoreConfigurationState(@"C:\Data", @"C:\Data\config.yaml", true),
                3,
                2,
                24,
                150,
                5,
                4,
                new LogStorageSummary(@"C:\Data\logs.sqlite", 2048, 9, 11),
                new TrafficStatisticsSummary(1024, 2048, 11, 7, 3, 6, 8, 10),
                new MihomoServiceStatus(true, true, "Service running"),
                new StartupRestoreFallbackStatus(true, "helper.exe --restore"),
                ActiveProfileId: "direct"),
        };
        MasterControlViewModel viewModel = CreateViewModel(runtime: runtime);

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "core-config-file" && tile.Value == "Available");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "profile-count" && tile.Value == "3");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "subscription-count" && tile.Value == "2");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "proxy-node-count" && tile.Value == "24");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "rule-count" && tile.Value == "150");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "trigger-count" && tile.Value == "4/5");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "system-log-count" && tile.Value == "9");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "connection-records" && tile.Value == "11");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "traffic-total" && tile.Value == "3 KB");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "traffic-snapshots" && tile.Value == "7");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "node-health-records" && tile.Value == "8");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "mihomo-service" && tile.Value == "Service running");
        Assert.Contains(viewModel.InfoTiles, tile => tile.Id == "startup-restore-fallback" && tile.Value == "Registered");
    }

    [Fact]
    public async Task LoadAsync_AwaitsRuntimeSnapshotWithoutSynchronouslyBlockingTheCaller()
    {
        TaskCompletionSource<MasterControlRuntimeSnapshot> snapshotCompletion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeMasterRuntime runtime = new()
        {
            SnapshotTask = snapshotCompletion.Task,
        };
        MasterControlViewModel viewModel = CreateViewModel(runtime: runtime);

        Task loadTask = viewModel.LoadAsync(CancellationToken.None);

        Assert.False(loadTask.IsCompleted);
        snapshotCompletion.SetResult(MasterControlRuntimeSnapshot.Unavailable);
        await loadTask;
        Assert.Equal(1, runtime.SnapshotCount);
    }

    [Fact]
    public async Task LoadCommand_WhenPageLifetimeIsCanceled_DiscardsOldRuntimeResultAndNextLoadRecovers()
    {
        using CancellationTokenSource firstLifetime = new();
        TaskCompletionSource firstStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource coreStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource trayStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<string> firstCoreCompletion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<TrayStatusSnapshot> firstTrayCompletion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<MasterControlRuntimeSnapshot> firstCompletion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<CancellationToken> observedTokens = [];
        int callCount = 0;
        int coreCallCount = 0;
        int trayCallCount = 0;
        FakeMasterCore core = new()
        {
            GetVersionTextAsyncHandler = _ =>
            {
                coreCallCount++;
                if (coreCallCount == 1)
                {
                    coreStarted.TrySetResult();
                    return firstCoreCompletion.Task;
                }

                return Task.FromResult("Mihomo Meta v2.0.0");
            },
        };
        FakeMasterTrayStatus trayStatus = new()
        {
            GetSnapshotAsyncHandler = _ =>
            {
                trayCallCount++;
                if (trayCallCount == 1)
                {
                    trayStarted.TrySetResult();
                    return firstTrayCompletion.Task;
                }

                return Task.FromResult(new TrayStatusSnapshot("New node", 12));
            },
        };
        FakeMasterRuntime runtime = new()
        {
            GetSnapshotAsyncHandler = cancellationToken =>
            {
                observedTokens.Add(cancellationToken);
                callCount++;
                if (callCount == 1)
                {
                    firstStarted.TrySetResult();
                    return firstCompletion.Task;
                }

                return Task.FromResult(
                    MasterControlRuntimeSnapshot.Unavailable with { IsAvailable = true, ProfileCount = 7 });
            },
        };
        MasterControlViewModel viewModel = CreateViewModel(
            core: core,
            trayStatus: trayStatus,
            runtime: runtime);

        Task firstLoad = viewModel.LoadCommand.ExecuteObservedAsync(null, firstLifetime.Token);
        await Task.WhenAll(firstStarted.Task, coreStarted.Task, trayStarted.Task);
        firstLifetime.Cancel();
        firstCoreCompletion.SetResult("Mihomo Meta v41.0.0");
        firstTrayCompletion.SetResult(new TrayStatusSnapshot("Old node", 410));
        firstCompletion.SetResult(
            MasterControlRuntimeSnapshot.Unavailable with { IsAvailable = true, ProfileCount = 41 });
        await firstLoad;

        Assert.Equal("Unavailable", viewModel.InfoTiles.Single(static tile => tile.Id == "profile-count").Value);
        Assert.Equal(string.Empty, viewModel.CoreStatusText);
        Assert.Equal("No node", viewModel.CurrentNodeText);

        await viewModel.LoadCommand.ExecuteObservedAsync(null, CancellationToken.None);

        Assert.Equal([firstLifetime.Token, CancellationToken.None], observedTokens);
        Assert.Equal("7", viewModel.InfoTiles.Single(static tile => tile.Id == "profile-count").Value);
        Assert.Equal("Core ready: v2.0.0", viewModel.CoreStatusText);
        Assert.Equal("New node", viewModel.CurrentNodeText);
    }

    [Fact]
    public async Task LoadAsync_WhenRuntimeStorageIsUnavailable_FallsBackToUnavailableSnapshot()
    {
        DateTimeOffset now = new(2026, 7, 27, 12, 0, 0, TimeSpan.Zero);
        int callCount = 0;
        FakeMasterRuntime runtime = new()
        {
            GetSnapshotAsyncHandler = _ =>
            {
                callCount++;
                return callCount == 1
                    ? Task.FromResult(
                        MasterControlRuntimeSnapshot.Unavailable with { IsAvailable = true, ProfileCount = 9 })
                    : Task.FromException<MasterControlRuntimeSnapshot>(
                        new MasterControlRuntimeUnavailableException(
                            new IOException("storage failed")));
            },
        };
        MasterControlViewModel viewModel = CreateViewModel(
            runtime: runtime,
            getNow: () => now);

        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal("9", viewModel.InfoTiles.Single(static tile => tile.Id == "profile-count").Value);

        now = now.AddSeconds(6);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("Unavailable", viewModel.InfoTiles.Single(static tile => tile.Id == "profile-count").Value);
    }

    /// <summary>Verifies the transparent-proxy tile toggle persists through the settings boundary.</summary>
    [Fact]
    public async Task ToggleTransparentProxyCommand_UpdatesSettingsAndTile()
    {
        FakeMasterSettings settings = new() { TransparentProxyEnabled = true };
        FakeMasterRuntime runtime = new()
        {
            Snapshot = MasterControlRuntimeSnapshot.Unavailable with
            {
                IsAvailable = true,
                RuntimeOwnershipKnown = true,
                EffectiveOwner = MihomoCoreOwner.None,
                NetworkState = ObservedNetwork(ClashSharpMode.Disabled).NetworkState,
            },
        };
        FakeApplicationActionDispatcher actions = new()
        {
            OnDispatch = (_, value, _) =>
            {
                settings.TransparentProxyEnabled = bool.Parse(value);
                return Task.CompletedTask;
            },
        };
        MasterControlViewModel viewModel = CreateViewModel(
            settings: settings,
            runtime: runtime,
            actions: actions);
        await viewModel.LoadAsync(CancellationToken.None);
        MasterControlInfoTileViewModel tile = viewModel.InfoTiles.Single(item => item.Id == "transparent-proxy");

        Assert.True(tile.IsToggleOn);
        Assert.Equal("On", tile.Value);
        Assert.Equal("Current state: Off", tile.Detail);

        tile.TileCommand?.Execute(null);
        await Assert.IsAssignableFrom<AsyncRelayCommand>(tile.TileCommand).ExecutionTask!;

        Assert.False(settings.TransparentProxyEnabled);
        Assert.False(tile.IsToggleOn);
        Assert.Equal("Off", tile.Value);
        Assert.Equal("Current state: Off", tile.Detail);
        Assert.Equal("Off", viewModel.TransparentProxyStatusText);
    }

    /// <summary>Verifies failed tile mutations restore the applied setting and surface one tracked error.</summary>
    [Fact]
    public async Task ToggleTransparentProxyCommand_WhenDispatchFails_RestoresAppliedState()
    {
        FakeMasterSettings settings = new() { TransparentProxyEnabled = true };
        InvalidOperationException failure = new("dispatch failed");
        FakeApplicationActionDispatcher actions = new() { ExceptionToThrow = failure };
        FakeApplicationErrorSink errorSink = new();
        MasterControlViewModel viewModel = CreateViewModel(
            settings: settings,
            actions: actions,
            errorSink: errorSink);
        await viewModel.LoadAsync(CancellationToken.None);
        MasterControlInfoTileViewModel tile = viewModel.InfoTiles.Single(item => item.Id == "transparent-proxy");
        AsyncRelayCommand command = Assert.IsAssignableFrom<AsyncRelayCommand>(tile.TileCommand);

        command.Execute(null);
        await Assert.IsAssignableFrom<Task>(command.ExecutionTask);

        Assert.True(settings.TransparentProxyEnabled);
        Assert.True(tile.IsToggleOn);
        Assert.Equal("Unavailable", viewModel.TransparentProxyStatusText);
        Assert.Equal("Unexpected error", viewModel.OperationErrorText);
        Assert.True(viewModel.HasOperationError);
        ApplicationError error = Assert.Single(errorSink.Errors);
        Assert.Equal("master-transparent-proxy-setting", error.OperationName);
        Assert.Same(failure, error.Exception);
    }

    [Fact]
    public async Task ToggleTransparentProxyCommand_WhenDispatchHasStableCode_ShowsActionableDiagnostic()
    {
        FakeMasterSettings settings = new() { TransparentProxyEnabled = true };
        TestStableRuntimeDiagnosticException failure = new("geo.assets_missing");
        FakeApplicationActionDispatcher actions = new() { ExceptionToThrow = failure };
        FakeApplicationErrorSink errorSink = new();
        MasterControlViewModel viewModel = CreateViewModel(
            settings: settings,
            actions: actions,
            errorSink: errorSink);
        await viewModel.LoadAsync(CancellationToken.None);
        MasterControlInfoTileViewModel tile = viewModel.InfoTiles.Single(
            static item => item.Id == "transparent-proxy");
        AsyncRelayCommand command = Assert.IsAssignableFrom<AsyncRelayCommand>(tile.TileCommand);

        command.Execute(null);
        await Assert.IsAssignableFrom<Task>(command.ExecutionTask);

        Assert.True(settings.TransparentProxyEnabled);
        Assert.True(tile.IsToggleOn);
        Assert.Equal(
            "Geo data unavailable [geo.assets_missing]",
            viewModel.OperationErrorText);
        ApplicationError error = Assert.Single(errorSink.Errors);
        Assert.Same(failure, error.Exception);
    }

    /// <summary>Verifies functional tiles request page-level actions without directly owning dialogs.</summary>
    [Fact]
    public async Task FunctionalTileCommands_RequestPageActions()
    {
        List<MasterControlTileAction> actions = [];
        MasterControlViewModel viewModel = CreateViewModel(presentTileActionAsync: (action, _) =>
        {
            actions.Add(action);
            return Task.CompletedTask;
        });
        await viewModel.LoadAsync(CancellationToken.None);
        foreach (string id in new[] { "startup-prompt", "startup-conflicts", "latency", "export-config", "import-config", "connection-test" })
        {
            AsyncRelayCommand command = Assert.IsType<AsyncRelayCommand>(viewModel.InfoTiles.Single(tile => tile.Id == id).TileCommand);
            await command.ExecuteAsync(null);
        }

        Assert.Equal(
            [MasterControlTileAction.ShowStartupPrompt, MasterControlTileAction.CheckStartupConflicts,
                MasterControlTileAction.RunLatencyTest, MasterControlTileAction.ExportConfiguration,
                MasterControlTileAction.ImportConfiguration, MasterControlTileAction.OpenConnectionTest],
            actions);
    }

    [Fact]
    public async Task FunctionalTileCommand_TracksPresentationUntilItCompletesAndRejectsDuplicateClicks()
    {
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        MasterControlViewModel viewModel = CreateViewModel(presentTileActionAsync: (_, token) =>
        {
            calls++;
            return completion.Task.WaitAsync(token);
        });
        await viewModel.LoadAsync(CancellationToken.None);
        AsyncRelayCommand command = Assert.IsType<AsyncRelayCommand>(viewModel.InfoTiles.Single(tile => tile.Id == "latency").TileCommand);
        command.Execute(null);
        Task execution = Assert.IsAssignableFrom<Task>(command.ExecutionTask);
        Assert.True(command.IsRunning);
        Assert.False(command.CanExecute(null));
        command.Execute(null);
        Assert.Same(execution, command.ExecutionTask);
        Assert.Equal(1, calls);

        completion.SetResult();
        await execution.WaitAsync(TestTimeouts.Completion);
        Assert.False(command.IsRunning);
        Assert.True(command.CanExecute(null));
    }

    [Fact]
    public async Task InvalidateAfterAction_RefreshesImportedModeAndRuntimeWithinTheNormalThrottleWindow()
    {
        FakeMasterSettings settings = new() { CurrentMode = ClashSharpMode.Disabled };
        FakeMasterRuntime runtime = new();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        MasterControlViewModel viewModel = CreateViewModel(settings: settings, runtime: runtime, getNow: () => now);
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Equal(1, runtime.SnapshotCount);
        settings.CurrentMode = ClashSharpMode.Standby;
        runtime.Snapshot = ObservedNetwork(ClashSharpMode.Standby);

        viewModel.InvalidateAfterAction(settingsImported: true);
        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(ClashSharpMode.Standby, viewModel.SelectedMode);
        Assert.Equal(2, runtime.SnapshotCount);
        Assert.True(viewModel.IsStandbyModeSelected);
    }

    /// <summary>Creates a master control view model with fake dependencies.</summary>
    /// <param name="core">Optional fake core service.</param>
    /// <param name="proxy">Optional fake Windows proxy service.</param>
    /// <param name="settings">Optional fake settings store.</param>
    /// <param name="takeover">Optional fake takeover service.</param>
    /// <param name="log">Optional fake log service.</param>
    /// <returns>A configured master control view model.</returns>
    private static MasterControlViewModel CreateViewModel(
        FakeMasterCore? core = null,
        FakeMasterWindowsProxy? proxy = null,
        FakeMasterSettings? settings = null,
        FakeMasterTakeover? takeover = null,
        FakeMasterLog? log = null,
        FakeMasterTrayStatus? trayStatus = null,
        FakeMasterRuntime? runtime = null,
        FakeMasterHeroStatusLayoutService? heroStatusLayout = null,
        FakeMasterInfoTileLayoutService? infoTileLayout = null,
        Func<DateTimeOffset>? getNow = null,
        IMasterControlActions? actions = null,
        IApplicationErrorSink? errorSink = null,
        Func<ClashSharpMode, Task>? modeApplied = null,
        Func<MasterControlTileAction, CancellationToken, Task>? presentTileActionAsync = null,
        Func<CancellationToken, Task<RuntimeTrafficRateSnapshot>>? getRuntimeTrafficAsync = null,
        Func<string, CancellationToken, Task<WebsiteProbeResult>>? probeWebsiteAsync = null,
        Func<CancellationToken, Task<PublicIpInformation>>? probePublicIpAsync = null,
        IApplicationUpdateChecker? updateChecker = null,
        Func<Func<CancellationToken, Task>, CancellationToken, Task>? runTileOperationAsync = null,
        Action<string>? navigateToPage = null,
        IMasterControlLocalization? localization = null)
    {
        return new MasterControlViewModel(
            localization ?? new FakeMasterLocalization(),
            core ?? new FakeMasterCore(),
            proxy ?? new FakeMasterWindowsProxy(),
            settings ?? new FakeMasterSettings(),
            takeover ?? new FakeMasterTakeover(),
            log ?? new FakeMasterLog(),
            infoTileLayout ?? new FakeMasterInfoTileLayoutService(),
            heroStatusLayout ?? new FakeMasterHeroStatusLayoutService(),
            errorSink ?? new FakeApplicationErrorSink(),
            presentTileActionAsync ?? ((_, _) => Task.CompletedTask),
            runTileOperationAsync ?? ((operation, token) => operation(token)),
            trayStatus ?? new FakeMasterTrayStatus(),
            runtime ?? new FakeMasterRuntime(),
            actions: actions,
            modeApplied: modeApplied,
            getNow: getNow,
            getRuntimeTrafficAsync: getRuntimeTrafficAsync,
            probeWebsiteAsync: probeWebsiteAsync,
            probePublicIpAsync: probePublicIpAsync,
            updateChecker: updateChecker,
            navigateToPage: navigateToPage);
    }

    /// <summary>Fake localization provider for master-control tests.</summary>
    private sealed class FakeMasterLocalization : IMasterControlLocalization
    {
        /// <summary>Gets a localized string for a key.</summary>
        /// <param name="key">Localization key. Must not be null.</param>
        /// <returns>Localized test string.</returns>
        public string GetString(string key)
        {
            return key switch
            {
                "Nav.MasterControl" => "Master",
                "Master.Ip.Details.Format" => "IP: {0}\nLocation: {1}\nASN: {2}\nISP: {3}\nOrganization: {4}\nTimezone: {5}\nChecked: {6}\nSource: ipwho.is",
                "Page.MasterControl.Description" => "Description",
                "Master.StatusControl.Title" => "Status title",
                "Master.StatusControl.Description" => "Status description",
                "Master.Mode.Disabled.Title" => "Disabled",
                "Master.Mode.Disabled.Description" => "Disabled description",
                "Master.Mode.Standby.Title" => "Standby mode",
                "Master.Mode.Standby.Description" => "Standby description",
                "Master.Mode.RuleTakeover.Title" => "Rule mode",
                "Master.Mode.RuleTakeover.Description" => "Rule description",
                "Master.Mode.FullTakeover.Title" => "Full mode",
                "Master.Mode.FullTakeover.Description" => "Full description",
                "Master.Status.Core" => "Core",
                "Master.Status.SystemProxy" => "System proxy",
                "Master.Status.TransparentProxy" => "Transparent proxy",
                "Master.Status.CurrentRuntime.Format" => "Current state: {0}",
                "Master.BasicStatus.Unavailable" => "Unavailable",
                "Master.BasicStatus.Unknown" => "Unconfirmed",
                "Master.BasicStatus.Ready" => "Ready",
                "Master.BasicStatus.Active" => "Active",
                "Master.Tile.Core" => "Core",
                "Master.Tile.SystemProxy" => "System proxy",
                "Master.Tile.TransparentProxy" => "Transparent proxy",
                "Master.Tile.Latency" => "Latency",
                "Master.Tile.MihomoVersion" => "Mihomo version",
                "Master.Tile.StartupLaunch" => "Startup launch",
                "Master.Tile.ConnectionSampling" => "Connection sampling",
                "Master.Tile.BlockedUrl" => "Blocked URL",
                "Master.Tile.ActiveProfile" => "Active profile",
                "Master.Tile.Port" => "Port",
                "Master.Tile.ConnectionTest" => "Connection test",
                "Master.Tile.ConnectionTestProxyUrl1" => "Test URL 1",
                "Master.Tile.ConnectionTestProxyUrl2" => "Test URL 2",
                "Master.Tile.ConnectionTestDirectUrl" => "Direct URL",
                "Master.Tile.StartupPrompt" => "Startup prompt",
                "Master.Tile.StartupConflicts" => "Startup conflicts",
                "Master.Tile.Type.Controllable" => "Controllable",
                "Master.Tile.Type.Information" => "Information",
                "Master.Tile.Type.Action" => "Action",
                "Master.Tile.Type.Navigation" => "Navigation",
                "Master.Tile.ExportConfig" => "Export config",
                "Master.Tile.ImportConfig" => "Import config",
                "Master.Tile.AppName" => "App name",
                "Master.Tile.Visible" => "Visible",
                "Master.Tile.Edit" => "Edit tiles",
                "Master.Tile.EditTiles" => "Edit tiles",
                "Master.Hero.SetDisplay" => "Set display",
                "Master.Hero.RestoreDefault" => "Restore default",
                "Master.Hero.Slot.Row1Left" => "Row 1 left",
                "Master.Hero.Slot.Row1Right" => "Row 1 right",
                "Master.Hero.Slot.Row2Left" => "Row 2 left",
                "Master.Hero.Slot.Row2Right" => "Row 2 right",
                "Master.Hero.Slot.Row3Left" => "Row 3 left",
                "Master.Hero.Slot.Row3Right" => "Row 3 right",
                "Master.Hero.Slot.Row4Left" => "Row 4 left",
                "Master.Hero.Slot.Row4Right" => "Row 4 right",
                "Master.Hero.Item.CoreStatus" => "Core status",
                "Master.Hero.Item.SystemProxy" => "System proxy",
                "Master.Hero.Item.TransparentProxy" => "Transparent proxy",
                "Master.Hero.Item.CurrentNode" => "Current node",
                "Master.Hero.Item.Latency" => "Latency",
                "Master.Hero.Item.UploadRate" => "Upload rate",
                "Master.Hero.Item.DownloadRate" => "Download rate",
                "Master.Hero.Item.TotalTraffic" => "Total traffic",
                "Master.Hero.Item.ActiveConnections" => "Active connections",
                "Master.Hero.Item.CurrentMode" => "Current mode",
                "Master.Hero.Item.ActiveProfile" => "Current profile",
                "Master.Hero.Item.MihomoService" => "Mihomo service",
                "Master.Hero.Item.StartupLaunch" => "Startup launch",
                "Master.Hero.Item.Availability" => "Availability",
                "Master.Tile.SearchPlaceholder" => "Search tiles",
                "Master.Tile.Description.Core" => "Core status description",
                "Master.Tile.Description.SystemProxy" => "System proxy description",
                "Master.Tile.Description.TransparentProxy" => "Transparent proxy description",
                "Master.Tile.Description.Latency" => "Latency description",
                "Master.Tile.Description.MihomoVersion" => "Mihomo version description",
                "Master.Tile.Description.StartupLaunch" => "Startup launch description",
                "Master.Tile.Description.ConnectionSampling" => "Connection sampling description",
                "Master.Tile.Description.BlockedUrl" => "Blocked URL description",
                "Master.Tile.Description.ActiveProfile" => "Active profile description",
                "Master.Tile.Description.Port" => "Port description",
                "Master.Tile.Description.ConnectionTest" => "Connection test description",
                "Master.Tile.Description.ConnectionTestProxyUrl1" => "Proxy URL 1 description",
                "Master.Tile.Description.ConnectionTestProxyUrl2" => "Proxy URL 2 description",
                "Master.Tile.Description.ConnectionTestDirectUrl" => "Direct URL description",
                "Master.Tile.Description.StartupPrompt" => "Startup prompt description",
                "Master.Tile.Description.StartupConflicts" => "Startup conflicts description",
                "Master.Tile.Description.ExportConfig" => "Export config description",
                "Master.Tile.Description.ImportConfig" => "Import config description",
                "Master.Tile.Description.AppName" => "App name description",
                "Master.Tile.Description.AppVersion" => "App version description",
                "Master.Tile.Description.AppRuntime" => "App runtime description",
                "Settings.StartupGuide.ShowNow" => "Show now",
                "Settings.CheckStartupConflicts.Now" => "Check now",
                "Settings.Notification.Enabled.Title" => "Notifications enabled",
                "Settings.Notification.Enabled.Description" => "Notifications enabled description",
                "Settings.Notification.Title" => "Notifications",
                "Settings.Notification.Description" => "Notifications description",
                "Settings.Notification.Default" => "Default",
                "Settings.Notification.CriticalOnly" => "Critical only",
                "Settings.Notification.More" => "More",
                "Settings.Triggers.Enabled.Title" => "Triggers enabled",
                "Settings.Triggers.Enabled.Description" => "Triggers enabled description",
                "Settings.Triggers.Notifications.Title" => "Trigger notifications",
                "Settings.Triggers.Notifications.Description" => "Trigger notifications description",
                "Settings.Section.Triggers" => "Triggers",
                "Settings.Tray.VisibleFeatures.Title" => "Tray features",
                "Settings.Tray.VisibleFeatures.Description" => "Tray features description",
                "Settings.Tray.VisibleFeatures.Summary.Format" => "{0} features enabled",
                "Settings.Tray.MonochromeInactiveIcon.Title" => "Monochrome tray icon",
                "Settings.Tray.MonochromeInactiveIcon.Description" => "Monochrome tray icon description",
                "Settings.CloseBehavior.Title" => "Close behavior",
                "Settings.CloseBehavior.Description" => "Close behavior description",
                "Settings.CloseBehavior.ExitWithoutConfirmation" => "Exit without confirmation",
                "Settings.CloseBehavior.ConfirmExit" => "Exit with confirmation",
                "Settings.CloseBehavior.MinimizeToTray" => "Minimize",
                "Settings.StartupBehavior.Title" => "Startup behavior",
                "Settings.StartupBehavior.Description" => "Startup behavior description",
                "Settings.StartupBehavior.LastSetting" => "Last setting",
                "Settings.StartupBehavior.StartRuleProxy" => "Start proxy",
                "Settings.StartupBehavior.DisableProxy" => "Disable proxy",
                "Settings.AppTheme.Title" => "Theme",
                "Settings.AppTheme.Description" => "Theme description",
                "Settings.AppTheme.FollowSystem" => "Follow system",
                "Settings.AppTheme.Light" => "Light",
                "Settings.AppTheme.Dark" => "Dark",
                "Settings.Language.Title" => "Language",
                "Settings.Language.Description" => "Language description",
                "Settings.Language.AutoDetect" => "Auto detect",
                "Settings.AppAccentColor.Title" => "Accent color",
                "Settings.AppAccentColor.Description" => "Accent color description",
                "Settings.AppAccentColor.FollowSystem" => "Follow system",
                "Settings.AppAccentColor.Custom" => "Custom",
                "Settings.SamplingInterval.Title" => "Sampling interval",
                "Settings.SamplingInterval.Description" => "Sampling interval description",
                "Settings.RestoreProxyOnExit.Title" => "Restore proxy on exit",
                "Settings.RestoreProxyOnExit.Description" => "Restore proxy on exit description",
                "Settings.CheckStaleProxy.Title" => "Stale proxy check",
                "Settings.CheckStaleProxy.Description" => "Stale proxy check description",
                "Settings.StartupConflictCheck.Title" => "Startup conflict check",
                "Settings.StartupConflictCheck.Description" => "Startup conflict check description",
                "Settings.StartupGuide.Title" => "Startup guide",
                "Settings.StartupGuide.Description" => "Startup guide description",
                "Settings.MainlandChinaDisplay.Title" => "Mainland display",
                "Settings.MainlandChinaDisplay.Description" => "Mainland display description",
                "Settings.MainlandChinaFeature.Disabled" => "Disabled",
                "Settings.MainlandChinaFeature.FlagOnly" => "Flag only",
                "Settings.MainlandChinaFeature.FlagAndText" => "Flag and text",
                "Settings.MainlandChinaFeature.KeywordFilter" => "Keyword filter",
                "Settings.MainlandChinaFeature.All" => "All",
                "Settings.StartupRestoreFallback.Title" => "Fallback restore",
                "Settings.StartupRestoreFallback.Description" => "Fallback restore description",
                "Settings.StartupRestoreFallback.Status.Registered" => "Registered",
                "Settings.StartupRestoreFallback.Status.NotRegistered" => "Not registered",
                "Settings.TransparentProxy.Service.Title" => "Mihomo service",
                "Settings.TransparentProxy.Service.Description" => "Mihomo service description",
                "Settings.ProxyInformation.Description" => "Proxy information description",
                "Settings.ProxyInformation.CoreBinary.Missing" => "Missing",
                "Tray.Menu.Mode" => "Mode",
                "Tray.Status.Node.Format" => "Node: {0}",
                "Nav.Profiles" => "Profiles",
                "Page.Profiles.Description" => "Profiles description",
                "StartupPrompt.Check.Subscription.Title" => "Subscriptions",
                "Nav.ProxyNodes" => "Nodes",
                "Page.ProxyNodes.Description" => "Nodes description",
                "Nav.Rules" => "Rules",
                "Page.Rules.Description" => "Rules description",
                "Page.Triggers.Description" => "Triggers description",
                "Statistics.LogsShortcut.Title" => "System logs",
                "Statistics.LogsShortcut.Description" => "System logs description",
                "Nav.Connections" => "Connections",
                "Page.Connections.Description" => "Connections description",
                "Statistics.Total.Title" => "Total",
                "Page.Statistics.Description" => "Statistics description",
                "Statistics.TotalTraffic.Format" => "Upload {0} / download {1}",
                "Master.Subscription.Remaining.Format" => "Remaining: {0}",
                "Master.Subscription.Exceeded.Format" => "Quota exceeded by {0}",
                "Master.Subscription.DaysRemaining.Format" => "Days remaining: {0}",
                "Statistics.ByDate.Title" => "By date",
                "Statistics.Node.Title" => "Nodes",
                "ProfileCatalog.Status.Available" => "Available",
                "About.App.Description" => "Clash# app",
                "About.Version.Title" => "Version",
                "About.Version.Value.Format" => "Version {0}",
                "About.Runtime.Title" => "Runtime",
                "About.Runtime.Value" => ".NET 10 + WinUI 3",
                "Master.Log.ApplyModeFailed" => "Mode failed",
                "RuntimeFailure.GeoData" => "Geo data unavailable",
                "Master.Status.Seconds.Format" => "{0} s",
                "Master.Status.CurrentNodeUnavailable" => "No node",
                "Master.Status.LatencyUnavailable" => "Not tested",
                "Master.Status.Latency.Format" => "{0} ms",
                "Master.Status.StartupLaunchOn" => "On",
                "Master.Status.StartupLaunchOff" => "Off",
                "Master.Status.CoreReady.Format" => "Core ready: {0}",
                "Master.Status.CoreUnavailable" => "Core unavailable",
                "Master.Status.Running" => "Running",
                "Master.Status.NotRunning" => "Not running",
                "Master.Status.On" => "On",
                "Master.Status.Off" => "Off",
                "Master.Status.Fallback" => "Fallback",
                "Master.Status.CoreStartFailed" => "Core failed",
                "Master.Status.Unavailable" => "Unavailable",
                "Master.Status.Standby" => "Standby",
                "MihomoService.Status.Unknown" => "Unknown",
                "Application.UnexpectedError" => "Unexpected error",
                _ => key,
            };
        }
    }

    private sealed class FakeApplicationActionDispatcher : IMasterControlActions
    {
        public Exception? ExceptionToThrow { get; set; }

        public Func<ApplicationActionKind, string, CancellationToken, Task>? OnDispatch { get; set; }

        public Task DispatchAsync(
            ApplicationActionKind kind,
            string value,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ExceptionToThrow is not null)
            {
                return Task.FromException(ExceptionToThrow);
            }

            return OnDispatch?.Invoke(kind, value, cancellationToken) ?? Task.CompletedTask;
        }
    }

    private sealed class FakeApplicationErrorSink : IApplicationErrorSink
    {
        public List<ApplicationError> Errors { get; } = [];

        public Task ReportAsync(ApplicationError applicationError, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Errors.Add(applicationError);
            return Task.CompletedTask;
        }
    }

    /// <summary>Fake core service for master-control tests.</summary>
    private sealed class FakeMasterCore : IMasterControlCore
    {
        /// <summary>Gets or sets the version text returned by the fake core.</summary>
        /// <value>Version text returned by <see cref="GetVersionTextAsync"/>.</value>
        public string VersionText { get; set; } = "mihomo";

        /// <summary>Gets or sets an exception to throw during version probing.</summary>
        /// <value>Exception thrown when non-null.</value>
        public Exception? ExceptionToThrow { get; set; }

        public Func<CancellationToken, Task<string>>? GetVersionTextAsyncHandler { get; set; }

        public int VersionProbeCount { get; private set; }

        /// <summary>Gets fake core version text.</summary>
        /// <param name="cancellationToken">Cancellation token observed by the fake.</param>
        /// <returns>Configured version text.</returns>
        public Task<string> GetVersionTextAsync(CancellationToken cancellationToken)
        {
            VersionProbeCount++;
            return GetVersionTextAsyncHandler?.Invoke(cancellationToken)
                ?? (ExceptionToThrow is null
                ? Task.FromResult(VersionText)
                : Task.FromException<string>(ExceptionToThrow));
        }
    }

    /// <summary>Fake Windows proxy service for master-control tests.</summary>
    private sealed class FakeMasterWindowsProxy : IMasterControlWindowsProxy
    {
        /// <summary>Gets or sets the proxy state returned by the fake service.</summary>
        /// <value>Current fake proxy state.</value>
        public WindowsProxyState CurrentState { get; set; } = new(false, string.Empty);

        /// <summary>Gets current fake proxy state.</summary>
        /// <returns>Configured fake proxy state.</returns>
        public WindowsProxyState GetCurrentState()
        {
            return CurrentState;
        }
    }

    /// <summary>Fake settings store for master-control tests.</summary>
    private sealed class FakeMasterSettings : IMasterControlSettings
    {
        public List<IReadOnlyList<SettingValueChange>> PreferenceWrites { get; } = [];

        public Func<IReadOnlyList<SettingValueChange>, CancellationToken, Task>? ApplyChangesAsyncHandler { get; set; }

        public Task ApplyChangesAsync(IReadOnlyList<SettingValueChange> changes, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PreferenceWrites.Add(changes.ToArray());
            if (ApplyChangesAsyncHandler is not null) { return ApplyChangesAsyncHandler(changes, cancellationToken); }
            CommitPreferenceChanges(changes);
            return Task.CompletedTask;
        }

        public void CommitPreferenceChanges(IReadOnlyList<SettingValueChange> changes)
        {
            foreach (SettingValueChange change in changes)
            {
                bool value = change.Value.Get<bool>();
                switch (change.Key.Value)
                {
                    case nameof(MainlandChinaUrlBlockingEnabled): MainlandChinaUrlBlockingEnabled = value; break;
                    case nameof(RestoreProxyOnExit): RestoreProxyOnExit = value; break;
                    case nameof(CheckStaleProxyOnStartup): CheckStaleProxyOnStartup = value; break;
                    case nameof(StartupConflictCheckEnabled): StartupConflictCheckEnabled = value; break;
                    case nameof(ShowStartupGuideOnStartup): ShowStartupGuideOnStartup = value; break;
                    default: throw new ArgumentException("Unexpected preference", nameof(changes));
                }
            }
        }

        /// <summary>Gets or sets the current master mode.</summary>
        /// <value>Current fake mode.</value>
        public ClashSharpMode CurrentMode { get; set; } = ClashSharpMode.Disabled;

        /// <summary>Gets or sets whether transparent proxy is enabled.</summary>
        /// <value>True when transparent proxy is enabled.</value>
        public bool TransparentProxyEnabled { get; set; }

        public bool LaunchAtStartupEnabled { get; set; }

        public bool ConnectionSamplingEnabled { get; set; } = true;

        public bool MainlandChinaUrlBlockingEnabled { get; set; }

        public string ActiveProfileId { get; set; } = "direct";

        public int MixedPort { get; set; } = 10000;

        public string ConnectionTestProxyUrl1 { get; set; } = "https://www.google.com";

        public string ConnectionTestProxyUrl2 { get; set; } = "https://github.com";

        public string ConnectionTestDirectUrl { get; set; } = "https://www.baidu.com";

        public AppLanguage DisplayLanguage { get; set; } = AppLanguage.AutoDetect;

        public AppThemeMode AppThemeMode { get; set; } = AppThemeMode.FollowSystem;

        public int ConnectionSamplingIntervalSeconds { get; set; } = 30;

        public StartupBehaviorMode StartupBehaviorMode { get; set; } = StartupBehaviorMode.LastSetting;

        public bool TriggersEnabled { get; set; } = true;

        public bool TriggerNotificationsEnabled { get; set; } = true;

        public CloseBehaviorMode CloseBehaviorMode { get; set; } = CloseBehaviorMode.MinimizeToTray;

        public bool TrayUseMonochromeInactiveIcon { get; set; }

        public string TrayVisibleFeatureIds { get; set; } = "status,mode,pages,transparent-proxy,settings,safe-exit";

        public bool NotificationEnabled { get; set; } = true;

        public NotificationLevel NotificationLevel { get; set; } = NotificationLevel.Default;

        private bool _restoreProxyOnExit = true;

        public Exception? PreferenceWriteFailure { get; set; }

        public bool RestoreProxyOnExit
        {
            get => _restoreProxyOnExit;
            set
            {
                if (PreferenceWriteFailure is not null) { throw PreferenceWriteFailure; }
                _restoreProxyOnExit = value;
            }
        }

        public bool CheckStaleProxyOnStartup { get; set; } = true;

        public bool StartupConflictCheckEnabled { get; set; } = true;

        public bool ShowStartupGuideOnStartup { get; set; } = true;

        public MainlandChinaFeatureMode MainlandChinaFeatureMode { get; set; } = MainlandChinaFeatureMode.FlagReplacementAndTextCompletion;

        public AppAccentColorMode AppAccentColorMode { get; set; } = AppAccentColorMode.FollowSystem;

        public string AppAccentColorValue { get; set; } = "#FF0078D4";
    }

    /// <summary>Fake takeover service for master-control tests.</summary>
    private sealed class FakeMasterTakeover : IMasterControlTakeover
    {
        /// <summary>Gets or sets the result returned by the fake takeover service.</summary>
        /// <value>Configured fake takeover result.</value>
        public NetworkTakeoverResult Result { get; set; } = new(ClashSharpMode.Disabled, false, false, false, "disabled");

        public Task<NetworkTakeoverResult>? PendingResult { get; set; }

        /// <summary>Gets or sets an exception to throw when applying a mode.</summary>
        /// <value>Exception thrown when non-null.</value>
        public Exception? ExceptionToThrow { get; set; }

        /// <summary>Applies a fake master mode.</summary>
        /// <param name="mode">Mode requested by the view model.</param>
        /// <returns>Configured takeover result using the requested mode when the result has default disabled mode.</returns>
        public int ApplyCount { get; private set; }

        public Task<NetworkTakeoverResult> ApplyModeAsync(ClashSharpMode mode, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ApplyCount++;
            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            NetworkTakeoverResult result = Result.Mode == ClashSharpMode.Disabled && mode != ClashSharpMode.Disabled
                ? Result with { Mode = mode }
                : Result;
            return PendingResult ?? Task.FromResult(result);
        }
    }

    /// <summary>Fake log service for master-control tests.</summary>
    private sealed class FakeMasterLog : IMasterControlLog
    {
        /// <summary>Gets captured log entries.</summary>
        /// <value>Mutable list of captured entries.</value>
        public List<LogEntry> Entries { get; } = [];

        /// <summary>Captures one fake log entry.</summary>
        /// <param name="level">Log level. Must not be null.</param>
        /// <param name="category">Log category. Must not be null.</param>
        /// <param name="message">Log message. Must not be null.</param>
        /// <param name="detail">Optional detail text.</param>
        public void Append(string level, string category, string message, string? detail)
        {
            Entries.Add(new LogEntry(level, category, message, detail));
        }
    }

    /// <summary>Captured log entry.</summary>
    /// <param name="Level">Log level.</param>
    /// <param name="Category">Log category.</param>
    /// <param name="Message">Log message.</param>
    /// <param name="Detail">Optional detail text.</param>
    private sealed record LogEntry(string Level, string Category, string Message, string? Detail);

    /// <summary>Fake tray-status provider for master-control tests.</summary>
    private sealed class FakeMasterTrayStatus : IMasterControlTrayStatus
    {
        public TrayStatusSnapshot Snapshot { get; set; } = TrayStatusSnapshot.Unavailable;

        public Func<CancellationToken, Task<TrayStatusSnapshot>>? GetSnapshotAsyncHandler { get; set; }

        public Task<TrayStatusSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            if (GetSnapshotAsyncHandler is not null)
            {
                return GetSnapshotAsyncHandler(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Snapshot);
        }
    }

    private sealed class DashboardTrafficConnections : IRuntimeTrafficConnections
    {
        private readonly Guid _epoch = Guid.NewGuid();

        public IReadOnlyList<ActiveConnection> Connections { get; set; } = [];

        public int ReadCount { get; private set; }

        public Task<MihomoTrafficSnapshot> GetTrafficSnapshotAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ++ReadCount;
            return Task.FromResult(new MihomoTrafficSnapshot(_epoch,
                Connections.Sum(row => row.UploadBytes), Connections.Sum(row => row.DownloadBytes), Connections));
        }
    }

    private sealed class FakeMasterRuntime : IMasterControlRuntime
    {
        public MasterControlRuntimeSnapshot Snapshot { get; set; } = MasterControlRuntimeSnapshot.Unavailable;

        public Task<MasterControlRuntimeSnapshot>? SnapshotTask { get; set; }

        public Func<CancellationToken, Task<MasterControlRuntimeSnapshot>>? GetSnapshotAsyncHandler { get; set; }

        public int SnapshotCount { get; private set; }

        public Task<MasterControlRuntimeSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SnapshotCount++;
            return GetSnapshotAsyncHandler?.Invoke(cancellationToken)
                ?? SnapshotTask
                ?? Task.FromResult(Snapshot);
        }
    }

    private sealed class FakeMasterHeroStatusLayoutService : IMasterHeroStatusLayoutService
    {
        public IReadOnlyList<MasterHeroStatusItemKind> SavedLayout { get; private set; } = MasterHeroStatusLayoutService.DefaultLayout;
        public Func<CancellationToken, Task>? BeforeSaveAsync { get; set; }
        public Func<CancellationToken, Task>? AfterSaveAsync { get; set; }
        public int SaveCount { get; private set; }

        public int GetLayoutCount { get; private set; }

        public int GetDefaultLayoutCount { get; private set; }

        public int GetCandidatesCount { get; private set; }

        public IReadOnlyList<MasterHeroStatusItemKind> GetLayout()
        {
            GetLayoutCount++;
            return SavedLayout;
        }

        public IReadOnlyList<MasterHeroStatusItemKind> GetDefaultLayout()
        {
            GetDefaultLayoutCount++;
            return MasterHeroStatusLayoutService.DefaultLayout;
        }

        public IReadOnlyList<MasterHeroStatusItemKind> GetCandidates()
        {
            GetCandidatesCount++;
            return MasterHeroStatusLayoutService.Candidates;
        }

        public async Task<IReadOnlyList<MasterHeroStatusItemKind>> SaveLayoutAsync(
            IEnumerable<MasterHeroStatusItemKind> layout, CancellationToken cancellationToken)
        {
            MasterHeroStatusItemKind[] requested = layout.ToArray();
            SaveCount++;
            await (BeforeSaveAsync?.Invoke(cancellationToken) ?? Task.CompletedTask);
            cancellationToken.ThrowIfCancellationRequested();
            SavedLayout = requested;
            await (AfterSaveAsync?.Invoke(cancellationToken) ?? Task.CompletedTask);
            return SavedLayout;
        }

        public Task<IReadOnlyList<MasterHeroStatusItemKind>> ResetLayoutAsync(CancellationToken cancellationToken) =>
            SaveLayoutAsync(MasterHeroStatusLayoutService.DefaultLayout, cancellationToken);
    }

    private sealed class FakeMasterInfoTileLayoutService : IMasterInfoTileLayoutService
    {
        public IReadOnlyList<string> GetRecommendedLayout(IReadOnlyCollection<string> availableTileIds) =>
            MasterInfoTileLayoutService.DefaultLayout.Where(availableTileIds.Contains).ToArray();

        public IReadOnlyList<string> SavedLayout { get; set; } =
            MasterInfoTileLayoutService.DefaultLayout;
        public Func<CancellationToken, Task>? BeforeSaveAsync { get; set; }
        public Func<CancellationToken, Task>? AfterSaveAsync { get; set; }
        public Exception? ReadFailure { get; set; }

        public int SaveCount { get; private set; }

        public int GetLayoutCount { get; private set; }

        public IReadOnlyList<string> GetLayout(IReadOnlyCollection<string> availableTileIds)
        {
            GetLayoutCount++;
            if (ReadFailure is not null) { throw ReadFailure; }
            return SavedLayout
                .Where(availableTileIds.Contains)
                .ToArray();
        }

        public async Task<IReadOnlyList<string>> SaveLayoutAsync(
            IEnumerable<string> tileIds,
            IReadOnlyCollection<string> availableTileIds,
            CancellationToken cancellationToken)
        {
            SaveCount++;
            string[] requested = tileIds
                .Where(availableTileIds.Contains)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            await (BeforeSaveAsync?.Invoke(cancellationToken) ?? Task.CompletedTask);
            cancellationToken.ThrowIfCancellationRequested();
            SavedLayout = requested;
            await (AfterSaveAsync?.Invoke(cancellationToken) ?? Task.CompletedTask);
            return SavedLayout;
        }

        public IReadOnlyList<MasterInfoTilePresetEntry> SavedPresets { get; set; } =
            MasterInfoTilePresetList.BuiltInIds.Select(MasterInfoTilePresetEntry.BuiltIn).ToArray();

        public IReadOnlyList<MasterInfoTilePresetEntry> GetPresets() => SavedPresets;

        public Task<IReadOnlyList<MasterInfoTilePresetEntry>> SavePresetsAsync(
            IEnumerable<MasterInfoTilePresetEntry> entries,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            SavedPresets = entries.ToArray();
            return Task.FromResult(SavedPresets);
        }

        public Task<IReadOnlyList<MasterInfoTilePresetEntry>> RestoreDefaultPresetsAsync(CancellationToken cancellationToken) =>
            SavePresetsAsync(MasterInfoTilePresetList.BuiltInIds.Select(MasterInfoTilePresetEntry.BuiltIn), cancellationToken);
    }

    private sealed class TestStableRuntimeDiagnosticException(string diagnosticCode)
        : InvalidOperationException("typed runtime failure"), IStableDiagnosticCodeProvider
    {
        public string DiagnosticCode { get; } = diagnosticCode;
    }
}
