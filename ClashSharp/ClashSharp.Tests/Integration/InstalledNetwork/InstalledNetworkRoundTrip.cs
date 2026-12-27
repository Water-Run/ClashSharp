using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using ClashSharp.ApplicationModel.Security;
using ClashSharp.Distribution;
using ClashSharp.Hosting.Settings;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Tests.Unit.AppServices;
using Xunit.Abstractions;

namespace ClashSharp.Tests.Integration;

/// <summary>Exercises actual WinINet writes, a Job-owned core and the installed LocalSystem service in a disposable guest.</summary>
public sealed class InstalledNetworkRoundTrip(ITestOutputHelper output)
{
    [Fact]
    public async Task SubscriptionRefreshAndOwnerTransferPreserveNetworkState()
    {
        Assert.Equal("WDAGUtilityAccount", Environment.UserName);
        Assert.Equal(@"C:\Users\WDAGUtilityAccount", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ignoreCase: true);
        string family = Environment.GetEnvironmentVariable("CLASHSHARP_SANDBOX_FAMILY") ?? string.Empty;
        Assert.Equal(AppDistribution.IsStorePreview
            ? "WaterRun.ClashSharp.StorePreview_p0ne6qnv360kj"
            : "67dc1dc3-13fd-46c5-84f4-2932d94b566f_n1h4vndby9va0", family);
        Assert.Equal(AppDistribution.IsStorePreview, AppDistribution.IsStore);
        string state = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", family, "LocalState", "Data", "v1");
        string pointer = Path.Combine(state, "current-generation.json");
        byte[] initialPointer = await File.ReadAllBytesAsync(pointer);
        Guid generation = Guid.NewGuid();
        string data = Path.Combine(state, "generations", generation.ToString("N"));
        Assert.False(Directory.Exists(data));
        var proxy = WindowsProxyService.Instance;
        var initial = proxy.ObserveOwnership();
        Assert.True(initial.HasReleasedOwnership);
        Assert.False(proxy.GetCurrentState().IsEnabled);
        using CancellationTokenSource lifetime = new(TimeSpan.FromMinutes(4));
        var token = lifetime.Token;
        var service = MihomoServiceManager.Instance;
        var idle = await service.GetStatusAsync(token);
        Assert.True(idle.HasReleasedChildOwnership);
        Assert.Equal(!AppDistribution.IsStorePreview, idle.IsScmRunning);
        if (AppDistribution.IsStorePreview)
        {
            Assert.False(idle.IsInstalled);
            Assert.Equal(MihomoServiceIpcEndpoint.StoreEditionCode, MihomoServiceIpcEndpoint.LoadForCurrentUser().ProvisioningFailureCode);
        }
        Assert.Empty(Process.GetProcessesByName("mihomo"));
        int adapters = ActiveInterfaces;
        var core = MihomoCoreService.Instance;
        var settings = new Settings();
        var binder = new MihomoAppControllerTransport(new MihomoCoreAppProcessIdentitySource(core), WindowsTcpOwnerVerifier.Instance);
        using HttpClient control = new(MihomoControllerClient.CreateLocalHttpMessageHandler(binder)) { Timeout = TimeSpan.FromSeconds(6) };
        var controller = new MihomoControllerClient(control, new Uri("http://127.0.0.1:9090/"), settings.GetSecret,
            () => core.IsRunning, new MihomoControllerServiceBroker(service), binder);
        string directory = Path.Combine(data, "mihomo");
        Directory.CreateDirectory(directory);
        var provider = new TestProviderHandler();
        using var providerHttp = new SubscriptionHttpTransport(provider, new HttpClientHandler(), new WebProxy());
        CoreConfigurationService configuration = new(directory, settings, settings, new CoreConfigurationProfileMetricsAdapter(),
            new CoreConfigurationValidator(), static key => key, dataGenerationId: generation, providerTransport: providerHttp);
        var admission = UncoordinatedProfileCatalogMutationCoordinator.Instance;
        var store = new ProxySelectionStore(Path.Combine(directory, "proxy-selections.json"));
        var choices = new ProxySelectionService(store, controller.GetProxyGroupsAsync, controller.SelectProxyAsync,
            configuration.ObserveRuntimeConfigurationIntegrity, admission,
            () => File.ReadAllText(configuration.GetState().ConfigPath), controller.ClearFixedProxyAsync);
        NetworkTakeoverService runtime = new(new NetworkTakeoverCoreConfigurationAdapter(configuration),
            new NetworkTakeoverCoreAdapter(core), new NetworkTakeoverWindowsProxyAdapter(proxy),
            new NetworkTakeoverMihomoServiceAdapter(service), new NetworkTakeoverProxyRecoveryAdapter(new()),
            new NetworkTakeoverReadinessAdapter(controller), static key => key, choices);
        await using var catalog = ProfileCatalogServiceFactory.CreateForDirectory(data, settings,
            new ProfileCatalogCoreConfigurationAdapter(configuration), new ProfileCatalogRuntimeAdapter(configuration, runtime, proxy),
            settings, static key => key, admission);
        await using var source = new LoopbackHttpServer((context, _) => Reply.TextAsync(context, 204, string.Empty));
        await using var first = SandboxExit.Start("qa-exit-A", source.Port);
        await using var second = SandboxExit.Start("qa-exit-B", source.Port);
        void Respond(string variant) => source.Handler = (context, _) =>
            SubscriptionAsync(context, variant, first.Port, second.Port, source.Url("/health"));
        Respond("normal");
        var link = await catalog.AddSubscriptionLinkAsync(string.Empty, source.Url("/subscription"), token);
        var imported = await catalog.ImportSubscriptionLinkAsync(link, token);
        string id = imported.ProfileId;
        var saved = Assert.Single(catalog.GetSubscriptionLinks());
        Assert.Equal("QA-Network", saved.Name);
        Assert.Equal(3, saved.UpdateIntervalHours);
        Assert.Equal(104857600, saved.Usage!.TotalBytes);
        output.WriteLine("Subscription negotiated and verified by the bundled core.");

        Task ApplyAsync(ClashSharpMode mode, bool tun) => runtime.ApplyNetworkSettingsConfigurationAsync(configuration,
            new NetworkSettingsConfiguration(mode, id, tun, settings.MixedPort), token);
        async Task CheckPinsAsync()
        {
            async Task<MihomoProxyGroup> ReadAsync() => (await controller.GetProxyGroupsAsync(token)).Single(r => r.Name == "Fast");
            var automatic = await ReadAsync();
            Assert.True(automatic.SupportsPinning);
            await choices.SelectAsync("Fast", automatic.CurrentSelection, token);
            Assert.Equal(automatic.CurrentSelection, (await ReadAsync()).FixedSelection);
            await choices.ClearFixedAsync("Fast", token);
            Assert.Equal(string.Empty, (await ReadAsync()).FixedSelection);
            Assert.DoesNotContain("Fast", store.Read(id).Keys);
        }

        try
        {
            await ApplyAsync(ClashSharpMode.RuleTakeover, false);
            int pid = core.CaptureAppProcessIdentity()!.Value.RootProcessId;
            Assert.True(proxy.ObserveOwnership().MatchesOwnedProxy("127.0.0.1:18800"));
            Assert.Equal("qa-exit-A", await SendAsync(false, token));
            await choices.SelectAsync("Main", "Exit B", token);
            Assert.Equal("qa-exit-B", await SendAsync(false, token));
            await CheckPinsAsync();
            var baseline = configuration.ObserveRuntimeConfigurationIntegrity();
            await VerifyHeldTunnelAsync(() => catalog.ImportSubscriptionLinkAsync(saved, token), token);
            Assert.Equal(pid, core.CaptureAppProcessIdentity()!.Value.RootProcessId);
            Assert.Equal(baseline, configuration.ObserveRuntimeConfigurationIntegrity());
            output.WriteLine("Unchanged subscription kept an established CONNECT tunnel and its process.");
            foreach (string variant in new[] { "lost", "partial", "rate" })
            {
                Respond(variant);
                var error = await Record.ExceptionAsync(async () => { await catalog.ImportSubscriptionLinkAsync(saved, token); });
                if (variant == "lost") { Assert.IsType<SubscriptionRouteLossException>(error); }
                else if (variant == "partial") { Assert.IsType<InvalidDataException>(error); }
                else
                {
                    Assert.Equal(HttpStatusCode.TooManyRequests, Assert.IsAssignableFrom<HttpRequestException>(error).StatusCode);
                    Assert.Empty(catalog.GetDueSubscriptionLinks(DateTimeOffset.Now.AddHours(1)));
                }
                Assert.Equal(baseline, configuration.ObserveRuntimeConfigurationIntegrity());
                Assert.Equal(pid, core.CaptureAppProcessIdentity()!.Value.RootProcessId);
                Assert.Single(catalog.GetProfileHistory(id));
                Assert.Equal("qa-exit-B", await SendAsync(false, token));
                output.WriteLine("Rejected {0} response and preserved exit B.", variant);
            }

            if (AppDistribution.IsStorePreview)
            {
                Respond("changed");
                await catalog.ImportSubscriptionLinkAsync(saved, token);
                Assert.True(core.IsRunning);
                Assert.NotEqual(baseline, configuration.ObserveRuntimeConfigurationIntegrity());
                Assert.Equal("qa-exit-B", await SendAsync(false, token));
                Assert.True(proxy.ObserveOwnership().MatchesOwnedProxy("127.0.0.1:18800"));
                Assert.False((await service.GetStatusAsync(token)).IsInstalled);
                output.WriteLine("Store edition updated a real app-owned route without contacting the installed service.");
            }
            else
            {
                Respond("normal");
                await ApplyAsync(ClashSharpMode.RuleTakeover, true);
                var tun = await service.GetStatusAsync(token);
                Assert.True(tun.IsReady);
                Assert.Equal(generation, tun.ActiveDataGenerationId);
                Assert.False(core.IsRunning);
                Assert.True(proxy.ObserveOwnership().HasReleasedOwnership);
                Assert.True(ActiveInterfaces > adapters);
                await CheckPinsAsync();
                Assert.Equal("qa-exit-B", await SendAsync(true, token));
                await choices.SelectAsync("Main", "Exit A", token);
                Assert.Equal("qa-exit-A", await SendAsync(true, token));
                await catalog.ImportSubscriptionLinkAsync(saved, token);
                Assert.Equal(tun.ChildProcessId, (await service.GetStatusAsync(token)).ChildProcessId);
                output.WriteLine("TUN served B then A with HTTP proxy disabled and retained its child on refresh.");
                await VerifyChildRecoveryAsync(service, tun, generation, token);

                Respond("changed");
                await catalog.ImportSubscriptionLinkAsync(saved, token);
                var updated = await service.GetStatusAsync(token);
                Assert.True(updated.IsReady && updated.ActiveGeneration > tun.ActiveGeneration);
                Assert.Equal("qa-exit-B", await SendAsync(true, token));
                await VerifyProviderRefreshAsync(catalog, configuration, runtime, service, provider, first.Port, second.Port, token);
            }
            Assert.Equal(2, catalog.GetProfileHistory(id).Count);
            await ApplyAsync(ClashSharpMode.FullTakeover, false);
            Assert.True(core.IsRunning && (await service.GetStatusAsync(token)).HasReleasedChildOwnership);
            Assert.Equal("qa-exit-B", await SendAsync(false, token));
            await ApplyAsync(ClashSharpMode.Disabled, false);
            Assert.False(core.IsRunning);
            Assert.True((await service.GetStatusAsync(token)).HasReleasedChildOwnership);
            Assert.Equal(initial, proxy.ObserveOwnership());
        }
        finally
        {
            // Cleanup has an independent lifetime. Stop only this probe's app core or exact service generation.
            try { proxy.DisableProxy(); }
            finally
            {
                core.Stop();
                var last = await service.GetStatusAsync(CancellationToken.None);
                if (last.ActiveDataGenerationId == generation) { await service.StopAsync(CancellationToken.None); }
            }
        }

        Assert.Equal(initialPointer, await File.ReadAllBytesAsync(pointer, token));
        Assert.Empty(Process.GetProcessesByName("mihomo"));
        for (int wait = 0; wait < 50 && ActiveInterfaces != adapters; wait++) { await Task.Delay(100, token); }
        Assert.Equal(adapters, ActiveInterfaces);
        output.WriteLine("Restored proxy, interfaces and original package data pointer.");
    }

