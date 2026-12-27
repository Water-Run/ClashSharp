using ClashSharp.Distribution;
using ClashSharp.Service;
using ClashSharp.Settings;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.Services;

public sealed class DistributionChannelTests
{
    [Fact]
    public void InitialReleaseHasNoPublicStoreProduct()
    {
        Assert.Null(MicrosoftStoreCatalog.Current.Product);
        Assert.Equal(AppDistribution.IsStorePreview, AppDistribution.IsStore);
    }

    [Fact]
    public void PreviewIsNeverALiveStoreLink()
    {
        StoreProduct preview = MicrosoftStoreCatalog.Current.Preview;
        Assert.False(preview.Published);
        Assert.Null(preview.StoreUri);
        Assert.Null(preview.Listing);
        Assert.Null(preview.ProductId);
        Assert.Equal("WaterRun.ClashSharp.StorePreview_p0ne6qnv360kj", preview.PackageFamilyName);
    }

    [Fact]
    public async Task CompiledChannelDeterminesUpdatesAndServiceAccess()
    {
        IApplicationUpdateChecker checker = ApplicationUpdateCheckerFactory.Create("1.0.0");
        Assert.Equal("1.0.0", checker.CurrentVersion);
        if (!AppDistribution.IsStore)
        {
            Assert.False(AppDistribution.IsStorePreview);
            Assert.Null(AppDistribution.StoreIdentity);
            Assert.IsType<GitHubReleaseUpdateChecker>(checker);
            return;
        }

        Assert.IsType<StoreManagedUpdateChecker>(checker);
        Assert.Equal(ApplicationUpdateAvailability.StoreManaged, (await checker.CheckAsync(CancellationToken.None)).Availability);
        Assert.Equal(MihomoServiceIpcEndpoint.StoreEditionCode, MihomoServiceIpcEndpoint.LoadForCurrentUser().ProvisioningFailureCode);
        Assert.Equal(InstallerTransactionState.Clear, new InstallerTransactionStateReader("relative").Read());
        if (AppDistribution.IsStorePreview)
        {
            Assert.Equal(MicrosoftStoreCatalog.Current.Preview, AppDistribution.StoreIdentity);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoreDisablesImportedAndResetTransparentProxyValues(bool input)
    {
        SettingDefinition definition = SettingsRegistry.Default.Get(SettingsRegistry.Keys.TransparentProxyEnabled.Value);
        Assert.Equal(!AppDistribution.IsStore, definition.DefaultValue.Get<bool>());
        Assert.False(definition.SafeFallback.Get<bool>());
        Assert.Equal(!AppDistribution.IsStore && input, definition.NormalizeValue(input).Value!.Get<bool>());
        Assert.Equal(!AppDistribution.IsStore && input, definition.Normalize(input ? "true" : "false").Value!.Get<bool>());
        Assert.Equal(!AppDistribution.IsStore, definition.AllowedValues.Any(value => value.Get<bool>()));
        Assert.False(definition.Normalize("on").IsSuccess);
        Assert.False(definition.NormalizeValue(1).IsSuccess);
    }

    [Fact]
    public async Task StoreCheckerDoesNotPublishACurrentOrOutdatedVerdict()
    {
        var checker = new StoreManagedUpdateChecker("1.0.0");
        ApplicationUpdateCheckResult result = await checker.CheckAsync(CancellationToken.None);
        Assert.Equal(ApplicationUpdateAvailability.StoreManaged, result.Availability);
        Assert.Null(result.LatestVersion);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => checker.CheckAsync(cancellation.Token));
    }
}
