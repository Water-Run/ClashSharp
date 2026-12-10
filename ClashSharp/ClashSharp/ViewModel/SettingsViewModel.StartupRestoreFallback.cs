using System.Threading;
using System.Threading.Tasks;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    /// <summary>Refreshes the startup restore fallback registration status text.</summary>
    public async Task RefreshStartupRestoreFallbackStatusAsync(CancellationToken cancellationToken)
    {
        bool registered = await _isStartupRestoreFallbackRegistered(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _startupRestoreFallbackRegistered = registered;
        NotifyStartupRestoreFallbackState();
    }

    /// <summary>Runs an explicit, visible registration check and keeps its result below the row.</summary>
    /// <param name="cancellationToken">Page operation lifetime.</param>
    public async Task DetectStartupRestoreFallbackAsync(CancellationToken cancellationToken)
    {
        _isCheckingStartupRestoreFallback = true;
        _hasStartupRestoreFallbackCheckResult = false;
        NotifyStartupRestoreFallbackState();
        try
        {
            await Task.WhenAll(
                RefreshStartupRestoreFallbackStatusAsync(cancellationToken),
                Task.Delay(MinimumStartupRestoreFallbackCheckFeedback, cancellationToken));
            _hasStartupRestoreFallbackCheckResult = true;
        }
        finally
        {
            _isCheckingStartupRestoreFallback = false;
            NotifyStartupRestoreFallbackState();
        }
    }

    private void NotifyStartupRestoreFallbackState()
    {
        OnPropertyChanged(nameof(StartupRestoreFallbackStatusText));
        OnPropertyChanged(nameof(IsCheckingStartupRestoreFallback));
        OnPropertyChanged(nameof(HasStartupRestoreFallbackCheckResult));
        OnPropertyChanged(nameof(IsStartupRestoreFallbackRegistered));
        OnPropertyChanged(nameof(IsStartupRestoreFallbackNotRegistered));
        OnPropertyChanged(nameof(StartupRestoreFallbackCheckResultText));
        OnPropertyChanged(nameof(CanRegisterStartupRestoreFallback));
        OnPropertyChanged(nameof(CanRemoveStartupRestoreFallbackRegistration));
    }

    /// <summary>Registers the startup restore fallback helper and refreshes status.</summary>
    public async Task RegisterStartupRestoreFallbackAsync(CancellationToken cancellationToken)
    {
        await _registerStartupRestoreFallback(cancellationToken);
        _hasStartupRestoreFallbackCheckResult = false;
        await RefreshStartupRestoreFallbackStatusAsync(cancellationToken);
    }

    /// <summary>Removes the startup restore fallback registration and refreshes status.</summary>
    public async Task RemoveStartupRestoreFallbackRegistrationAsync(CancellationToken cancellationToken)
    {
        await _removeStartupRestoreFallbackRegistration(cancellationToken);
        _hasStartupRestoreFallbackCheckResult = false;
        await RefreshStartupRestoreFallbackStatusAsync(cancellationToken);
    }
}
