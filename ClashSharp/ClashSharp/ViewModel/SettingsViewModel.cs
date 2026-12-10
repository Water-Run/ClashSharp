using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using ClashSharp.Settings;

namespace ClashSharp.ViewModel;

/// <summary>Owns user-editable settings state and persistence for the settings page.</summary>
/// <remarks>
/// Invariants: Numeric values exposed by properties remain within the persisted settings range.
/// Thread safety: Not thread-safe; intended for UI-thread use.
/// Side effects: Set methods persist values and may trigger injected application callbacks.
/// </remarks>
internal sealed partial class SettingsViewModel : ObservableObject
{
    private const string DefaultAppAccentColorValue = "#FF0078D4";
    private const int MinConnectionSamplingIntervalSeconds = 3;
    private const int MaxConnectionSamplingIntervalSeconds = 300;
    internal const string DefaultConnectionTestProxyUrl1 = "https://www.google.com";
    internal const string DefaultConnectionTestProxyUrl2 = "https://github.com";
    internal const string DefaultConnectionTestDirectUrl = "https://www.baidu.com";
    private const string DefaultTrayVisibleFeatureIds = "status,mode,pages,transparent-proxy,settings,safe-exit";

    public static IReadOnlyList<SettingsTrayFeatureDefinition> TrayFeatureDefinitions { get; } =
    [
        new("status", "Settings.Tray.Feature.Status", "Settings.Tray.Feature.Status.Description", "\uE946"),
        new("mode", "Settings.Tray.Feature.Mode", "Settings.Tray.Feature.Mode.Description", "\uE8AB"),
        new("pages", "Settings.Tray.Feature.Pages", "Settings.Tray.Feature.Pages.Description", "\uE8A7"),
        new("transparent-proxy", "Settings.Tray.Feature.TransparentProxy", "Settings.Tray.Feature.TransparentProxy.Description", "\uE968"),
        new("settings", "Settings.Tray.Feature.Settings", "Settings.Tray.Feature.Settings.Description", "\uE713"),
        new("safe-exit", "Settings.Tray.Feature.SafeExit", "Settings.Tray.Feature.SafeExit.Description", "\uE8BB"),
    ];

    private static readonly (string ResourceKey, string[] Hosts)[] KnownConnectionTestUrlHosts =
    [
        ("Settings.ConnectionTestUrl.Provider.Google", ["google.com"]),
        ("Settings.ConnectionTestUrl.Provider.GitHub", ["github.com"]),
        ("Settings.ConnectionTestUrl.Provider.Baidu", ["baidu.com"]),
        ("Settings.ConnectionTestUrl.Provider.Bilibili", ["bilibili.com", "b23.tv"]),
        ("Settings.ConnectionTestUrl.Provider.Zhihu", ["zhihu.com"]),
        ("Settings.ConnectionTestUrl.Provider.YouTube", ["youtube.com", "youtu.be"]),
        ("Settings.ConnectionTestUrl.Provider.ChatGPT", ["chatgpt.com", "chat.openai.com"]),
        ("Settings.ConnectionTestUrl.Provider.OpenAI", ["openai.com", "platform.openai.com", "api.openai.com"]),
    ];

    /// <summary>Persistent settings store used by this view model.</summary>
    private readonly ISettingsStore _settings;

    /// <summary>Unexpected error sink used by handled operations that still require diagnostics.</summary>
    private readonly IApplicationErrorSink _errorSink;

    /// <summary>Callback invoked when the display language changes.</summary>
    private readonly Action<AppLanguage> _applyLanguage;

    /// <summary>Callback invoked when the display style changes.</summary>
    private readonly Action<AppThemeMode> _applyTheme;

    /// <summary>Callback invoked when the application accent color changes.</summary>
    private readonly Action<AppAccentColorMode, string> _applyAccentColor;

    /// <summary>Owns startup registration, preference commit, and compensation outside the page.</summary>
    private readonly Func<bool, CancellationToken, Task> _applyLaunchAtStartupAsync;

    /// <summary>Callback invoked when background connection sampling settings change.</summary>
    private readonly Func<bool, int, CancellationToken, Task> _applyConnectionSamplingAsync;

    /// <summary>Applies requested TUN and mixed-port values through the verified runtime transaction.</summary>
    private readonly Func<bool, int, CancellationToken, Task> _applyNetworkSettingsAsync;

    /// <summary>Drains process-wide mutations for full settings commit and compensation.</summary>
    private readonly Func<CancellationToken, ValueTask<ISettingsDestructiveRuntimeScope>>
        _beginDestructiveRuntimeMutationAsync;

    private bool _pendingLaunchAtStartup;

    private int _launchAtStartupRevision;

    private int _appliedLaunchAtStartupRevision;

    private Task _launchAtStartupRequeueTask = Task.CompletedTask;

    private ConnectionSamplingSettings _pendingConnectionSampling = new(true, 30);

    private int _appliedConnectionSamplingRevision;

    private Task _connectionSamplingRequeueTask = Task.CompletedTask;

    private int _connectionSamplingRevision;

    private bool _appliedTransparentProxyEnabled;

    private int _appliedMixedPort;

    private int _networkSettingsRevision;

    private int _appliedNetworkSettingsRevision;

    private readonly SemaphoreSlim _networkSettingsGate = new(1, 1);

    /// <summary>Serializes retained reset commit points within this view model.</summary>
    private readonly SemaphoreSlim _resetSettingsGate = new(1, 1);

    private Task _networkSettingsRequeueTask = Task.CompletedTask;

    /// <summary>Localization resolver used by bindable settings labels.</summary>
    private readonly Func<string, string> _getString;

    /// <summary>Immutable supported-language catalog supplied by the composition boundary.</summary>
    private readonly IReadOnlyList<(AppLanguage Language, string DisplayName)> _supportedLanguages;

    /// <summary>Proxy information snapshot provider used by the proxy information card.</summary>
    private readonly Func<SettingsProxyInformation> _getProxyInformation;

    /// <summary>Connection-test HTTP probe.</summary>
    private readonly Func<Uri, CancellationToken, Task<int>> _testConnectionAsync;

    /// <summary>Callback invoked when a connection-test target times out.</summary>
    private readonly Action<string> _notifyConnectionTestTimeout;

    /// <summary>Runtime log sink used for settings actions that produce diagnostics.</summary>
    private readonly Action<string, string, string, string?> _appendLog;

    /// <summary>Callback that resets persisted settings.</summary>
    private readonly Action _resetAllSettings;

    /// <summary>Starts a reset generation while retaining the complete previous settings snapshot.</summary>
    private readonly Func<ISettingsResetTransactionReceipt> _beginResetSettings;

    /// <summary>Callback that clears all local application data.</summary>
    private readonly Func<CancellationToken, Task> _clearAllDataAsync;

    private readonly Action _exitApplication;

    private readonly Action _restartApplication;

    /// <summary>Requests the mandatory process restart used after reset compensation cannot converge.</summary>
    private readonly Func<bool> _requestResetRecoveryRestart;

    private readonly Func<CancellationToken, Task<bool>> _isStartupRestoreFallbackRegistered;

    private readonly Func<CancellationToken, Task> _registerStartupRestoreFallback;

    private readonly Func<CancellationToken, Task> _removeStartupRestoreFallbackRegistration;

    /// <summary>Startup conflict checker.</summary>
    private readonly Func<int, CancellationToken, Task<IReadOnlyList<StartupConflictIssue>>> _checkStartupConflictsAsync;

    /// <summary>Compares desired accent color settings against the currently applied app accent state.</summary>
    private readonly Func<AppAccentColorMode, string, bool> _isAccentColorRestartPending;

    /// <summary>Compares the persisted language choice against the language used by the running app.</summary>
    private readonly Func<AppLanguage, bool> _isDisplayLanguageRestartPending;

    /// <summary>Diagnostics command router used by Windows-native diagnostic buttons.</summary>
    private readonly SettingsDiagnosticsViewModel? _diagnosticsViewModel;

    /// <summary>Mihomo service controller used by transparent proxy settings.</summary>
    private readonly IMihomoServiceController _mihomoServiceController;

#if UNIT_TESTS
    private static IReadOnlyList<(AppLanguage Language, string DisplayName)> TestSupportedLanguages { get; } =
        Array.AsReadOnly<(AppLanguage Language, string DisplayName)>(
        [
            (AppLanguage.AutoDetect, "Auto"),
            (AppLanguage.SimplifiedChinese, "简体中文"),
            (AppLanguage.TraditionalChinese, "繁體中文"),
            (AppLanguage.English, "English"),
            (AppLanguage.Russian, "Русский"),
            (AppLanguage.French, "Français"),
            (AppLanguage.German, "Deutsch"),
            (AppLanguage.Persian, "فارسی"),
            (AppLanguage.Korean, "한국어"),
        ]);

    private static void NoOpLifecycleAction()
    {
    }

    private static Task<int> SuccessfulConnectionTestAsync(Uri uri, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(uri);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(204);
    }

    /// <summary>Initializes a test-facing settings view model with the smallest dependency set.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action restartConnectionSampling)
        : this(
            settings,
            applyLanguage,
            _ => { },
            restartConnectionSampling,
            _ => { },
            key => key,
            () => new SettingsProxyInformation(string.Empty, false, string.Empty),
            TestOnlyApplicationErrorSink.Shared,
            NoOpLifecycleAction,
            NoOpLifecycleAction,
            static _ => Task.FromResult(false),
            static _ => Task.CompletedTask,
            static _ => Task.CompletedTask,
            SuccessfulConnectionTestAsync)
    {
    }

