using System.Net;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Tests.Unit.AppServices;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Tests.Integration;

public sealed class TunProviderSnapshotTests
{
    private const string Source = """
        proxy-providers:
          office:
            Type: HTTP
            Url: https://provider.example/test
            Path: ./cache/nodes.yaml
            Header:
              Authorization: ['Bearer fixture']
        proxy-groups: [{name: Main, type: select, use: [office]}]
        rules: ['MATCH,Main']
        """;
    private const string Nodes = "proxies: [{name: Exit, type: http, server: 127.0.0.1, port: 8000}]";

    [Fact]
    public async Task PreparedSnapshotSurvivesIndependentServicePolicyAndNativeValidation()
    {
        using ScratchDirectory scratch = new("provider-snapshot");
        using var transport = Transport(Nodes);
        YamlMappingNode profile = Read(Source);
        await TunProxyProviderSnapshot.PrepareAsync(profile, transport, default);
        string candidate = MihomoRuntimeConfigurationBuilder.BuildFromExpandedProfile(
            profile, 7890, ClashSharpMode.FullTakeover, true, new string('a', 64));
        Assert.DoesNotContain("provider.example", candidate, StringComparison.Ordinal);
        Assert.DoesNotContain("Bearer", candidate, StringComparison.Ordinal);
        Assert.DoesNotContain("nodes.yaml", candidate, StringComparison.Ordinal);
        Assert.Contains("Exit", candidate, StringComparison.Ordinal);
        MihomoServiceConfigurationTrustValidator.ValidatePolicyText(candidate);
        string path = scratch.Combine("config.yaml");
        await File.WriteAllTextAsync(path, candidate);
        string bin = Path.Combine(AppContext.BaseDirectory, "Binaries");
        await new CoreConfigurationValidator(Path.Combine(bin, "mihomo.exe"), Path.Combine(bin, "GeoData"))
            .ValidateRuntimeAsync(scratch.Path, path, default);
    }

    [Theory]
    [InlineData("proxies: [{name: Test, type: ssh, private-key: invalid}]")]
    [InlineData("proxies: [{name: Test, type: tailscale, state-dir: invalid}]")]
    [InlineData("proxies: []")]
    [InlineData("not a proxy list")]
    public async Task UnsupportedProviderDoesNotReplaceTheSource(string body)
    {
        using var transport = Transport(body);
        var profile = Read(Source);
        var failure = await Assert.ThrowsAsync<StableRuntimeDiagnosticException>(() =>
            TunProxyProviderSnapshot.PrepareAsync(profile, transport, default));
        Assert.Equal(RuntimeFailureDiagnostics.TunPolicyUnsupported, failure.DiagnosticCode);
        Assert.Equal("http", profile["proxy-providers"]["office"]["type"].ToString());
    }

    [Fact]
    public async Task DownloadHonorsTheProviderLimitAndCallerCancellation()
    {
        using var transport = Transport(Nodes);
        var profile = Read(Source.Replace("Path:", "size-limit: 8\n    Path:", StringComparison.Ordinal));
        var failure = await Assert.ThrowsAsync<StableRuntimeDiagnosticException>(() =>
            TunProxyProviderSnapshot.PrepareAsync(profile, transport, default));
        Assert.Equal(RuntimeFailureDiagnostics.ProviderUpdateFailed, failure.DiagnosticCode);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TunProxyProviderSnapshot.PrepareAsync(profile, transport, new CancellationToken(true)));
    }

    [Fact]
    public async Task PartialContentMustNotBePromotedToACompleteProvider()
    {
        using var transport = new SubscriptionHttpTransport(
            new ProviderHandler(Nodes, HttpStatusCode.PartialContent), new HttpClientHandler(), new WebProxy());
        var profile = Read(Source);
        var failure = await Assert.ThrowsAsync<StableRuntimeDiagnosticException>(() =>
            TunProxyProviderSnapshot.PrepareAsync(profile, transport, default));
        Assert.Equal(RuntimeFailureDiagnostics.ProviderUpdateFailed, failure.DiagnosticCode);
        Assert.Equal("http", profile["proxy-providers"]["office"]["type"].ToString());
    }

    private static YamlMappingNode Read(string text)
    {
        var profile = MihomoProfileShapeValidator.ReadValidatedRoot(text);
        ProfileRoutePolicy.RequireSelfContainedProviders(profile);
        return profile;
    }

    private static SubscriptionHttpTransport Transport(string body) => new(new ProviderHandler(body), new HttpClientHandler(), new WebProxy());

    private sealed class ProviderHandler(string body, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.Host == "provider.example")
            {
                Assert.Equal("Bearer fixture", request.Headers.Authorization?.ToString());
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)
                {
                    Headers = { Location = new Uri("https://cdn.example/nodes") },
                });
            }
            Assert.Null(request.Headers.Authorization);
            Assert.Equal("cdn.example", request.RequestUri.Host);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
