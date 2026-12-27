using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

/// <summary>Unit tests for rules, statistics, and about page view models.</summary>
public sealed partial class DisplayPageViewModelTests
{
    [Fact]
    public async Task RemainingPages_RulesReplacementClearsOldRowsWhenTheNewReadFails()
    {
        MutableRuleCatalog catalog = new();
        TestApplicationErrorSink errors = new();
        RulesViewModel viewModel = new(new FakeDisplayLocalization(), catalog, errors, new ModelDisplayMapper(text => text));
        await viewModel.LoadAsync(CancellationToken.None);
        Assert.Single(viewModel.Rules);
        catalog.Read = () => throw new IOException("replacement unavailable");

        await viewModel.ReloadForDataChangeAsync(CancellationToken.None);

        Assert.Empty(viewModel.Rules);
        Assert.Single(errors.Errors);
    }

    [Fact]
    public async Task RemainingPages_RulesDiscardAReadFromThePreviousDirectory()
    {
        using ManualResetEventSlim release = new();
        TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MutableRuleCatalog catalog = new()
        {
            Read = () =>
        {
            entered.SetResult();
            if (!release.Wait(TimeSpan.FromSeconds(5))) { throw new TimeoutException(); }
            return [new("old", "DOMAIN", "old.example", "PROXY", 1)];
        }
        };
        RulesViewModel viewModel = new(new FakeDisplayLocalization(), catalog, new TestApplicationErrorSink(), new ModelDisplayMapper(text => text));
        Task old = viewModel.LoadAsync(CancellationToken.None);
        try
        {
            await entered.Task.WaitAsync(TestTimeouts.Completion);
            catalog.Read = () => [new("new", "DOMAIN", "new.example", "DIRECT", 0)];
            await viewModel.ReloadForDataChangeAsync(CancellationToken.None);
        }
        finally { release.Set(); }
        await old;
        Assert.Equal("new.example", Assert.Single(viewModel.Rules).Model.Payload);
    }

    private sealed class MutableRuleCatalog : IRuleCatalog
    {
        public Func<IReadOnlyList<RulePreview>> Read { get; set; } = () => [new("old", "DOMAIN", "old.example", "PROXY", 1)];
        public IReadOnlyList<RulePreview> GetRules() => Read();
    }

    /// <summary>Verifies rules view model loads labels and rule rows.</summary>
    [Fact]
    public async Task RulesViewModel_LoadAsync_LoadsRulesAfterPureConstruction()
    {
        FakeDisplayLocalization localization = new();
        FakeRuleCatalog rules = new();

        RulesViewModel viewModel = new(
            localization,
            rules,
            new TestApplicationErrorSink(),
            new ModelDisplayMapper(static text => $"display:{text}"));

        Assert.Equal("Rules", viewModel.PageTitleText);
        Assert.Equal("Rules description", viewModel.DescriptionText);
        Assert.Empty(viewModel.Rules);
        Assert.Equal(0, rules.GetRulesCallCount);

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal(rules.Rules, viewModel.Rules.Select(static row => row.Model));
        Assert.Equal("display:provider", viewModel.Rules[0].ProviderNameDisplay);
        Assert.Equal("display:example.com", viewModel.Rules[0].PayloadDisplay);
        Assert.Equal(1, rules.GetRulesCallCount);
    }

    [Fact]
    public async Task RulesViewModel_LoadAsync_WhenReadFails_ReportsStableError()
    {
        TestApplicationErrorSink errorSink = new();
        RulesViewModel viewModel = new(
            new FakeDisplayLocalization(),
            new ThrowingRuleCatalog(),
            errorSink,
            new ModelDisplayMapper(static text => text));

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Empty(viewModel.Rules);
        ApplicationError error = Assert.Single(errorSink.Errors);
        Assert.Equal("rules-load", error.OperationName);
        Assert.IsType<InvalidOperationException>(error.Exception);
    }

