using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    /// <summary>Executes a Windows-native diagnostic command and updates the target status text.</summary>
    /// <param name="parameter">Command tag in the form "Target:Action"; null is ignored.</param>
    /// <param name="cancellationToken">Cancels the diagnostic operation when requested.</param>
    /// <returns>A task that completes after the diagnostic command is routed.</returns>
    /// <remarks>
    /// Cancellation semantics: Passed through to the diagnostics view model.
    /// Thread / reentrancy: UI callers should use <see cref="WindowsDiagnosticCommand"/> to prevent reentrancy.
    /// </remarks>
    public async Task ExecuteWindowsDiagnosticCommandAsync(object? parameter, CancellationToken cancellationToken)
    {
        if (_diagnosticsViewModel is null)
        {
            return;
        }

        string? commandTag = parameter as string;
        SettingsDiagnosticStatus? status = await _diagnosticsViewModel.ExecuteCommandAsync(commandTag, cancellationToken);
        if (status is SettingsDiagnosticStatus value)
        {
            SetDiagnosticStatus(value);
        }
    }

    /// <summary>Resets all diagnostic status text to the localized not-run value.</summary>
    private void ResetDiagnosticStatusText()
    {
        _diagnosticStatuses.Clear();
        RefreshDiagnosticStatusPresentation();
    }

    /// <summary>Refreshes retained diagnostic text without starting or repeating a diagnostic command.</summary>
    internal void RefreshDiagnosticStatusPresentation()
    {
        OnPropertyChanged(nameof(WslDiagnosticStatusText));
        OnPropertyChanged(nameof(TerminalDiagnosticStatusText));
        OnPropertyChanged(nameof(StoreDiagnosticStatusText));
    }

    private string GetDiagnosticStatusText(WindowsDiagnosticTarget target) =>
        _diagnosticStatuses.TryGetValue(target, out SettingsDiagnosticStatus status)
            ? status.MessageResourceKey is string key ? _getString(key) : status.Message
            : DiagnosticNotRunText;

    /// <summary>Updates the diagnostic status for one target.</summary>
    /// <param name="status">Captured diagnostic result and explicit display provenance.</param>
    private void SetDiagnosticStatus(SettingsDiagnosticStatus status)
    {
        ArgumentNullException.ThrowIfNull(status.Message);
        string property = status.Target switch
        {
            WindowsDiagnosticTarget.Wsl => nameof(WslDiagnosticStatusText),
            WindowsDiagnosticTarget.Terminal => nameof(TerminalDiagnosticStatusText),
            WindowsDiagnosticTarget.MicrosoftStore => nameof(StoreDiagnosticStatusText),
            _ => throw new ArgumentOutOfRangeException(nameof(status), status.Target, "Unsupported Windows diagnostic target."),
        };
        _diagnosticStatuses[status.Target] = status;
        OnPropertyChanged(property);
    }
}
