using System.IO.Compression;
using System.Net;
using System.Text;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.AppServices;

public sealed class SubscriptionReadinessTests
{
    private const string Proxy = "proxies: [{ name: Exit, type: http, server: 127.0.0.1, port: 8888 }]\nrules: ['MATCH,Exit']\n";

    [Fact]
    public async Task CheckImportRedirectAndRefreshNegotiateTheSameDocument()
    {
        await using CatalogHarness catalog = new();
        string agent = "ClashSharp/" + ApplicationVersion.Current;
        await using LoopbackHttpServer server = new((context, _) =>
            context.Request.Url!.AbsolutePath == "/start" ? Reply.RedirectAsync(context, 302, "/subscription")
            : Reply.TextAsync(context, 200, context.Request.UserAgent == agent ? Proxy : "bm90LXlhbWw=",
                headers: [("Profile-Update-Interval", "6"), ("Subscription-Userinfo", "upload=1; download=2; total=42")]));
        ProfileSubscriptionLink link = await catalog.Service.AddSubscriptionLinkAsync("Provider", server.Url("/start"), default);
        await catalog.Service.CheckSubscriptionLinkAsync(link, default);
        ProfileImportResult imported = await catalog.Service.ImportSubscriptionLinkAsync(link, default);
        Assert.Equal(Proxy, catalog.Sources.Get(imported.ProfileId));
        ProfileSubscriptionLink saved = Assert.Single(catalog.Service.GetSubscriptionLinks());
        Assert.Equal(6, saved.UpdateIntervalHours);
        Assert.Empty(catalog.Service.GetDueSubscriptionLinks(DateTimeOffset.Now.AddHours(5)));
        Assert.Single(catalog.Service.GetDueSubscriptionLinks(DateTimeOffset.Now.AddHours(7)));
        Assert.NotNull(saved.Usage);
        Assert.True(await catalog.Service.TryUpdateSubscriptionLinkAsync(link.Id, link.Name, link.Uri, true, 12, default));
        await catalog.Service.ImportSubscriptionLinkAsync(Assert.Single(catalog.Service.GetSubscriptionLinks()), default);
        Assert.Equal(12, Assert.Single(catalog.Service.GetSubscriptionLinks()).UpdateIntervalHours);
        Assert.Equal(6, server.Requests.Count);
        Assert.All(server.Requests, request => Assert.Equal(agent, request.Headers["User-Agent"]));
        Assert.True(await catalog.Service.TryUpdateSubscriptionLinkAsync(link.Id, "New", server.Url("/new"), true, 12, default));
        ProfileSubscriptionLink changed = Assert.Single(catalog.Service.GetSubscriptionLinks());
        Assert.Equal(DateTimeOffset.MinValue, changed.LastUpdatedAt);
        Assert.Null(changed.Usage);
        Assert.Equal("ProfileCatalog.Status.Added", changed.Status);
        Assert.Equal(Proxy, catalog.Sources.Get(imported.ProfileId));
    }

    [Theory]
    [InlineData("proxies: []\nproxy-groups: []\nrules: []\n")]
    [InlineData("dns: {enable: true}\n")]
    [InlineData("proxies: [{name: Exit, type: http, server: 127.0.0.1, port: 8888}]\nrules: ['MATCH,DIRECT']\n")]
    [InlineData("proxies: [{ name: Exit, type: http, server: 127.0.0.1, port: 8888 }]\n")]
    public async Task RouteLosingRefreshKeepsTheLastWorkingSource(string replacement)
    {
        await using CatalogHarness catalog = new();
        await using LoopbackHttpServer server = new((c, _) => Reply.TextAsync(c, 200, Proxy));
        var link = await catalog.Service.AddSubscriptionLinkAsync("Example", server.Url(), default);
        var imported = await catalog.Service.ImportSubscriptionLinkAsync(link, default);
        var previous = Assert.Single(catalog.Service.GetSubscriptionLinks());
        server.Handler = (c, _) => Reply.TextAsync(c, 200, replacement);
        await Assert.ThrowsAsync<SubscriptionRouteLossException>(() =>
            catalog.Service.ImportDueSubscriptionLinkAsync(previous, DateTimeOffset.Now.AddDays(2), default));
        Assert.Equal(Proxy, catalog.Sources.Get(imported.ProfileId));
        Assert.Single(catalog.Service.GetProfileHistory(imported.ProfileId));
        Assert.Equal(previous.LastUpdatedAt, Assert.Single(catalog.Service.GetSubscriptionLinks()).LastUpdatedAt);
        Assert.Empty(catalog.PendingHistoryFiles());
    }

