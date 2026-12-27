using System;
using System.Globalization;
using System.IO;
using System.Linq;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class MasterControlViewModel
{
    private static string CompactUrl(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            return value;
        }

        return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host[4..]
            : uri.Host;
    }

    private string FormatSwitch(bool isEnabled)
    {
        return isEnabled
            ? _localization.GetString("Master.Status.On")
            : _localization.GetString("Master.Status.Off");
    }

    private string GetCoreTileStatusText()
    {
        if (_isNetworkStateKnown) { return _localization.GetString(_isCoreRunning ? "Master.Status.Running" : "Master.Status.NotRunning"); }
        if (!_isCoreAvailable) { return _localization.GetString("Master.Status.CoreUnavailable"); }
        return _localization.GetString("Master.Status.Unavailable");
    }

    private bool RuntimeOwnershipMatchesNetwork => _isNetworkStateKnown && _runtimeSnapshot.RuntimeOwnershipKnown
        && _runtimeSnapshot.NetworkState is { IsKnown: true } network && network.Mode == SelectedMode
        && network.CoreRunning == _isCoreRunning
        && _runtimeSnapshot.EffectiveOwner == (network.CoreRunning
            ? network.TransparentProxyEnabled ? MihomoCoreOwner.Service : MihomoCoreOwner.App
            : MihomoCoreOwner.None);

    private string GetStartupRestoreFallbackStatusText()
    {
        if (!_runtimeSnapshot.IsAvailable) { return _localization.GetString("Master.Status.Unavailable"); }
        return _runtimeSnapshot.StartupRestoreFallback.IsRegistered
            ? _localization.GetString("Settings.StartupRestoreFallback.Status.Registered")
            : _localization.GetString("Settings.StartupRestoreFallback.Status.NotRegistered");
    }

    private string GetMihomoServiceStatusText()
    {
        if (!string.IsNullOrWhiteSpace(_runtimeSnapshot.MihomoService.Message))
        {
            return _runtimeSnapshot.MihomoService.Message;
        }

        if (!_runtimeSnapshot.MihomoService.IsKnown)
        {
            return _localization.GetString("MihomoService.Status.Unknown");
        }

        return _runtimeSnapshot.MihomoService.IsRunning
            ? _localization.GetString("MihomoService.Status.DeployedRunning")
            : _runtimeSnapshot.MihomoService.IsInstalled
                ? _localization.GetString("MihomoService.Status.Deployed")
                : _localization.GetString(Distribution.AppDistribution.IsStore
                    ? "MihomoService.Status.StoreEdition" : "MihomoService.Status.NotDeployed");
    }

    private string GetCoreConfigurationStatusText()
    {
        if (!_runtimeSnapshot.IsAvailable) { return _localization.GetString("Master.Status.Unavailable"); }
        return _runtimeSnapshot.CoreConfiguration.Exists
            ? _localization.GetString("ProfileCatalog.Status.Available")
            : _localization.GetString("Settings.ProxyInformation.CoreBinary.Missing");
    }

    private string GetAppAccentColorText(AppAccentColorMode mode)
    {
        return mode switch
        {
            AppAccentColorMode.FollowSystem => _localization.GetString("Settings.AppAccentColor.FollowSystem"),
            AppAccentColorMode.Custom => _localization.GetString("Settings.AppAccentColor.Custom"),
            _ => _localization.GetString("Settings.AppAccentColor.FollowSystem"),
        };
    }

    private string GetMainlandChinaFeatureText(MainlandChinaFeatureMode mode)
    {
        return mode switch
        {
            MainlandChinaFeatureMode.Disabled => _localization.GetString("Settings.MainlandChinaFeature.Disabled"),
            MainlandChinaFeatureMode.FlagReplacementOnly => _localization.GetString("Settings.MainlandChinaFeature.FlagOnly"),
            MainlandChinaFeatureMode.FlagReplacementAndTextCompletion => _localization.GetString("Settings.MainlandChinaFeature.FlagAndText"),
            MainlandChinaFeatureMode.FlagTextCompletionAndKeywordFilter => _localization.GetString("Settings.MainlandChinaFeature.KeywordFilter"),
            MainlandChinaFeatureMode.AllIncludingUrlBlacklist => _localization.GetString("Settings.MainlandChinaFeature.All"),
            _ => _localization.GetString("Settings.MainlandChinaFeature.Disabled"),
        };
    }

    private static string FormatNumber(long value)
    {
        return Math.Max(0, value).ToString("N0", CultureInfo.CurrentCulture);
    }

    private static string FormatEnabledCount(int enabledCount, int totalCount)
    {
        return string.Create(
            CultureInfo.CurrentCulture,
            $"{Math.Max(0, enabledCount):N0}/{Math.Max(0, totalCount):N0}");
    }

    private string FormatBytes(decimal bytes) => _localization.Formatter.Bytes(bytes);

    private string FormatBytesPerSecond(long bytes) => _localization.Formatter.Rate(bytes);

    private static string CompactPath(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string fileName = Path.GetFileName(value);
        return string.IsNullOrWhiteSpace(fileName) ? value : fileName;
    }

    private string FormatTrayVisibleFeatureCount(string value)
    {
        int count = value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        return string.Format(CultureInfo.CurrentCulture, _localization.GetString("Settings.Tray.VisibleFeatures.Summary.Format"), count);
    }

    private string GetModeTitle(ClashSharpMode mode)
    {
        return mode switch
        {
            ClashSharpMode.Disabled => DisabledModeTitleText,
            ClashSharpMode.Standby => StandbyModeTitleText,
            ClashSharpMode.RuleTakeover => RuleTakeoverModeTitleText,
            ClashSharpMode.FullTakeover => FullTakeoverModeTitleText,
            _ => _localization.GetString("Master.BasicStatus.Unknown"),
        };
    }

    private string GetModeDescription(ClashSharpMode mode)
    {
        return mode switch
        {
            ClashSharpMode.Disabled => DisabledModeDescriptionText,
            ClashSharpMode.Standby => StandbyModeDescriptionText,
            ClashSharpMode.RuleTakeover => RuleTakeoverModeDescriptionText,
            ClashSharpMode.FullTakeover => FullTakeoverModeDescriptionText,
            _ => _localization.GetString("Master.BasicStatus.Unknown"),
        };
    }

    private string GetNotificationLevelText(NotificationLevel level)
    {
        return level switch
        {
            NotificationLevel.Default => _localization.GetString("Settings.Notification.Default"),
            NotificationLevel.CriticalOnly => _localization.GetString("Settings.Notification.CriticalOnly"),
            NotificationLevel.More => _localization.GetString("Settings.Notification.More"),
            _ => _localization.GetString("Settings.Notification.Default"),
        };
    }

    private string GetCloseBehaviorText(CloseBehaviorMode mode)
    {
        return mode switch
        {
            CloseBehaviorMode.ExitWithoutConfirmation => _localization.GetString("Settings.CloseBehavior.ExitWithoutConfirmation"),
            CloseBehaviorMode.ConfirmExit => _localization.GetString("Settings.CloseBehavior.ConfirmExit"),
            CloseBehaviorMode.MinimizeToTray => _localization.GetString("Settings.CloseBehavior.MinimizeToTray"),
            _ => _localization.GetString("Settings.CloseBehavior.MinimizeToTray"),
        };
    }

    private string GetStartupBehaviorText(StartupBehaviorMode mode)
    {
        return mode switch
        {
            StartupBehaviorMode.LastSetting => _localization.GetString("Settings.StartupBehavior.LastSetting"),
            StartupBehaviorMode.StartRuleProxy => _localization.GetString("Settings.StartupBehavior.StartRuleProxy"),
            StartupBehaviorMode.DisableProxy => _localization.GetString("Settings.StartupBehavior.DisableProxy"),
            _ => _localization.GetString("Settings.StartupBehavior.LastSetting"),
        };
    }

    private string GetAppThemeText(AppThemeMode mode)
    {
        return mode switch
        {
            AppThemeMode.FollowSystem => _localization.GetString("Settings.AppTheme.FollowSystem"),
            AppThemeMode.Light => _localization.GetString("Settings.AppTheme.Light"),
            AppThemeMode.Dark => _localization.GetString("Settings.AppTheme.Dark"),
            _ => _localization.GetString("Settings.AppTheme.FollowSystem"),
        };
    }

    private string GetDisplayLanguageText(AppLanguage language)
    {
        return language switch
        {
            AppLanguage.AutoDetect => _localization.GetString("Settings.Language.AutoDetect"),
            AppLanguage.SimplifiedChinese => "简体中文",
            AppLanguage.TraditionalChinese => "繁體中文",
            AppLanguage.English => "English",
            AppLanguage.Russian => "Русский",
            AppLanguage.French => "Français",
            AppLanguage.German => "Deutsch",
            AppLanguage.Persian => "فارسی",
            AppLanguage.Korean => "한국어",
            _ => _localization.GetString("Settings.Language.AutoDetect"),
        };
    }
}
