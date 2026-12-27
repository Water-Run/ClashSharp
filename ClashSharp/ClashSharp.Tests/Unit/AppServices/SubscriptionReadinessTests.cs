using System.IO.Compression;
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
    [InlineData("proxies: [{name: Exit, type: http}]\nrules: ['DOMAIN,one.example,Exit', 'MATCH,DIRECT']")]
    [InlineData("proxies: [{name: Exit, type: http}]\nrules: ['DOMAIN,one.example,Exit']")]
    [InlineData("proxies: [{name: Exit, type: http}]\nproxy-groups: [{name: Outer, type: select, proxies: [Inner]}, {name: Inner, type: select, proxies: [DIRECT, REJECT]}]\nrules: ['MATCH,Outer']")]
    [InlineData("proxies: [{name: Exit, type: http}, {name: Local, type: direct}]\nproxy-groups: [{name: Outer, type: select, proxies: [Local]}]\nrules: ['MATCH,Outer']")]
    [InlineData("proxies: [{name: Exit, type: http}]\nproxy-providers: {only: {type: inline, payload: [{name: Local, type: direct}]}}\nproxy-groups: [{name: Outer, type: select, use: [only]}]\nrules: ['MATCH,Outer']")]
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
    public void RouteCheckAcceptsRenamedMembersDynamicSourcesAndExistingDirectDefaults()
    {
        const string renamed = "proxies: [{name: Other, type: http}]\n";
        const string http = "proxy-providers: {p: {type: http, url: 'https://example.invalid/p'}}\n";
        const string inline = "proxy-providers: {p: {type: inline, payload: [{name: Other, type: http}]}}\n";
        const string fallback = "rules: ['match,Next']";
        foreach (string source in new[]
        {
            renamed + "proxy-groups: [{name: Next, type: select, proxies: [DIRECT, Inner]}, {name: Inner, type: select, proxies: [Other]}]\n",
            renamed + "proxy-groups: [{name: Next, type: select, include-all-proxies: true}]\n",
            http + "proxy-groups: [{name: Next, type: select, include-all: true}]\n",
            http + "proxy-groups: [{name: Next, type: select, proxies: [DIRECT], use: [p]}]\n",
            inline + "proxy-groups: [{name: Next, type: fallback, include-all-providers: true}]\n",
            inline + "proxy-groups: [{name: Next, type: select, use: [p]}]\n",
        })
        {
            ProfileRoutePolicy.CheckReplacement(Proxy, source + fallback);
        }
        ProfileRoutePolicy.CheckReplacement(
            renamed + "rules: ['DOMAIN,old.example,Other', 'MATCH,DIRECT']",
            renamed + "rules: ['DOMAIN,new.example,Other', 'MATCH,DIRECT']");
        ProfileRoutePolicy.CheckReplacement(null, "rules: ['MATCH,DIRECT']");
    }

    [Fact]
    public void LongNestedGroupRoutesAndCyclesDoNotRecurseOrTurnLocalRoutesIntoExits()
    {
        string groups = string.Join('\n', Enumerable.Range(1, 2000).Select(i =>
            $"  - {{name: G{i}, type: select, proxies: [G{i + 1}]}}"));
        string root = $"proxies: [{{name: Exit, type: http}}]\nproxy-groups:\n{groups}\n";
        const string rules = "\nrules: ['MATCH,G1']";
        ProfileRoutePolicy.CheckReplacement(Proxy, root + "  - {name: G2001, type: select, proxies: [Exit]}" + rules);
        Assert.Throws<SubscriptionRouteLossException>(() => ProfileRoutePolicy.CheckReplacement(
            Proxy, root + "  - {name: G2001, type: select, proxies: [G1, DIRECT]}" + rules));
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
    [InlineData("http://10.1.2.3:26952/sub/hidden")]
    [InlineData("https://172.31.1.2:26952/sub/hidden?token=secret")]
    [InlineData("https://example.org:8443/sub/hidden")]
    public async Task OnlyTheUserControlsSchedulingAndNoLinkRowRevealsCredentials(string address)
    {
        await using CatalogHarness catalog = new();
        var link = await catalog.Service.AddSubscriptionLinkAsync("Office", address, default);
        Assert.True(link.IsEnabled);
        var row = new ModelDisplayMapper(text => text).Map(link);
        Assert.DoesNotContain("hidden", row.UriDisplay, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", row.UriDisplay, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden", link.ToString(), StringComparison.Ordinal);
        var edit = new SubscriptionLinkEditRequest(link.Id, link.Name, address, true, 12);
        Assert.DoesNotContain("hidden", edit.ToString(), StringComparison.Ordinal);
        Assert.Equal(address, row.Model.Uri);
        await catalog.ReopenAsync();
        Assert.Single(catalog.Service.GetDueSubscriptionLinks(DateTimeOffset.Now.AddDays(5)));
        Assert.True(await catalog.Service.TryUpdateSubscriptionLinkAsync(link.Id, link.Name, address, false, 12, default));
        await catalog.ReopenAsync();
        Assert.Empty(catalog.Service.GetDueSubscriptionLinks(DateTimeOffset.Now.AddDays(5)));
    }
}