    /// <summary>Initializes a test-facing settings view model with language and theme callbacks.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action<AppThemeMode> applyTheme,
        Action restartConnectionSampling)
        : this(
            settings,
            applyLanguage,
            applyTheme,
            restartConnectionSampling,
            _ => { },
            key => key,
            () => new SettingsProxyInformation(string.Empty, false, string.Empty),
            TestOnlyApplicationErrorSink.Shared,
            NoOpLifecycleAction,
            NoOpLifecycleAction,
            static _ => Task.FromResult(false),
            static _ => Task.CompletedTask,
            static _ => Task.CompletedTask,
            SuccessfulConnectionTestAsync)
    {
    }

    /// <summary>Initializes a test-facing settings view model with an explicit mihomo service controller.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action restartConnectionSampling,
        IMihomoServiceController mihomoServiceController)
        : this(
            settings,
            applyLanguage,
            _ => { },
            restartConnectionSampling,
            _ => { },
            key => key,
            () => new SettingsProxyInformation(string.Empty, false, string.Empty),
            TestOnlyApplicationErrorSink.Shared,
            NoOpLifecycleAction,
            NoOpLifecycleAction,
            static _ => Task.FromResult(false),
            static _ => Task.CompletedTask,
            static _ => Task.CompletedTask,
            SuccessfulConnectionTestAsync,
            mihomoServiceController: mihomoServiceController)
    {
    }

    /// <summary>Initializes a test-facing settings view model with a localization resolver.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action restartConnectionSampling,
        Func<string, string> getString)
        : this(
            settings,
            applyLanguage,
            _ => { },
            restartConnectionSampling,
            _ => { },
            getString,
            () => new SettingsProxyInformation(string.Empty, false, string.Empty),
            TestOnlyApplicationErrorSink.Shared,
            NoOpLifecycleAction,
            NoOpLifecycleAction,
            static _ => Task.FromResult(false),
            static _ => Task.CompletedTask,
            static _ => Task.CompletedTask,
            SuccessfulConnectionTestAsync)
    {
    }

    /// <summary>Initializes a test-facing settings view model with launch-at-startup behavior.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action<AppThemeMode> applyTheme,
        Action restartConnectionSampling,
        Action<bool> applyLaunchAtStartup)
        : this(
            settings,
            applyLanguage,
            applyTheme,
            restartConnectionSampling,
            applyLaunchAtStartup,
            key => key,
            () => new SettingsProxyInformation(string.Empty, false, string.Empty),
            TestOnlyApplicationErrorSink.Shared,
            NoOpLifecycleAction,
            NoOpLifecycleAction,
            static _ => Task.FromResult(false),
            static _ => Task.CompletedTask,
            static _ => Task.CompletedTask,
            SuccessfulConnectionTestAsync)
    {
    }

    /// <summary>Initializes a test-facing settings view model with proxy information.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action restartConnectionSampling,
        Func<string, string> getString,
        Func<SettingsProxyInformation> getProxyInformation,
        SettingsDiagnosticsViewModel? diagnosticsViewModel = null)
        : this(
            settings,
            applyLanguage,
            _ => { },
            restartConnectionSampling,
            _ => { },
            getString,
            getProxyInformation,
            TestOnlyApplicationErrorSink.Shared,
            NoOpLifecycleAction,
            NoOpLifecycleAction,
            static _ => Task.FromResult(false),
            static _ => Task.CompletedTask,
            static _ => Task.CompletedTask,
            SuccessfulConnectionTestAsync,
            diagnosticsViewModel)
    {
    }
#endif

    /// <summary>Initializes a new settings view model with localization, theme, startup, and proxy information providers.</summary>
    public SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action<AppThemeMode> applyTheme,
        Action restartConnectionSampling,
        Action<bool> applyLaunchAtStartup,
        Func<string, string> getString,
        Func<SettingsProxyInformation> getProxyInformation,
        IApplicationErrorSink errorSink,
        Action exitApplication,
        Action restartApplication,
        Func<CancellationToken, Task<bool>> isStartupRestoreFallbackRegistered,
        Func<CancellationToken, Task> registerStartupRestoreFallback,
        Func<CancellationToken, Task> removeStartupRestoreFallbackRegistration,
        Func<Uri, CancellationToken, Task<int>> testConnectionAsync,
        SettingsDiagnosticsViewModel? diagnosticsViewModel = null,
        IMihomoServiceController? mihomoServiceController = null,
        Action<AppAccentColorMode, string>? applyAccentColor = null,
        Action? resetAllSettings = null,
        Action? clearAllData = null,
        Func<int, CancellationToken, Task<IReadOnlyList<StartupConflictIssue>>>? checkStartupConflictsAsync = null,
        Func<AppAccentColorMode, string, bool>? isAccentColorRestartPending = null,
        Action<string>? notifyConnectionTestTimeout = null,
        Action<string, string, string, string?>? appendLog = null,
        Func<bool, int, CancellationToken, Task>? applyConnectionSamplingAsync = null,
        Func<bool, CancellationToken, Task>? applyLaunchAtStartupAsync = null,
        Func<CancellationToken, Task>? clearAllDataAsync = null,
        IReadOnlyList<(AppLanguage Language, string DisplayName)>? supportedLanguages = null,
        Func<bool, int, CancellationToken, Task>? applyNetworkSettingsAsync = null,
        Func<bool>? requestResetRecoveryRestart = null,
        Func<CancellationToken, ValueTask<ISettingsDestructiveRuntimeScope>>?
            beginDestructiveRuntimeMutationAsync = null,
        Func<ISettingsResetTransactionReceipt>? beginResetSettings = null,
        Func<AppLanguage, bool>? isDisplayLanguageRestartPending = null,
        Func<CancellationToken, Task<SettingsDataReplacementResult>>? replaceAllSettingsAsync = null,
        ISettingsRuntimeGroupReset? runtimeGroupReset = null,
        Action? requireSettingsRestart = null,
        IUserOperationNotifications? notifications = null)
        : this(
            settings,
            applyLanguage,
            applyTheme,
            restartConnectionSampling,
            applyLaunchAtStartup,
            getString,
            getProxyInformation,
            errorSink,
            diagnosticsViewModel,
            mihomoServiceController,
            applyAccentColor,
            testConnectionAsync,
            resetAllSettings,
            clearAllData,
            checkStartupConflictsAsync,
            isAccentColorRestartPending,
            notifyConnectionTestTimeout,
            appendLog,
            applyConnectionSamplingAsync,
            applyLaunchAtStartupAsync,
            clearAllDataAsync,
            exitApplication,
            restartApplication,
            isStartupRestoreFallbackRegistered,
            registerStartupRestoreFallback,
            removeStartupRestoreFallbackRegistration,
            supportedLanguages,
            applyNetworkSettingsAsync,
            requestResetRecoveryRestart,
            beginDestructiveRuntimeMutationAsync,
            beginResetSettings,
            isDisplayLanguageRestartPending,
            replaceAllSettingsAsync,
            runtimeGroupReset,
            requireSettingsRestart,
            notifications)
    {
    }

    /// <summary>Initializes a new settings view model with localization, theme, startup, lifecycle, and proxy information providers.</summary>
    private SettingsViewModel(
        ISettingsStore settings,
        Action<AppLanguage> applyLanguage,
        Action<AppThemeMode> applyTheme,
        Action restartConnectionSampling,
        Action<bool> applyLaunchAtStartup,
        Func<string, string> getString,
        Func<SettingsProxyInformation> getProxyInformation,
        IApplicationErrorSink errorSink,
        SettingsDiagnosticsViewModel? diagnosticsViewModel,
        IMihomoServiceController? mihomoServiceController,
        Action<AppAccentColorMode, string>? applyAccentColor,
        Func<Uri, CancellationToken, Task<int>>? testConnectionAsync,
        Action? resetAllSettings,
        Action? clearAllData,
        Func<int, CancellationToken, Task<IReadOnlyList<StartupConflictIssue>>>? checkStartupConflictsAsync,
        Func<AppAccentColorMode, string, bool>? isAccentColorRestartPending,
        Action<string>? notifyConnectionTestTimeout,
        Action<string, string, string, string?>? appendLog,
        Func<bool, int, CancellationToken, Task>? applyConnectionSamplingAsync,
        Func<bool, CancellationToken, Task>? applyLaunchAtStartupAsync,
        Func<CancellationToken, Task>? clearAllDataAsync,
        Action? exitApplication,
        Action? restartApplication,
        Func<CancellationToken, Task<bool>>? isStartupRestoreFallbackRegistered,
        Func<CancellationToken, Task>? registerStartupRestoreFallback,
        Func<CancellationToken, Task>? removeStartupRestoreFallbackRegistration,
        IReadOnlyList<(AppLanguage Language, string DisplayName)>? supportedLanguages,
        Func<bool, int, CancellationToken, Task>? applyNetworkSettingsAsync,
        Func<bool>? requestResetRecoveryRestart,
        Func<CancellationToken, ValueTask<ISettingsDestructiveRuntimeScope>>?
            beginDestructiveRuntimeMutationAsync = null,
        Func<ISettingsResetTransactionReceipt>? beginResetSettings = null,
        Func<AppLanguage, bool>? isDisplayLanguageRestartPending = null,
        Func<CancellationToken, Task<SettingsDataReplacementResult>>? replaceAllSettingsAsync = null,
        ISettingsRuntimeGroupReset? runtimeGroupReset = null,
        Action? requireSettingsRestart = null,
        IUserOperationNotifications? notifications = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _requireSettingsRestart = requireSettingsRestart ?? (() => { });
        _operationNotifications = new(notifications);
        _userNotifications = notifications;
#if UNIT_TESTS
        _replaceAllSettingsAsync = replaceAllSettingsAsync;
        _runtimeGroupReset = runtimeGroupReset;
#else
        _replaceAllSettingsAsync = replaceAllSettingsAsync ?? throw new ArgumentNullException(nameof(replaceAllSettingsAsync));
        _runtimeGroupReset = runtimeGroupReset ?? throw new ArgumentNullException(nameof(runtimeGroupReset));
#endif
        _errorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
        _applyLanguage = applyLanguage ?? throw new ArgumentNullException(nameof(applyLanguage));
        _applyTheme = applyTheme ?? throw new ArgumentNullException(nameof(applyTheme));
        _applyAccentColor = applyAccentColor ?? ((_, _) => { });
        ArgumentNullException.ThrowIfNull(applyLaunchAtStartup);
        ArgumentNullException.ThrowIfNull(restartConnectionSampling);
#if UNIT_TESTS
        _applyLaunchAtStartupAsync = applyLaunchAtStartupAsync ?? (async (isEnabled, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            applyLaunchAtStartup(isEnabled);
            await settings.ApplyChangesAsync([CreatePreferenceChange(SettingsRegistry.Keys.LaunchAtStartupEnabled, isEnabled)], cancellationToken);
        });
#else
        _applyLaunchAtStartupAsync = applyLaunchAtStartupAsync
            ?? throw new ArgumentNullException(nameof(applyLaunchAtStartupAsync));
#endif
#if UNIT_TESTS
        _applyConnectionSamplingAsync = applyConnectionSamplingAsync ?? (async (enabled, intervalSeconds, cancellationToken) =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            restartConnectionSampling();
            await settings.ApplyChangesAsync(
                [CreatePreferenceChange(SettingsRegistry.Keys.ConnectionSamplingEnabled, enabled),
                 CreatePreferenceChange(SettingsRegistry.Keys.ConnectionSamplingIntervalSeconds, intervalSeconds)], cancellationToken);
        });
#else
        _applyConnectionSamplingAsync = applyConnectionSamplingAsync
            ?? throw new ArgumentNullException(nameof(applyConnectionSamplingAsync));
