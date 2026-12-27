using ClashSharp.Installer.Contracts;

namespace ClashSharp.Installer.Presentation;

public sealed partial class InstallerShellViewModel
{
    private bool _awaitingRemoval;
    private bool _resumeRemoval;

    /// <summary>Starts a fresh uninstall only after the user has reviewed the data-loss warning.</summary>
    public AsyncDelegateCommand ConfirmStandaloneRemovalCommand { get; }

    /// <summary>Returns to maintenance without invoking the backend or changing user preferences.</summary>
    public DelegateCommand DeclineStandaloneRemovalCommand { get; }

    /// <summary>Whether this user is deciding on a fresh removal of the installer-owned application.</summary>
    public bool IsStandaloneRemovalVisible => _awaitingRemoval && !_disposed && !_shutdownRequested && !IsBusy;

    /// <summary>Explains the scope of data loss, taking a separate Store registration into account.</summary>
    public string StandaloneRemovalDetail => _storeInstalled
        ? T("请先导出独立版的订阅和配置。卸载会移除独立版及其本地数据，商店版和它的数据会保留。")
        : T("卸载会移除此账户的独立版及其本地数据。请先导出要保留的订阅和配置。");

    private Task RequestOperationAsync(InstallerOperation? operation)
    {
        if (operation != InstallerOperation.Uninstall || _resumeRemoval)
        {
            return ExecuteOperationAsync(operation);
        }

        lock (_operationSync)
        {
            if (!CanStartOperation || !CanExecuteMutations || _activeCancellation is not null) { return Task.CompletedTask; }
            _awaitingRemoval = true;
        }
        NotifyRemovalDecision();
        return Task.CompletedTask;
    }

    private Task ConfirmStandaloneRemovalAsync()
    {
        lock (_operationSync)
        {
            if (!IsStandaloneRemovalVisible || !CanExecuteMutations
                || (_primaryOperation != InstallerOperation.Uninstall && _secondaryOperation != InstallerOperation.Uninstall))
            {
                return Task.CompletedTask;
            }
            _awaitingRemoval = false;
        }
        // Start the operation before observers can re-enter from the visibility change.
        Task operation = ExecuteOperationAsync(InstallerOperation.Uninstall);
        NotifyRemovalDecision();
        return operation;
    }

    private void DeclineStandaloneRemoval()
    {
        lock (_operationSync)
        {
            if (!IsStandaloneRemovalVisible) { return; }
            _awaitingRemoval = false;
        }
        NotifyRemovalDecision();
    }

    private void NotifyRemovalDecision()
    {
        OnPropertyChanged(nameof(IsOperationSummaryVisible));
        OnPropertyChanged(nameof(CanChangeLanguage));
        NotifyActionVisibility();
        NotifyCommandAvailability();
    }
}
