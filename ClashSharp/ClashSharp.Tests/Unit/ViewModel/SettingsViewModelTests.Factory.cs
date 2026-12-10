using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.Settings;
using ClashSharp.ViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

public sealed partial class SettingsViewModelTests
{
    private static SettingsViewModel CreateTestPage(
        ISettingsStore settings,
        Action<AppLanguage>? applyLanguage = null,
        Action<AppThemeMode>? applyTheme = null,
        Action? restartConnectionSampling = null,
        Action<bool>? applyLaunchAtStartup = null,
        Func<string, string>? getString = null,
        Func<SettingsProxyInformation>? getProxyInformation = null,
        IApplicationErrorSink? errorSink = null,
        Func<CancellationToken, Task<bool>>? isStartupRestoreFallbackRegistered = null,
        Func<Uri, CancellationToken, Task<int>>? testConnectionAsync = null,
        SettingsDiagnosticsViewModel? diagnosticsViewModel = null,
        IMihomoServiceController? mihomoServiceController = null,
        Func<int, CancellationToken, Task<IReadOnlyList<StartupConflictIssue>>>? checkStartupConflictsAsync = null,
        Func<AppAccentColorMode, string, bool>? isAccentColorRestartPending = null,
        Action<string, string, string, string?>? appendLog = null,
        Func<bool, int, CancellationToken, Task>? applyConnectionSamplingAsync = null,
        Func<bool, CancellationToken, Task>? applyLaunchAtStartupAsync = null,
        Func<bool, int, CancellationToken, Task>? applyNetworkSettingsAsync = null,
        Func<AppLanguage, bool>? isDisplayLanguageRestartPending = null,
        Action? clearAllData = null,
        Func<CancellationToken, Task<SettingsDataReplacementResult>>? replaceAllSettingsAsync = null,
        ISettingsRuntimeGroupReset? runtimeGroupReset = null)
    {
        return new SettingsViewModel(settings, applyLanguage ?? (_ => { }), applyTheme ?? (_ => { }),
            getString ?? (key => key),
            getProxyInformation ?? (() => new(string.Empty, false, string.Empty)), errorSink ?? new FakeApplicationErrorSink(),
            () => { }, () => { }, isStartupRestoreFallbackRegistered ?? (_ => Task.FromResult(false)),
            _ => Task.CompletedTask, _ => Task.CompletedTask, testConnectionAsync ?? ((_, _) => Task.FromResult(204)),
            diagnosticsViewModel: diagnosticsViewModel, mihomoServiceController: mihomoServiceController,
            clearAllData: clearAllData, checkStartupConflictsAsync: checkStartupConflictsAsync,
            isAccentColorRestartPending: isAccentColorRestartPending, appendLog: appendLog,
            applyConnectionSamplingAsync: applyConnectionSamplingAsync ?? ((enabled, seconds, token) =>
            {
                token.ThrowIfCancellationRequested();
                restartConnectionSampling?.Invoke();
                return settings.ApplyChangesAsync([Change(SettingsRegistry.Keys.ConnectionSamplingEnabled, enabled),
                    Change(SettingsRegistry.Keys.ConnectionSamplingIntervalSeconds, seconds)], token);
            }),
            applyLaunchAtStartupAsync: applyLaunchAtStartupAsync ?? ((enabled, token) =>
            {
                token.ThrowIfCancellationRequested();
                applyLaunchAtStartup?.Invoke(enabled);
                return settings.ApplyChangesAsync([Change(SettingsRegistry.Keys.LaunchAtStartupEnabled, enabled)], token);
            }),
            applyNetworkSettingsAsync: applyNetworkSettingsAsync ?? ((enabled, port, token) =>
                settings.ApplyChangesAsync([Change(SettingsRegistry.Keys.TransparentProxyEnabled, enabled),
                    Change(SettingsRegistry.Keys.MixedPort, port)], token)),
            supportedLanguages: LocalizationService.GetSupportedLanguages().ToArray(),
            isDisplayLanguageRestartPending: isDisplayLanguageRestartPending,
            replaceAllSettingsAsync: replaceAllSettingsAsync ?? (_ => throw new InvalidOperationException("Unexpected full reset.")),
            runtimeGroupReset: runtimeGroupReset ?? new UnexpectedRuntimeGroupReset());
    }

    private static SettingValueChange Change<T>(SettingKey key, T value) where T : notnull =>
        new(key, SettingsRegistry.Default.Get(key.Value).NormalizeValue(value).Value!);

    private sealed class UnexpectedRuntimeGroupReset : ISettingsRuntimeGroupReset
    {
        public Task<SettingsRuntimeGroupResetResult> ResetRuntimeGroupAsync(
            SettingsResetScope scope, bool transparentProxySupported, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected runtime group reset.");

        public Task<SettingsRuntimeGroupResetResult> RetryRuntimeGroupAsync(
            SettingsRuntimeGroupResetResult previous, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected runtime group retry.");
    }
}
