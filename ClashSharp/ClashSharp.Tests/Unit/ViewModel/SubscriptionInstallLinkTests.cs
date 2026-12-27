using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed partial class ProfileAndLinkLifecycleViewModelTests
{
    [Theory]
    [InlineData("clash://install-config?name=Work+VPN&url=https://example.invalid/a?token=ABC+%2F%26&name=inner",
        "https://example.invalid/a?token=ABC+%2F%26&name=inner", "Work VPN")]
    [InlineData("clash-verge://install-config?url=https%3A%2F%2Fexample.invalid%2Fa%3Fs%3D%252F%2B%26x%3D1&name=%E8%AE%A2%E9%98%85",
        "https://example.invalid/a?s=%2F+&x=1", "订阅")]
    [InlineData("CLASH-NYANPASU://INSTALL-CONFIG/?url=http%253A%252F%252Fexample.invalid%252Fx", "http://example.invalid/x", null)]
    [InlineData("clash:/install-config?url=https%3A%2F%2Fexample.invalid/a&b/file?token=abc", "https://example.invalid/a&b/file?token=abc", null)]
    public void PastedInstallLinkPreservesSignedQueriesAndDecodesOnlyTheWrapper(string value, string address, string? name)
    {
        Assert.True(SubscriptionInstallLink.TryDecode(value, out var link));
        Assert.Equal(address, link.Address);
        Assert.Equal(name, link.SuggestedName);
        Assert.DoesNotContain(address, link.ToString()!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("clash://install-config?url=file%3A%2F%2FC%3A%2Fprofile.yaml")]
    [InlineData("clash://settings?url=https://example.invalid/a")]
    [InlineData("clash://install-config?url=clash://install-config?url=https://example.invalid")]
    [InlineData("clash://install-config?url=https://one.invalid&url=https://two.invalid")]
    [InlineData("clash://install-config?name=A&name=B&url=https://example.invalid")]
    [InlineData("clash://install-config?url=https%3A%2F%2Fexample.invalid&name=A&url=B")]
    [InlineData("clash://install-config?url=https://decoy.invalid@other.invalid/sub")]
    [InlineData("clash://install-config?name=ab%E2%80%AEcd&url=https://example.invalid/sub")]
    [InlineData("clash://install-config?name=ab%0Acd&url=https://example.invalid/sub")]
    [InlineData("clash://install-config?url=http%3A%2F%2Fexample.invalid%0D%0Aheader")]
    [InlineData("clash://install-config?url=https%25253A%25252F%25252Fexample.invalid")]
    [InlineData("unrelated://install-config?url=https://example.invalid")]
    [InlineData("https://example.invalid/?url=https://another.invalid")]
    public void OnlyUnambiguousInstallActionsAreExpanded(string value) =>
        Assert.False(SubscriptionInstallLink.TryDecode(value, out _));

    [Theory]
    [InlineData("", "From link")]
    [InlineData("Mine", "Mine")]
    public async Task ReviewIsLocalOnlyUntilConfirmedAndTheStatusNeverContainsThePathOrToken(string draft, string expected)
    {
        const string target = "https://example.invalid:8443/private-path?token=hidden";
        var links = new FakeSubscriptionLinkCatalog();
        links.AddSubscriptionLink = (name, address, _) =>
        {
            Assert.Equal(expected, name);
            Assert.Equal(target, address);
            var saved = CreateLink("review") with { Name = name, Uri = address };
            links.Links = [saved];
            return Task.FromResult(saved);
        };
        var localization = new MutablePageLocalization { Language = AppLanguage.English };
        var page = new ProfilesViewModel(localization.GetString, new FakeProfileManagementCatalog(),
            new RecordingPageLog(), () => "builtin-direct", new TestApplicationErrorSink(),
            new ModelDisplayMapper(static text => text), links)
        {
            SubscriptionName = draft,
            SubscriptionUri = "clash://install-config?name=From+link&url=" + Uri.EscapeDataString(target),
        };

        await page.ImportSubscriptionAsync(default);
        Assert.Equal(0, links.GetLinksCallCount);
        Assert.Empty(links.Links);
        Assert.Equal(0, links.ImportCallCount);
        Assert.Equal(target, page.SubscriptionUri);
        Assert.Equal(expected, page.SubscriptionName);
        Assert.Equal(PageStatusSeverity.Informational, page.StatusSeverity);
        Assert.Contains("https://example.invalid:8443", page.StatusText, StringComparison.Ordinal);
        string english = page.StatusText;
        localization.Language = AppLanguage.Persian;
        page.RefreshLocalization();
        Assert.NotEqual(english, page.StatusText);
        Assert.DoesNotContain("private-path", page.StatusText, StringComparison.Ordinal);
        Assert.DoesNotContain("hidden", page.StatusText, StringComparison.Ordinal);

        page.SubscriptionUri = "https://other.invalid/profile";
        Assert.False(page.HasStatusText);
        page.SubscriptionUri = target;
        await page.ImportSubscriptionAsync(default);
        Assert.Single(links.Links);
        Assert.Equal(1, links.ImportCallCount);
        Assert.Empty(page.SubscriptionUri);
    }
}
