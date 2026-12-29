using System.Net;
using ClashSharp.Model;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.Services;

public sealed partial class RuntimeConfigurationTransactionTests
{
    private const string OfficeSource = """
        proxy-providers:
          Office:
            type: http
            url: https://provider.example/nodes
            interval: 3600
        proxy-groups: [{name: Main, type: select, use: [Office]}]
        rules: ['MATCH,Main']
        """;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TunProviderRefreshOnlyChangesRuntimeWhenAValidatedSnapshotChanges(bool dataGeneration)
    {
        using TempDirectory folder = new();
        var source = new ProviderHandler();
        using var http = new SubscriptionHttpTransport(source, new HttpClientHandler(), new WebProxy());
        var configuration = new CoreConfigurationService(folder.Path, new FakeSettings(), new FixedControllerCredentialProvider(),
            new EmptyMetrics(), new RecordingValidator(), static key => key, dataGeneration ? Guid.NewGuid() : null, http);
        var imported = await configuration.ImportProfileConfigurationAsync("profile-one", "Office", OfficeSource, default);
        string stored = await File.ReadAllTextAsync(imported.ConfigPath);
        var initial = await configuration.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover,
            true, 7890, new RecordingRuntime(), default);
        Assert.True(initial.IsApplied);
        var before = configuration.ObserveRuntimeConfigurationIntegrity();
        Assert.True(before.IsKnown);
        Assert.NotEqual("unknown", before.StatisticsIdentity);
        var refresh = new ProviderRefreshRuntime(new("Office", before.StatisticsIdentity));
        Task<RuntimeConfigurationTransactionResult> Apply(ProviderRefreshRuntime selected) =>
            configuration.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover, true, 7890, selected, default);

        Assert.True((await Apply(refresh)).IsApplied);
        Assert.Equal(before, configuration.ObserveRuntimeConfigurationIntegrity());
        Assert.Equal(before.StatisticsIdentity, refresh.RecheckedIdentity);
        Assert.Empty(refresh.AppliedGenerations);
        Assert.Equal(2, source.Requests);

        foreach (var rejected in new[] { new TunProviderRefresh("Office", "other-generation"),
            new TunProviderRefresh("Other", before.StatisticsIdentity) })
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(new ProviderRefreshRuntime(rejected)));
        }
        Assert.Equal(2, source.Requests);

        source.Status = HttpStatusCode.PartialContent;
        await Assert.ThrowsAsync<StableRuntimeDiagnosticException>(() => Apply(refresh));
        Assert.Equal(before, configuration.ObserveRuntimeConfigurationIntegrity());
        Assert.Empty(refresh.AppliedGenerations);

        source.Status = HttpStatusCode.OK;
        source.Port = 9081;
        Assert.True((await Apply(refresh)).IsApplied);
        var after = configuration.ObserveRuntimeConfigurationIntegrity();
        Assert.NotEqual(before.StatisticsIdentity, after.StatisticsIdentity);
        Assert.Equal(after.AppliedGeneration, Assert.Single(refresh.AppliedGenerations));
        Assert.Single(refresh.CommittedGenerations);
        string live = await File.ReadAllTextAsync(initial.Configuration.ConfigPath);
        Assert.Contains("9081", live, StringComparison.Ordinal);
        Assert.DoesNotContain("provider.example", live, StringComparison.Ordinal);
        Assert.Equal(stored, await File.ReadAllTextAsync(imported.ConfigPath));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(refresh));
        Assert.Equal(4, source.Requests);
        AssertNoRuntimeSidecars(folder.Path);
    }

    [Fact]
    public async Task ScheduledRefreshReusesVerifiedNonDueAndOneShotProvidersWithoutFetchingThemAgain()
    {
        const string profile = """
            proxy-providers:
              Fast: {type: http, url: https://provider.example/short, interval: 3600}
              Slow: {type: http, url: https://provider.example/long, interval: 86400}
              Once: {type: http, url: https://provider.example/once}
            proxy-groups: [{name: Main, type: select, use: [Fast, Slow, Once]}]
            rules: ['MATCH,Main']
            """;
        using TempDirectory folder = new();
        var handler = new ScheduledHandler();
        using var transport = new SubscriptionHttpTransport(handler, new HttpClientHandler(), new WebProxy());
        var config = new CoreConfigurationService(folder.Path, new FakeSettings(), new FixedControllerCredentialProvider(),
            new EmptyMetrics(), new RecordingValidator(), static key => key, Guid.NewGuid(), transport);
        var imported = await config.ImportProfileConfigurationAsync("profile-one", "Office", profile, default);
        Task<RuntimeConfigurationTransactionResult> Apply(ICoreConfigurationRuntime runtime) =>
            config.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover, true, 7890, runtime, default);

        var startup = await Apply(new RecordingRuntime());
        Assert.True(startup.IsApplied);
        var initial = config.ObserveRuntimeConfigurationIntegrity();
        Assert.Null(config.GetDueTunProviderRefresh(DateTimeOffset.UtcNow));
        Assert.Equal(["/short", "/long", "/once"], handler.Paths);
        DateTimeOffset tick = DateTimeOffset.UtcNow.AddMinutes(61);
        var first = Assert.IsType<TunProviderRefresh>(config.GetDueTunProviderRefresh(tick));
        Assert.Equal("Fast", first.ProviderName);
        Assert.Equal(initial.StatisticsIdentity, first.ConfigurationIdentity);

        var unchanged = new ProviderRefreshRuntime(first);
        Assert.True((await Apply(unchanged)).IsApplied);
        Assert.Empty(unchanged.CommittedGenerations);
        Assert.Equal(initial, config.ObserveRuntimeConfigurationIntegrity());
        Assert.Equal(["/short", "/long", "/once", "/short"], handler.Paths);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(new ProviderRefreshRuntime(first)));
        Assert.Equal(4, handler.Paths.Count);

        Assert.Null(config.GetDueTunProviderRefresh(tick));
        tick = tick.AddMinutes(61);
        handler.Limited = true;
        var current = Assert.IsType<TunProviderRefresh>(config.GetDueTunProviderRefresh(tick));
        var rejected = await Assert.ThrowsAsync<StableRuntimeDiagnosticException>(() => Apply(new ProviderRefreshRuntime(current)));
        Assert.Equal(RuntimeFailureDiagnostics.ProviderUpdateFailed, rejected.DiagnosticCode);
        Assert.Equal(initial, config.ObserveRuntimeConfigurationIntegrity());
        Assert.Null(config.GetDueTunProviderRefresh(tick));
        Assert.Equal(5, handler.Paths.Count);

        handler.Limited = false;
        handler.Port = 8081;
        Assert.Null(config.GetDueTunProviderRefresh(tick.AddMinutes(119)));
        var later = Assert.IsType<TunProviderRefresh>(config.GetDueTunProviderRefresh(tick.AddHours(2)));
        Assert.True((await Apply(new ProviderRefreshRuntime(later))).IsApplied);
        Assert.Equal(["/short", "/long", "/once", "/short", "/short", "/short"], handler.Paths);
        var next = config.ObserveRuntimeConfigurationIntegrity();
        Assert.NotEqual(initial.StatisticsIdentity, next.StatisticsIdentity);
        string live = await File.ReadAllTextAsync(startup.Configuration.ConfigPath);
        Assert.Contains("8081", live, StringComparison.Ordinal);
        Assert.Contains("8082", live, StringComparison.Ordinal);
        Assert.Contains("8083", live, StringComparison.Ordinal);

        var manual = new ProviderRefreshRuntime(new("Slow", next.StatisticsIdentity));
        Assert.True((await Apply(manual)).IsApplied);
        Assert.Equal("/long", handler.Paths[6]);
        Assert.Equal(7, handler.Paths.Count);
        Assert.Empty(manual.AppliedGenerations);

        var stale = Assert.IsType<TunProviderRefresh>(config.GetDueTunProviderRefresh(tick.AddDays(2)));
        await File.AppendAllTextAsync(imported.ConfigPath, "\n# edited while the page was open");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Apply(new ProviderRefreshRuntime(stale)));
        Assert.Equal(7, handler.Paths.Count);
        Assert.Equal(next, config.ObserveRuntimeConfigurationIntegrity());
    }

    [Fact]
    public async Task PostRestartCoreConfigurationService_HydratesTunProviderScheduleForAutomaticAndManualRefresh()
    {
        using TempDirectory folder = new();
        Guid dataGenerationId = Guid.NewGuid();
        var source = new ProviderHandler();
        using var http = new SubscriptionHttpTransport(source, new HttpClientHandler(), new WebProxy());
        var firstSession = new CoreConfigurationService(folder.Path, new FakeSettings(), new FixedControllerCredentialProvider(),
            new EmptyMetrics(), new RecordingValidator(), static key => key, dataGenerationId, http);
        await firstSession.ImportProfileConfigurationAsync("profile-one", "Office", OfficeSource, default);
        var startup = await firstSession.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover,
            true, 7890, new RecordingRuntime(), default);
        Assert.True(startup.IsApplied);
        var baseline = firstSession.ObserveRuntimeConfigurationIntegrity();

        // Simulate a cold process restart with a fresh CoreConfigurationService instance over the converged TUN state.
        var restarted = new CoreConfigurationService(folder.Path, new FakeSettings(), new FixedControllerCredentialProvider(),
            new EmptyMetrics(), new RecordingValidator(), static key => key, dataGenerationId, http);
        DateTimeOffset later = DateTimeOffset.UtcNow.AddHours(2);
        TunProviderRefresh due = Assert.IsType<TunProviderRefresh>(restarted.GetDueTunProviderRefresh(later));
        Assert.Equal("Office", due.ProviderName);
        Assert.Equal(baseline.StatisticsIdentity, due.ConfigurationIdentity);

        source.Port = 9095;
        var autoRefresh = new ProviderRefreshRuntime(due);
        var autoResult = await restarted.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover,
            true, 7890, autoRefresh, default);
        Assert.True(autoResult.IsApplied);
        Assert.Contains("9095", await File.ReadAllTextAsync(autoResult.Configuration.ConfigPath), StringComparison.Ordinal);

        // Fresh instance again, verifying manual refresh also hydrates without calling GetDueTunProviderRefresh first.
        var thirdSession = new CoreConfigurationService(folder.Path, new FakeSettings(), new FixedControllerCredentialProvider(),
            new EmptyMetrics(), new RecordingValidator(), static key => key, dataGenerationId, http);
        var afterAuto = thirdSession.ObserveRuntimeConfigurationIntegrity();
        source.Port = 9096;
        var manual = new ProviderRefreshRuntime(new("Office", afterAuto.StatisticsIdentity));
        var manualResult = await thirdSession.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover,
            true, 7890, manual, default);
        Assert.True(manualResult.IsApplied);
        Assert.Contains("9096", await File.ReadAllTextAsync(manualResult.Configuration.ConfigPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TunProviderSnapshot_ExpandsMergeKeysAndRejectsHiddenUnsafeProxyFields()
    {
        using TempDirectory folder = new();
        var handler = new PayloadSwitchHandler
        {
            Payload = """
                defaults: &base
                  type: http
                  server: 127.0.0.1
                proxies:
                  - <<: *base
                    name: MergedNode
                    port: 8123
                """,
        };
        using var http = new SubscriptionHttpTransport(handler, new HttpClientHandler(), new WebProxy());
        var config = new CoreConfigurationService(folder.Path, new FakeSettings(), new FixedControllerCredentialProvider(),
            new EmptyMetrics(), new RecordingValidator(), static key => key, Guid.NewGuid(), http);
        await config.ImportProfileConfigurationAsync("profile-one", "Office", OfficeSource, default);

        var applied = await config.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover,
            true, 7890, new RecordingRuntime(), default);
        Assert.True(applied.IsApplied);
        string live = await File.ReadAllTextAsync(applied.Configuration.ConfigPath);
        Assert.Contains("MergedNode", live, StringComparison.Ordinal);
        Assert.Contains("8123", live, StringComparison.Ordinal);

        handler.Payload = """
            hidden: &evil
              type: ssh
              private-key: C:/Users/attacker/id_ed25519
            proxies:
              - <<: *evil
                name: EvilNode
                server: 127.0.0.1
                port: 22
            """;
        var identity = config.ObserveRuntimeConfigurationIntegrity().StatisticsIdentity;
        var refresh = new ProviderRefreshRuntime(new("Office", identity));
        var failure = await Assert.ThrowsAsync<StableRuntimeDiagnosticException>(() =>
            config.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover, true, 7890, refresh, default));
        Assert.Equal(RuntimeFailureDiagnostics.TunPolicyUnsupported, failure.DiagnosticCode);
    }

    [Fact]
    public async Task ScheduledMultiProviderRefresh_IsolatesOneFailingProviderWithBackoffAndClockRollbackGuard()
    {
        const string profile = """
            proxy-providers:
              Alpha: {type: http, url: https://provider.example/alpha, Interval: 3600}
              Beta: {type: http, url: https://provider.example/beta, Interval: 3600}
            proxy-groups: [{name: Main, type: select, use: [Alpha, Beta]}]
            rules: ['MATCH,Main']
            """;
        using TempDirectory folder = new();
        var handler = new MultiProviderHandler();
        using var http = new SubscriptionHttpTransport(handler, new HttpClientHandler(), new WebProxy());
        var config = new CoreConfigurationService(folder.Path, new FakeSettings(), new FixedControllerCredentialProvider(),
            new EmptyMetrics(), new RecordingValidator(), static key => key, Guid.NewGuid(), http);
        await config.ImportProfileConfigurationAsync("profile-one", "Dual", profile, default);
        var startup = await config.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover,
            true, 7890, new RecordingRuntime(), default);
        Assert.True(startup.IsApplied);

        // Small NTP rollback does not prematurely trigger refresh; large RTC rollback recovers instead of freezing.
        Assert.Null(config.GetDueTunProviderRefresh(DateTimeOffset.UtcNow.AddMinutes(-30)));
        Assert.NotNull(config.GetDueTunProviderRefresh(DateTimeOffset.UtcNow.AddHours(-3)));

        // Both Alpha and Beta become due; Alpha fails (500) while Beta publishes a new port.
        handler.FailAlpha = true;
        handler.BetaPort = 9202;
        DateTimeOffset dueTime = DateTimeOffset.UtcNow.AddMinutes(61);
        TunProviderRefresh due = Assert.IsType<TunProviderRefresh>(config.GetDueTunProviderRefresh(dueTime));
        var partialRefresh = new ProviderRefreshRuntime(due);
        var applied = await config.ApplyRuntimeConfigurationAsync("profile-one", ClashSharpMode.RuleTakeover,
            true, 7890, partialRefresh, default);
        Assert.True(applied.IsApplied);
        string live = await File.ReadAllTextAsync(applied.Configuration.ConfigPath);
        Assert.Contains("9101", live, StringComparison.Ordinal); // Alpha's verified prior snapshot retained.
        Assert.Contains("9202", live, StringComparison.Ordinal); // Beta updated without being blocked by Alpha.

        // Alpha is locally backed off (at least 15 minutes), so neither provider is immediately due again.
        Assert.Null(config.GetDueTunProviderRefresh(dueTime.AddMinutes(5)));
    }

    private sealed class PayloadSwitchHandler : HttpMessageHandler
    {
        internal string Payload { get; set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Payload) });
    }

    private sealed class MultiProviderHandler : HttpMessageHandler
    {
        internal bool FailAlpha { get; set; }
        internal int AlphaPort { get; set; } = 9101;
        internal int BetaPort { get; set; } = 9201;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            if (path == "/alpha" && FailAlpha)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }
            int port = path == "/alpha" ? AlphaPort : BetaPort;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(FormattableString.Invariant(
                    $"proxies: [{{name: Node-{port}, type: http, server: 127.0.0.1, port: {port}}}]")),
            });
        }
    }

    private sealed class ScheduledHandler : HttpMessageHandler
    {
        internal bool Limited { get; set; }
        internal int Port { get; set; } = 8080;
        internal List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            if (Limited)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
                {
                    Headers = { RetryAfter = new(TimeSpan.FromHours(2)) },
                });
            }
            int port = path switch { "/long" => 8082, "/once" => 8083, _ => Port };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(FormattableString.Invariant(
                    $"proxies: [{{name: Exit-{port}, type: http, server: 127.0.0.1, port: {port}}}]")),
            });
        }
    }

    private sealed class ProviderRefreshRuntime(TunProviderRefresh request) : RecordingRuntime, IObservedProfileRefresh
    {
        public TunProviderRefresh? ProviderRefresh => request;
        internal string? RecheckedIdentity { get; private set; }

        public Task VerifyUnchangedAsync(Func<RuntimeConfigurationIntegrityObservation> readIntegrity, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RecheckedIdentity = readIntegrity().StatisticsIdentity;
            return Task.CompletedTask;
        }
    }

    private sealed class ProviderHandler : HttpMessageHandler
    {
        internal int Requests { get; private set; }
        internal int Port { get; set; } = 9080;
        internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Assert.Equal("https://provider.example/nodes", request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(Status)
            {
                Content = new StringContent(FormattableString.Invariant(
                    $"proxies: [{{name: Exit, type: http, server: 127.0.0.1, port: {Port}}}]")),
            });
        }
    }
}
