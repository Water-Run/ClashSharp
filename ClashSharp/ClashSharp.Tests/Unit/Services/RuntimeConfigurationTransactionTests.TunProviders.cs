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
