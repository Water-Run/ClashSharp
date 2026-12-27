using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Runtime;

namespace ClashSharp.Installer.Presentation.Tests;

public sealed class InstallerRemovalConfirmationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeclineAndShutdownNeverAuthorizeAnUninstall(bool both)
    {
        var runtime = new ScriptedInstallerRuntime
        {
            SupportsCertificateRetention = true,
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(InstallerProductState.Installed,
                allowedOperations: both ? [InstallerOperation.Uninstall] : [InstallerOperation.Repair, InstallerOperation.Uninstall]) with
            {
                Store = both ? new InstallerStoreRegistration("1.0.0.98", true, false) : null,
            }),
        };
        using var model = new InstallerShellViewModel(runtime);
        await model.InitializeAsync();
        var remove = both ? model.PrimaryActionCommand : model.SecondaryActionCommand;
        model.RemovePackageCertificates = false;

        await remove.ExecuteAsync();
        Assert.True(model.IsStandaloneRemovalVisible);
        Assert.False(model.IsOperationSummaryVisible);
        Assert.False(model.IsCertificateRemovalVisible);
        Assert.False(model.IsPrimaryActionDefault);
        Assert.False(model.IsLaunchApplicationVisible);
        Assert.False(model.IsBusy);
        Assert.False(model.CanChangeLanguage);
        Assert.False(model.RefreshCommand.CanExecute(null));
        Assert.False(model.PrimaryActionCommand.CanExecute(null));
        Assert.False(model.SecondaryActionCommand.CanExecute(null));
        Assert.Contains("导出", model.StandaloneRemovalDetail, StringComparison.Ordinal);
        Assert.Equal(both, model.StandaloneRemovalDetail.Contains("商店版", StringComparison.Ordinal));
        await remove.ExecuteAsync();
        await model.RefreshCommand.ExecuteAsync();
        model.DeclineStandaloneRemovalCommand.Execute(null);
        await model.ConfirmStandaloneRemovalCommand.ExecuteAsync();
        Assert.False(model.IsStandaloneRemovalVisible);
        Assert.True(model.IsOperationSummaryVisible);
        Assert.True(model.IsCertificateRemovalVisible);
        Assert.False(model.RemovePackageCertificates);
        Assert.Equal(1, runtime.InspectionCount);
        Assert.Empty(runtime.Operations);

        await remove.ExecuteAsync();
        model.RequestShutdown();
        Assert.False(model.ConfirmStandaloneRemovalCommand.CanExecute(null));
        await model.ConfirmStandaloneRemovalCommand.ExecuteAsync();
        Assert.Empty(runtime.Operations);
    }

    [Fact]
    public async Task ConfirmIsSingleUseAndCannotRunBeforeTheWarning()
    {
        var runtime = new ScriptedInstallerRuntime
        {
            Inspect = _ => Task.FromResult(InstallerPresentationTestData.Readiness(InstallerProductState.Installed)),
        };
        using var model = new InstallerShellViewModel(runtime);
        await model.InitializeAsync();
        await model.ConfirmStandaloneRemovalCommand.ExecuteAsync();
        Assert.Empty(runtime.Operations);
        await model.SecondaryActionCommand.ExecuteAsync();
        await model.ConfirmStandaloneRemovalCommand.ExecuteAsync();
        await model.ConfirmStandaloneRemovalCommand.ExecuteAsync();
        Assert.Equal(InstallerOperation.Uninstall, Assert.Single(runtime.Operations));
        Assert.False(model.IsStandaloneRemovalVisible);
    }
}