    private async Task VerifyProviderRefreshAsync(IProfileCatalog catalog, CoreConfigurationService configuration,
        NetworkTakeoverService runtime, MihomoServiceManager service, TestProviderHandler provider, int first, int second,
        CancellationToken token)
    {
        const string id = "local-provider-qa";
        const string profile = """
            proxy-providers:
              Remote: {type: http, url: https://provider.example/qa, interval: 600}
            proxy-groups:
              - {name: Choose, type: select, use: [Remote]}
            rules:
              - IP-CIDR,127.0.0.0/8,DIRECT,no-resolve
              - MATCH,Choose
            """;
        provider.Port = first;
        await configuration.ImportProfileConfigurationAsync(id, "Test provider", profile, token);
        await runtime.ApplyNetworkSettingsConfigurationAsync(configuration,
            new NetworkSettingsConfiguration(ClashSharpMode.RuleTakeover, id, true, 18800), token);
        var current = configuration.ObserveRuntimeConfigurationIntegrity();
        var active = await service.GetStatusAsync(token);
        Assert.True(active.IsReady && current.IsKnown);
        Assert.Equal("qa-exit-A", await SendAsync(true, token));
        var selected = new TunProviderRefresh("Remote", current.StatisticsIdentity);
        Assert.True(await catalog.RefreshTunProvidersAsync(selected, token));
        Assert.Equal(active.ChildProcessId, (await service.GetStatusAsync(token)).ChildProcessId);
        provider.Partial = true;
        await Assert.ThrowsAsync<StableRuntimeDiagnosticException>(() => catalog.RefreshTunProvidersAsync(selected, token));
        Assert.Equal(current, configuration.ObserveRuntimeConfigurationIntegrity());
        Assert.Equal("qa-exit-A", await SendAsync(true, token));

        provider.Partial = false;
        provider.Port = second;
        var due = Assert.IsType<TunProviderRefresh>(configuration.GetDueTunProviderRefresh(DateTimeOffset.UtcNow.AddMinutes(15)));
        Assert.True(await catalog.RefreshTunProvidersAsync(due, token));
        Assert.Equal("qa-exit-B", await SendAsync(true, token));
        Assert.False(await catalog.RefreshTunProvidersAsync(selected, token));
        Assert.Equal(4, provider.Requests);
        Assert.DoesNotContain("provider.example", await File.ReadAllTextAsync(configuration.GetState().ConfigPath, token), StringComparison.Ordinal);
        output.WriteLine("TUN kept exit A on identical and partial provider responses, then selected B on a scheduled snapshot refresh.");
    }

