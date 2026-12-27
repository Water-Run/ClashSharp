extern alias ClashSharpUi;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Tests.Unit.AppServices;
using ClashSharp.Tests.Unit.Services;
using ProductBuilder = ClashSharpUi::ClashSharp.Service.MihomoRuntimeConfigurationBuilder;

namespace ClashSharp.Tests.Integration;

/// <summary>Crosses real proxy recovery, native validation, profile files and catalog restart boundaries.</summary>
public sealed class SubscriptionNativeImportTests
{
    private static readonly string[] OperatorNames =
        ["CLOUDFLARE", "FACEBOOK", "FASTLY", "GOOGLE", "NETFLIX", "TELEGRAM", "TWITTER"];

    private const string Profile = "proxies:\n  - name: Import smoke node\n    type: direct\nproxy-groups:\n  - name: Import smoke group\n    type: select\n    proxies: [Import smoke node]\nrules:\n  - MATCH,Import smoke group\n";

    [Fact]
    public async Task ImportedProfileStartsAnIsolatedCoreAndServesNodesSelectionsAndActualProxyTraffic()
    {
        using ScratchDirectory scratch = new("native-profile-runtime");
        string packageRoot = Path.GetDirectoryName(typeof(ProductBuilder).Assembly.Location)!;
        string binary = Path.Combine(packageRoot, "Binaries", "mihomo.exe");
        // Windows has separate TCP and UDP exclusion ranges. Keep all three bindings
        // reserved through native validation, and release them just before starting the core.
        using MixedPortReservation mixedReservation = ReserveMixedPort();
        using TcpListener controllerReservation = new(IPAddress.Loopback, 0);
        controllerReservation.Start();
        int mixedPort = mixedReservation.Port;
        int controllerPort = ((IPEndPoint)controllerReservation.LocalEndpoint).Port;
        const string secret = "1234567890abcdef1234567890abcdef1234567890abcdef1234567890abcdef";
        await using LoopbackHttpServer health = new((context, _) =>
        {
            context.Response.StatusCode = 204;
            context.Response.Close();
            return Task.CompletedTask;
        });
        string profile = Profile.Replace("rules:", $$"""
              - { name: Fast, type: url-test, proxies: [Import smoke node, DIRECT], url: '{{health.Url()}}', interval: 3600 }
              - { name: Backup, type: fallback, proxies: [Import smoke node, DIRECT], url: '{{health.Url()}}', interval: 3600 }
            rules:
            """, StringComparison.Ordinal);
        string candidate = MihomoRuntimeConfigurationBuilder.OverrideRuntimeKeys(profile, mixedPort, ClashSharpMode.RuleTakeover, false, secret);
        // Keep the production overlay, isolating only its fixed controller port from the user's live clients.
        candidate = candidate.Replace("127.0.0.1:9090", $"127.0.0.1:{controllerPort}", StringComparison.Ordinal);
        string config = scratch.Combine("config.yaml");
        await File.WriteAllTextAsync(config, candidate);
        await new CoreConfigurationValidator(binary, Path.Combine(packageRoot, "Binaries", "GeoData"))
            .ValidateRuntimeAsync(scratch.Path, config, CancellationToken.None);
        ProcessStartInfo start = new(binary)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = scratch.Path,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in new[] { "-d", scratch.Path, "-f", config }) { start.ArgumentList.Add(argument); }
        mixedReservation.Dispose();
        controllerReservation.Stop();
        using Process process = Process.Start(start)!;
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(20));
        using HttpClient controller = new(new HttpClientHandler { UseProxy = false }) { BaseAddress = new($"http://127.0.0.1:{controllerPort}/") };
        controller.DefaultRequestHeaders.Authorization = new("Bearer", secret);
        try
        {
            while (true)
            {
                deadline.Token.ThrowIfCancellationRequested();
                Assert.False(process.HasExited, "The real core exited before both of its listeners were ready.");
                // The version API can answer before the mixed proxy starts accepting
                // requests. Do not send the controller token to an unrelated listener.
                if (!WindowsTcpOwnerVerifier.Instance.IsLoopbackListenerOwnedBy(controllerPort, process.Id)
                    || !WindowsTcpOwnerVerifier.Instance.IsLoopbackListenerOwnedBy(mixedPort, process.Id))
                {
                    await Task.Delay(50, deadline.Token);
                    continue;
                }
                try { using HttpResponseMessage ready = await controller.GetAsync("version", deadline.Token); ready.EnsureSuccessStatusCode(); break; }
                catch (HttpRequestException) { await Task.Delay(50, deadline.Token); }
            }
            using JsonDocument nodes = JsonDocument.Parse(await controller.GetStringAsync("proxies", deadline.Token));
            Assert.True(nodes.RootElement.GetProperty("proxies").TryGetProperty("Import smoke node", out _));
            Assert.Equal("Import smoke node", nodes.RootElement.GetProperty("proxies").GetProperty("Import smoke group").GetProperty("now").GetString());
            using StringContent selection = new("{\"name\":\"Import smoke node\"}", Encoding.UTF8, "application/json");
            using HttpResponseMessage selected = await controller.PutAsync("proxies/Import%20smoke%20group", selection, deadline.Token);
            selected.EnsureSuccessStatusCode();
            var client = new MihomoControllerClient(controller, controller.BaseAddress, secret);
            var store = new ProxySelectionStore(scratch.Combine("choices.json"));
            var plan = new RuntimeConfigurationActivationPlan(ClashSharpMode.RuleTakeover, false, mixedPort, "native");
            var choices = new ProxySelectionService(store, client.GetProxyGroupsAsync, client.SelectProxyAsync,
                () => new(true, plan), UncoordinatedProfileCatalogMutationCoordinator.Instance,
                clearFixed: client.ClearFixedProxyAsync);
            foreach (string name in new[] { "Fast", "Backup" })
            {
                async Task<MihomoProxyGroup> ReadGroupAsync() =>
                    (await client.GetProxyGroupsAsync(deadline.Token)).Single(group => group.Name == name);
                Assert.Equal(string.Empty, (await ReadGroupAsync()).FixedSelection);
                await choices.SelectAsync(name, "DIRECT", deadline.Token);
                Assert.Equal("DIRECT", (await ReadGroupAsync()).FixedSelection);
                Assert.Equal("DIRECT", store.Read("native")[name]);
                await choices.ClearFixedAsync(name, deadline.Token);
                Assert.Equal(string.Empty, (await ReadGroupAsync()).FixedSelection);
                Assert.Empty(store.Read("native"));
            }
            await using LoopbackHttpServer target = new(async (context, token) =>
            {
                byte[] payload = "clashsharp-native-import-ok"u8.ToArray();
                context.Response.ContentLength64 = payload.Length;
                await context.Response.OutputStream.WriteAsync(payload, token);
                context.Response.Close();
            });
            using HttpClient throughCore = new(new HttpClientHandler { Proxy = new WebProxy($"http://127.0.0.1:{mixedPort}", false) });
            Assert.Equal("clashsharp-native-import-ok", await throughCore.GetStringAsync(target.Url(), deadline.Token));
            Assert.Single(target.Requests);
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); }
            Assert.True(process.WaitForExit(5000), "The owned native validation core must exit before scratch cleanup.");
            await Task.WhenAll(stdout, stderr);
        }
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task BundledGeoDataSupportsCountryPrivateDomainAndAsnRulesOffline(string mode)
    {
        using ScratchDirectory scratch = new("native-geodata");
        string bin = Path.Combine(AppContext.BaseDirectory, "Binaries");
        string path = scratch.Combine("config.yaml");
        string operatorRules = mode == "true"
            ? string.Join("\n", OperatorNames.Select(name => $"  - GEOIP,{name},DIRECT"))
            : string.Empty;
        await File.WriteAllTextAsync(path, $$"""
            geodata-mode: {{mode}}
            geo-auto-update: false
            rules:
              - GEOSITE,cn,DIRECT
              - GEOSITE,geolocation-!cn,DIRECT
              - GEOSITE,category-ads-all,REJECT
              - GEOSITE,google,DIRECT
              - GEOIP,CN,DIRECT
              - GEOIP,PRIVATE,DIRECT
              - GEOIP,US,DIRECT
              - IP-ASN,15169,DIRECT
            {{operatorRules}}
              - MATCH,DIRECT
            """);
        await new CoreConfigurationValidator(Path.Combine(bin, "mihomo.exe"), Path.Combine(bin, "GeoData"))
            .ValidateRuntimeAsync(scratch.Path, path, CancellationToken.None);
        foreach (string asset in new[] { "Country.mmdb", "ASN.mmdb", "GeoIP.dat", "GeoSite.dat" })
        {
            Assert.Equal(new FileInfo(Path.Combine(bin, "GeoData", asset)).Length, new FileInfo(scratch.Combine(asset)).Length);
        }
    }

    [Fact]
    public async Task NestedLocalBundle_RequiresEachSelectionEvenWhenTheReferencedFilesExist()
    {
        using ScratchDirectory scratch = new("nested-import");
        string bin = Path.Combine(AppContext.BaseDirectory, "Binaries");
        var configuration = new CoreConfigurationService(scratch.Combine("mihomo"), new Settings(),
            new FixedControllerCredentialProvider(), new Metrics(),
            new CoreConfigurationValidator(Path.Combine(bin, "mihomo.exe"), Path.Combine(bin, "GeoData")), static key => key);
        Directory.CreateDirectory(scratch.Combine("nodes"));
        Directory.CreateDirectory(scratch.Combine("rules"));
        string main = scratch.Combine("team.yaml");
        string nodes = Path.Combine(scratch.Path, "nodes", "office.yaml");
        string rules = Path.Combine(scratch.Path, "rules", "work.yml");
        string other = scratch.Combine("other.yml");
        await File.WriteAllTextAsync(main, """
            proxy-providers:
              office: {type: file, path: ./nodes/office.yaml}
            rule-providers:
              work: {type: file, behavior: domain, path: ./rules/work.yml}
            proxy-groups:
              - {name: Main, type: select, use: [office]}
            rules:
              - RULE-SET,work,Main
              - MATCH,DIRECT
            """);
        await File.WriteAllTextAsync(nodes, """
            proxies:
              - {name: Office, type: http, server: 127.0.0.1, port: 33333}
            """);
        await File.WriteAllTextAsync(rules, "payload: [office.example]\n");
        await File.WriteAllTextAsync(other, "payload: [unrelated.example]\n");
        await using var catalog = new ProfileCatalogService(scratch.Combine("catalog.json"), scratch.Combine("history"),
            new CatalogSettingsFake(), new NativeCore(configuration), new CatalogRuntimeFake(new CatalogSourceStore()),
            new CatalogLogFake(), static key => key, UncoordinatedProfileCatalogMutationCoordinator.Instance);
        // A BOM counts against the aggregate raw input budget, even if the decoded documents fit.
        string bounded = scratch.Combine("bounded.yml");
        int allowance = 4 * 1024 * 1024 - checked((int)new FileInfo(main).Length);
        await File.WriteAllTextAsync(bounded, "#" + new string(' ', allowance - 1), new UTF8Encoding(true));
        await Assert.ThrowsAsync<InvalidDataException>(() => catalog.ImportLocalBundleAsync([main, bounded], default));
        var first = await Assert.ThrowsAsync<ProfileDependencyException>(() => catalog.ImportLocalProfileAsync(main, default));
        Assert.True(first.CanAddFiles);
        var second = await Assert.ThrowsAsync<ProfileDependencyException>(() => catalog.ImportLocalBundleAsync([main, nodes], default));
        Assert.True(second.CanAddFiles);
        var invalid = await Assert.ThrowsAsync<ProfileDependencyException>(() => catalog.ImportLocalBundleAsync([main, nodes, other], default));
        Assert.False(invalid.CanAddFiles);
        ProfileImportResult result = await catalog.ImportLocalBundleAsync([main, nodes, rules], default);
        string stored = await File.ReadAllTextAsync(result.ConfigPath);
        Assert.Contains("office.example", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("office.yaml", stored, StringComparison.Ordinal);
        Assert.DoesNotContain("work.yml", stored, StringComparison.Ordinal);
        File.Delete(rules);
        File.Delete(nodes);
        Assert.Equal(1, (await configuration.ValidateImportedProfileAsync(result.ProfileId, default)).NodeCount);
        Assert.Single(catalog.GetProfileHistory(result.ProfileId));
    }

    [Fact]
    public async Task LocalBundle_RequiresExplicitFilesAndKeepsInlineMembersAcrossRestart()
    {
        using ScratchDirectory scratch = new("bundle-import");
        string bin = Path.Combine(AppContext.BaseDirectory, "Binaries");
        var configuration = new CoreConfigurationService(scratch.Combine("mihomo"), new Settings(),
            new FixedControllerCredentialProvider(), new Metrics(),
            new CoreConfigurationValidator(Path.Combine(bin, "mihomo.exe"), Path.Combine(bin, "GeoData")), static key => key);
        var file = scratch.Combine("team.yaml");
        var nodes = scratch.Combine("nodes.yaml");
        await File.WriteAllTextAsync(file, """
            proxy-providers:
              office: {Type: File, Path: ./nodes.yaml}
            proxy-groups:
              - {name: Main, type: select, use: [office]}
            rules:
              - MATCH,Main
            """);
        await File.WriteAllTextAsync(nodes, """
            proxies:
              - {name: Node A, type: http, server: 127.0.0.1, port: 11111}
              - {name: Node B, type: http, server: 127.0.0.1, port: 22222}
            """);
        ProfileCatalogService Open() => new(scratch.Combine("catalog.json"), scratch.Combine("history"),
            new CatalogSettingsFake(), new NativeCore(configuration), new CatalogRuntimeFake(new CatalogSourceStore()),
            new CatalogLogFake(), static key => key, UncoordinatedProfileCatalogMutationCoordinator.Instance);
        ProfileImportResult result;
        await using (var catalog = Open())
        {
            await Assert.ThrowsAsync<ProfileDependencyException>(() => catalog.ImportLocalProfileAsync(file, default));
            result = await catalog.ImportLocalBundleAsync([nodes, file], default);
            Assert.Equal(2, result.NodeCount);
            Assert.Equal("team", result.ProfileName);
            Assert.DoesNotContain("nodes.yaml", await File.ReadAllTextAsync(result.ConfigPath), StringComparison.Ordinal);
        }
        File.Delete(nodes);
        await using var reopened = Open();
        Assert.Equal(2, Assert.Single(reopened.GetProfileHistory(result.ProfileId)).NodeCount);
        Assert.Equal(2, (await configuration.ValidateImportedProfileAsync(result.ProfileId, default)).NodeCount);
    }

    private static MixedPortReservation ReserveMixedPort()
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return new MixedPortReservation(0); }
            catch (SocketException failure) when (attempt < 32
                && failure.SocketErrorCode is SocketError.AccessDenied or SocketError.AddressAlreadyInUse)
            {
                // Only the ephemeral port allocation is retried, never the actual proxy request.
            }
        }
    }

    [Fact]
    public async Task RefusedProxyImportsARealNativeValidatedProfileAndFailedUpdatesPreserveItAcrossRestart()
    {
        using ScratchDirectory scratch = new("native-subscription");
        string packageRoot = Path.GetDirectoryName(typeof(ProductBuilder).Assembly.Location)!;
        string binary = Path.Combine(packageRoot, "Binaries", "mihomo.exe");
        string assets = Path.Combine(packageRoot, "Binaries", "GeoData");
        Assert.True(File.Exists(binary), "The actual bundled Mihomo binary is required, not a process substitute.");
        CoreConfigurationService configuration = new(scratch.Combine("mihomo"), new Settings(),
            new FixedControllerCredentialProvider(), new Metrics(), new CoreConfigurationValidator(binary, assets), static key => key);
        NativeCore core = new(configuration);
        CatalogSettingsFake settings = new();
        CatalogRuntimeFake runtime = new(new CatalogSourceStore());
        using TcpListener closed = new(IPAddress.Loopback, 0);
        closed.Start();
        int port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();
        WebProxy proxy = new($"http://127.0.0.1:{port}", false);
        using SubscriptionHttpTransport transport = new(new HttpClientHandler { Proxy = proxy }, new HttpClientHandler { UseProxy = false }, proxy);
        string servedText = Profile;
        await using LoopbackHttpServer server = new(async (context, token) =>
        {
            byte[] bytes = Encoding.UTF8.GetBytes(servedText);
            context.Response.ContentLength64 = bytes.Length;
            await context.Response.OutputStream.WriteAsync(bytes, token);
            context.Response.Close();
        });
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(30));
        string profileId;
        string committed;
        DateTimeOffset updatedAt;
        await using (ProfileCatalogService catalog = Open())
        {
            ProfileSubscriptionLink link = await catalog.AddSubscriptionLinkAsync("Native import", server.Url("/sub?token=fixture"), deadline.Token);
            ProfileImportResult imported = await catalog.ImportSubscriptionLinkAsync(link, deadline.Token);
            profileId = imported.ProfileId;
            committed = await File.ReadAllTextAsync(imported.ConfigPath, deadline.Token);
            Assert.Equal(Profile, committed);
            Assert.Equal(1, imported.NodeCount);
            Assert.Equal(1, imported.RuleCount);
            Assert.Single(catalog.GetProfiles(), row => row.Id == profileId);
            Assert.Single(catalog.GetProfileHistory(profileId));
            ProfileSubscriptionLink goodLink = Assert.Single(catalog.GetSubscriptionLinks());
            updatedAt = goodLink.LastUpdatedAt;
            Assert.NotEqual(DateTimeOffset.MinValue, updatedAt);

            // Valid YAML with an invalid native group membership must not replace a working import.
            servedText = Profile.Replace("proxies: [Import smoke node]", "proxies: [missing-native-node]", StringComparison.Ordinal);
            await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.ImportSubscriptionLinkAsync(goodLink, deadline.Token));
            Assert.Equal(committed, await File.ReadAllTextAsync(imported.ConfigPath, deadline.Token));
            Assert.Single(catalog.GetProfileHistory(profileId));
            Assert.Equal(updatedAt, Assert.Single(catalog.GetSubscriptionLinks()).LastUpdatedAt);
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(imported.ConfigPath)!, "config.yaml.staging.*"));
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(imported.ConfigPath)!, "config.yaml.backup.*"));
        }
        await using (ProfileCatalogService reopened = Open())
        {
            ConfigurationProfile row = Assert.Single(reopened.GetProfiles(), item => item.Id == profileId);
            Assert.Equal((1, 1), (row.NodeCount, row.RuleCount));
            ProfileHistoryPreview retained = Assert.Single(await reopened.GetProfileHistoryPreviewsAsync(profileId, deadline.Token));
            Assert.True(retained.CanRestore);
            Assert.Equal(committed, await core.ReadImportedProfileConfigurationAsync(profileId, deadline.Token));
            servedText = Profile;
            await reopened.ImportSubscriptionLinkAsync(Assert.Single(reopened.GetSubscriptionLinks()), deadline.Token);
            Assert.Equal("ProfileCatalog.Subscription.Updated", Assert.Single(reopened.GetSubscriptionLinks()).Status);
        }

        ProfileCatalogService Open() => new(scratch.Combine("ProfileCatalog.json"), scratch.Combine("history"),
            settings, core, runtime, new CatalogLogFake(), static key => key,
            UncoordinatedProfileCatalogMutationCoordinator.Instance, subscriptionTransport: transport);
    }

    private sealed class Settings : ICoreConfigurationSettings
    {
        public bool TransparentProxyEnabled => false;
        public int MixedPort => 17890;
        public string ActiveProfileId => ProfileCatalogIds.BuiltInDirect;
    }

    private sealed class Metrics : ICoreConfigurationProfileMetrics
    {
        public int CountNodes(string text) => MihomoProfilePreviewParser.ParseNodes(text, static _ => new("ZZ", "Unknown", "zz")).Count;
        public int CountRules(string text) => MihomoProfilePreviewParser.ParseRules(text, static key => key).Count;
    }

    private sealed class NativeCore(CoreConfigurationService configuration) : IProfileCatalogCoreConfiguration
    {
        public Task<ProfileImportResult> ImportProfileConfigurationAsync(string id, string name, string text, CancellationToken token) =>
            configuration.ImportProfileConfigurationAsync(id, name, text, token);
        public Task<string?> ReadImportedProfileConfigurationAsync(string id, CancellationToken token) =>
            Task.FromResult(configuration.TryReadProfileConfigurationText(id, out string? text) ? text : null);
        public CoreConfigurationState EnsureDefaultConfiguration() => configuration.EnsureDefaultConfiguration();
        public Task<ProfileImportResult> ValidateImportedProfileAsync(string id, CancellationToken token) => configuration.ValidateImportedProfileAsync(id, token);
    }
}
