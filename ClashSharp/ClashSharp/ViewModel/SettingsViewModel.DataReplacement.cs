using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Settings;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    private readonly Func<CancellationToken, Task<SettingsDataReplacementResult>> _replaceAllSettingsAsync;
    private bool _dataReplacementRestartPending;
    private bool _dataReplacementHasWarnings;

    public bool HasDataReplacementWarning => _dataReplacementHasWarnings && !_dataReplacementRestartPending;
    public string DataReplacementWarningText => _getString("Settings.DataReplacement.Warning.Description");

    /// <summary>Projects a committed import while preserving the process's regional restart baseline.</summary>
    public void ReloadAfterDataImport(SettingsDataReplacementResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        PublishDataReplacement(result, CaptureRestartRequiredSettingsBaseline());
    }

    private async Task ResetThroughDataReplacementAsync(CancellationToken cancellationToken)
    {
        RestartRequiredSettingsBaseline baseline = CaptureRestartRequiredSettingsBaseline();
        SettingsDataReplacementResult result;
        try { result = await _replaceAllSettingsAsync(cancellationToken); }
        catch (SettingsDataReplacementRecoveryException)
        {
            // The replacement port has already requested startup recovery. Do not issue another restart
            // or reload repositories while the owning transaction still has admission closed.
            IsResetRecoveryRequired = true;
            _dataReplacementRestartPending = true;
            SetOperationError("Settings.DataReplacement.RecoveryRequired.Description");
            OnPropertyChanged(nameof(HasRestartRequiredSettings));
            throw;
        }

        PublishDataReplacement(result, baseline);
    }

    private void PublishDataReplacement(SettingsDataReplacementResult result, RestartRequiredSettingsBaseline baseline)
    {
        // Warnings belong to this commit. A required process restart survives later successful replacements.
        _dataReplacementRestartPending |= result.RequiresRestart;
        ClearRuntimeGroupResetRetry();
        _dataReplacementHasWarnings = result.Warnings.Count > 0;
        SetOperationError(null);
        ReloadAfterSettingsReset(baseline);
        OnPropertyChanged(nameof(HasRestartRequiredSettings));
        OnPropertyChanged(nameof(HasDataReplacementWarning));
    }
}
