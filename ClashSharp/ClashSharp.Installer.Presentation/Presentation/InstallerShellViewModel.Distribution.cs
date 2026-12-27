using ClashSharp.Installer.Contracts;
using ClashSharp.Installer.Runtime;

namespace ClashSharp.Installer.Presentation;

public sealed partial class InstallerShellViewModel
{
    private readonly IInstallerDistributionLinks? _distributionLinks;
    private bool _storeInstalled;
    private bool _offerStore;
    private bool _storePreview;
    private string _linkFailure = string.Empty;

    /// <summary>Gets a read-only alternative to running the standalone installer.</summary>
    public AsyncDelegateCommand OpenStoreCommand { get; }

    /// <summary>Gets the link to Windows Installed apps for user-managed channel changes.</summary>
    public AsyncDelegateCommand OpenInstalledAppsCommand { get; }

    /// <summary>Whether there is a public listing and a verified idle channel choice.</summary>
    public bool IsStoreLinkVisible => CanStartOperation && _offerStore && !_storePreview
        && _distributionLinks is { HasPublishedListing: true };

    /// <summary>Whether Windows Settings can be opened for the observed Store package.</summary>
    public bool IsInstalledAppsLinkVisible => CanStartOperation && _storeInstalled && _distributionLinks is not null;

    /// <summary>Gets navigation feedback without replacing installation or recovery guidance.</summary>
    public string LinkFailure
    {
        get => _linkFailure;
        private set => SetProperty(ref _linkFailure, value);
    }

    private void SetDistribution(InstallerRuntimeReadiness readiness)
    {
        _storeInstalled = readiness.Store is not null;
        _storePreview = readiness.Store?.IsPreview == true;
        _offerStore = _storeInstalled || (readiness.ProductState == InstallerProductState.Available && readiness.CanExecute);
        LinkFailure = string.Empty;
    }

    private async Task OpenDistributionLinkAsync(bool installedApps)
    {
        if (_distributionLinks is null || !(installedApps ? IsInstalledAppsLinkVisible : IsStoreLinkVisible)) { return; }
        OperationGeneration? generation = TryBeginOperation();
        if (generation is null) { return; }
        IsBusy = true;
        IsProgressIndeterminate = true;
        ProgressStatus = installedApps ? T("正在打开 Windows 设置…") : T("正在打开 Microsoft Store…");
        bool opened = false;
        try
        {
            opened = installedApps
                ? await _distributionLinks.OpenInstalledAppsAsync(generation.Cancellation.Token)
                : await _distributionLinks.OpenListingAsync(generation.Cancellation.Token);
        }
        catch (Exception exception) when (InstallerPresentationExceptionPolicy.IsRecoverable(exception))
        {
            opened = false;
        }
        finally
        {
            if (IsCurrent(generation))
            {
                LinkFailure = opened || generation.Cancellation.IsCancellationRequested ? string.Empty :
                    T("无法打开页面，请在 Windows 设置或 Microsoft Store 中手动查找 Clash#。");
            }
            CompleteOperation(generation);
        }
    }
}