    [Fact]
    public async Task DuplicateRefreshPreservesHistoryButRepairsLostCopyAndDeletedSourceStaysDeleted()
    {
        await using CatalogHarness catalog = new();
        await using LoopbackHttpServer server = new((c, _) => Reply.TextAsync(c, 200, Proxy));
        var link = await catalog.Service.AddSubscriptionLinkAsync("Example", server.Url(), default);
        var imported = await catalog.Service.ImportSubscriptionLinkAsync(link, default);
        var entry = Assert.Single(catalog.Service.GetProfileHistory(imported.ProfileId));
        await catalog.Service.ImportSubscriptionLinkAsync(link, default);
        Assert.Equal(entry, Assert.Single(catalog.Service.GetProfileHistory(imported.ProfileId)));
        File.Delete(Assert.Single(catalog.HistoryFiles()));
        await catalog.Service.ImportSubscriptionLinkAsync(link, default);
        Assert.Equal(Proxy, await File.ReadAllTextAsync(Assert.Single(catalog.HistoryFiles())));
        Assert.True(await catalog.Service.TryDeleteProfileAsync(imported.ProfileId, default));
        await catalog.ReopenAsync();
        Assert.False(Assert.Single(catalog.Service.GetSubscriptionLinks()).IsEnabled);
        Assert.Empty(catalog.Service.GetDueSubscriptionLinks(DateTimeOffset.Now.AddDays(10)));
        Assert.Null(await catalog.Service.ImportDueSubscriptionLinkAsync(link, DateTimeOffset.Now.AddDays(10), default));
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task LimitIsAppliedToInflatedBytes()
    {
        await using CatalogHarness catalog = new();
        using MemoryStream buffer = new();
        using (GZipStream gzip = new(buffer, CompressionLevel.Fastest, true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(Proxy));
            gzip.Write(new byte[4 * 1024 * 1024]);
        }
        await using LoopbackHttpServer server = new((c, _) =>
            Reply.BytesAsync(c, 200, buffer.ToArray(), "text/yaml", [("Content-Encoding", "gzip")]));
        var link = await catalog.Service.AddSubscriptionLinkAsync("Example", server.Url(), default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => catalog.Service.ImportSubscriptionLinkAsync(link, default));
        Assert.Empty(catalog.HistoryFiles());
        Assert.Equal(0, catalog.Core.ImportCalls);
    }

    [Theory]
    [InlineData("http://10.1.2.3:26952/sub/hidden", true)]
    [InlineData("https://172.31.1.2:26952/sub/hidden?token=secret", true)]
    [InlineData("https://172.32.1.2:26952/sub/hidden", false)]
    [InlineData("https://example.org:26952/sub/hidden", false)]
    [InlineData("http://10.1.2.3:26952/profiles/hidden", false)]
    [InlineData("http://user:secret@10.1.2.3:26952/sub/hidden", false)]
    public async Task ShortLivedRoutesNeverScheduleAndNoLinkRowRevealsCredentials(string address, bool temporary)
    {
        await using CatalogHarness catalog = new();
        var link = await catalog.Service.AddSubscriptionLinkAsync("Office", address, default);
        Assert.Equal(!temporary, link.IsEnabled);
        Assert.Equal(temporary, LanPortalDiscovery.KnownPortals([link], null).Any());
        var row = new ModelDisplayMapper(text => text).Map(link);
        Assert.DoesNotContain("hidden", row.UriDisplay, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", row.UriDisplay, StringComparison.Ordinal);
        Assert.Equal(address, row.Model.Uri);
        await catalog.ReopenAsync();
        Assert.Equal(!temporary, catalog.Service.GetDueSubscriptionLinks(DateTimeOffset.Now.AddDays(5)).Any());
    }

    [Theory]
    [InlineData("yy-lan-vpn-web", "{\"ok\":true,\"uptime\":123}", true)]
    [InlineData("other", "{\"ok\":true,\"uptime\":123}", false)]
    [InlineData("yy-lan-vpn-web", "{\"ok\":false,\"uptime\":123}", false)]
    [InlineData("yy-lan-vpn-web", "login", false)]
    public async Task LanPortalProbeRequiresProductAndHealthAndDoesNotSendTheSubscription(string product, string body, bool expected)
    {
        using HttpClient client = new(new HealthHandler(product, body));
        Uri portal = Assert.Single(LanPortalDiscovery.KnownPortals([], "192.168.1.10"));
        Assert.Equal(expected, await LanPortalDiscovery.CheckAsync(client, portal, default));
        Assert.Empty(LanPortalDiscovery.KnownPortals([], "203.0.113.7"));
    }

    private sealed class HealthHandler(string product, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("/healthz", request.RequestUri!.PathAndQuery);
            Assert.Null(request.Headers.Authorization);
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
            response.Headers.Server.ParseAdd(product);
            return Task.FromResult(response);
        }
    }
}