    private sealed class TestProviderHandler : HttpMessageHandler
    {
        internal int Port { get; set; }
        internal bool Partial { get; set; }
        internal int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.Equal("https://provider.example/qa", request.RequestUri!.AbsoluteUri);
            Requests++;
            return Task.FromResult(new HttpResponseMessage(Partial ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new StringContent(FormattableString.Invariant(
                    $"proxies: [{{name: Selected, type: http, server: 127.0.0.1, port: {Port}}}]")),
            });
        }
    }

    private static int ActiveInterfaces =>
        NetworkInterface.GetAllNetworkInterfaces().Count(i => i.OperationalStatus == OperationalStatus.Up);

    private static async Task<string> SendAsync(bool transparent, CancellationToken token)
    {
        using var http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = !transparent,
            Proxy = transparent ? null : new WebProxy("http://127.0.0.1:18800", false),
        })
        { Timeout = TimeSpan.FromSeconds(8) };
        return await http.GetStringAsync("http://192.0.2.60/qa-exit", token);
    }

    private static async Task VerifyHeldTunnelAsync(Func<Task> refresh, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, 18800, limit.Token);
        using var stream = tcp.GetStream();
        await stream.WriteAsync("CONNECT 192.0.2.60:80 HTTP/1.1\r\nHost: 192.0.2.60:80\r\n\r\n"u8.ToArray(), limit.Token);
        using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
        Assert.Contains("200", await reader.ReadLineAsync(limit.Token), StringComparison.Ordinal);
        while (!string.IsNullOrEmpty(await reader.ReadLineAsync(limit.Token))) { }
        await refresh();
        await stream.WriteAsync("GET /qa-exit HTTP/1.1\r\nHost: 192.0.2.60\r\nConnection: close\r\n\r\n"u8.ToArray(), limit.Token);
        Assert.Contains("qa-exit-B", await reader.ReadToEndAsync(limit.Token), StringComparison.Ordinal);
    }

    private async Task VerifyChildRecoveryAsync(MihomoServiceManager service, MihomoServiceStatus owner, Guid generation,
        CancellationToken token)
    {
        Assert.Equal(generation, owner.ActiveDataGenerationId);
        using (var child = Process.GetProcessById(owner.ChildProcessId!.Value))
        {
            Assert.Equal("mihomo", child.ProcessName, ignoreCase: true);
            Assert.Equal(0, child.SessionId);
            Assert.False(child.HasExited);
            var current = await service.GetStatusAsync(token);
            Assert.True(current.IsReady && current.ActiveDataGenerationId == generation
                && current.ChildProcessId == child.Id && current.ServiceSessionId == owner.ServiceSessionId
                && current.ActiveGeneration == owner.ActiveGeneration && current.ActiveConfigurationHash == owner.ActiveConfigurationHash);
            child.Kill();
            await child.WaitForExitAsync(token);
        }
        var watch = Stopwatch.StartNew();
        var recovered = await service.GetStatusAsync(token);
        while (watch.Elapsed < TimeSpan.FromSeconds(50) && (!recovered.IsReady || recovered.ChildProcessId == owner.ChildProcessId))
        {
            await Task.Delay(300, token);
            recovered = await service.GetStatusAsync(token);
        }
        Assert.True(recovered.IsReady);
        Assert.NotEqual(owner.ChildProcessId, recovered.ChildProcessId);
        Assert.Equal(generation, recovered.ActiveDataGenerationId);
        Assert.Equal(owner.ServiceSessionId, recovered.ServiceSessionId);
        Assert.Equal(owner.ActiveGeneration, recovered.ActiveGeneration);
        Assert.Equal(owner.ActiveConfigurationHash, recovered.ActiveConfigurationHash);
        Assert.Equal("qa-exit-A", await SendAsync(true, token));
        output.WriteLine("Service child recovered in {0} ms with the same session, configuration and exit A.", watch.ElapsedMilliseconds);
    }

    private static Task SubscriptionAsync(HttpListenerContext context, string variant, int a, int b, string health)
    {
        if (context.Request.Url?.AbsolutePath == "/health") { return Reply.TextAsync(context, 204, string.Empty); }
        if (variant == "rate") { return Reply.TextAsync(context, 429, "wait", headers: [("Retry-After", "7200")]); }
        string fallback = variant == "lost" ? "DIRECT" : "Main";
        int first = variant == "changed" ? b : a;
        string profile = FormattableString.Invariant($$"""
            proxies:
              - {name: Exit A, type: http, server: 127.0.0.1, port: {{first}}}
              - {name: Exit B, type: http, server: 127.0.0.1, port: {{b}}}
            proxy-groups:
              - {name: Main, type: select, proxies: [Exit A, Exit B, Fast, DIRECT], default-selected: Exit A}
              - {name: Fast, type: url-test, url: '{{health}}', interval: 3600, proxies: [Exit A, Exit B]}
            rules:
              - IP-CIDR,127.0.0.0/8,DIRECT,no-resolve
              - DOMAIN,one.invalid,Exit A
              - MATCH,{{fallback}}
            """);
        return Reply.TextAsync(context, variant == "partial" ? 206 : 200, profile, headers:
            [("Profile-Title", "QA-Network"), ("X-Amz-Meta-Subscription-Userinfo", "upload=1048576; download=5242880; total=104857600; expire=0"),
             ("Profile-Update-Interval", "3")]);
    }

    private sealed class Settings : ICoreConfigurationSettings, IProfileCatalogSettings, IControllerCredentialProvider, IProfileCatalogLog
    {
        private readonly string _key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        public string GetSecret() => _key;
        public bool TransparentProxyEnabled => false;
        public int MixedPort => 18800;
        public string ActiveProfileId { get; private set; } = ProfileCatalogIds.BuiltInDirect;
        public Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ActiveProfileId = profileId;
            return Task.CompletedTask;
        }

        public void AppendLog(string level, string category, string message, string? detail) { }
    }
}