    /// <summary>Verifies statistics view model formats summary and loads row collections.</summary>
    [Fact]
    public async Task StatisticsViewModel_LoadAsync_LoadsSummaryAfterPureConstruction()
    {
        using TestCultureScope culture = TestCultureScope.UsEnglish();
        FakeDisplayLocalization localization = new();
        FakeStatisticsStore statistics = new();
        FakeStatisticsProfiles profiles = new();

        StatisticsViewModel viewModel = new(
            localization,
            statistics,
            profiles,
            () => { },
            new TestApplicationErrorSink(),
            new ModelDisplayMapper(static text => $"display:{text}"));

        Assert.Equal(0, statistics.SummaryReadCount);
        Assert.Empty(viewModel.ProfileTrafficRows);

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("1.0 KB / 2.0 KB", viewModel.TotalTrafficText);
        Assert.Equal("3 connections", viewModel.ConnectionCountText);
        Assert.Equal("1 profiles", viewModel.ProfileStatisticText);
        Assert.Equal("5 snapshots", viewModel.SnapshotStatisticText);
        Assert.Equal("2 nodes / 4 health", viewModel.NodeStatisticText);
        Assert.Equal("6 rules", viewModel.RuleStatisticText);
        Assert.Equal("display:Active profile", viewModel.ProfileTrafficRows.Single().Label);
        Assert.Equal(statistics.DailyRows, viewModel.DailyTrafficRows.Select(static row => row.Model));
        Assert.Equal(statistics.NodeRows, viewModel.NodeTrafficRows.Select(static row => row.Model));
        Assert.Equal("display:Node", Assert.Single(viewModel.NodeTrafficRows).Label);
        Assert.Equal(1, statistics.SummaryReadCount);
    }

    /// <summary>Verifies statistics view model invokes the supplied logs navigation action.</summary>
    [Fact]
    public void StatisticsViewModel_OpenLogsCommand_InvokesNavigation()
    {
        bool navigated = false;
        StatisticsViewModel viewModel = new(
            new FakeDisplayLocalization(),
            new FakeStatisticsStore(),
            new FakeStatisticsProfiles(),
            () => navigated = true,
            new TestApplicationErrorSink(),
            new ModelDisplayMapper(static text => text));

        viewModel.OpenLogsCommand.Execute(null);

        Assert.True(navigated);
    }

    [Fact]
    public async Task AboutCoreProbeFailuresBecomeAnUnavailableStatus()
    {
        foreach (Exception failure in new Exception[] { new IOException(), new UnauthorizedAccessException(), new System.ComponentModel.Win32Exception(), new TimeoutException() })
        {
            var sink = new TestApplicationErrorSink();
            AboutViewModel model = new(new FakeDisplayLocalization(), new FakeAboutCore { Failure = failure },
                new FakeApplicationUpdateChecker(), new FakeUriLauncher(), sink);
            await model.LoadAsync(default);
            Assert.Equal("Unavailable", model.MihomoStatusText);
            Assert.Empty(sink.Errors);
        }
    }

