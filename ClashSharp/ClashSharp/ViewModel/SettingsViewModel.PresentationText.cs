using System.Collections.Generic;
using System.Globalization;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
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

    public string TransparentProxyDescriptionText => _getString(Distribution.AppDistribution.IsStore
        ? "Settings.TransparentProxy.StoreEdition" : "Settings.TransparentProxy.Description");

    public string TransparentProxyServiceTitleText => _getString("Settings.TransparentProxy.Service.Title");

    public string TransparentProxyServiceDescriptionText => _getString(Distribution.AppDistribution.IsStore
        ? "Settings.TransparentProxy.Service.StoreEdition" : "Settings.TransparentProxy.Service.Description");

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

    public string ProxyLocalEntryText => _proxyInformation.HasValue
        ? string.Format(CultureInfo.CurrentCulture, _getString("Settings.ProxyInformation.LocalEntry.Format"), MixedPort)
        : string.Empty;

    public string ProxyCoreConfigurationText => _proxyInformation is { } info
        ? string.Format(CultureInfo.CurrentCulture, _getString("Settings.ProxyInformation.CoreConfig.Format"), info.ConfigPath)
        : string.Empty;

    public string ProxyCoreBinaryText => _proxyInformation is { } info
        ? string.Format(CultureInfo.CurrentCulture, _getString("Settings.ProxyInformation.CoreBinary.Format"),
            info.IsCoreBinaryAvailable ? info.CoreBinaryPath : _getString("Settings.ProxyInformation.CoreBinary.Missing"))
        : string.Empty;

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

    public string WindowsNativeTitleText => _getString(Distribution.AppDistribution.IsStore
        ? "Settings.WindowsNative.StoreTitle" : "Settings.WindowsNative.Title");

    public string WindowsNativeDescriptionText => _getString(Distribution.AppDistribution.IsStore
        ? "Settings.WindowsNative.StoreDescription" : "Settings.WindowsNative.Description");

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
}