#endif
#if UNIT_TESTS
        _applyNetworkSettingsAsync = applyNetworkSettingsAsync
            ?? ((transparentProxyEnabled, mixedPort, cancellationToken) => settings.ApplyChangesAsync(
                [CreatePreferenceChange(SettingsRegistry.Keys.TransparentProxyEnabled, transparentProxyEnabled),
                 CreatePreferenceChange(SettingsRegistry.Keys.MixedPort, mixedPort)], cancellationToken));
#else
        _applyNetworkSettingsAsync = applyNetworkSettingsAsync
            ?? throw new ArgumentNullException(nameof(applyNetworkSettingsAsync));
#endif
        _resetAllSettings = resetAllSettings ?? (() => { });
        _beginResetSettings = beginResetSettings
            ?? new Func<ISettingsResetTransactionReceipt>(
                () => new LegacySettingsResetTransactionReceipt(_resetAllSettings));
#if UNIT_TESTS
        _beginDestructiveRuntimeMutationAsync = beginDestructiveRuntimeMutationAsync
            ?? (cancellationToken =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return ValueTask.FromResult<ISettingsDestructiveRuntimeScope>(
                    new PassthroughDestructiveRuntimeScope(
                        _applyLaunchAtStartupAsync,
                        cancellationToken => _applyConnectionSamplingAsync(
                            settings.ConnectionSamplingEnabled,
                            settings.ConnectionSamplingIntervalSeconds,
                            cancellationToken),
                        _applyNetworkSettingsAsync,
                        () => _beginResetSettings(),
                        (snapshot, token) => settings.ApplyChangesAsync(
                            [CreatePreferenceChange(SettingsRegistry.Keys.DisplayLanguage, snapshot.DisplayLanguage),
                             CreatePreferenceChange(SettingsRegistry.Keys.AppThemeMode, snapshot.AppThemeMode),
                             CreatePreferenceChange(SettingsRegistry.Keys.AppAccentColorMode, snapshot.AppAccentColorMode),
                             CreatePreferenceChange(SettingsRegistry.Keys.AppAccentColorValue, snapshot.AppAccentColorValue),
                             CreatePreferenceChange(SettingsRegistry.Keys.LaunchAtStartupEnabled, snapshot.LaunchAtStartupEnabled),
                             CreatePreferenceChange(SettingsRegistry.Keys.ConnectionSamplingEnabled, snapshot.ConnectionSamplingEnabled),
                             CreatePreferenceChange(SettingsRegistry.Keys.ConnectionSamplingIntervalSeconds, snapshot.ConnectionSamplingIntervalSeconds),
                             CreatePreferenceChange(SettingsRegistry.Keys.CurrentMode, snapshot.CurrentMode),
                             CreatePreferenceChange(SettingsRegistry.Keys.ActiveProfileId, snapshot.ActiveProfileId),
                             CreatePreferenceChange(SettingsRegistry.Keys.TransparentProxyEnabled, snapshot.TransparentProxyEnabled),
                             CreatePreferenceChange(SettingsRegistry.Keys.MixedPort, snapshot.MixedPort)], token)));
            });
#else
        _beginDestructiveRuntimeMutationAsync = beginDestructiveRuntimeMutationAsync
            ?? (_ => throw new InvalidOperationException("Legacy runtime reset scopes are unavailable in production."));
#endif
        _getString = getString ?? throw new ArgumentNullException(nameof(getString));
#if UNIT_TESTS
        supportedLanguages ??= TestSupportedLanguages;
#endif
        ArgumentNullException.ThrowIfNull(supportedLanguages);
        _supportedLanguages = Array.AsReadOnly(supportedLanguages.ToArray());
        _getProxyInformation = getProxyInformation ?? throw new ArgumentNullException(nameof(getProxyInformation));
        _testConnectionAsync = testConnectionAsync ?? throw new ArgumentNullException(nameof(testConnectionAsync));
        _notifyConnectionTestTimeout = notifyConnectionTestTimeout ?? (_ => { });
        _appendLog = appendLog ?? ((_, _, _, _) => { });
        _clearAllDataAsync = clearAllDataAsync ?? (cancellationToken =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            clearAllData?.Invoke();
            return Task.CompletedTask;
        });
        _exitApplication = exitApplication ?? throw new ArgumentNullException(nameof(exitApplication));
        _restartApplication = restartApplication ?? throw new ArgumentNullException(nameof(restartApplication));
        _requestResetRecoveryRestart = requestResetRecoveryRestart ?? (() =>
        {
            _restartApplication();
            return true;
        });
        _isStartupRestoreFallbackRegistered = isStartupRestoreFallbackRegistered
            ?? throw new ArgumentNullException(nameof(isStartupRestoreFallbackRegistered));
        _registerStartupRestoreFallback = registerStartupRestoreFallback
            ?? throw new ArgumentNullException(nameof(registerStartupRestoreFallback));
        _removeStartupRestoreFallbackRegistration = removeStartupRestoreFallbackRegistration
            ?? throw new ArgumentNullException(nameof(removeStartupRestoreFallbackRegistration));
        _checkStartupConflictsAsync = checkStartupConflictsAsync
            ?? ((_, cancellationToken) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult<IReadOnlyList<StartupConflictIssue>>([]);
            });
        _isAccentColorRestartPending = isAccentColorRestartPending ?? IsAccentColorChangedSinceLoad;
        _isDisplayLanguageRestartPending = isDisplayLanguageRestartPending
            ?? (language => language != _loadedDisplayLanguage);
        _diagnosticsViewModel = diagnosticsViewModel;
        _mihomoServiceController = mihomoServiceController ?? AlwaysAvailableMihomoServiceController.Instance;
        RefreshSelectorOptions();
        WindowsDiagnosticCommand = new AsyncRelayCommand(
            ExecuteWindowsDiagnosticCommandAsync,
            errorSink,
            operationName: "settings-windows-diagnostic");
        RefreshMihomoServiceStatusCommand = new AsyncRelayCommand(
            RefreshMihomoServiceStatusAsync,
            errorSink,
            operationName: "settings-refresh-mihomo-service");
        ApplyLaunchAtStartupCommand = new AsyncRelayCommand(
            SynchronizeLaunchAtStartupAsync,
            errorSink,
            operationName: "settings-launch-at-startup");
        RestartConnectionSamplingCommand = new AsyncRelayCommand(
            SynchronizeConnectionSamplingAsync,
            errorSink,
            operationName: "settings-connection-sampling");
        ApplyNetworkSettingsCommand = new AsyncRelayCommand(
            SynchronizeNetworkSettingsAsync,
            errorSink,
            operationName: "settings-network-runtime");
        ExitApplicationCommand = new RelayCommand(ExitApplication);
        RestartApplicationCommand = new RelayCommand(RestartApplication);
        ResetDiagnosticStatusText();
    }

