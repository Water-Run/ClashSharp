using ClashSharp.Distribution;
using ClashSharp.Installer.Contracts;
using Windows.System;

namespace ClashSharp.Installer.Windows.Execution;

/// <summary>Provides only the signed distribution catalog's listing and Windows Installed apps.</summary>
public sealed class WindowsInstallerDistributionLinks : IInstallerDistributionLinks
{
    private static readonly Uri InstalledApps = new("ms-settings:appsfeatures");
    private readonly StoreProduct? _product;
    private readonly Func<Uri, Task<bool>> _open;

    /// <summary>Creates the Windows launcher over the embedded catalog.</summary>
    public WindowsInstallerDistributionLinks()
        : this(MicrosoftStoreCatalog.Current.Product, static async uri => await Launcher.LaunchUriAsync(uri))
    {
    }

    internal WindowsInstallerDistributionLinks(StoreProduct? product, Func<Uri, Task<bool>> open)
    {
        _product = product;
        _open = open;
    }

    /// <inheritdoc />
    public bool HasPublishedListing => _product?.Listing is not null;

    /// <inheritdoc />
    public async Task<bool> OpenListingAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return _product?.StoreUri is { } native && _product.Listing is { } web
            && (await TryOpenAsync(native, cancellationToken) || await TryOpenAsync(web, cancellationToken));
    }

    /// <inheritdoc />
    public Task<bool> OpenInstalledAppsAsync(CancellationToken cancellationToken) =>
        TryOpenAsync(InstalledApps, cancellationToken);

    private async Task<bool> TryOpenAsync(Uri uri, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return await _open(uri);
        }
        catch (Exception exception) when (!InstallerExceptionPolicy.IsProcessFatal(exception)
            && !cancellationToken.IsCancellationRequested)
        {
            return false;
        }
    }
}
