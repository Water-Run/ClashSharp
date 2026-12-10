using System;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;
using ClashSharp.Settings;

namespace ClashSharp.ViewModel;

internal sealed partial class MasterControlViewModel
{
    private async Task ToggleTransparentProxyAsync(CancellationToken cancellationToken)
    {
        InvalidateAfterAction();
        bool desired = !_settings.TransparentProxyEnabled;
        SetLocalizedMessage(nameof(OperationErrorText), null);
        try
        {
            await _actions.DispatchAsync(
                ApplicationActionKind.SetTransparentProxy,
                desired.ToString(),
                cancellationToken);
            await RefreshRuntimeSnapshotAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await RefreshRuntimeSnapshotAsync(CancellationToken.None);
            throw;
        }
        catch (Exception exception)
        {
            await RefreshRuntimeSnapshotAsync(CancellationToken.None);
            SetLocalizedOperationError("Application.UnexpectedError",
                RuntimeFailureDiagnostics.TryExtractCode(exception, out string? diagnosticCode) ? diagnosticCode : null);
            throw;
        }
        finally
        {
            InvalidateAfterAction();
            RefreshTileValues();
        }
    }

    private async Task ToggleStartupLaunchAsync(CancellationToken cancellationToken)
    {
        await ToggleSettingAsync(
            ApplicationActionKind.SetLaunchAtStartup,
            () => _settings.LaunchAtStartupEnabled,
            cancellationToken);
    }

    private async Task ToggleConnectionSamplingAsync(CancellationToken cancellationToken)
    {
        await ToggleSettingAsync(
            ApplicationActionKind.SetConnectionSampling,
            () => _settings.ConnectionSamplingEnabled,
            cancellationToken);
    }

    private async Task ToggleSettingAsync(
        ApplicationActionKind kind,
        Func<bool> getValue,
        CancellationToken cancellationToken)
    {
        bool baseline = getValue();
        bool desired = !baseline;
        SetLocalizedMessage(nameof(OperationErrorText), null);
        try
        {
            await _actions.DispatchAsync(kind, desired.ToString(), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            SetLocalizedOperationError("Application.UnexpectedError");
            throw;
        }
        finally
        {
            RefreshTileValues();
        }
    }

    private async Task TogglePreferenceAsync(
        SettingKey key,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        SetLocalizedMessage(nameof(OperationErrorText), null);
        try
        {
            // Read only after the page queue admits this action; an earlier import may
            // have changed the setting while this tile was waiting.
            bool current = key.Value switch
            {
                nameof(IMasterControlSettings.MainlandChinaUrlBlockingEnabled) => _settings.MainlandChinaUrlBlockingEnabled,
                nameof(IMasterControlSettings.RestoreProxyOnExit) => _settings.RestoreProxyOnExit,
                nameof(IMasterControlSettings.CheckStaleProxyOnStartup) => _settings.CheckStaleProxyOnStartup,
                nameof(IMasterControlSettings.StartupConflictCheckEnabled) => _settings.StartupConflictCheckEnabled,
                nameof(IMasterControlSettings.ShowStartupGuideOnStartup) => _settings.ShowStartupGuideOnStartup,
                _ => throw new ArgumentOutOfRangeException(nameof(key)),
            };
            SettingNormalizationResult normalized = SettingsRegistry.Default.Get(key.Value).NormalizeValue(!current);
            if (!normalized.IsSuccess) { throw new InvalidOperationException(normalized.Error!.Code); }
            await _settings.ApplyChangesAsync([new(key, normalized.Value!)], cancellationToken);
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            if (!ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
            {
                SetLocalizedOperationError("Application.UnexpectedError");
            }
            try
            {
                // Notification can fail after a durable commit. Reflect the stored value,
                // retain the failure, and never compensate by blindly toggling it again.
                RefreshTileValues();
            }
            catch (Exception readFailure) when (!ExceptionGraphClassifier.IsProcessFatal(readFailure))
            {
                SetLocalizedOperationError("Application.UnexpectedError");
                throw new AggregateException(exception, readFailure);
            }
            throw;
        }
        RefreshTileValues();
    }
}
