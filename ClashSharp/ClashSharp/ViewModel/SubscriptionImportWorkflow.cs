using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Retains the saved link for one user-initiated import and its subsequent retries.</summary>
internal sealed class SubscriptionImportWorkflow(string name, string uri)
{
    internal SubscriptionImportWorkflow(ProfileSubscriptionLink link) : this(link.Name, link.Uri)
    {
        SavedLink = link;
    }

    internal ProfileSubscriptionLink? SavedLink { get; private set; }

    internal async Task<(ProfileSubscriptionLink Link, ProfileImportResult Profile)> ImportAsync(
        ISubscriptionLinkCatalog catalog, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        cancellationToken.ThrowIfCancellationRequested();
        SavedLink ??= await GetOrAddLinkAsync(catalog, name, uri, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ProfileSubscriptionLink link = SavedLink.Value;
        ProfileImportResult profile = await catalog.ImportSubscriptionLinkAsync(link, cancellationToken);
        return (link, profile);
    }

    private static async Task<ProfileSubscriptionLink> GetOrAddLinkAsync(
        ISubscriptionLinkCatalog catalog, string name, string uri, CancellationToken cancellationToken)
    {
        string input = uri.Trim();
        if (!Uri.TryCreate(input, UriKind.Absolute, out Uri? parsed)
            || parsed.Scheme is not ("http" or "https") || string.IsNullOrWhiteSpace(parsed.Host))
        {
            throw new ArgumentException("A subscription requires an absolute HTTP or HTTPS URL.", nameof(uri));
        }
        ProfileSubscriptionLink? existing = catalog.GetSubscriptionLinks().Where(link =>
            ProfileSubscriptionLink.HasSameUri(link.Uri, parsed.AbsoluteUri))
            .Select(static link => (ProfileSubscriptionLink?)link).FirstOrDefault();
        return existing ?? await catalog.AddSubscriptionLinkAsync(
            name.Trim(), input, cancellationToken);
    }
}
