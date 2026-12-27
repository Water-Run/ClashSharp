using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Runtime;
using ClashSharp.Installer.Transactions;

namespace ClashSharp.Installer.Presentation.Tests;

public sealed partial class ProductionInstallerRuntimeTests
{
    [Theory]
    [InlineData(false, false, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(false, true, false, true)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)]
    public async Task StoreVersionIsNeverPromotedToInstallerOwnership(bool standalone, bool preview, bool healthy, bool unpublished)
    {
        var store = new InstallerStoreRegistration("2.1.0.225", healthy, preview);
        var backend = new RecordingBackend(new InstallerRuntimeInspection(
            new(true, standalone ? Version : null, false, null) { Store = store }, null, Version)
        {
            PendingUserPreferences = true,
        });
        using var runtime = new ProductionInstallerRuntime(backend);
        InstallerRuntimeReadiness readiness = await runtime.InspectReadinessAsync(CancellationToken.None);

        Assert.Equal(store, readiness.Store);
        Assert.Equal(standalone, readiness.CanExecute);
        Assert.Equal(standalone ? [InstallerOperation.Uninstall] : Array.Empty<InstallerOperation>(), readiness.AllowedOperations);
        Assert.False(readiness.IsUpgrade);
        Assert.False(readiness.CanRestoreOriginal);
        Assert.False(readiness.PendingUserPreferences);
        Assert.Contains(readiness.Capabilities, capability => capability.Detail.Contains(store.Version, StringComparison.Ordinal));

        var links = new Links(!unpublished);
        using var model = new InstallerShellViewModel(runtime, distributionLinks: links);
        await model.RefreshCommand.ExecuteAsync();

        Assert.True(model.IsInstalledAppsLinkVisible);
        Assert.Equal(!preview && !unpublished, model.IsStoreLinkVisible);
        Assert.False(model.IsInstallPreferencesVisible);
        Assert.False(model.IsLaunchApplicationVisible);
        Assert.False(model.IsOwnerTransferActionVisible);
        Assert.False(model.IsRetiredUninstallActionVisible);
        Assert.Equal(standalone, model.IsPrimaryActionVisible);
        Assert.False(model.IsPrimaryActionDefault);
        Assert.False(model.IsSecondaryActionVisible);
        if (standalone) { Assert.Equal("仅卸载独立版", model.PrimaryActionText); }
        await model.OpenInstalledAppsCommand.ExecuteAsync();
        Assert.Equal(1, links.Settings);
        Assert.Empty(backend.Operations);
    }

    [Theory]
    [InlineData(InstallerOperation.Install, false)]
    [InlineData(InstallerOperation.Repair, false)]
    [InlineData(InstallerOperation.Uninstall, true)]
    public async Task OnlyUninstallJournalCanResumeWhileStoreIsPresent(InstallerOperation operation, bool expected)
    {
        InstallerTransactionSnapshot durable = InstallerTransactionSnapshot.Create(InstallerTransactionJournal.Create(Request(operation)));
        var backend = new RecordingBackend(new InstallerRuntimeInspection(
            new(true, null, false, null) { Store = new("1.0.1.2", false, false) }, durable, Version));
        using var runtime = new ProductionInstallerRuntime(backend);
        InstallerRuntimeReadiness readiness = await runtime.InspectReadinessAsync(CancellationToken.None);

        Assert.Equal(expected, readiness.CanExecute);
        Assert.Equal(expected ? [InstallerOperation.Uninstall] : Array.Empty<InstallerOperation>(), readiness.AllowedOperations);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task ListingNavigationCannotStartInstallationOrChangeReadiness(bool published, bool opens, bool failure)
    {
        var backend = new RecordingBackend(Inspection(true, null, false));
        using var runtime = new ProductionInstallerRuntime(backend);
        var links = new Links(published) { Opens = opens };
        using var model = new InstallerShellViewModel(runtime, distributionLinks: links);
        await model.RefreshCommand.ExecuteAsync();
        Assert.True(model.CanExecuteMutations);
        Assert.True(model.IsPrimaryActionDefault);
        Assert.Equal(published, model.IsStoreLinkVisible);
        Assert.Equal(published, model.OpenStoreCommand.CanExecute(null));
        Assert.False(model.IsInstalledAppsLinkVisible);
        string detail = model.StatusDetail;

        await model.OpenStoreCommand.ExecuteAsync();

        Assert.Equal(published ? 1 : 0, links.Listing);
        Assert.Equal(failure, model.LinkFailure.Length > 0);
        Assert.Equal(detail, model.StatusDetail);
        Assert.True(model.CanExecuteMutations);
        Assert.Empty(backend.Operations);
    }

    private sealed class Links(bool published) : IInstallerDistributionLinks
    {
        internal int Listing { get; private set; }
        internal int Settings { get; private set; }
        internal bool Opens { get; init; } = true;
        public bool HasPublishedListing => published;

        public Task<bool> OpenListingAsync(CancellationToken cancellationToken)
        {
            Listing++;
            return Task.FromResult(Opens);
        }

        public Task<bool> OpenInstalledAppsAsync(CancellationToken cancellationToken)
        {
            Settings++;
            return Task.FromResult(Opens);
        }
    }
}
