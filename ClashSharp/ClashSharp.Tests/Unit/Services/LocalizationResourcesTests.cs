using System;
using System.Collections.Generic;
using System.Linq;
using ClashSharp.Model;
using ClashSharp.Strings;

namespace ClashSharp.Tests.Unit.Services;

/// <summary>Tests localized string resource coverage and fallback behavior.</summary>
/// <remarks>
/// Invariants: Every supported language must carry the same key set as English.
/// Thread safety: xUnit may run tests concurrently; resource tables are immutable after type initialization.
/// Side effects: None.
/// </remarks>
public sealed class LocalizationResourcesTests
{
    /// <summary>Verifies every <see cref="AppLanguage"/> has a resource dictionary.</summary>
    [Fact]
    public void Translations_AllSupportedLanguages_HaveDictionaries()
    {
        AppLanguage[] languages = Enum.GetValues<AppLanguage>();

        foreach (AppLanguage language in languages)
        {
            Assert.True(
                LocalizationResources.Translations.ContainsKey(language),
                $"Missing localization dictionary for {language}.");
        }
    }

    /// <summary>Verifies every explicit non-English resource dictionary uses the same key set as English.</summary>
    [Fact]
    public void ExplicitTranslations_NonEnglishLanguages_MatchEnglishKeySet()
    {
        IReadOnlyDictionary<AppLanguage, IReadOnlyDictionary<string, string>> explicitTranslations =
            LocalizationResources.BuildExplicitTranslations()
                .ToDictionary(
                    pair => pair.Key,
                    pair => (IReadOnlyDictionary<string, string>)pair.Value);
        IReadOnlySet<string> englishKeys = explicitTranslations[AppLanguage.English].Keys.ToHashSet(StringComparer.Ordinal);

        Assert.Equal(8, explicitTranslations.Count);
        Assert.True(englishKeys.Count >= 704);
        Assert.DoesNotContain(AppLanguage.AutoDetect, explicitTranslations.Keys);

        foreach ((AppLanguage language, IReadOnlyDictionary<string, string> translations) in explicitTranslations)
        {
            string[] missingKeys = englishKeys.Except(translations.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            string[] extraKeys = translations.Keys.Except(englishKeys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

            Assert.True(missingKeys.Length == 0, $"{language} is missing: {string.Join(", ", missingKeys)}");
            Assert.True(extraKeys.Length == 0, $"{language} has unexpected keys: {string.Join(", ", extraKeys)}");
        }
    }

    /// <summary>
    /// Every translation of a composite format carries exactly the English placeholders and formats without error.
    /// A dropped placeholder silently loses a value (a name, a size, a date); an extra or malformed one throws
    /// <see cref="FormatException"/> at the moment the text is needed, often inside a notification.
    /// </summary>
    [Fact]
    public void ExplicitTranslations_KeepTheEnglishPlaceholdersAndFormatCleanly()
    {
        Dictionary<AppLanguage, Dictionary<string, string>> translations = LocalizationResources.BuildExplicitTranslations()
            .ToDictionary(pair => pair.Key, pair => pair.Value.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal));
        Dictionary<string, string> english = translations[AppLanguage.English];
        List<string> failures = [];
        foreach ((AppLanguage language, Dictionary<string, string> catalog) in translations)
        {
            foreach ((string key, string englishText) in english)
            {
                if (!catalog.TryGetValue(key, out string? text)) { continue; }
                SortedSet<int> expected = PlaceholderIndices(englishText);
                SortedSet<int> actual = PlaceholderIndices(text);
                if (!expected.SetEquals(actual))
                {
                    failures.Add($"{language} {key}: {{{string.Join(",", actual)}}} instead of {{{string.Join(",", expected)}}}");
                    continue;
                }

                if (expected.Count == 0 && !text.Contains('{', StringComparison.Ordinal)) { continue; }
                object[] arguments = Enumerable.Range(0, expected.Count == 0 ? 0 : expected.Max + 1).Select(index => (object)("v" + index)).ToArray();
                try
                {
                    _ = string.Format(System.Globalization.CultureInfo.InvariantCulture, text, arguments);
                }
                catch (FormatException)
                {
                    failures.Add($"{language} {key}: does not format");
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static SortedSet<int> PlaceholderIndices(string text)
    {
        // Doubled braces are literal text; a format item is {index[,alignment][:format]}.
        string unescaped = text.Replace("{{", string.Empty, StringComparison.Ordinal).Replace("}}", string.Empty, StringComparison.Ordinal);
        return new(System.Text.RegularExpressions.Regex.Matches(unescaped, @"\{(\d+)(?:,[^}:]*)?(?::[^}]*)?\}")
            .Select(match => int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>Verifies automatic language selection keeps the established Simplified Chinese alias.</summary>
    [Fact]
    public void Translations_AutoDetect_AliasesSimplifiedChineseCatalog()
    {
        Assert.Same(
            LocalizationResources.Translations[AppLanguage.SimplifiedChinese],
            LocalizationResources.Translations[AppLanguage.AutoDetect]);
    }

    /// <summary>Verifies removed backup/data-package entry points are not exposed in addition to current export choices.</summary>
    [Fact]
    public void Translations_DoNotExposeRemovedBackupEntryPoints()
    {
        string[] removedStandaloneBackupKeys =
        [
            "Command.Backup",
            "Master.Tile.Backup",
            "Master.Tile.Description.Backup",
            "Master.Status.BackupAvailable",
            "Settings.DataPackage.Scope.All",
            "Settings.DataPackage.Scope.All.Description",
            "Settings.DataPackage.Scope.SystemLogs",
            "Settings.DataPackage.Scope.SystemLogs.Description",
        ];

        foreach (IReadOnlyDictionary<string, string> translations in LocalizationResources.Translations.Values)
        {
            foreach (string key in removedStandaloneBackupKeys)
            {
                Assert.False(translations.ContainsKey(key), $"Removed backup entry point key remains: {key}");
            }
        }
    }

    /// <summary>Verifies non-CJK languages do not contain copied Chinese resource values.</summary>
    [Fact]
    public void Translations_NonCjkLanguages_DoNotContainCjkValues()
    {
        AppLanguage[] languages =
        [
            AppLanguage.English,
            AppLanguage.Russian,
            AppLanguage.French,
            AppLanguage.German,
            AppLanguage.Persian,
            AppLanguage.Korean,
        ];

        foreach (AppLanguage language in languages)
        {
            string[] cjkValues = LocalizationResources.Translations[language]
                .Where(pair => pair.Value.Any(IsCjk))
                .Select(pair => $"{language}:{pair.Key}={pair.Value}")
                .Order(StringComparer.Ordinal)
                .ToArray();

            Assert.Empty(cjkValues);
        }
    }

    /// <summary>Verifies Chinese resource dictionaries do not contain accidentally pasted Cyrillic strings.</summary>
    [Theory]
    [InlineData(AppLanguage.SimplifiedChinese)]
    [InlineData(AppLanguage.TraditionalChinese)]
    public void Translations_ChineseLanguages_DoNotContainCyrillicValues(AppLanguage language)
    {
        string[] cyrillicValues = LocalizationResources.Translations[language]
            .Where(pair => pair.Value.Any(IsCyrillic))
            .Select(pair => $"{language}:{pair.Key}={pair.Value}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(cyrillicValues);
    }

    /// <summary>Verifies known previously mixed resource values stay in the matching language.</summary>
    [Theory]
    [InlineData(AppLanguage.SimplifiedChinese, "About.Runtime.Value", "基于 .NET 10 和 WinUI 3 构建")]
    [InlineData(AppLanguage.SimplifiedChinese, "Settings.ConnectionTest.Succeeded.Format", "连接测试成功，HTTP 状态：{0}。")]
    [InlineData(AppLanguage.TraditionalChinese, "Settings.ConnectionTest.Succeeded.Format", "連線測試成功，HTTP 狀態：{0}。")]
    [InlineData(AppLanguage.TraditionalChinese, "StartupConflict.Mihomo.Title", "另一個 mihomo 核心正在執行")]
    [InlineData(AppLanguage.Russian, "About.ProxyInformation.Title", "Локальный прокси")]
    [InlineData(AppLanguage.Russian, "Settings.ConnectionTest.Succeeded.Format", "Проверка подключения успешна, HTTP-статус: {0}.")]
    [InlineData(AppLanguage.Russian, "StartupConflict.Proxy.Repair", "Отключить прокси")]
    [InlineData(AppLanguage.French, "About.ProxyInformation.Title", "Proxy local")]
    [InlineData(AppLanguage.French, "Settings.ConnectionTest.Succeeded.Format", "Test de connexion réussi, état HTTP : {0}.")]
    [InlineData(AppLanguage.French, "StartupConflict.Proxy.Repair", "Désactiver le proxy")]
    [InlineData(AppLanguage.German, "Settings.ConnectionTest.Succeeded.Format", "Verbindungstest erfolgreich, HTTP-Status: {0}.")]
    [InlineData(AppLanguage.Persian, "About.ProxyInformation.Title", "پروکسی محلی")]
    [InlineData(AppLanguage.Persian, "Settings.ConnectionTest.Succeeded.Format", "آزمایش اتصال موفق بود. وضعیت HTTP: {0}.")]
    [InlineData(AppLanguage.Persian, "StartupConflict.Proxy.Repair", "غیرفعال کردن پروکسی")]
    [InlineData(AppLanguage.Korean, "About.ProxyInformation.Title", "로컬 프록시")]
    [InlineData(AppLanguage.Korean, "Settings.ConnectionTest.Succeeded.Format", "연결 테스트에 성공했습니다. HTTP 상태: {0}.")]
    [InlineData(AppLanguage.Korean, "StartupConflict.Proxy.Repair", "프록시 끄기")]
    public void Translations_PreviouslyMixedValues_AreCorrectLanguage(AppLanguage language, string key, string expected)
    {
        // Authored text: the runtime right-to-left table adds bidirectional marks, checked in RightToLeftCatalogTextTests.
        Assert.Equal(expected, LocalizationResources.BuildExplicitTranslations()[language][key]);
    }

    /// <summary>Verifies core navigation keys are present in the English fallback resources.</summary>
    [Theory]
    [InlineData("Nav.MasterControl")]
    [InlineData("Nav.Settings")]
    [InlineData("Nav.About")]
    [InlineData("Page.About.Description")]
    [InlineData("About.GitHub.Title")]
    [InlineData("About.Mihomo.Title")]
    [InlineData("Command.Refresh")]
    [InlineData("Command.Edit")]
    [InlineData("Command.Export")]
    [InlineData("Command.Save")]
    [InlineData("Command.Register")]
    [InlineData("Command.Detect")]
    [InlineData("Settings.MainlandChinaDisplay.Description")]
    [InlineData("Settings.ConnectionTestUrl.Proxy1")]
    [InlineData("Settings.ConnectionTestUrl.Proxy2")]
    [InlineData("Settings.ConnectionTestUrl.Direct")]
    [InlineData("Settings.MainlandChinaFeature.All")]
    [InlineData("Settings.ProxyInformation.CoreConfig.Format")]
    [InlineData("Settings.Section.Startup")]
    [InlineData("Settings.AppAccentColor.Title")]
    [InlineData("Settings.AppAccentColor.FollowSystem")]
    [InlineData("Settings.AppAccentColor.Custom")]
    [InlineData("Settings.AppAccentColor.Pick")]
    [InlineData("Settings.RestartRequired.Title")]
    [InlineData("Settings.RestartRequired.Message")]
    [InlineData("Settings.RestartSettingConfirm.Title")]
    [InlineData("Settings.RestartSettingConfirm.Message")]
    [InlineData("Settings.ResetGroupToDefaults")]
    [InlineData("Settings.ResetGroupConfirm.Title")]
    [InlineData("Settings.ResetGroupConfirm.Message")]
    [InlineData("Settings.ResetGroupConfirm.ServiceDeploymentNote")]
    [InlineData("Settings.DataPackage.Title")]
    [InlineData("Settings.DataPackage.Description")]
    [InlineData("Settings.DataPackage.Scope.Settings")]
    [InlineData("Settings.DataPackage.Scope.SettingsAndProxyConfiguration")]
    [InlineData("Settings.DataPackage.Scope.Settings.Description")]
    [InlineData("Settings.DataPackage.Scope.SettingsAndProxyConfiguration.Description")]
    [InlineData("Settings.DataExport.Title")]
    [InlineData("Settings.DataExport.Description")]
    [InlineData("Settings.DataImport.Warning.Title")]
    [InlineData("Settings.DataImport.Completed")]
    [InlineData("Settings.DataImport.Completed.Description")]
    [InlineData("Settings.DataImport.Invalid")]
    [InlineData("Settings.DataImport.Invalid.Description")]
    [InlineData("Settings.DataImport.Failed")]
    [InlineData("Settings.DataImport.Failed.Description")]
    [InlineData("Settings.DataImport.Warning.Message")]
    [InlineData("Settings.DataImport.Warning.ReplaceProfiles")]
    [InlineData("Settings.DataImport.Warning.Scope.Format")]
    [InlineData("Settings.DataImport.SecondConfirm.Title")]
    [InlineData("Settings.DataImport.SecondConfirm.Message")]
    [InlineData("Settings.CheckStartupConflicts.Title")]
    [InlineData("Settings.ConnectionTestUrl.Summary.Default")]
    [InlineData("Settings.ConnectionTestUrl.Provider.Custom")]
    [InlineData("Settings.ConnectionTestUrl.Provider.Google")]
    [InlineData("Settings.ConnectionTestUrl.Provider.GitHub")]
    [InlineData("Settings.ConnectionTestUrl.Provider.Baidu")]
    [InlineData("Settings.ConnectionTestUrl.Provider.Bilibili")]
    [InlineData("Settings.ConnectionTestUrl.Provider.Zhihu")]
    [InlineData("Settings.ConnectionTestUrl.Provider.YouTube")]
    [InlineData("Settings.ConnectionTestUrl.Provider.ChatGPT")]
    [InlineData("Settings.ConnectionTestUrl.Provider.OpenAI")]
    [InlineData("Settings.StartupGuide.Title")]
    [InlineData("Settings.StartupGuide.ShowNow")]
    [InlineData("Settings.StartupRestoreFallback.Title")]
    [InlineData("Settings.StartupRestoreFallback.Status.Registered")]
    [InlineData("Settings.StartupRestoreFallback.Status.NotRegistered")]
    [InlineData("StartupPrompt.Check.Subscription.Title")]
    [InlineData("StartupPrompt.Check.Subscription.Ready")]
    [InlineData("StartupPrompt.Check.Subscription.Missing")]
    [InlineData("StartupPrompt.Check.TransparentProxy.Title")]
    [InlineData("StartupPrompt.Check.TransparentProxy.Missing")]
    [InlineData("Startup.Shell.Starting")]
    [InlineData("Startup.Shell.Failed")]
    [InlineData("Startup.Shell.InstallerTransactionPending")]
    [InlineData("StartupPrompt.Check.Fallback.Title")]
    [InlineData("StartupPrompt.Check.StaleProxy.Title")]
    [InlineData("StartupPrompt.Check.Unavailable")]
    [InlineData("MihomoService.Status.NotDeployed")]
    [InlineData("MihomoService.Status.DeployedRunning")]
    [InlineData("Tray.Menu.Mode")]
    [InlineData("Tray.Menu.Status")]
    [InlineData("Tray.Menu.Pages")]
    [InlineData("Tray.Status.Mode.Format")]
    [InlineData("Tray.Status.Node.Format")]
    [InlineData("Tray.Status.NodeUnavailable")]
    [InlineData("Tray.Status.Latency.Format")]
    [InlineData("Tray.Status.LatencyUnavailable")]
    [InlineData("Master.BasicStatus.Unavailable")]
    [InlineData("Master.BasicStatus.Ready")]
    [InlineData("Master.BasicStatus.Active")]
    [InlineData("Master.Tile.Core")]
    [InlineData("Master.Tile.SystemProxy")]
    [InlineData("Master.Tile.TransparentProxy")]
    [InlineData("Master.Tile.Latency")]
    [InlineData("Master.Tile.StartupLaunch")]
    [InlineData("Master.Tile.ActiveProfile")]
    [InlineData("Master.Tile.MixedPort")]
    [InlineData("Master.Tile.ConnectionTest")]
    [InlineData("Master.Tile.ConnectionTestProxyUrl1")]
    [InlineData("Master.Tile.ConnectionTestProxyUrl2")]
    [InlineData("Master.Tile.ConnectionTestDirectUrl")]
    [InlineData("Master.Tile.StartupPrompt")]
    [InlineData("Master.Tile.StartupConflicts")]
    [InlineData("Master.Tile.AppName")]
    [InlineData("Master.Tile.Visible")]
    [InlineData("Master.Tile.Edit")]
    [InlineData("Master.Tile.EditTiles")]
    [InlineData("Master.Tile.SearchPlaceholder")]
    [InlineData("Master.Tile.Description.Core")]
    [InlineData("Master.Tile.Description.SystemProxy")]
    [InlineData("Master.Tile.Description.TransparentProxy")]
    [InlineData("Master.Tile.Description.Latency")]
    [InlineData("Master.Tile.Description.StartupLaunch")]
    [InlineData("Master.Tile.Description.ActiveProfile")]
    [InlineData("Master.Tile.Description.MixedPort")]
    [InlineData("Master.Tile.Description.ConnectionTest")]
    [InlineData("Master.Tile.Description.ConnectionTestProxyUrl1")]
    [InlineData("Master.Tile.Description.ConnectionTestProxyUrl2")]
    [InlineData("Master.Tile.Description.ConnectionTestDirectUrl")]
    [InlineData("Master.Tile.Description.StartupPrompt")]
    [InlineData("Master.Tile.Description.StartupConflicts")]
    [InlineData("Master.Tile.Description.AppName")]
    [InlineData("Master.Tile.Description.AppVersion")]
    [InlineData("Master.Tile.Description.AppRuntime")]
    [InlineData("Settings.RestartRequiredNotice")]
    [InlineData("Master.Status.Seconds.Format")]
    [InlineData("Master.Log.ApplyModeFailed")]
    [InlineData("Master.Status.CurrentNodeUnavailable")]
    [InlineData("Master.Status.LatencyUnavailable")]
    [InlineData("Master.Status.Latency.Format")]
    [InlineData("Master.LatencyDialog.Title")]
    [InlineData("Master.LatencyDialog.Running")]
    [InlineData("Master.LatencyDialog.Completed.Format")]
    [InlineData("Master.LatencyDialog.Failed")]
    [InlineData("Master.LatencyDialog.Description")]
    [InlineData("ProxyNodes.Latency.Direct")]
    [InlineData("ProxyNodes.Latency.NoEndpoint")]
    [InlineData("ProxyNodes.Latency.Failed")]
    [InlineData("Master.Status.StartupLaunchOn")]
    [InlineData("Master.Status.StartupLaunchOff")]
    [InlineData("Tray.Settings")]
    [InlineData("Tray.SafeExit")]
    [InlineData("Settings.Section.Notification")]
    [InlineData("Settings.Notification.Enabled.Title")]
    [InlineData("Settings.Notification.Enabled.Description")]
    [InlineData("Settings.Section.Triggers")]
    [InlineData("Settings.Triggers.Enabled.Title")]
    [InlineData("Settings.Triggers.Enabled.Description")]
    [InlineData("Settings.Triggers.Notifications.Title")]
    [InlineData("Settings.Triggers.Notifications.Description")]
    [InlineData("Settings.Section.Tray")]
    [InlineData("Settings.CloseBehavior.Title")]
    [InlineData("Settings.CloseBehavior.Description")]
    [InlineData("Settings.CloseBehavior.ExitWithoutConfirmation")]
    [InlineData("Settings.CloseBehavior.ConfirmExit")]
    [InlineData("Settings.CloseBehavior.MinimizeToTray")]
    [InlineData("Settings.Tray.MonochromeInactiveIcon.Title")]
    [InlineData("Settings.Tray.MonochromeInactiveIcon.Description")]
    [InlineData("Settings.Tray.VisibleFeatures.Title")]
    [InlineData("Settings.Tray.VisibleFeatures.Description")]
    [InlineData("Settings.Tray.VisibleFeatures.Summary.Format")]
    [InlineData("Settings.Tray.VisibleFeatures.SearchPlaceholder")]
    [InlineData("Settings.Tray.Feature.Status")]
    [InlineData("Settings.Tray.Feature.Status.Description")]
    [InlineData("Settings.Tray.Feature.Mode")]
    [InlineData("Settings.Tray.Feature.Mode.Description")]
    [InlineData("Settings.Tray.Feature.Pages")]
    [InlineData("Settings.Tray.Feature.Pages.Description")]
    [InlineData("Settings.Tray.Feature.TransparentProxy")]
    [InlineData("Settings.Tray.Feature.TransparentProxy.Description")]
    [InlineData("Settings.Tray.Feature.Settings")]
    [InlineData("Settings.Tray.Feature.Settings.Description")]
    [InlineData("Settings.Tray.Feature.SafeExit")]
    [InlineData("Settings.Tray.Feature.SafeExit.Description")]
    [InlineData("Notification.ProxyMode.Title")]
    [InlineData("Notification.ProxyMode.Message.Format")]
    [InlineData("Notification.TriggerFired.Title")]
    [InlineData("Notification.TriggerFired.Message.Format")]
    [InlineData("Notification.ConnectionTestTimeout.Title")]
    [InlineData("Notification.ConnectionTestTimeout.Message.Format")]
    [InlineData("Notification.Custom.Title")]
    [InlineData("Notification.Custom.Message")]
    [InlineData("Notification.Log.Shown")]
    [InlineData("Notification.Log.Suppressed")]
    [InlineData("Notification.Log.Failed")]
    [InlineData("Logs.Filter.SearchPlaceholder")]
    [InlineData("Logs.Filter.Level")]
    [InlineData("Logs.Filter.Category")]
    [InlineData("Logs.Filter.AllLevels")]
    [InlineData("Logs.Filter.AllCategories")]
    [InlineData("Logs.Column.Time")]
    [InlineData("Logs.Column.Level")]
    [InlineData("Logs.Column.Category")]
    [InlineData("Logs.Column.Content")]
    [InlineData("Logs.Empty")]
    [InlineData("Triggers.Log.Fired.Format")]
    [InlineData("ApplicationAction.UiPickerRequired.Format")]
    [InlineData("Command.Next")]
    [InlineData("Triggers.EnableAll")]
    [InlineData("Triggers.DisableAll")]
    [InlineData("Triggers.DisabledNotice")]
    [InlineData("Triggers.Add.NameStep")]
    [InlineData("Triggers.Add.ConditionStep")]
    [InlineData("Triggers.Add.ActionStep")]
    [InlineData("Links.Dialog.AddTitle")]
    [InlineData("Links.Dialog.Name")]
    [InlineData("Links.Dialog.DefaultName")]
    [InlineData("Links.Dialog.Uri")]
    [InlineData("ProxyNodes.Command.RefreshRuntime")]
    [InlineData("NetworkTakeover.Disabled")]
    [InlineData("NetworkTakeover.Standby")]
    [InlineData("NetworkTakeover.StartupRecovered")]
    [InlineData("NetworkTakeover.SystemProxy.Full")]
    [InlineData("NetworkTakeover.SystemProxy.Rule")]
    [InlineData("NetworkTakeover.TransparentProxy.Full")]
    [InlineData("NetworkTakeover.TransparentProxy.Rule")]
    [InlineData("NetworkTakeover.TransparentProxyServiceMissing.Full")]
    [InlineData("NetworkTakeover.TransparentProxyServiceMissing.Rule")]
    [InlineData("ProxyRecovery.CheckDisabled")]
    [InlineData("ProxyRecovery.NoStaleProxy")]
    [InlineData("ProxyRecovery.Disabled")]
    [InlineData("ProxyRecovery.StartupFailed")]
    [InlineData("StartupLaunch.UpdateFailed")]
    [InlineData("Startup.Log.ProxyBehaviorFailed")]
    [InlineData("Startup.Log.ConflictDialogSkipped")]
    [InlineData("Startup.Log.PromptSkipped")]
    [InlineData("Profiles.Log.FilePickerNoMainWindow")]
    [InlineData("Maintenance.LogClearFailed")]
    [InlineData("Maintenance.RuntimeCleanupFailed")]
    [InlineData("Maintenance.FileDeleteFailed")]
    [InlineData("Maintenance.DirectoryDeleteFailed")]
    [InlineData("ConnectionSampling.Failed")]
    [InlineData("ConnectionSampling.Recovered")]
    [InlineData("ConnectionSampling.RecoveredDetail.Format")]
    [InlineData("Diagnostic.Failed.Diagnose")]
    [InlineData("Diagnostic.Failed.Apply")]
    [InlineData("Diagnostic.Failed.Reset")]
    [InlineData("Diagnostic.UnsupportedCommand")]
    [InlineData("StartupConflict.Dialog.Introduction")]
    [InlineData("CoreConfiguration.Imported")]
    [InlineData("CoreConfiguration.Validated")]
    [InlineData("ProfileCatalog.Status.Added")]
    [InlineData("ProfileCatalog.Status.Available")]
    [InlineData("ProfileCatalog.Status.Canceled")]
    [InlineData("ProfileCatalog.Subscription.CheckSucceeded.Format")]
    [InlineData("ProfileCatalog.Subscription.CheckFailed")]
    [InlineData("ProfileCatalog.Subscription.Downloading")]
    [InlineData("ProfileCatalog.Subscription.Updated")]
    [InlineData("ProfileCatalog.Subscription.UpdateFailed")]
    [InlineData("ProfileCatalog.Profile.BuiltInDirectAvailable")]
    [InlineData("ProfileCatalog.Profile.ValidationSucceeded")]
    [InlineData("ProfileCatalog.Profile.ValidationFailed")]
    [InlineData("ProfileCatalog.BuiltInDirect.Name")]
    [InlineData("ProfilePreview.CurrentConfiguration")]
    [InlineData("RuleCatalog.BuiltInDirect.Name")]
    [InlineData("Region.CN")]
    [InlineData("Region.MainlandChina.CN")]
    [InlineData("Region.HK")]
    [InlineData("Region.MO")]
    [InlineData("Region.TW")]
    [InlineData("Region.JP")]
    [InlineData("Region.KR")]
    [InlineData("Region.SG")]
    [InlineData("Region.US")]
    [InlineData("Region.GB")]
    [InlineData("Region.DE")]
    [InlineData("Region.FR")]
    [InlineData("Region.MainlandChina.HK")]
    [InlineData("Region.MainlandChina.MO")]
    [InlineData("Region.MainlandChina.TW")]
    [InlineData("WindowsDiagnostic.Wsl.Ready")]
    [InlineData("WindowsDiagnostic.Wsl.ProxyEnvironmentMissing")]
    [InlineData("WindowsDiagnostic.Wsl.BridgeMissing")]
    [InlineData("WindowsDiagnostic.Wsl.Unavailable")]
    [InlineData("WindowsDiagnostic.Target.Terminal")]
    [InlineData("WindowsDiagnostic.Terminal.Ready")]
    [InlineData("WindowsDiagnostic.Terminal.ProxyEnvironmentMissing")]
    [InlineData("WindowsDiagnostic.MicrosoftStore.Ready")]
    [InlineData("WindowsDiagnostic.MicrosoftStore.LoopbackMissing")]
    [InlineData("Close.Confirm.Title")]
    [InlineData("Close.Confirm.Message")]
    public void Translations_EnglishFallback_ContainsRequiredCoreKeys(string key)
    {
        Assert.True(
            LocalizationResources.Translations[AppLanguage.English].ContainsKey(key),
            $"Missing English fallback key {key}.");
    }

    /// <summary>Verifies the accent color picker command clearly communicates custom color selection.</summary>
    [Fact]
    public void Translations_AccentColorPickText_DescribesCustomColorSelection()
    {
        Assert.Equal("选择自定义颜色", LocalizationResources.Translations[AppLanguage.SimplifiedChinese]["Settings.AppAccentColor.Pick"]);
        Assert.Equal("選擇自訂顏色", LocalizationResources.Translations[AppLanguage.TraditionalChinese]["Settings.AppAccentColor.Pick"]);
        Assert.Equal("Choose custom color", LocalizationResources.Translations[AppLanguage.English]["Settings.AppAccentColor.Pick"]);
    }

    /// <summary>Verifies Simplified Chinese uses the requested template title and standard wording elsewhere.</summary>
    [Fact]
    public void Translations_SimplifiedChinese_DoesNotUseLegacyDefaultWording()
    {
        IReadOnlyDictionary<string, string> translations = LocalizationResources.Translations[AppLanguage.SimplifiedChinese];
        const string presetTitle = "Master.Preset.Default.Title";
        Assert.Equal("缺省", translations[presetTitle]);
        string[] legacyValues = translations
            .Where(pair => pair.Key != presetTitle && pair.Value.Contains("缺省", StringComparison.Ordinal))
            .Select(pair => $"{pair.Key}={pair.Value}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Empty(legacyValues);
    }

    /// <summary>Verifies China and mainland China labels remain separate so completion level can choose between them.</summary>
    [Fact]
    public void Translations_ChinaAndMainlandChinaLabels_AreSeparate()
    {
        Assert.Equal("中国", LocalizationResources.Translations[AppLanguage.SimplifiedChinese]["Region.CN"]);
        Assert.Equal("中国大陆", LocalizationResources.Translations[AppLanguage.SimplifiedChinese]["Region.MainlandChina.CN"]);
        Assert.Equal("China", LocalizationResources.Translations[AppLanguage.English]["Region.CN"]);
        Assert.Equal("Mainland China", LocalizationResources.Translations[AppLanguage.English]["Region.MainlandChina.CN"]);
        Assert.Equal("چین", LocalizationResources.Translations[AppLanguage.Persian]["Region.CN"]);
        Assert.Equal("چین قاره‌ای", LocalizationResources.Translations[AppLanguage.Persian]["Region.MainlandChina.CN"]);
    }

    /// <summary>Verifies the Persian catalog uses Arabic-script text rather than leftover Latin copies.</summary>
    [Fact]
    public void Translations_PersianCatalog_ContainsArabicScriptValues()
    {
        string[] arabicValues = LocalizationResources.Translations[AppLanguage.Persian]
            .Where(pair => pair.Value.Any(IsArabicScript))
            .Select(pair => pair.Key)
            .ToArray();

        Assert.True(arabicValues.Length >= 600, $"Persian catalog has too few Arabic-script values: {arabicValues.Length}.");
    }

    /// <summary>Verifies the Korean catalog uses Hangul text rather than leftover Latin copies.</summary>
    [Fact]
    public void Translations_KoreanCatalog_ContainsHangulValues()
    {
        string[] hangulValues = LocalizationResources.Translations[AppLanguage.Korean]
            .Where(pair => pair.Value.Any(IsHangul))
            .Select(pair => pair.Key)
            .ToArray();

        Assert.True(hangulValues.Length >= 600, $"Korean catalog has too few Hangul values: {hangulValues.Length}.");
    }

    private static bool IsCjk(char value)
    {
        return value is >= '\u4E00' and <= '\u9FFF';
    }

    private static bool IsCyrillic(char value)
    {
        return value is >= '\u0400' and <= '\u04FF'
            or >= '\u0500' and <= '\u052F';
    }

    private static bool IsHangul(char value)
    {
        return value is >= '\uAC00' and <= '\uD7AF'
            or >= '\u1100' and <= '\u11FF'
            or >= '\u3130' and <= '\u318F';
    }

    private static bool IsArabicScript(char value)
    {
        return value is >= '\u0600' and <= '\u06FF'
            or >= '\u0750' and <= '\u077F'
            or >= '\u08A0' and <= '\u08FF'
            or >= '\uFB50' and <= '\uFDFF'
            or >= '\uFE70' and <= '\uFEFF';
    }
}
