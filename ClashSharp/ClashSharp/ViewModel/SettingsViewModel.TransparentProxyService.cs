using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    /// <summary>Persists the transparent proxy switch.</summary>
    /// <param name="isEnabled">Switch value.</param>
    public void SetTransparentProxyEnabled(bool isEnabled)
    {
        if (isEnabled && !CanToggleTransparentProxy)
        {
            SetProperty(ref _transparentProxyEnabled, false, nameof(TransparentProxyEnabled));
            return;
        }

        if (SetProperty(ref _transparentProxyEnabled, isEnabled, nameof(TransparentProxyEnabled)))
        {
            RequestNetworkSettingsApply();
        }
    }

    /// <summary>Refreshes the cached mihomo service status.</summary>
    private void RefreshMihomoServiceStatus()
    {
        SetMihomoServiceStatus(_mihomoServiceController.GetLatestStatus());
    }

    private async Task RefreshMihomoServiceStatusAsync(CancellationToken cancellationToken)
    {
        OperationErrorText = string.Empty;
        try
        {
            MihomoServiceStatus status = await _mihomoServiceController.RefreshStatusAsync(cancellationToken);
            SetMihomoServiceStatus(status);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            OperationErrorText = _getString("Application.UnexpectedError");
            throw;
        }
    }

    /// <summary>Sets the cached mihomo service status and dependent bindable values.</summary>
    /// <param name="status">New service status.</param>
    private void SetMihomoServiceStatus(MihomoServiceStatus status)
    {
        _mihomoServiceStatus = status;
        MihomoServiceStatusText = string.IsNullOrWhiteSpace(status.Message)
            ? _getString("MihomoService.Status.Unknown")
            : status.Message;
        MihomoServiceDiagnosticText = RuntimeFailureDiagnostics.Format(
            status.ProvisioningFailureCode ?? status.IpcFailureCode,
            _getString,
            MihomoServiceStatusText);
        OnPropertyChanged(nameof(CanToggleTransparentProxy));
    }
}