    /// <summary>Verifies about view model loads text and mihomo status.</summary>
    [Fact]
    public async Task AboutViewModel_LoadAsync_WhenCoreAvailable_FormatsVersionStatus()
    {
        FakeAboutCore core = new() { VersionText = "Mihomo Meta v1.19.11 windows amd64 with go1.24.4" };
        AboutViewModel viewModel = new(
            new FakeDisplayLocalization(),
            core,
            new FakeApplicationUpdateChecker(),
            new FakeUriLauncher(),
            new TestApplicationErrorSink());

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("About", viewModel.PageTitleText);
        Assert.Equal("Version 1.0.0.0", viewModel.VersionSummaryText);
        Assert.Equal("Built with .NET 10 and WinUI 3", viewModel.RuntimeValueText);
        Assert.Equal("mihomo available: v1.19.11", viewModel.MihomoStatusText);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10000)]
    [InlineData(65535)]
    public void AboutViewModel_ConfiguredEndpointIsAvailableBeforeNetworkChecks(int port)
    {
        AboutViewModel viewModel = new(new FakeDisplayLocalization(), new FakeAboutCore(),
            new FakeApplicationUpdateChecker(), new FakeUriLauncher(), new TestApplicationErrorSink());
        Assert.Empty(viewModel.ProxyEntryText);
        viewModel.SetProxyPort(port);
        Assert.Equal($"Configured proxy: 127.0.0.1:{port}", viewModel.ProxyEntryText);
        viewModel.RefreshLocalization();
        Assert.Equal($"Configured proxy: 127.0.0.1:{port}", viewModel.ProxyEntryText);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65536)]
    public void AboutViewModel_RejectsInvalidProxyPort(int port)
    {
        AboutViewModel viewModel = new(new FakeDisplayLocalization(), new FakeAboutCore(),
            new FakeApplicationUpdateChecker(), new FakeUriLauncher(), new TestApplicationErrorSink());
        Assert.Throws<ArgumentOutOfRangeException>(() => viewModel.SetProxyPort(port));
    }

    /// <summary>Verifies core version output is reduced to the stable semantic version token when possible.</summary>
    [Theory]
    [InlineData("Mihomo Meta v1.19.11 windows amd64 with go1.24.4", "v1.19.11")]
    [InlineData("mihomo 1.18.10", "1.18.10")]
    [InlineData("custom core build", "custom core build")]
    public void CoreVersionDisplayFormatter_Format_ExtractsStableVersionText(string rawText, string expectedText)
    {
        string formattedText = CoreVersionDisplayFormatter.Format(rawText);

        Assert.Equal(expectedText, formattedText);
    }

    /// <summary>Verifies about view model launch commands call the URL launcher.</summary>
    [Fact]
    public async Task AboutViewModel_LinkCommands_LaunchExpectedUris()
    {
        FakeUriLauncher launcher = new();
        AboutViewModel viewModel = new(
            new FakeDisplayLocalization(),
            new FakeAboutCore(),
            new FakeApplicationUpdateChecker(),
            launcher,
            new TestApplicationErrorSink());

        await viewModel.OpenGitHubCommand.ExecuteAsync(null);
        await viewModel.OpenLicenseCommand.ExecuteAsync(null);
        await viewModel.OpenMihomoCommand.ExecuteAsync(null);
        await viewModel.OpenReleasesCommand.ExecuteAsync(null);

        Assert.Contains("https://github.com/Water-Run/ClashSharp", launcher.LaunchedUris.Select(uri => uri.ToString()));
        Assert.Contains("https://github.com/Water-Run/ClashSharp/blob/main/LICENSE", launcher.LaunchedUris.Select(uri => uri.ToString()));
        Assert.Contains("https://github.com/MetaCubeX/mihomo", launcher.LaunchedUris.Select(uri => uri.ToString()));
        if (Distribution.AppDistribution.IsStore)
        {
            Uri? listing = Distribution.AppDistribution.StoreIdentity?.Listing;
            Assert.Equal(listing is not null, viewModel.HasUpdateDestination);
            Assert.Equal(listing is not null, viewModel.OpenReleasesCommand.CanExecute(null));
            Assert.DoesNotContain(launcher.LaunchedUris, uri => uri.AbsolutePath.EndsWith("/releases/latest", StringComparison.Ordinal));
            if (listing is not null) { Assert.Contains(listing, launcher.LaunchedUris); }
        }
        else
        {
            Assert.True(viewModel.HasUpdateDestination);
            Assert.Contains("https://github.com/Water-Run/ClashSharp/releases/latest", launcher.LaunchedUris.Select(uri => uri.ToString()));
        }
    }

    [Fact]
    public async Task AboutStoreChannelShowsTheLocalPreviewWithoutClaimingAnUpdate()
    {
        var checker = new Service.StoreManagedUpdateChecker("1.0.0");
        var viewModel = new AboutViewModel(new FakeDisplayLocalization(), new FakeAboutCore(),
            checker, new FakeUriLauncher(), new TestApplicationErrorSink());
        await viewModel.LoadAsync(default);
        Assert.Equal(Distribution.AppDistribution.IsStorePreview ? "Local Store preview" : "Managed by Store", viewModel.UpdateStatusText);
        if (Distribution.AppDistribution.IsStorePreview)
        {
            Assert.False(viewModel.HasUpdateDestination);
            Assert.Equal("No public listing", viewModel.UpdateDescriptionText);
        }
    }

    /// <summary>Verifies the about page displays a newer stable release without consuming a remote URL.</summary>
    [Fact]
    public async Task AboutViewModel_LoadAsync_WhenUpdateExists_DisplaysLatestVersion()
    {
        FakeApplicationUpdateChecker updateChecker = new()
        {
            Result = ApplicationUpdateCheckResult.UpdateAvailable("1.2.3"),
        };
        AboutViewModel viewModel = new(
            new FakeDisplayLocalization(),
            new FakeAboutCore(),
            updateChecker,
            new FakeUriLauncher(),
            new TestApplicationErrorSink());

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("A new version is available: 1.2.3", viewModel.UpdateStatusText);
        Assert.Equal(1, updateChecker.CallCount);
    }

    /// <summary>Verifies release-service failures remain a quiet about-page status.</summary>
    [Fact]
    public async Task AboutViewModel_LoadAsync_WhenUpdateCheckFails_DegradesWithoutReportingApplicationError()
    {
        TestApplicationErrorSink errorSink = new();
        AboutViewModel viewModel = new(
            new FakeDisplayLocalization(),
            new FakeAboutCore(),
            new ThrowingApplicationUpdateChecker(),
            new FakeUriLauncher(),
            errorSink);

        await viewModel.LoadAsync(CancellationToken.None);

        Assert.Equal("Unavailable", viewModel.UpdateStatusText);
        Assert.Empty(errorSink.Errors);
    }

    /// <summary>Fake localization provider shared by display page tests.</summary>
    private sealed class FakeDisplayLocalization : IDisplayPageLocalization
    {
        /// <summary>Gets a localized string for a key.</summary>
        /// <param name="key">Localization key. Must not be null.</param>
        /// <returns>Localized test string.</returns>
        public string GetString(string key)
        {
            return key switch
            {
                "Nav.Rules" => "Rules",
                "Page.Rules.Description" => "Rules description",
                "Nav.Statistics" => "Statistics",
                "Page.Statistics.Description" => "Statistics description",
                "Statistics.Total.Title" => "Total",
                "Statistics.Profile.Title" => "Profiles",
                "Statistics.Node.Title" => "Nodes",
                "Statistics.ByProfile.Title" => "By profile",
                "Statistics.ByDate.Title" => "By date",
                "Statistics.ByNode.Title" => "By node",
                "Statistics.LogsShortcut.Title" => "Logs",
                "Statistics.LogsShortcut.Description" => "Open logs",
                "Statistics.OpenLogs" => "Open",
                "Statistics.TotalTraffic.Format" => "{0} / {1}",
                "Statistics.ConnectionCount.Format" => "{0} connections",
                "Statistics.ProfileCount.Format" => "{0} profiles",
                "Statistics.SnapshotCount.Format" => "{0} snapshots",
                "Statistics.NodeCount.Format" => "{0} nodes / {1} health",
                "Statistics.RuleCount.Format" => "{0} rules",
                "Nav.About" => "About",
                "Page.About.Description" => "About description",
                "About.App.Description" => "App description",
                "About.Author.Title" => "Author",
                "Settings.ProxyInformation.LocalEntry.Format" => "Configured proxy: 127.0.0.1:{0}",
                "About.Author.Value" => "WaterRun",
                "About.OpenSource.Title" => "Open source",
                "About.OpenSource.Description" => "AGPL",
                "About.GitHub.Title" => "GitHub",
                "About.GitHub.Description" => "Project",
                "About.OpenGitHub" => "Open GitHub",
                "About.Update.Title" => "Software update",
                "About.Update.Description" => "Installer-owned update",
                "About.Update.Checking" => "Checking",
                "About.Update.PreviewStatus" => "Local Store preview",
                "About.Update.PreviewDescription" => "No public listing",
                "About.Update.StoreManaged" => "Managed by Store",
                "About.Update.Available.Format" => "A new version is available: {0}",
                "About.Update.Current" => "Current",
                "About.Update.Unavailable" => "Unavailable",
                "About.Update.OpenReleases" => "View releases",
                "About.Mihomo.Title" => "mihomo",
                "About.Mihomo.Description" => "Core",
                "About.OpenMihomo" => "Open mihomo",
                "About.Version.Title" => "Version",
                "About.Version.Value.Format" => "Version {0}",
                "About.Runtime.Title" => "Runtime",
                "About.Runtime.Value" => "Built with .NET 10 and WinUI 3",
                "About.License.Title" => "License",
                "About.Mihomo.Loading" => "Loading",
                "About.Mihomo.Available.Format" => "mihomo available: {0}",
                "About.Mihomo.Unavailable" => "Unavailable",
                _ => key,
            };
        }
    }

    /// <summary>Fake rule catalog for rules tests.</summary>
    private sealed class FakeRuleCatalog : IRuleCatalog
    {
        public int GetRulesCallCount { get; private set; }

        /// <summary>Gets fake rule rows.</summary>
        /// <value>Current fake rule rows.</value>
        public IReadOnlyList<RulePreview> Rules { get; } =
        [
            new("provider", "DOMAIN", "example.com", "PROXY", 1),
        ];

        /// <summary>Gets fake rule rows.</summary>
        /// <returns>Configured rule rows.</returns>
        public IReadOnlyList<RulePreview> GetRules()
        {
            GetRulesCallCount++;
            return Rules;
        }
    }

    private sealed class ThrowingRuleCatalog : IRuleCatalog
    {
        public IReadOnlyList<RulePreview> GetRules()
        {
            throw new InvalidOperationException("Synthetic rule read failure.");
        }
    }

    /// <summary>Fake statistics store for statistics tests.</summary>
    private sealed class FakeStatisticsStore : IStatisticsStore
    {
        public IReadOnlyDictionary<string, long> GetRuleHitCounts() => new Dictionary<string, long>();
        public int SummaryReadCount { get; private set; }

        /// <summary>Gets fake daily traffic rows.</summary>
        /// <value>Configured daily rows.</value>
        public IReadOnlyList<TrafficStatisticRow> DailyRows { get; } =
        [
            new("2026-06-17", 1, 2, 3, DateTimeOffset.UnixEpoch),
        ];

        /// <summary>Gets fake node traffic rows.</summary>
        /// <value>Configured node rows.</value>
        public IReadOnlyList<TrafficStatisticRow> NodeRows { get; } =
        [
            new("Node", 4, 5, 0, DateTimeOffset.UnixEpoch),
        ];

        /// <summary>Gets fake statistics summary.</summary>
        /// <returns>Configured statistics summary.</returns>
        public StatisticsSummary GetTrafficStatisticsSummary()
        {
            SummaryReadCount++;
            return new StatisticsSummary(1024, 2048, 3, 5, 1, 2, 4, 6);
        }

        /// <summary>Gets fake profile traffic rows.</summary>
        /// <param name="limit">Maximum row count.</param>
        /// <returns>Configured profile row.</returns>
        public IReadOnlyList<TrafficStatisticRow> GetProfileTrafficRows(int limit)
        {
            return [new("profile-1", 10, 20, 1, DateTimeOffset.UnixEpoch)];
        }

        /// <summary>Gets fake daily traffic rows.</summary>
        /// <param name="limit">Maximum row count.</param>
        /// <returns>Configured daily rows.</returns>
        public IReadOnlyList<TrafficStatisticRow> GetDailyTrafficRows(int limit)
        {
            return DailyRows;
        }

        /// <summary>Gets fake node traffic rows.</summary>
        /// <param name="limit">Maximum row count.</param>
        /// <returns>Configured node rows.</returns>
        public IReadOnlyList<TrafficStatisticRow> GetNodeTrafficRows(int limit)
        {
            return NodeRows;
        }
    }

    /// <summary>Fake profile catalog for statistics tests.</summary>
    private sealed class FakeStatisticsProfiles : IStatisticsProfiles
    {
        /// <summary>Gets profile display names keyed by identifier.</summary>
        /// <returns>Configured profile display names.</returns>
        public IReadOnlyDictionary<string, string> GetProfileDisplayNamesById()
        {
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["profile-1"] = "Active profile",
            };
        }
    }

    /// <summary>Fake about core for about tests.</summary>
    private sealed class FakeAboutCore : IAboutCore
    {
        public int CallCount { get; private set; }
        /// <summary>Gets or sets fake version text.</summary>
        /// <value>Configured version text.</value>
        public string VersionText { get; set; } = "mihomo";
        public Exception? Failure { get; init; }

        /// <summary>Gets fake version text.</summary>
        /// <param name="cancellationToken">Cancellation token observed by the fake.</param>
        /// <returns>Configured version text.</returns>
        public Task<string> GetVersionTextAsync(CancellationToken cancellationToken)
        {
            CallCount++;
            return Failure is null ? Task.FromResult(VersionText) : Task.FromException<string>(Failure);
        }
    }

    /// <summary>Fake read-only application update checker.</summary>
    private sealed class FakeApplicationUpdateChecker : IApplicationUpdateChecker
    {
        public string CurrentVersion { get; set; } = "1.0.0.0";

        public ApplicationUpdateCheckResult Result { get; set; } =
            ApplicationUpdateCheckResult.Current();

        public int CallCount { get; private set; }

        public Task<ApplicationUpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(Result);
        }
    }

    private sealed class ThrowingApplicationUpdateChecker : IApplicationUpdateChecker
    {
        public string CurrentVersion => "1.0.0.0";

        public Task<ApplicationUpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
        {
            throw new HttpRequestException("Synthetic GitHub outage.");
        }
    }

    /// <summary>Fake URI launcher for about tests.</summary>
    private sealed class FakeUriLauncher : IUriLauncher
    {
        /// <summary>Gets launched URIs.</summary>
        /// <value>Mutable list of launched URIs.</value>
        public List<Uri> LaunchedUris { get; } = [];

        /// <summary>Captures one launched URI.</summary>
        /// <param name="uri">URI to launch. Must not be null.</param>
        /// <param name="cancellationToken">Cancellation token accepted for command shape.</param>
        /// <returns>A completed task after capture.</returns>
        public Task LaunchAsync(Uri uri, CancellationToken cancellationToken)
        {
            LaunchedUris.Add(uri);
            return Task.CompletedTask;
        }
    }
}
