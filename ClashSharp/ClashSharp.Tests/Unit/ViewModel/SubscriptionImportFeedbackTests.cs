using System.Net;
using System.Net.Http;
using System.Text;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.Presentation.Adapters;
using ClashSharp.Tests.Unit.AppServices;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed partial class ProfileAndLinkLifecycleViewModelTests
{
    [Fact]
    public async Task InvalidUtf8FromProviderOffersARetryThatImportsTheCorrectedResponse()
    {
        await using CatalogHarness harness = new();
        await using LoopbackHttpServer server = new((context, _) => Reply.BytesAsync(context, 200, [0xff, 0xfe]));
        using CancellationTokenSource lifetime = new(TimeSpan.FromSeconds(30));
        RecordingPageLog log = new();
        TestApplicationErrorSink sink = new();
        LinksViewModel page = CreateLinksViewModel(new SubscriptionLinkCatalogAdapter(harness.Service), log, sink);
        string uri = server.Url("/private-token");

        await page.AddLinkCommand.ExecuteObservedAsync(("Draft", uri), lifetime.Token);

        Assert.Empty(sink.Errors);
        Assert.Equal("Subscription.Error.Encoding", page.StatusText);
        Assert.True(page.CanRetryImport);
        Assert.Equal(uri, page.ImportUriDraft);
        ProfileSubscriptionLink saved = Assert.Single(harness.Service.GetSubscriptionLinks());
        Assert.Equal(saved.Id, page.SelectedLink!.Model.Id);
        Assert.Empty(harness.HistoryFiles());

        const string profile = "proxies: []\nproxy-groups: []\nrules: [MATCH,DIRECT]\n";
        server.Handler = (context, _) => Reply.TextAsync(context, 200, profile);
        await page.RetryImportAsync(lifetime.Token);

        Assert.Equal(PageStatusSeverity.Success, page.StatusSeverity);
        Assert.Equal(string.Empty, page.ImportUriDraft);
        Assert.False(page.CanRetryImport);
        Assert.Equal(saved.Id, Assert.Single(harness.Service.GetSubscriptionLinks()).Id);
        Assert.Equal(profile, harness.Sources.Get("subscription-" + saved.Id));
        Assert.Single(harness.HistoryFiles());
        Assert.Equal(2, server.Requests.Count);
        Assert.DoesNotContain(log.Entries, entry => (entry.Message + entry.Detail).Contains("private-token", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("delete", false)]
    [InlineData("edit", false)]
    [InlineData("replace", false)]
    [InlineData("delete", true)]
    [InlineData("edit", true)]
    [InlineData("replace", true)]
    public async Task RetryAfterAnExternalChangeCannotRestoreOrImportADifferentLink(string change, bool refreshPage)
    {
        await using CatalogHarness harness = new();
        await using LoopbackHttpServer server = new((context, _) => Reply.TextAsync(context, 503, "unavailable"));
        using CancellationTokenSource lifetime = new(TimeSpan.FromSeconds(30));
        CancellationToken token = lifetime.Token;
        ProfileSubscriptionLink original = await harness.Service.AddSubscriptionLinkAsync("Original", server.Url(), token);
        LinksViewModel page = CreateLinksViewModel(new SubscriptionLinkCatalogAdapter(harness.Service), new RecordingPageLog());
        await page.LoadAsync(token);
        page.SelectedLink = Assert.Single(page.SubscriptionLinks);
        await page.UpdateSelectedLinkAsync(token);
        Assert.True(page.CanRetryImport);

        if (change == "edit")
        {
            Assert.True(await harness.Service.TryUpdateSubscriptionLinkAsync(original.Id, "Edited", server.Url("/new"), true, 24, token));
        }
        else
        {
            Assert.True(await harness.Service.TryDeleteSubscriptionLinkAsync(original.Id, token));
            if (change == "replace")
            {
                await harness.Service.AddSubscriptionLinkAsync("Replacement", original.Uri, token);
            }
        }
        var before = harness.Service.GetSubscriptionLinks().ToArray();
        if (refreshPage)
        {
            await page.LoadAsync(token);
            Assert.False(page.CanRetryImport);
        }
        await page.RetryImportAsync(token);

        Assert.False(page.CanRetryImport);
        Assert.Equal("Subscription.Error.Changed", page.StatusText);
        Assert.Equal(before, harness.Service.GetSubscriptionLinks().ToArray());
        Assert.Single(server.Requests);
        Assert.Empty(harness.HistoryFiles());
    }

    [Fact]
    public async Task RetryCanStillSaveADraftWhenTheFirstSaveFailed()
    {
        ProfileSubscriptionLink link = CreateLink("draft");
        FakeSubscriptionLinkCatalog catalog = new()
        {
            AddSubscriptionLink = (_, _, _) => throw new IOException("save failed")
        };
        LinksViewModel page = CreateLinksViewModel(catalog, new RecordingPageLog());
        await page.AddSubscriptionLinkAsync(link.Name, link.Uri, CancellationToken.None);
        Assert.True(page.CanRetryImport);
        Assert.Equal(0, catalog.ImportCallCount);
        catalog.AddSubscriptionLink = (name, uri, _) =>
        {
            Assert.Equal((link.Name, link.Uri), (name, uri));
            catalog.Links = [link];
            return Task.FromResult(link);
        };

        await page.RetryImportAsync(CancellationToken.None);

        Assert.False(page.CanRetryImport);
        Assert.Equal(1, catalog.ImportCallCount);
        Assert.Equal(link.Id, page.SelectedLink!.Model.Id);
    }

    [Fact]
    public async Task SubscriptionFailureShowsSavedRowAndRetainsDraftWhileRetryReusesTheLinkAndPageToken()
    {
        TaskCompletionSource<ProfileImportResult> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeSubscriptionLinkCatalog catalog = new();
        int adds = 0;
        ProfileSubscriptionLink link = CreateLink("retained");
        catalog.AddSubscriptionLink = (_, _, _) =>
        {
            adds++;
            catalog.Links = [link];
            return Task.FromResult(link);
        };
        catalog.ImportSubscription = (_, _) => pending.Task;
        LinksViewModel page = CreateLinksViewModel(catalog, new RecordingPageLog());
        Task import = page.AddSubscriptionLinkAsync("Draft", link.Uri, CancellationToken.None);
        Assert.True(page.IsImporting);
        Assert.False(page.CanAddLink);
        Assert.False(page.CanRetryImport);
        Assert.False(page.HasStatusText);
        pending.SetException(new SubscriptionProxyUnavailableException(new HttpRequestException("private proxy detail"), new HttpRequestException("private direct detail")));
        await import;

        Assert.False(page.IsImporting);
        Assert.True(page.CanAddLink);
        Assert.True(page.CanRetryImport);
        Assert.Equal("Subscription.Error.LocalProxy", page.StatusText);
        Assert.Equal(PageStatusSeverity.Error, page.StatusSeverity);
        Assert.Equal(link.Id, Assert.Single(page.SubscriptionLinks).Model.Id);
        Assert.Same(page.SubscriptionLinks[0], page.SelectedLink);
        Assert.Equal(("Draft", link.Uri), (page.ImportNameDraft, page.ImportUriDraft));

        using CancellationTokenSource retryLifetime = new();
        catalog.ImportSubscription = (_, token) =>
        {
            Assert.Equal(retryLifetime.Token, token);
            Assert.True(page.IsImporting);
            Assert.False(page.CanAddLink);
            return Task.FromResult(CreateImportResult(link.Id));
        };
        await page.RetryImportAsync(retryLifetime.Token);

        Assert.Equal(1, adds);
        Assert.Equal(2, catalog.ImportCallCount);
        Assert.True(page.CanAddLink);
        Assert.False(page.CanRetryImport);
        Assert.Equal(PageStatusSeverity.Success, page.StatusSeverity);
        Assert.Equal("Links.Import.Success.Format", page.StatusText);
        Assert.Equal(("", ""), (page.ImportNameDraft, page.ImportUriDraft));
    }

    [Fact]
    public async Task ReplacingDataClearsTheFailedInputAndItsRetryAction()
    {
        ProfileSubscriptionLink link = CreateLink("retained");
        FakeSubscriptionLinkCatalog catalog = new()
        {
            Links = [link],
            ImportSubscription = (_, _) => throw new HttpRequestException("private"),
        };
        LinksViewModel page = CreateLinksViewModel(catalog, new RecordingPageLog());
        await page.AddSubscriptionLinkAsync(link.Name, link.Uri, CancellationToken.None);
        Assert.True(page.CanRetryImport);
        await page.ReloadForDataChangeAsync(CancellationToken.None);
        await page.RetryImportAsync(CancellationToken.None);
        Assert.False(page.CanRetryImport);
        Assert.Equal(("", ""), (page.ImportNameDraft, page.ImportUriDraft));
        Assert.Equal(1, catalog.ImportCallCount);
    }

    [Fact]
    public async Task LeavingThePageDuringImportDoesNotShowANetworkFailure()
    {
        ProfileSubscriptionLink link = CreateLink("pending");
        FakeSubscriptionLinkCatalog catalog = new()
        {
            Links = [link],
            ImportSubscription = async (_, token) => { await Task.Delay(Timeout.Infinite, token); return default; },
        };
        LinksViewModel page = CreateLinksViewModel(catalog, new RecordingPageLog());
        using CancellationTokenSource lifetime = new();
        Task import = page.AddSubscriptionLinkAsync(link.Name, link.Uri, lifetime.Token);
        Assert.True(page.IsImporting);
        Assert.False(page.CanAddLink);
        lifetime.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import);
        Assert.False(page.IsImporting);
        Assert.True(page.CanAddLink);
        Assert.False(page.HasStatusText);
        Assert.False(page.CanRetryImport);
    }

    [Theory]
    [MemberData(nameof(PageLocalizationTestData.Languages), MemberType = typeof(PageLocalizationTestData))]
    public void SubscriptionFailureIsLocalizedAndNeverDisplaysPrivateExceptionDetails(AppLanguage language)
    {
        MutablePageLocalization localization = new() { Language = language };
        foreach (Exception failure in new Exception[]
        {
            new HttpRequestException("https://private.example/sub?token=private"),
            new HttpRequestException("private", null, HttpStatusCode.Unauthorized),
            new HttpRequestException("private", null, HttpStatusCode.NotFound),
            new HttpRequestException("private", null, HttpStatusCode.TooManyRequests),
            new HttpRequestException("private", null, HttpStatusCode.ProxyAuthenticationRequired),
            new HttpRequestException(HttpRequestError.SecureConnectionError, "private"),
            new InvalidDataException("private", new DecoderFallbackException("private")),
            new SubscriptionProxyUnavailableException(new HttpRequestException("private"), new HttpRequestException("private")),
            MihomoConfigurationFailure.CreateYamlSyntaxException("private yaml line detail", null),
            MihomoConfigurationFailure.CreateProfileShapeException("private root detail", null),
            new StableRuntimeDiagnosticException(RuntimeFailureDiagnostics.TunPolicyUnsupported, "private tun detail"),
            new TaskCanceledException("private"),
        })
        {
            Func<string> text = SubscriptionFailureText.Create(failure, localization.GetString, "Subscription.Error.Import");
            Assert.DoesNotContain("private", text(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Subscription.Error.", text(), StringComparison.Ordinal);
            string before = text();
            localization.Language = language == AppLanguage.English ? AppLanguage.SimplifiedChinese : AppLanguage.English;
            Assert.NotEqual(before, text());
            localization.Language = language;
        }
    }

    [Fact]
    public void SubscriptionFailureText_MapsYamlSyntaxShapeAndDiagnosticCodesDistinctly()
    {
        Assert.Equal(
            "Subscription.Error.UnsupportedYaml",
            SubscriptionFailureText.Create(MihomoConfigurationFailure.CreateYamlSyntaxException("bad", null), static key => key, "fallback")());
        Assert.Equal(
            "Subscription.Error.InvalidProfile",
            SubscriptionFailureText.Create(MihomoConfigurationFailure.CreateProfileShapeException("bad", null), static key => key, "fallback")());
        Assert.Equal(
            "RuntimeFailure.TunPolicy [configuration.tun_policy_unsupported]",
            SubscriptionFailureText.Create(
                new StableRuntimeDiagnosticException(RuntimeFailureDiagnostics.TunPolicyUnsupported, "bad"),
                static key => key,
                "fallback")());
    }
}
