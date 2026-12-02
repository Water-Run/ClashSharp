using System.Net.Http;
using ClashSharp.Model;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed class SubscriptionImportWorkflowTests
{
    [Fact]
    public async Task NewUrlIsDownloadedImmediatelyAndCanUseAnOptionalName()
    {
        Catalog catalog = new();
        var result = await new SubscriptionImportWorkflow("", " https://example.com/sub.yaml ").ImportAsync(catalog, CancellationToken.None);
        Assert.Equal("example.com", result.Link.Name);
        Assert.Equal(string.Empty, catalog.LastAddedName);
        Assert.True(result.Link.UseProviderName);
        Assert.Equal(1, catalog.ImportCount);
        Assert.Equal(result.Link.Id, result.Profile.ProfileId);
        Assert.Single(catalog.Links);
    }

    [Fact]
    public async Task RetryingTheSameUrlReusesItsLinkInsteadOfCreatingDuplicates()
    {
        Catalog catalog = new();
        await new SubscriptionImportWorkflow("First", "https://example.com/sub.yaml").ImportAsync(catalog, CancellationToken.None);
        await new SubscriptionImportWorkflow("Second", "https://EXAMPLE.com/sub.yaml").ImportAsync(catalog, CancellationToken.None);
        Assert.Single(catalog.Links);
        Assert.Equal(2, catalog.ImportCount);
    }

    [Theory]
    [InlineData("https://example.com/sub?token=AbC", "https://example.com/sub?token=abc")]
    [InlineData("https://example.com/Profile", "https://example.com/profile")]
    [InlineData("https://first:password@example.com/sub", "https://second:password@example.com/sub")]
    public async Task DistinctRequestAddressesKeepSeparateSubscriptions(string first, string second)
    {
        Catalog catalog = new();
        await new SubscriptionImportWorkflow("First", first).ImportAsync(catalog, CancellationToken.None);
        await new SubscriptionImportWorkflow("Second", second).ImportAsync(catalog, CancellationToken.None);
        Assert.Equal(2, catalog.Links.Count);
        Assert.Equal(2, catalog.ImportCount);
    }

    [Fact]
    public async Task FailedDownloadKeepsTheLinkForRetry()
    {
        Catalog catalog = new() { FailDownload = true };
        SubscriptionImportWorkflow import = new("Example", "https://example.com/sub.yaml");
        await Assert.ThrowsAsync<HttpRequestException>(() => import.ImportAsync(catalog, CancellationToken.None));
        Assert.Single(catalog.Links);
        catalog.FailDownload = false;
        await import.ImportAsync(catalog, CancellationToken.None);
        Assert.Single(catalog.Links);
        Assert.Equal(2, catalog.ImportCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("file:///C:/profile.yaml")]
    [InlineData("not a subscription")]
    public async Task InvalidInputDoesNotPersistOrDownload(string input)
    {
        Catalog catalog = new();
        SubscriptionImportWorkflow import = new("Name", input);
        await Assert.ThrowsAsync<ArgumentException>(() => import.ImportAsync(catalog, CancellationToken.None));
        Assert.Empty(catalog.Links);
        Assert.Equal(0, catalog.ImportCount);
    }

    [Fact]
    public async Task CancellationAfterSavingTheLinkDoesNotStartADownload()
    {
        using CancellationTokenSource lifetime = new();
        Catalog catalog = new() { OnAdded = lifetime.Cancel };
        SubscriptionImportWorkflow import = new("Example", "https://example.com/sub.yaml");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => import.ImportAsync(catalog, lifetime.Token));
        Assert.Single(catalog.Links);
        Assert.Equal(0, catalog.ImportCount);
    }

    private sealed class Catalog : ISubscriptionLinkCatalog
    {
        public List<ProfileSubscriptionLink> Links { get; } = [];
        public int ImportCount { get; private set; }
        public bool FailDownload { get; set; }
        public Action? OnAdded { get; init; }
        public string? LastAddedName { get; private set; }
        public IReadOnlyList<ProfileSubscriptionLink> GetSubscriptionLinks() => Links;
        public Task<ProfileSubscriptionLink> AddSubscriptionLinkAsync(string name, string uri, CancellationToken cancellationToken)
        {
            LastAddedName = name;
            ProfileSubscriptionLink link = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = string.IsNullOrWhiteSpace(name) ? new Uri(uri).Host : name,
                Uri = uri,
                Status = "Saved",
                IsEnabled = true,
                UseProviderName = string.IsNullOrWhiteSpace(name)
            };
            Links.Add(link);
            OnAdded?.Invoke();
            return Task.FromResult(link);
        }
        public Task<ProfileImportResult> ImportSubscriptionLinkAsync(ProfileSubscriptionLink link, CancellationToken cancellationToken)
        {
            ImportCount++;
            if (FailDownload) { throw new HttpRequestException("download failed"); }
            return Task.FromResult(new ProfileImportResult(link.Id, link.Name, "profile.yaml", 2, 3, "Imported"));
        }
        public Task<bool> TryUpdateSubscriptionLinkAsync(SubscriptionLinkEditRequest request, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<bool> TryDeleteSubscriptionLinkAsync(string linkId, CancellationToken cancellationToken) => Task.FromResult(false);
        public Task<string> CheckSubscriptionLinkAsync(ProfileSubscriptionLink link, CancellationToken cancellationToken) => Task.FromResult("Available");
    }
}
