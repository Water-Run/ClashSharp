namespace ClashSharp.Installer.Contracts;

/// <summary>Opens fixed, read-only destinations without passing arbitrary URIs across the UI boundary.</summary>
public interface IInstallerDistributionLinks
{
    /// <summary>Whether the publisher has activated the verified public Store listing.</summary>
    bool HasPublishedListing { get; }

    /// <summary>Opens the listing with a browser fallback when the Store client is unavailable.</summary>
    Task<bool> OpenListingAsync(CancellationToken cancellationToken);

    /// <summary>Opens the user's Installed apps page without starting an uninstall.</summary>
    Task<bool> OpenInstalledAppsAsync(CancellationToken cancellationToken);
}