#if UNIT_TESTS
    private sealed class TestOnlyApplicationErrorSink : IApplicationErrorSink
    {
        private TestOnlyApplicationErrorSink()
        {
        }

        public static TestOnlyApplicationErrorSink Shared { get; } = new();

        public Task ReportAsync(
            ApplicationError applicationError,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(applicationError);
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }
#endif

    public string PageTitleText => _getString("Nav.Settings");

    public string DescriptionText => _getString("Page.Settings.Description");

    /// <summary>Gets the localized generic message shown for unexpected command failures.</summary>
    public string UnexpectedErrorText => _getString("Application.UnexpectedError");

    public string LanguageSectionTitleText => _getString("Settings.Section.Language");

    public string UnitsSectionTitleText => _getString("Settings.Section.Units");

    public string ConnectionTestRunningText => _getString("Settings.ConnectionTest.Running");

    public string LanguageTitleText => _getString("Settings.Language.Title");

    public string LanguageDescriptionText => _getString("Settings.Language.Description");

    public IReadOnlyList<string> DisplayLanguageOptions => _displayLanguageOptions;

    public string AppThemeModeTitleText => _getString("Settings.AppTheme.Title");

    public string AppThemeModeDescriptionText => _getString("Settings.AppTheme.Description");

    public string AppThemeFollowSystemText => _getString("Settings.AppTheme.FollowSystem");

    public string AppThemeLightText => _getString("Settings.AppTheme.Light");

    public string AppThemeDarkText => _getString("Settings.AppTheme.Dark");

    public IReadOnlyList<string> AppThemeModeOptions => _appThemeModeOptions;

    public string AppAccentColorTitleText => IsAppAccentColorRestartPending
        ? $"{_getString("Settings.AppAccentColor.Title")}*"
        : _getString("Settings.AppAccentColor.Title");

    public string AppAccentColorDescriptionText => _getString("Settings.AppAccentColor.Description");

    public string AppAccentColorFollowSystemText => _getString("Settings.AppAccentColor.FollowSystem");

    public string AppAccentColorCustomText => _getString("Settings.AppAccentColor.Custom");

    public string AppAccentColorPickText => _getString("Settings.AppAccentColor.Pick");

    public IReadOnlyList<string> AppAccentColorModeOptions => _appAccentColorModeOptions;

    public string LaunchAtStartupTitleText => _getString("Settings.LaunchAtStartup.Title");

    public string LaunchAtStartupDescriptionText => _getString("Settings.LaunchAtStartup.Description");

    public string StartupSectionTitleText => _getString("Settings.Section.Startup");

    public string CheckStartupConflictsTitleText => _getString("Settings.CheckStartupConflicts.Title");

    public string CheckStartupConflictsDescriptionText => _getString("Settings.CheckStartupConflicts.Description");

    public string CheckStartupConflictsNowText => _getString("Settings.CheckStartupConflicts.Now");

    public string StartupGuideTitleText => _getString("Settings.StartupGuide.Title");

    public string StartupGuideDescriptionText => _getString("Settings.StartupGuide.Description");

    public string StartupGuideShowNowText => _getString("Settings.StartupGuide.ShowNow");

    public string StartupRestoreFallbackTitleText => _getString("Settings.StartupRestoreFallback.Title");

    public string StartupRestoreFallbackDescriptionText => _getString("Settings.StartupRestoreFallback.Description");

    public string StartupRestoreFallbackStatusText => _isCheckingStartupRestoreFallback
        ? _getString("Settings.StartupRestoreFallback.Checking")
        : _startupRestoreFallbackRegistered is bool registered
            ? _getString(registered
                ? "Settings.StartupRestoreFallback.Status.Registered"
                : "Settings.StartupRestoreFallback.Status.NotRegistered")
            : string.Empty;

    /// <summary>Gets whether an explicit registration check is running.</summary>
    public bool IsCheckingStartupRestoreFallback => _isCheckingStartupRestoreFallback;

    /// <summary>Gets whether the last explicit check result should be shown below the row.</summary>
    public bool HasStartupRestoreFallbackCheckResult => _hasStartupRestoreFallbackCheckResult && !_isCheckingStartupRestoreFallback
        && _startupRestoreFallbackRegistered is not null;

    /// <summary>Gets whether the last observed state is registered, for the success glyph of the check result.</summary>
    public bool IsStartupRestoreFallbackRegistered => _startupRestoreFallbackRegistered is true;

    /// <summary>Gets whether the last observed state is not registered, for the caution glyph of the check result.</summary>
    public bool IsStartupRestoreFallbackNotRegistered => _startupRestoreFallbackRegistered is false;

    /// <summary>Gets the explicit check result, for example "Check complete: registered".</summary>
    public string StartupRestoreFallbackCheckResultText => string.Format(CultureInfo.CurrentCulture,
        _getString("Settings.StartupRestoreFallback.CheckResult.Format"), StartupRestoreFallbackStatusText);

    /// <summary>Gets whether registering would change the observed state.</summary>
    public bool CanRegisterStartupRestoreFallback => !_isCheckingStartupRestoreFallback && _startupRestoreFallbackRegistered is not true;

    /// <summary>Gets whether removing the registration would change the observed state.</summary>
    public bool CanRemoveStartupRestoreFallbackRegistration => !_isCheckingStartupRestoreFallback && _startupRestoreFallbackRegistered is true;

    public string RegisterText => _getString("Command.Register");

    public string DetectText => _getString("Command.Detect");

    public string ProxySectionTitleText => _getString("Settings.Section.Proxy");

    public string TransparentProxyTitleText => _getString("Settings.TransparentProxy.Title");

    public string TransparentProxyDescriptionText => _getString("Settings.TransparentProxy.Description");

    public string TransparentProxyServiceTitleText => _getString("Settings.TransparentProxy.Service.Title");

    public string TransparentProxyServiceDescriptionText => _getString("Settings.TransparentProxy.Service.Description");

    public string RemoveRegistrationText => _getString("Command.RemoveRegistration");

    public string MixedPortTitleText => _getString("Settings.MixedPort.Title");

    public string MixedPortDescriptionText => _getString("Settings.MixedPort.Description");

    public string ConnectionTestUrlTitleText => _getString("Settings.ConnectionTestUrl.Title");

    public string ConnectionTestUrlDescriptionText => _getString("Settings.ConnectionTestUrl.Description");

    public string ConnectionTestUrlValidationText => _getString("Settings.ConnectionTestUrl.Invalid");

    public string ConnectionTestProxyUrl1TitleText => _getString("Settings.ConnectionTestUrl.Proxy1");

    public string ConnectionTestProxyUrl2TitleText => _getString("Settings.ConnectionTestUrl.Proxy2");

    public string ConnectionTestDirectUrlTitleText => _getString("Settings.ConnectionTestUrl.Direct");

    public string ConnectionTestStatusColumnText => _getString("Settings.ConnectionTest.StatusColumn");

    public string ConnectionTestLatencyColumnText => _getString("Settings.ConnectionTest.LatencyColumn");

    public string ConnectionTestUrlSummaryText => string.Join(
        " | ",
        FormatConnectionTestUrlSummaryPart(ConnectionTestProxyUrl1),
        FormatConnectionTestUrlSummaryPart(ConnectionTestProxyUrl2),
        FormatConnectionTestUrlSummaryPart(ConnectionTestDirectUrl));

    public bool IsConnectionTestRunning
    {
        get => _isConnectionTestRunning;
        private set => SetProperty(ref _isConnectionTestRunning, value);
    }

    public string ProxyInformationTitleText => _getString("Settings.ProxyInformation.Title");

    public string ProxyInformationDescriptionText => _getString("Settings.ProxyInformation.Description");

    public string ProxyLocalEntryText
    {
        get => _proxyLocalEntryText;
        private set => SetProperty(ref _proxyLocalEntryText, value);
    }

    public string ProxyCoreConfigurationText
    {
        get => _proxyCoreConfigurationText;
        private set => SetProperty(ref _proxyCoreConfigurationText, value);
    }

    public string ProxyCoreBinaryText
    {
        get => _proxyCoreBinaryText;
        private set => SetProperty(ref _proxyCoreBinaryText, value);
    }

    public string ConnectionSamplingTitleText => _getString("Settings.ConnectionSampling.Title");

    public string ConnectionSamplingDescriptionText => _getString("Settings.ConnectionSampling.Description");

    public string SamplingIntervalTitleText => _getString("Settings.SamplingInterval.Title");

    public string SamplingIntervalDescriptionText => _getString("Settings.SamplingInterval.Description");

    public string StartupConflictCheckTitleText => _getString("Settings.StartupConflictCheck.Title");

    public string StartupConflictCheckDescriptionText => _getString("Settings.StartupConflictCheck.Description");

    public string StartupBehaviorModeTitleText => _getString("Settings.StartupBehavior.Title");

    public string StartupBehaviorModeDescriptionText => _getString("Settings.StartupBehavior.Description");

    public string StartupBehaviorLastSettingText => _getString("Settings.StartupBehavior.LastSetting");

    public string StartupBehaviorStartRuleProxyText => _getString("Settings.StartupBehavior.StartRuleProxy");

    public string StartupBehaviorDisableProxyText => _getString("Settings.StartupBehavior.DisableProxy");

    public IReadOnlyList<string> StartupBehaviorModeOptions => _startupBehaviorModeOptions;

    public string TriggerSectionTitleText => _getString("Settings.Section.Triggers");

    public string TriggersEnabledTitleText => IsTriggerEngineRestartPending
        ? $"{_getString("Settings.Triggers.Enabled.Title")}*"
        : _getString("Settings.Triggers.Enabled.Title");

    public string TriggersEnabledDescriptionText => _getString("Settings.Triggers.Enabled.Description");

    public string TriggerNotificationsEnabledTitleText => _getString("Settings.Triggers.Notifications.Title");

    public string TriggerNotificationsEnabledDescriptionText => _getString("Settings.Triggers.Notifications.Description");

    public string TraySectionTitleText => _getString("Settings.Section.Tray");

    public string CloseBehaviorModeTitleText => _getString("Settings.CloseBehavior.Title");

    public string CloseBehaviorModeDescriptionText => _getString("Settings.CloseBehavior.Description");

    public string CloseBehaviorExitWithoutConfirmationText => _getString("Settings.CloseBehavior.ExitWithoutConfirmation");

    public string CloseBehaviorConfirmExitText => _getString("Settings.CloseBehavior.ConfirmExit");

    public string CloseBehaviorMinimizeToTrayText => _getString("Settings.CloseBehavior.MinimizeToTray");

    public IReadOnlyList<string> CloseBehaviorModeOptions => _closeBehaviorModeOptions;

    public string TrayUseMonochromeInactiveIconTitleText => _getString("Settings.Tray.MonochromeInactiveIcon.Title");

    public string TrayUseMonochromeInactiveIconDescriptionText => _getString("Settings.Tray.MonochromeInactiveIcon.Description");

    public string TrayVisibleFeaturesTitleText => _getString("Settings.Tray.VisibleFeatures.Title");

    public string TrayVisibleFeaturesDescriptionText => _getString("Settings.Tray.VisibleFeatures.Description");

    public string TrayVisibleFeatureSummaryText => string.Format(
        CultureInfo.CurrentCulture,
        _getString("Settings.Tray.VisibleFeatures.Summary.Format"),
        GetTrayVisibleFeatureDefinitions().Count);

    public string TrayVisibleFeatureSearchPlaceholderText => _getString("Settings.Tray.VisibleFeatures.SearchPlaceholder");

    public string ResetGroupServiceDeploymentNoteText => _getString("Settings.ResetGroupConfirm.ServiceDeploymentNote");

    public string WindowsNativeSectionTitleText => _getString("Settings.Section.WindowsNative");

    public string WindowsNativeTitleText => _getString("Settings.WindowsNative.Title");

    public string WindowsNativeDescriptionText => _getString("Settings.WindowsNative.Description");

    public string OpenText => _getString("Command.Open");

    public string EditText => _getString("Command.Edit");

    public string ExportText => _getString("Command.Export");

    public string ImportText => _getString("Command.Import");

    public string CheckText => _getString("Command.Check");

    public string TestText => _getString("Command.Test");

    public string WslDiagnosticTitleText => _getString("Settings.Wsl.Title");

    public string TerminalDiagnosticTitleText => _getString("Settings.Terminal.Title");

    public string StoreDiagnosticTitleText => _getString("Settings.Store.Title");

    public string DiagnoseText => _getString("Command.Diagnose");

    public string ApplyText => _getString("Command.Apply");

    public string ResetText => _getString("Command.Reset");

    public string CleanupText => _getString("Command.Cleanup");

    public string ExitApplicationText => _getString("Command.CloseApplication");

    public string RestartApplicationText => _getString("Command.RestartApplication");

    public string ApplicationLifecycleTitleText => _getString("Settings.ApplicationLifecycle.Title");

    public string ApplicationLifecycleDescriptionText => _getString("Settings.ApplicationLifecycle.Description");

    public string DiagnosticNotRunText => _getString("Diagnostic.NotRun");

    public string WslDiagnosticStatusText => GetDiagnosticStatusText(WindowsDiagnosticTarget.Wsl);

    public string TerminalDiagnosticStatusText => GetDiagnosticStatusText(WindowsDiagnosticTarget.Terminal);

    public string StoreDiagnosticStatusText => GetDiagnosticStatusText(WindowsDiagnosticTarget.MicrosoftStore);

    public string CheckStaleProxyTitleText => _getString("Settings.CheckStaleProxy.Title");

    public string CheckStaleProxyDescriptionText => _getString("Settings.CheckStaleProxy.Description");

    public string RestoreProxyOnExitTitleText => _getString("Settings.RestoreProxyOnExit.Title");

    public string RestoreProxyOnExitDescriptionText => _getString("Settings.RestoreProxyOnExit.Description");

    public string MainlandChinaSectionTitleText => _getString("Settings.Section.MainlandChina");

    public string MainlandChinaDisplayTitleText => IsMainlandChinaDisplayRestartPending
        ? _getString("Settings.MainlandChinaDisplay.Title") + "*"
        : _getString("Settings.MainlandChinaDisplay.Title");

    public string MainlandChinaDisplayDescriptionText => _getString("Settings.MainlandChinaDisplay.Description");

    public string MainlandChinaDisabledText => _getString("Settings.MainlandChinaFeature.Disabled");

    public string MainlandChinaFlagOnlyText => _getString("Settings.MainlandChinaFeature.FlagOnly");

    public string MainlandChinaFlagAndTextText => _getString("Settings.MainlandChinaFeature.FlagAndText");

    public string MainlandChinaKeywordFilterText => _getString("Settings.MainlandChinaFeature.KeywordFilter");

    public string MainlandChinaAllText => _getString("Settings.MainlandChinaFeature.All");

    public IReadOnlyList<string> MainlandChinaFeatureModeOptions => _mainlandChinaFeatureModeOptions;

    public string MainlandChinaUrlBlockingTitleText => IsMainlandChinaDisplayRestartPending
        ? _getString("Settings.MainlandChinaUrlBlocking.Title") + "*"
        : _getString("Settings.MainlandChinaUrlBlocking.Title");

    public string MainlandChinaUrlBlockingDescriptionText => _getString("Settings.MainlandChinaUrlBlocking.Description");

    public string NotificationSectionTitleText => _getString("Settings.Section.Notification");

    public string NotificationEnabledTitleText => _getString("Settings.Notification.Enabled.Title");

    public string NotificationEnabledDescriptionText => _getString("Settings.Notification.Enabled.Description");

    public string NotificationTitleText => _getString("Settings.Notification.Title");

    public string NotificationDescriptionText => _getString("Settings.Notification.Description");

    public string NotificationDefaultText => _getString("Settings.Notification.Default");

    public string NotificationCriticalOnlyText => _getString("Settings.Notification.CriticalOnly");

    public string NotificationMoreText => _getString("Settings.Notification.More");

    public IReadOnlyList<string> NotificationLevelOptions => _notificationLevelOptions;

    public string DataSectionTitleText => _getString("Settings.Section.Data");

    public string DataPackageTitleText => BackupRestoreTitleText;

    public string DataPackageDescriptionText => BackupRestoreDescriptionText;

    public string BackupRestoreTitleText => _getString("Settings.BackupRestore.Title");

    public string BackupRestoreDescriptionText => _getString("Settings.BackupRestore.Description");

    public string DataExportTitleText => _getString("Settings.DataExport.Title");

    public string DataExportDescriptionText => _getString("Settings.DataExport.Description");

    public string DataPackageScopeSettingsText => _getString("Settings.DataPackage.Scope.Settings");

    public string DataPackageScopeSettingsAndProxyConfigurationText => _getString("Settings.DataPackage.Scope.SettingsAndProxyConfiguration");

    public string ResetAllSettingsTitleText => _getString("Settings.ResetAllSettings.Title");

    public string ResetAllSettingsDescriptionText => _getString("Settings.ResetAllSettings.Description");

    public string ClearAllDataTitleText => _getString("Settings.ClearAllData.Title");

    public string ClearAllDataDescriptionText => _getString("Settings.ClearAllData.Description");

    public string ResetGroupToDefaultsText => _getString("Settings.ResetGroupToDefaults");

    public string ResetGroupConfirmTitleText => _getString("Settings.ResetGroupConfirm.Title");

    public string ResetGroupConfirmMessageText => _getString("Settings.ResetGroupConfirm.Message");

    /// <summary>Backing field for <see cref="DisplayLanguage"/>.</summary>
    private AppLanguage _displayLanguage;

    /// <summary>Display language loaded when this view model was initialized.</summary>
    private AppLanguage _loadedDisplayLanguage;

    /// <summary>Backing field for <see cref="AppThemeMode"/>.</summary>
    private AppThemeMode _appThemeMode;

    /// <summary>Backing field for <see cref="AppAccentColorMode"/>.</summary>
    private AppAccentColorMode _appAccentColorMode;

    /// <summary>Backing field for <see cref="AppAccentColorValue"/>.</summary>
    private string _appAccentColorValue = string.Empty;

    /// <summary>Accent color mode loaded when this view model was initialized.</summary>
    private AppAccentColorMode _loadedAppAccentColorMode;

    /// <summary>Accent color value loaded when this view model was initialized.</summary>
    private string _loadedAppAccentColorValue = string.Empty;

    /// <summary>Mainland China feature mode loaded when this view model was initialized.</summary>
    private MainlandChinaFeatureMode _loadedMainlandChinaFeatureMode;

    /// <summary>Mainland China URL blocking value loaded when this view model was initialized.</summary>
    private bool _loadedMainlandChinaUrlBlockingEnabled;

    /// <summary>Stable display-language option source used by WinUI ComboBox.</summary>
    private readonly ObservableCollection<string> _displayLanguageOptions = [];

    /// <summary>Stable app-theme option source used by WinUI ComboBox.</summary>
    private readonly ObservableCollection<string> _appThemeModeOptions = [];

    /// <summary>Stable accent-color option source used by WinUI ComboBox.</summary>
    private readonly ObservableCollection<string> _appAccentColorModeOptions = [];

    /// <summary>Stable startup-behavior option source used by WinUI ComboBox.</summary>
    private readonly ObservableCollection<string> _startupBehaviorModeOptions = [];

    /// <summary>Stable close-behavior option source used by WinUI ComboBox.</summary>
    private readonly ObservableCollection<string> _closeBehaviorModeOptions = [];

    /// <summary>Stable mainland-China feature option source used by WinUI ComboBox.</summary>
    private readonly ObservableCollection<string> _mainlandChinaFeatureModeOptions = [];

    /// <summary>Stable notification-level option source used by WinUI ComboBox.</summary>
    private readonly ObservableCollection<string> _notificationLevelOptions = [];

    /// <summary>Backing field for <see cref="LaunchAtStartupEnabled"/>.</summary>
    private bool _launchAtStartupEnabled;

    /// <summary>Backing field for <see cref="TransparentProxyEnabled"/>.</summary>
    private bool _transparentProxyEnabled;

    /// <summary>Backing field for <see cref="StartupRestoreFallbackStatusText"/>.</summary>
    private bool? _startupRestoreFallbackRegistered;

    /// <summary>Backing field for <see cref="IsCheckingStartupRestoreFallback"/>.</summary>
    private bool _isCheckingStartupRestoreFallback;

    /// <summary>Whether an explicit check completed since the last registration change.</summary>
    private bool _hasStartupRestoreFallbackCheckResult;

    /// <summary>Minimum visible duration of an explicit check, so a fast local probe still reads as a completed action.</summary>
    internal static readonly TimeSpan MinimumStartupRestoreFallbackCheckFeedback = TimeSpan.FromMilliseconds(450);

    /// <summary>Backing field for <see cref="MihomoServiceStatusText"/>.</summary>
    private string _mihomoServiceStatusText = string.Empty;

    private string _mihomoServiceDiagnosticText = string.Empty;

    /// <summary>Backing field for <see cref="NotificationLevel"/>.</summary>
    private NotificationLevel _notificationLevel;

    /// <summary>Backing field for <see cref="NotificationEnabled"/>.</summary>
    private bool _notificationEnabled;

    /// <summary>Latest mihomo service status snapshot.</summary>
    private MihomoServiceStatus _mihomoServiceStatus;

    /// <summary>Backing field for <see cref="MixedPort"/>.</summary>
    private int _mixedPort;

    /// <summary>Backing field for <see cref="ConnectionSamplingEnabled"/>.</summary>
    private bool _connectionSamplingEnabled;

    /// <summary>Backing field for <see cref="ConnectionSamplingIntervalSeconds"/>.</summary>
    private int _connectionSamplingIntervalSeconds;

    /// <summary>Backing field for <see cref="StartupConflictCheckEnabled"/>.</summary>
    private bool _startupConflictCheckEnabled;

    /// <summary>Backing field for <see cref="StartupBehaviorMode"/>.</summary>
    private StartupBehaviorMode _startupBehaviorMode;

    /// <summary>Backing field for <see cref="ShowStartupGuideOnStartup"/>.</summary>
    private bool _showStartupGuideOnStartup;

    /// <summary>Backing field for <see cref="TriggersEnabled"/>.</summary>
    private bool _triggersEnabled;

    /// <summary>Trigger engine setting loaded when this view model was initialized.</summary>
    private bool _loadedTriggersEnabled;

    /// <summary>Backing field for <see cref="TriggerNotificationsEnabled"/>.</summary>
    private bool _triggerNotificationsEnabled;

    /// <summary>Backing field for <see cref="CloseBehaviorMode"/>.</summary>
    private CloseBehaviorMode _closeBehaviorMode;

    /// <summary>Backing field for <see cref="TrayUseMonochromeInactiveIcon"/>.</summary>
    private bool _trayUseMonochromeInactiveIcon;

    /// <summary>Backing field for <see cref="TrayVisibleFeatureIds"/>.</summary>
    private string _trayVisibleFeatureIds = DefaultTrayVisibleFeatureIds;

    /// <summary>Backing field for <see cref="CheckStaleProxyOnStartup"/>.</summary>
    private bool _checkStaleProxyOnStartup;

    /// <summary>Backing field for <see cref="RestoreProxyOnExit"/>.</summary>
    private bool _restoreProxyOnExit;

    /// <summary>Backing field for <see cref="MainlandChinaFeatureMode"/>.</summary>
    private MainlandChinaFeatureMode _mainlandChinaFeatureMode;

    /// <summary>Backing field for <see cref="MainlandChinaUrlBlockingEnabled"/>.</summary>
    private bool _mainlandChinaUrlBlockingEnabled;

    /// <summary>Backing field for <see cref="ConnectionTestUrl"/>.</summary>
    private string _connectionTestUrl = string.Empty;

    private string _connectionTestProxyUrl1 = string.Empty;

    private string _connectionTestProxyUrl2 = string.Empty;

    private string _connectionTestDirectUrl = string.Empty;

    /// <summary>Backing field for <see cref="IsConnectionTestRunning"/>.</summary>
    private bool _isConnectionTestRunning;

    /// <summary>Backing field for <see cref="ProxyLocalEntryText"/>.</summary>
    private string _proxyLocalEntryText = string.Empty;

    /// <summary>Backing field for <see cref="ProxyCoreConfigurationText"/>.</summary>
    private string _proxyCoreConfigurationText = string.Empty;

    /// <summary>Backing field for <see cref="ProxyCoreBinaryText"/>.</summary>
    private string _proxyCoreBinaryText = string.Empty;

    private readonly Dictionary<WindowsDiagnosticTarget, SettingsDiagnosticStatus> _diagnosticStatuses = [];

    private string _operationErrorText = string.Empty;

    private bool _isResetRecoveryRequired;

    public AsyncRelayCommand WindowsDiagnosticCommand { get; }

    public AsyncRelayCommand RefreshMihomoServiceStatusCommand { get; }

    public AsyncRelayCommand ApplyLaunchAtStartupCommand { get; }

    public AsyncRelayCommand RestartConnectionSamplingCommand { get; }

    public AsyncRelayCommand ApplyNetworkSettingsCommand { get; }

    public string OperationErrorText
    {
        get => _operationErrorText;
        private set
        {
            if (SetProperty(ref _operationErrorText, value))
            {
                OnPropertyChanged(nameof(HasOperationError));
            }
        }
    }

    public bool HasOperationError => !string.IsNullOrWhiteSpace(OperationErrorText);

    /// <summary>
    /// Gets whether a full settings reset could not be compensated and the process must restart
    /// before further in-process state can be trusted.
    /// </summary>
    public bool IsResetRecoveryRequired
    {
        get => _isResetRecoveryRequired;
        private set => SetProperty(ref _isResetRecoveryRequired, value);
    }

    public RelayCommand ExitApplicationCommand { get; }

    public RelayCommand RestartApplicationCommand { get; }

    public AppLanguage DisplayLanguage
    {
        get => _displayLanguage;
        private set
        {
            if (SetProperty(ref _displayLanguage, value))
            {
                OnPropertyChanged(nameof(DisplayLanguageIndex));
            }
        }
    }

    public int DisplayLanguageIndex
    {
        get => DisplayLanguage == AppLanguage.AutoDetect ? 0 : (int)DisplayLanguage + 1;
    }

    public AppThemeMode AppThemeMode
    {
        get => _appThemeMode;
        private set
        {
            if (SetProperty(ref _appThemeMode, value))
            {
                OnPropertyChanged(nameof(AppThemeModeIndex));
            }
        }
    }

    public int AppThemeModeIndex
    {
        get => (int)AppThemeMode;
    }

    public AppAccentColorMode AppAccentColorMode
    {
        get => _appAccentColorMode;
        private set
        {
            if (SetProperty(ref _appAccentColorMode, value))
            {
                OnPropertyChanged(nameof(AppAccentColorModeIndex));
                OnPropertyChanged(nameof(IsCustomAccentColorSelected));
                RaiseAppAccentColorRestartStateChanged();
            }
        }
    }

    public int AppAccentColorModeIndex
    {
        get => (int)AppAccentColorMode;
    }

    public string AppAccentColorValue
    {
        get => _appAccentColorValue;
        private set
        {
            if (SetProperty(ref _appAccentColorValue, value))
            {
                RaiseAppAccentColorRestartStateChanged();
            }
        }
    }

    public bool IsCustomAccentColorSelected => AppAccentColorMode == ClashSharp.Model.AppAccentColorMode.Custom;

    public bool IsAppAccentColorRestartPending => _isAccentColorRestartPending(AppAccentColorMode, AppAccentColorValue);

    public bool IsDisplayLanguageRestartPending => _isDisplayLanguageRestartPending(DisplayLanguage);

    public bool IsMainlandChinaDisplayRestartPending =>
        MainlandChinaFeatureMode != _loadedMainlandChinaFeatureMode
        || MainlandChinaUrlBlockingEnabled != _loadedMainlandChinaUrlBlockingEnabled;

    public bool IsTriggerEngineRestartPending => false;

    public bool HasRestartRequiredSettings =>
        _dataReplacementRestartPending
        || IsDisplayLanguageRestartPending
        || IsAppAccentColorRestartPending
        || IsMainlandChinaDisplayRestartPending;

    public string RestartRequiredNoticeText => _getString("Settings.RestartRequiredNotice");

    public string RestartRequiredTitleText => _getString("Settings.RestartRequired.Title");

    public bool LaunchAtStartupEnabled
    {
        get => _launchAtStartupEnabled;
        set => SetLaunchAtStartupEnabled(value);
    }

    public bool TransparentProxyEnabled
    {
        get => _transparentProxyEnabled;
        set => SetTransparentProxyEnabled(value);
    }

    public bool CanToggleTransparentProxy =>
        _mihomoServiceStatus.IsKnown
        && _mihomoServiceStatus.IsInstalled
        && string.IsNullOrEmpty(_mihomoServiceStatus.ProvisioningFailureCode);

    public string MihomoServiceStatusText
    {
        get => _mihomoServiceStatusText;
        private set => SetProperty(ref _mihomoServiceStatusText, value);
    }

    /// <summary>Gets the full stable diagnostic shown as the service-status tooltip.</summary>
    public string MihomoServiceDiagnosticText
    {
        get => _mihomoServiceDiagnosticText;
        private set => SetProperty(ref _mihomoServiceDiagnosticText, value);
    }

    public int MixedPort
    {
        get => _mixedPort;
        private set
        {
            if (SetProperty(ref _mixedPort, value))
            {
                OnPropertyChanged(nameof(MixedPortValue));
            }
        }
    }

    public double MixedPortValue
    {
        get => MixedPort;
        set => SetMixedPort(value);
    }

    public bool ConnectionSamplingEnabled
    {
        get => _connectionSamplingEnabled;
        set => SetConnectionSamplingEnabled(value);
    }

    public int ConnectionSamplingIntervalSeconds
    {
        get => _connectionSamplingIntervalSeconds;
        private set
        {
            if (SetProperty(ref _connectionSamplingIntervalSeconds, value))
            {
                OnPropertyChanged(nameof(ConnectionSamplingIntervalSecondsValue));
            }
        }
    }

    public bool StartupConflictCheckEnabled
    {
        get => _startupConflictCheckEnabled;
    }

    public StartupBehaviorMode StartupBehaviorMode
    {
        get => _startupBehaviorMode;
        private set
        {
            if (SetProperty(ref _startupBehaviorMode, value))
            {
                OnPropertyChanged(nameof(StartupBehaviorModeIndex));
            }
        }
    }

    public int StartupBehaviorModeIndex
    {
        get => (int)StartupBehaviorMode;
    }

    public bool ShowStartupGuideOnStartup
    {
        get => _showStartupGuideOnStartup;
    }

    public bool TriggersEnabled
    {
        get => _triggersEnabled;
    }

    public bool TriggerNotificationsEnabled
    {
        get => _triggerNotificationsEnabled;
    }

    public CloseBehaviorMode CloseBehaviorMode
    {
        get => _closeBehaviorMode;
        private set
        {
            if (SetProperty(ref _closeBehaviorMode, value))
            {
                OnPropertyChanged(nameof(CloseBehaviorModeIndex));
            }
        }
    }

    public int CloseBehaviorModeIndex
    {
        get => (int)CloseBehaviorMode;
    }

    public bool TrayUseMonochromeInactiveIcon
    {
        get => _trayUseMonochromeInactiveIcon;
    }

    public string TrayVisibleFeatureIds
    {
        get => _trayVisibleFeatureIds;
        private set
        {
            if (SetProperty(ref _trayVisibleFeatureIds, value))
            {
                OnPropertyChanged(nameof(TrayVisibleFeatureSummaryText));
            }
        }
    }

    public double ConnectionSamplingIntervalSecondsValue
    {
        get => ConnectionSamplingIntervalSeconds;
        set => SetConnectionSamplingIntervalSeconds(value);
    }

    public bool CheckStaleProxyOnStartup
    {
        get => _checkStaleProxyOnStartup;
    }

    public bool RestoreProxyOnExit
    {
        get => _restoreProxyOnExit;
    }

    public MainlandChinaFeatureMode MainlandChinaFeatureMode
    {
        get => _mainlandChinaFeatureMode;
        private set
        {
            if (SetProperty(ref _mainlandChinaFeatureMode, value))
            {
                OnPropertyChanged(nameof(MainlandChinaFeatureModeIndex));
                RaiseMainlandChinaRestartStateChanged();
            }
        }
    }

    public int MainlandChinaFeatureModeIndex
    {
        get => (int)MainlandChinaFeatureMode;
    }

    public bool MainlandChinaUrlBlockingEnabled
    {
        get => _mainlandChinaUrlBlockingEnabled;
    }

    public bool NotificationEnabled
    {
        get => _notificationEnabled;
    }

    public NotificationLevel NotificationLevel
    {
        get => _notificationLevel;
        private set
        {
            if (SetProperty(ref _notificationLevel, value))
            {
                OnPropertyChanged(nameof(NotificationLevelIndex));
            }
        }
    }

    public int NotificationLevelIndex
    {
        get => (int)NotificationLevel;
    }

    public string ConnectionTestUrl
    {
        get => _connectionTestUrl;
        private set => SetProperty(ref _connectionTestUrl, value);
    }

    public string ConnectionTestProxyUrl1
    {
        get => _connectionTestProxyUrl1;
        private set
        {
            if (SetProperty(ref _connectionTestProxyUrl1, value))
            {
                OnPropertyChanged(nameof(ConnectionTestUrlSummaryText));
            }
        }
    }

    public string ConnectionTestProxyUrl2
    {
        get => _connectionTestProxyUrl2;
        private set
        {
            if (SetProperty(ref _connectionTestProxyUrl2, value))
            {
                OnPropertyChanged(nameof(ConnectionTestUrlSummaryText));
            }
        }
    }

    public string ConnectionTestDirectUrl
    {
        get => _connectionTestDirectUrl;
        private set
        {
            if (SetProperty(ref _connectionTestDirectUrl, value))
            {
                OnPropertyChanged(nameof(ConnectionTestUrlSummaryText));
            }
        }
    }

    /// <summary>Loads the latest persisted settings into the view model properties.</summary>
    public void Load()
    {
        LoadFormattingPreferences();
        _loadedDisplayLanguage = _settings.DisplayLanguage;
        DisplayLanguage = _loadedDisplayLanguage;
        AppThemeMode = _settings.AppThemeMode;
        AppAccentColorMode = _settings.AppAccentColorMode;
        AppAccentColorValue = _settings.AppAccentColorValue;
        _loadedAppAccentColorMode = AppAccentColorMode;
        _loadedAppAccentColorValue = AppAccentColorValue;
        RaiseAppAccentColorRestartStateChanged();
        ReloadCommittedLaunchAtStartup();
        RefreshMihomoServiceStatus();
        _appliedTransparentProxyEnabled = _settings.TransparentProxyEnabled;
        _appliedMixedPort = _settings.MixedPort;
        SetProperty(
            ref _transparentProxyEnabled,
            _appliedTransparentProxyEnabled,
            nameof(TransparentProxyEnabled));
        MixedPort = _appliedMixedPort;
        ReloadCommittedConnectionSampling();
        SetProperty(ref _startupConflictCheckEnabled, _settings.StartupConflictCheckEnabled, nameof(StartupConflictCheckEnabled));
        StartupBehaviorMode = _settings.StartupBehaviorMode;
        SetProperty(ref _showStartupGuideOnStartup, _settings.ShowStartupGuideOnStartup, nameof(ShowStartupGuideOnStartup));
        _loadedTriggersEnabled = _settings.TriggersEnabled;
        SetProperty(ref _triggersEnabled, _loadedTriggersEnabled, nameof(TriggersEnabled));
        SetProperty(ref _triggerNotificationsEnabled, _settings.TriggerNotificationsEnabled, nameof(TriggerNotificationsEnabled));
        CloseBehaviorMode = _settings.CloseBehaviorMode;
        SetProperty(ref _trayUseMonochromeInactiveIcon, _settings.TrayUseMonochromeInactiveIcon, nameof(TrayUseMonochromeInactiveIcon));
        TrayVisibleFeatureIds = _settings.TrayVisibleFeatureIds;
        RaiseTriggerRestartStateChanged();
        SetProperty(ref _checkStaleProxyOnStartup, _settings.CheckStaleProxyOnStartup, nameof(CheckStaleProxyOnStartup));
        SetProperty(ref _restoreProxyOnExit, _settings.RestoreProxyOnExit, nameof(RestoreProxyOnExit));
        _loadedMainlandChinaFeatureMode = _settings.MainlandChinaFeatureMode;
        _loadedMainlandChinaUrlBlockingEnabled = _settings.MainlandChinaUrlBlockingEnabled;
        MainlandChinaFeatureMode = _loadedMainlandChinaFeatureMode;
        SetProperty(ref _mainlandChinaUrlBlockingEnabled, _loadedMainlandChinaUrlBlockingEnabled, nameof(MainlandChinaUrlBlockingEnabled));
        RaiseMainlandChinaRestartStateChanged();
        SetProperty(ref _notificationEnabled, _settings.NotificationEnabled, nameof(NotificationEnabled));
        NotificationLevel = _settings.NotificationLevel;
        ConnectionTestUrl = _settings.ConnectionTestProxyUrl1;
        ConnectionTestProxyUrl1 = _settings.ConnectionTestProxyUrl1;
        ConnectionTestProxyUrl2 = _settings.ConnectionTestProxyUrl2;
        ConnectionTestDirectUrl = _settings.ConnectionTestDirectUrl;
        RefreshProxyInformation();
        RaiseDisplayLanguageRestartStateChanged();
    }

    /// <summary>Projects externally committed runtime choices without replacing in-flight page requests.</summary>
    public void RefreshCommittedRuntimeSettings()
    {
        if (_resetSettingsGate.CurrentCount == 0)
        {
            return;
        }

        RefreshCommittedPreferences();

        if (!ApplyLaunchAtStartupCommand.IsRunning
            && Volatile.Read(ref _launchAtStartupRevision) == Volatile.Read(ref _appliedLaunchAtStartupRevision))
        {
            ReloadCommittedLaunchAtStartup();
        }

        if (!ApplyNetworkSettingsCommand.IsRunning
            && Volatile.Read(ref _networkSettingsRevision) == Volatile.Read(ref _appliedNetworkSettingsRevision))
        {
            ReloadCommittedNetworkSettings();
        }

        if (!RestartConnectionSamplingCommand.IsRunning
            && Volatile.Read(ref _connectionSamplingRevision) == Volatile.Read(ref _appliedConnectionSamplingRevision))
        {
            ReloadCommittedConnectionSampling();
        }
    }

    /// <summary>Relocalizes the current display without changing inputs or starting another service probe.</summary>
    public void RefreshLocalization()
    {
        RaiseLocalizedTextChanges();
        RefreshMihomoServiceStatus();
    }

    /// <summary>Raises bindable notifications for the app accent color restart marker.</summary>
    private void RaiseAppAccentColorRestartStateChanged()
    {
        OnPropertyChanged(nameof(IsAppAccentColorRestartPending));
        OnPropertyChanged(nameof(HasRestartRequiredSettings));
        OnPropertyChanged(nameof(AppAccentColorTitleText));
        OnPropertyChanged(nameof(RestartRequiredTitleText));
        OnPropertyChanged(nameof(RestartRequiredNoticeText));
    }

    private void RaiseDisplayLanguageRestartStateChanged()
    {
        OnPropertyChanged(nameof(IsDisplayLanguageRestartPending));
        OnPropertyChanged(nameof(HasRestartRequiredSettings));
        OnPropertyChanged(nameof(RestartRequiredTitleText));
        OnPropertyChanged(nameof(RestartRequiredNoticeText));
    }

    /// <summary>Raises bindable notifications for mainland China display settings that need a restart.</summary>
    private void RaiseMainlandChinaRestartStateChanged()
    {
        OnPropertyChanged(nameof(IsMainlandChinaDisplayRestartPending));
        OnPropertyChanged(nameof(HasRestartRequiredSettings));
        OnPropertyChanged(nameof(MainlandChinaDisplayTitleText));
        OnPropertyChanged(nameof(MainlandChinaUrlBlockingTitleText));
        OnPropertyChanged(nameof(RestartRequiredTitleText));
        OnPropertyChanged(nameof(RestartRequiredNoticeText));
    }

    /// <summary>Raises bindable notifications for live trigger engine settings.</summary>
    private void RaiseTriggerRestartStateChanged()
    {
        OnPropertyChanged(nameof(IsTriggerEngineRestartPending));
        OnPropertyChanged(nameof(TriggersEnabledTitleText));
    }

    /// <summary>Refreshes stable selector option collections without replacing ComboBox item sources.</summary>
    private void RefreshSelectorOptions()
    {
        RefreshFormattingOptions();
        List<string> languageOptions = [];
        foreach ((AppLanguage language, string displayName) in _supportedLanguages)
        {
            languageOptions.Add(language == AppLanguage.AutoDetect
                ? _getString("Settings.Language.AutoDetect")
                : displayName);
        }

        ReplaceStableOptions(_displayLanguageOptions, languageOptions);
        ReplaceStableOptions(_appThemeModeOptions, [AppThemeFollowSystemText, AppThemeLightText, AppThemeDarkText]);
        ReplaceStableOptions(_appAccentColorModeOptions, [AppAccentColorFollowSystemText, AppAccentColorCustomText]);
        ReplaceStableOptions(_startupBehaviorModeOptions, [StartupBehaviorLastSettingText, StartupBehaviorStartRuleProxyText, StartupBehaviorDisableProxyText]);
        ReplaceStableOptions(_closeBehaviorModeOptions, [CloseBehaviorExitWithoutConfirmationText, CloseBehaviorConfirmExitText, CloseBehaviorMinimizeToTrayText]);
        ReplaceStableOptions(_mainlandChinaFeatureModeOptions, [MainlandChinaDisabledText, MainlandChinaFlagOnlyText, MainlandChinaFlagAndTextText, MainlandChinaKeywordFilterText]);
        ReplaceStableOptions(_notificationLevelOptions, [NotificationDefaultText, NotificationCriticalOnlyText, NotificationMoreText]);
    }

    private static void ReplaceStableOptions(ObservableCollection<string> target, IReadOnlyList<string> options)
    {
        for (int index = 0; index < options.Count; index++)
        {
            if (index >= target.Count)
            {
                target.Add(options[index]);
                continue;
            }

            if (!StringComparer.Ordinal.Equals(target[index], options[index]))
            {
                target[index] = options[index];
            }
        }

        while (target.Count > options.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    private static string NormalizeTrayVisibleFeatureIds(IEnumerable<string> ids)
    {
        HashSet<string> knownIds = TrayFeatureDefinitions
            .Select(static definition => definition.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
        List<string> normalized = [];
        foreach (string id in ids)
        {
            string trimmedId = id.Trim();
            if (!knownIds.Contains(trimmedId) || !seen.Add(trimmedId))
            {
                continue;
            }

            normalized.Add(trimmedId);
        }

        return normalized.Count == 0 ? DefaultTrayVisibleFeatureIds : string.Join(",", normalized);
    }

    private static IEnumerable<string> SplitTrayVisibleFeatureIds(string value)
    {
        return value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>Compares accent settings against the load-time fallback baseline.</summary>
    private bool IsAccentColorChangedSinceLoad(AppAccentColorMode mode, string colorValue)
    {
        return mode != _loadedAppAccentColorMode
            || (mode == ClashSharp.Model.AppAccentColorMode.Custom
                && _loadedAppAccentColorMode == ClashSharp.Model.AppAccentColorMode.Custom
                && !StringComparer.OrdinalIgnoreCase.Equals(colorValue, _loadedAppAccentColorValue));
    }

    /// <summary>Refreshes selector bindings after reset or language changes.</summary>
    private void RaiseSelectorBindingsChanged()
    {
        string[] propertyNames =
        [
            nameof(DisplayLanguageOptions),
            nameof(DisplayLanguageIndex),
            nameof(DataUnitStyleOptions), nameof(DataUnitStyleIndex),
            nameof(RateUnitOptions), nameof(RateUnitIndex),
            nameof(ClockFormatOptions), nameof(ClockFormatIndex),
            nameof(DataUnitStyleTitleText), nameof(DataUnitStyleDescriptionText),
            nameof(RateUnitTitleText), nameof(RateUnitDescriptionText),
            nameof(ClockFormatTitleText), nameof(ClockFormatDescriptionText),
            nameof(AppThemeModeOptions),
            nameof(AppThemeModeIndex),
            nameof(AppAccentColorModeOptions),
            nameof(AppAccentColorModeIndex),
            nameof(StartupBehaviorModeOptions),
            nameof(StartupBehaviorModeIndex),
            nameof(CloseBehaviorModeOptions),
            nameof(CloseBehaviorModeIndex),
            nameof(MainlandChinaFeatureModeOptions),
            nameof(MainlandChinaFeatureModeIndex),
        ];

        foreach (string propertyName in propertyNames)
        {
            OnPropertyChanged(propertyName);
        }
    }

    /// <summary>Raises property changes for all localized bindable text properties.</summary>
    private void RaiseLocalizedTextChanges()
    {
        RefreshSelectorOptions();
        string[] propertyNames =
        [
            nameof(PageTitleText),
            nameof(DescriptionText),
            nameof(LanguageSectionTitleText),
            nameof(UnitsSectionTitleText), nameof(ConnectionTestRunningText),
            nameof(LanguageTitleText),
            nameof(LanguageDescriptionText),
            // The existing observable language source updates its automatic label in place.
            // Rebinding it during selection would interrupt the open native ComboBox.
            nameof(DisplayLanguageIndex),
            nameof(AppThemeModeTitleText),
            nameof(AppThemeModeDescriptionText),
            nameof(AppThemeFollowSystemText),
            nameof(AppThemeLightText),
            nameof(AppThemeDarkText),
            nameof(DataUnitStyleOptions), nameof(DataUnitStyleIndex),
            nameof(RateUnitOptions), nameof(RateUnitIndex),
            nameof(ClockFormatOptions), nameof(ClockFormatIndex),
            nameof(DataUnitStyleTitleText), nameof(DataUnitStyleDescriptionText),
            nameof(RateUnitTitleText), nameof(RateUnitDescriptionText),
            nameof(ClockFormatTitleText), nameof(ClockFormatDescriptionText),
            nameof(AppThemeModeOptions),
            nameof(AppAccentColorTitleText),
            nameof(AppAccentColorDescriptionText),
            nameof(AppAccentColorFollowSystemText),
            nameof(AppAccentColorCustomText),
            nameof(AppAccentColorPickText),
            nameof(AppAccentColorModeOptions),
            nameof(RestartRequiredTitleText),
            nameof(RestartRequiredNoticeText),
            nameof(LaunchAtStartupTitleText),
            nameof(LaunchAtStartupDescriptionText),
            nameof(StartupSectionTitleText),
            nameof(CheckStartupConflictsTitleText),
            nameof(CheckStartupConflictsDescriptionText),
            nameof(CheckStartupConflictsNowText),
            nameof(StartupGuideTitleText),
            nameof(StartupGuideDescriptionText),
            nameof(StartupGuideShowNowText),
            nameof(StartupRestoreFallbackTitleText),
            nameof(StartupRestoreFallbackDescriptionText),
            nameof(StartupRestoreFallbackStatusText),
            nameof(StartupRestoreFallbackCheckResultText),
            nameof(RegisterText),
            nameof(DetectText),
            nameof(ProxySectionTitleText),
            nameof(TransparentProxyTitleText),
            nameof(TransparentProxyDescriptionText),
            nameof(TransparentProxyServiceTitleText),
            nameof(TransparentProxyServiceDescriptionText),
            nameof(RemoveRegistrationText),
            nameof(MihomoServiceStatusText),
            nameof(MixedPortTitleText),
            nameof(MixedPortDescriptionText),
            nameof(ConnectionTestUrlTitleText),
            nameof(ConnectionTestUrlDescriptionText),
            nameof(ConnectionTestProxyUrl1TitleText),
            nameof(ConnectionTestProxyUrl2TitleText),
            nameof(ConnectionTestDirectUrlTitleText),
            nameof(ConnectionTestStatusColumnText),
            nameof(ConnectionTestLatencyColumnText),
            nameof(ConnectionTestUrlSummaryText),
            nameof(ProxyInformationTitleText),
            nameof(ProxyInformationDescriptionText),
            nameof(ProxyLocalEntryText),
            nameof(ProxyCoreConfigurationText),
            nameof(ProxyCoreBinaryText),
            nameof(ConnectionSamplingTitleText),
            nameof(ConnectionSamplingDescriptionText),
            nameof(SamplingIntervalTitleText),
            nameof(SamplingIntervalDescriptionText),
            nameof(StartupConflictCheckTitleText),
            nameof(StartupConflictCheckDescriptionText),
            nameof(StartupBehaviorModeTitleText),
            nameof(StartupBehaviorModeDescriptionText),
            nameof(StartupBehaviorLastSettingText),
            nameof(StartupBehaviorStartRuleProxyText),
            nameof(StartupBehaviorDisableProxyText),
            nameof(StartupBehaviorModeOptions),
            nameof(TriggerSectionTitleText),
            nameof(TriggersEnabledTitleText),
            nameof(TriggersEnabledDescriptionText),
            nameof(TriggerNotificationsEnabledTitleText),
            nameof(TriggerNotificationsEnabledDescriptionText),
            nameof(IsTriggerEngineRestartPending),
            nameof(TraySectionTitleText),
            nameof(CloseBehaviorModeTitleText),
            nameof(CloseBehaviorModeDescriptionText),
            nameof(CloseBehaviorExitWithoutConfirmationText),
            nameof(CloseBehaviorConfirmExitText),
            nameof(CloseBehaviorMinimizeToTrayText),
            nameof(CloseBehaviorModeOptions),
            nameof(TrayUseMonochromeInactiveIconTitleText),
            nameof(TrayUseMonochromeInactiveIconDescriptionText),
            nameof(TrayVisibleFeaturesTitleText),
            nameof(TrayVisibleFeaturesDescriptionText),
            nameof(TrayVisibleFeatureSummaryText),
            nameof(TrayVisibleFeatureSearchPlaceholderText),
            nameof(WindowsNativeSectionTitleText),
            nameof(WindowsNativeTitleText),
            nameof(WindowsNativeDescriptionText),
            nameof(OpenText),
            nameof(EditText),
            nameof(ExportText),
            nameof(ImportText),
            nameof(CheckText),
            nameof(TestText),
            nameof(WslDiagnosticTitleText),
            nameof(TerminalDiagnosticTitleText),
            nameof(StoreDiagnosticTitleText),
            nameof(DiagnoseText),
            nameof(ApplyText),
            nameof(ResetText),
            nameof(CleanupText),
            nameof(ExitApplicationText),
            nameof(RestartApplicationText),
            nameof(ApplicationLifecycleTitleText),
            nameof(ApplicationLifecycleDescriptionText),
            nameof(DiagnosticNotRunText),
            nameof(WslDiagnosticStatusText),
            nameof(TerminalDiagnosticStatusText),
            nameof(StoreDiagnosticStatusText),
            nameof(CheckStaleProxyTitleText),
            nameof(CheckStaleProxyDescriptionText),
            nameof(RestoreProxyOnExitTitleText),
            nameof(RestoreProxyOnExitDescriptionText),
            nameof(MainlandChinaSectionTitleText),
            nameof(MainlandChinaDisplayTitleText),
            nameof(MainlandChinaDisplayDescriptionText),
            nameof(MainlandChinaDisabledText),
            nameof(MainlandChinaFlagOnlyText),
            nameof(MainlandChinaFlagAndTextText),
            nameof(MainlandChinaKeywordFilterText),
            nameof(MainlandChinaAllText),
            nameof(MainlandChinaFeatureModeOptions),
            nameof(MainlandChinaUrlBlockingTitleText),
            nameof(MainlandChinaUrlBlockingDescriptionText),
            nameof(NotificationSectionTitleText),
            nameof(NotificationEnabledTitleText),
            nameof(NotificationEnabledDescriptionText),
            nameof(NotificationTitleText),
            nameof(NotificationDescriptionText),
            nameof(NotificationDefaultText),
            nameof(NotificationCriticalOnlyText),
            nameof(NotificationMoreText),
            nameof(NotificationLevelOptions),
            nameof(NotificationMatrixTitleText),
            nameof(NotificationMatrixDescriptionText),
            nameof(NotificationMatrixCriticalTitleText),
            nameof(NotificationMatrixCriticalDescriptionText),
            nameof(NotificationMatrixImportantTitleText),
            nameof(NotificationMatrixImportantDescriptionText),
            nameof(NotificationMatrixRoutineTitleText),
            nameof(NotificationMatrixRoutineDescriptionText),
            nameof(NotificationMatrixTriggerTitleText),
            nameof(NotificationMatrixTriggerDescriptionText),
            nameof(DataSectionTitleText),
            nameof(DataPackageTitleText),
            nameof(DataPackageDescriptionText),
            nameof(BackupRestoreTitleText),
            nameof(BackupRestoreDescriptionText),
            nameof(DataExportTitleText),
            nameof(DataExportDescriptionText),
            nameof(DataPackageScopeSettingsText),
            nameof(DataPackageScopeSettingsAndProxyConfigurationText),
            nameof(ResetAllSettingsTitleText),
            nameof(ResetAllSettingsDescriptionText),
            nameof(ClearAllDataTitleText),
            nameof(ClearAllDataDescriptionText),
            nameof(ResetGroupToDefaultsText),
            nameof(ResetGroupConfirmTitleText),
            nameof(ResetGroupConfirmMessageText),
            nameof(ResetGroupServiceDeploymentNoteText),
        ];

        foreach (string propertyName in propertyNames)
        {
            OnPropertyChanged(propertyName);
        }
    }

    /// <summary>
    /// Reloads a transactionally activated package without claiming that restart-bound
    /// regional resources were rebuilt in the current process.
    /// </summary>
    public void ReloadAfterDataImport()
    {
        ClearRuntimeGroupResetRetry();
        OperationErrorText = string.Empty;
        RestartRequiredSettingsBaseline baseline = CaptureRestartRequiredSettingsBaseline();
        ReloadAfterSettingsReset(baseline);
    }

    /// <summary>Gets visible tray feature definitions in persisted order.</summary>
    public IReadOnlyList<SettingsTrayFeatureDefinition> GetTrayVisibleFeatureDefinitions()
    {
        Dictionary<string, SettingsTrayFeatureDefinition> definitions = TrayFeatureDefinitions.ToDictionary(
            static definition => definition.Id,
            StringComparer.OrdinalIgnoreCase);
        List<SettingsTrayFeatureDefinition> selected = [];
        foreach (string id in SplitTrayVisibleFeatureIds(TrayVisibleFeatureIds))
        {
            if (definitions.TryGetValue(id, out SettingsTrayFeatureDefinition definition))
            {
                selected.Add(definition);
            }
        }

        return selected.Count == 0 ? TrayFeatureDefinitions : selected;
    }

    private async Task ReportUnexpectedAsync(string operationName, Exception exception)
    {
        try
        {
            await _errorSink.ReportAsync(
                new ApplicationError(operationName, exception),
                CancellationToken.None);
        }
        catch (Exception sinkException) when (
            !ExceptionGraphClassifier.IsProcessFatal(sinkException))
        {
            // Preserve the generic UI result even when diagnostics are unavailable.
        }
    }

    /// <summary>Requests process-owned data removal without reading repositories that are about to be disposed.</summary>
    public async Task ClearAllDataAsync(CancellationToken cancellationToken)
    {
        await _clearAllDataAsync(cancellationToken);
    }

    public void ExitApplication()
    {
        _exitApplication();
    }

    public void RestartApplication()
    {
        _restartApplication();
    }

    /// <summary>Checks startup conflicts for the currently configured mixed port.</summary>
    /// <returns>Detected startup conflict issues.</returns>
    public Task<IReadOnlyList<StartupConflictIssue>> CheckStartupConflictsAsync(
        CancellationToken cancellationToken)
    {
        return _checkStartupConflictsAsync(MixedPort, cancellationToken);
    }

    private void ReloadAfterMaintenance()
    {
        Load();
        RaiseLocalizedTextChanges();
        RaiseSelectorBindingsChanged();
        ResetDiagnosticStatusText();
    }

}
