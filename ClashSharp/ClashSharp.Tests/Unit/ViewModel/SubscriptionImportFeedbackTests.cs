using System.Net;
using System.Net.Http;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed partial class ProfileAndLinkLifecycleViewModelTests
{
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
        Assert.False(page.CanRetryImport);
        Assert.False(page.HasStatusText);
        pending.SetException(new SubscriptionProxyUnavailableException(new HttpRequestException("private proxy detail"), new HttpRequestException("private direct detail")));
        await import;

        Assert.False(page.IsImporting);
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
            return Task.FromResult(CreateImportResult(link.Id));
        };
        await page.RetryImportAsync(retryLifetime.Token);

        Assert.Equal(1, adds);
        Assert.Equal(2, catalog.ImportCallCount);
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
        lifetime.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import);
        Assert.False(page.IsImporting);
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
            new SubscriptionProxyUnavailableException(new HttpRequestException("private"), new HttpRequestException("private")),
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
}
