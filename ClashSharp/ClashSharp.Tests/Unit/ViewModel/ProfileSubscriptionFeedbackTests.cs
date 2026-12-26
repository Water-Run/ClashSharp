using System.Net.Http;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed partial class ProfileAndLinkLifecycleViewModelTests
{
    [Fact]
    public async Task ProfileImportRetainsFailedInputAndRetryMakesTheImportedProfileAvailableWithoutActivatingIt()
    {
        ProfileSubscriptionLink link = CreateLink("subscription-retained");
        ConfigurationProfile builtIn = CreateProfile("builtin-direct", true);
        ConfigurationProfile imported = CreateProfile(link.Id, false) with { NodeCount = 109, RuleCount = 150 };
        FakeProfileManagementCatalog profiles = new() { Profiles = [builtIn] };
        TaskCompletionSource<ProfileImportResult> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        FakeSubscriptionLinkCatalog links = new() { Links = [link], ImportSubscription = (_, _) => pending.Task };
        MutablePageLocalization localization = new() { Language = AppLanguage.SimplifiedChinese };
        ProfilesViewModel page = new(localization.GetString, profiles, new RecordingPageLog(), () => builtIn.Id,
            new TestApplicationErrorSink(), new ModelDisplayMapper(static text => text), links)
        { SubscriptionName = "保留名称", SubscriptionUri = link.Uri };
        Task first = page.ImportSubscriptionAsync(CancellationToken.None);
        Assert.True(page.IsImporting);
        Assert.False(page.CanImport);
        pending.SetException(new SubscriptionProxyUnavailableException(new HttpRequestException("private proxy"), new HttpRequestException("private direct")));
        await first;
        Assert.Equal(("保留名称", link.Uri), (page.SubscriptionName, page.SubscriptionUri));
        Assert.Equal(localization.GetString("Subscription.Error.LocalProxy"), page.StatusText);
        Assert.True(page.CanRetrySubscriptionImport);
        Assert.False(page.CanUseImportedProfile);

        using CancellationTokenSource retryLifetime = new();
        links.ImportSubscription = (_, token) =>
        {
            Assert.Equal(retryLifetime.Token, token);
            profiles.Profiles = [builtIn, imported];
            return Task.FromResult(new ProfileImportResult(imported.Id, imported.Name, "fixture.yaml", 109, 150, "Imported"));
        };
        await page.RetrySubscriptionImportAsync(retryLifetime.Token);
        Assert.Equal(2, links.ImportCallCount);
        Assert.Single(links.Links);
        Assert.Equal(("", ""), (page.SubscriptionName, page.SubscriptionUri));
        Assert.Equal(imported.Id, page.SelectedProfile!.Model.Id);
        Assert.True(page.CanUseImportedProfile);
        Assert.False(page.CanRetrySubscriptionImport);
        Assert.Equal(PageStatusSeverity.Success, page.StatusSeverity);
        Assert.Contains("109", page.StatusText, StringComparison.Ordinal);
        Assert.Contains("150", page.StatusText, StringComparison.Ordinal);
        Assert.True(profiles.Profiles[0].IsActive);
        Assert.False(profiles.Profiles[1].IsActive);
    }

    [Fact]
    public async Task ValidationSuccess_DoesNotRedisplayTheLastImportsActivationButton()
    {
        FakeProfileManagementCatalog profiles = new()
        {
            Profiles = [CreateProfile("import", false)],
            ImportLocalProfile = (_, _) => Task.FromResult(CreateImportResult("import")),
            ValidateProfile = (_, _) => Task.FromResult(CreateImportResult("import")),
        };
        ProfilesViewModel page = CreateProfilesViewModel(profiles, new RecordingPageLog());
        await page.ImportLocalProfileAsync("profile.yaml", default);
        Assert.True(page.CanUseImportedProfile);
        await page.ValidateSelectedProfileAsync(default);
        Assert.Equal(PageStatusSeverity.Success, page.StatusSeverity);
        Assert.False(page.CanUseImportedProfile);
        Assert.True(page.CanActivateSelectedProfile);
    }

    [Fact]
    public async Task MissingFileAtTheSelectionLimit_DoesNotOfferAnImpossibleRetry()
    {
        FakeProfileManagementCatalog profiles = new()
        {
            ImportLocalProfile = (_, _) => throw new ProfileDependencyException(true),
            ImportLocalBundle = (_, _) => throw new ProfileDependencyException(true),
        };
        ProfilesViewModel page = CreateProfilesViewModel(profiles, new RecordingPageLog());
        await page.ImportLocalProfileAsync("profile.yaml", default);
        await page.AddProfileFilesAsync([.. Enumerable.Range(1, 63).Select(index => $"n{index}.yaml")], default);
        Assert.Equal("Profiles.Dependency.TooMany", page.StatusText);
        Assert.False(page.CanAddProfileFiles);
        Assert.False(page.CanRetrySubscriptionImport);
    }

    [Fact]
    public async Task ProfileRetryRejectsAReplacedLinkAndAllowsANewExplicitImport()
    {
        ProfileSubscriptionLink original = CreateLink("original");
        FakeSubscriptionLinkCatalog links = new()
        {
            Links = [original],
            ImportSubscription = (_, _) => throw new HttpRequestException("unavailable")
        };
        ProfilesViewModel page = new(static key => key, new FakeProfileManagementCatalog(), new RecordingPageLog(),
            static () => "builtin-direct", new TestApplicationErrorSink(), new ModelDisplayMapper(static text => text), links)
        { SubscriptionUri = original.Uri };
        await page.ImportSubscriptionAsync(CancellationToken.None);
        ProfileSubscriptionLink replacement = original with { Id = "replacement" };
        links.Links = [replacement];
        links.ImportSubscription = (link, _) => Task.FromResult(CreateImportResult(link.Id));
        await page.RetrySubscriptionImportAsync(CancellationToken.None);
        Assert.Equal("Subscription.Error.Changed", page.StatusText);
        Assert.False(page.CanRetrySubscriptionImport);
        Assert.Equal(1, links.ImportCallCount);

        await page.ImportSubscriptionAsync(CancellationToken.None);
        Assert.Equal(2, links.ImportCallCount);
        Assert.Equal(PageStatusSeverity.Success, page.StatusSeverity);
    }

    [Fact]
    public async Task CancellingAProfileSubscriptionImportRetainsTheDraftWithoutShowingAnErrorOrRetry()
    {
        ProfileSubscriptionLink link = CreateLink("pending");
        FakeSubscriptionLinkCatalog links = new()
        {
            Links = [link],
            ImportSubscription = async (_, token) => { await Task.Delay(Timeout.Infinite, token); return default; },
        };
        ProfilesViewModel page = new(static key => key, new FakeProfileManagementCatalog(), new RecordingPageLog(),
            static () => "builtin-direct", new TestApplicationErrorSink(), new ModelDisplayMapper(static text => text), links)
        { SubscriptionUri = link.Uri, SubscriptionName = "Draft" };
        using CancellationTokenSource lifetime = new();
        Task import = page.ImportSubscriptionAsync(lifetime.Token);
        lifetime.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import);
        Assert.True(page.CanImport);
        Assert.False(page.IsImporting);
        Assert.False(page.HasStatusText);
        Assert.False(page.CanRetrySubscriptionImport);
        Assert.Equal(("Draft", link.Uri), (page.SubscriptionName, page.SubscriptionUri));
    }
}
