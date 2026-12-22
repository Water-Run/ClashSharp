using System;

namespace ClashSharp.ViewModel;

/// <summary>Bindable view model for the main application shell.</summary>
/// <remarks>
/// Invariants: Navigation labels are non-null after construction.
/// Thread safety: Not thread-safe; intended for UI-thread shell binding.
/// Side effects: Subscribes to localization change notifications until disposed.
/// </remarks>
internal sealed class MainWindowViewModel : ObservableObject, IDisposable
{
    /// <summary>Localization provider used by navigation labels.</summary>
    private readonly IShellLocalization _localization;

    /// <summary>Restart-required state source used by the settings navigation marker.</summary>
    private readonly IShellRestartState _restartState;

    /// <summary>Backing field for <see cref="MasterControlText"/>.</summary>
    private string _masterControlText = string.Empty;

    /// <summary>Backing field for <see cref="ProxiesText"/>.</summary>
    private string _proxiesText = string.Empty;

    /// <summary>Backing field for <see cref="ProxyNodesText"/>.</summary>
    private string _proxyNodesText = string.Empty;

    /// <summary>Backing field for <see cref="ProfilesText"/>.</summary>
    private string _profilesText = string.Empty;

    /// <summary>Backing field for <see cref="LinksText"/>.</summary>
    private string _linksText = string.Empty;

    /// <summary>Backing field for <see cref="RulesText"/>.</summary>
    private string _rulesText = string.Empty;

    /// <summary>Backing field for <see cref="StatisticsText"/>.</summary>
    private string _statisticsText = string.Empty;

    /// <summary>Backing field for <see cref="ConnectionsText"/>.</summary>
    private string _connectionsText = string.Empty;

    /// <summary>Backing field for <see cref="TriggersText"/>.</summary>
    private string _triggersText = string.Empty;

    /// <summary>Backing field for <see cref="AboutText"/>.</summary>
    private string _aboutText = string.Empty;

    /// <summary>Backing field for <see cref="SettingsText"/>.</summary>
    private string _settingsText = string.Empty;

    private bool _isExitFailureVisible;
    private bool _hasSettingsApplicationFailures;
    private bool _isSettingsPageActive;
    private bool _isInstallationPinUnavailableVisible;
    private bool _isLanPortalVisible;
    private Uri? _dismissedPortal;

    public Uri? LanPortal { get; private set; }
    public string LanPortalTitle => _localization.GetString("LanPortal.Found");
    public string LanPortalAction => _localization.GetString("LanPortal.Open");
    public string LanPortalDescription => LanPortal is null ? string.Empty
        : string.Format(System.Globalization.CultureInfo.CurrentCulture, _localization.GetString("LanPortal.Description"), LanPortal.Authority);
    public bool IsLanPortalVisible
    {
        get => _isLanPortalVisible;
        set
        {
            if (SetProperty(ref _isLanPortalVisible, value) && !value && LanPortal is not null) { _dismissedPortal = LanPortal; }
        }
    }

    internal void ReportLanPortal(Uri? portal)
    {
        if (LanPortal == portal) { return; }
        LanPortal = portal;
        OnPropertyChanged(nameof(LanPortal));
        OnPropertyChanged(nameof(LanPortalDescription));
        IsLanPortalVisible = portal is not null && portal != _dismissedPortal;
    }

    /// <summary>Whether a requested native taskbar confirmation could not be offered.</summary>
    public bool IsInstallationPinUnavailableVisible
    {
        get => _isInstallationPinUnavailableVisible;
        set => SetProperty(ref _isInstallationPinUnavailableVisible, value);
    }

    /// <summary>Localized title for the dismissible installation taskbar notice.</summary>
    public string InstallationPinTitleText => _localization.GetString("Installation.Taskbar.Title");
    /// <summary>Localized manual pinning guidance when native confirmation is unavailable.</summary>
    public string InstallationPinUnavailableText => _localization.GetString("Installation.Taskbar.Unavailable");

    public bool HasSettingsApplicationFailures
    {
        get => _hasSettingsApplicationFailures;
        set
        {
            if (SetProperty(ref _hasSettingsApplicationFailures, value))
            {
                OnPropertyChanged(nameof(IsSettingsRecoveryVisible));
            }
        }
    }

    /// <summary>Gets or sets whether the current page provides the full settings recovery controls.</summary>
    public bool IsSettingsPageActive
    {
        get => _isSettingsPageActive;
        set
        {
            if (SetProperty(ref _isSettingsPageActive, value))
            {
                OnPropertyChanged(nameof(IsSettingsRecoveryVisible));
            }
        }
    }

    public bool IsSettingsRecoveryVisible => HasSettingsApplicationFailures && !IsSettingsPageActive;
    public string SettingsRecoveryTitleText => _localization.GetString("Settings.Recovery.Title");
    public string SettingsRecoveryDescriptionText => _localization.GetString("Settings.Recovery.Description");
    public string OpenSettingsRecoveryText => _localization.GetString("Settings.Recovery.Open");

    /// <summary>Gets or sets whether the shell exposes a failed safe-exit attempt.</summary>
    public bool IsExitFailureVisible
    {
        get => _isExitFailureVisible;
        set => SetProperty(ref _isExitFailureVisible, value);
    }

    /// <summary>Gets the localized safe-exit failure title.</summary>
    public string ExitFailureTitleText => _localization.GetString("Close.Failed.Title");

    /// <summary>Gets the localized recovery guidance after a safe-exit failure.</summary>
    public string ExitFailureMessageText => _localization.GetString("Close.Failed.Message");

    /// <summary>Initializes a shell view model with localization dependencies.</summary>
    /// <param name="localization">Localization provider. Must not be null.</param>
    /// <param name="restartState">Optional restart-required state source.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localization"/> is null.</exception>
    public MainWindowViewModel(
        IShellLocalization localization,
        IShellRestartState? restartState = null)
    {
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        _restartState = restartState ?? NoShellRestartState.Instance;
        _localization.LanguageChanged += OnLanguageChanged;
        _restartState.RestartPendingChanged += OnRestartPendingChanged;
        RefreshLocalizedText();
    }

    /// <summary>Gets the master-control navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string MasterControlText
    {
        get => _masterControlText;
        private set => SetProperty(ref _masterControlText, value);
    }

    /// <summary>Gets the proxy group navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string ProxiesText
    {
        get => _proxiesText;
        private set => SetProperty(ref _proxiesText, value);
    }

    /// <summary>Gets the proxy-node navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string ProxyNodesText
    {
        get => _proxyNodesText;
        private set => SetProperty(ref _proxyNodesText, value);
    }

    /// <summary>Gets the profiles navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string ProfilesText
    {
        get => _profilesText;
        private set => SetProperty(ref _profilesText, value);
    }

    /// <summary>Gets the subscription links navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string LinksText
    {
        get => _linksText;
        private set => SetProperty(ref _linksText, value);
    }

    /// <summary>Gets the rules navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string RulesText
    {
        get => _rulesText;
        private set => SetProperty(ref _rulesText, value);
    }

    /// <summary>Gets the statistics navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string StatisticsText
    {
        get => _statisticsText;
        private set => SetProperty(ref _statisticsText, value);
    }

    /// <summary>Gets the active-connections navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string ConnectionsText
    {
        get => _connectionsText;
        private set => SetProperty(ref _connectionsText, value);
    }

    /// <summary>Gets the triggers navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string TriggersText
    {
        get => _triggersText;
        private set => SetProperty(ref _triggersText, value);
    }

    /// <summary>Gets the about-page navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string AboutText
    {
        get => _aboutText;
        private set => SetProperty(ref _aboutText, value);
    }

    /// <summary>Gets the settings navigation label.</summary>
    /// <value>Localized label text; never null.</value>
    public string SettingsText
    {
        get => _settingsText;
        private set => SetProperty(ref _settingsText, value);
    }

    /// <summary>Unsubscribes from localization notifications.</summary>
    public void Dispose()
    {
        _localization.LanguageChanged -= OnLanguageChanged;
        _restartState.RestartPendingChanged -= OnRestartPendingChanged;
    }

    /// <summary>Refreshes all localized navigation labels.</summary>
    private void RefreshLocalizedText()
    {
        MasterControlText = _localization.GetString("Nav.MasterControl");
        ProxiesText = _localization.GetString("Nav.Proxies");
        ProxyNodesText = _localization.GetString("Nav.ProxyNodes");
        ProfilesText = _localization.GetString("Nav.Profiles");
        LinksText = _localization.GetString("Nav.Links");
        RulesText = _localization.GetString("Nav.Rules");
        TriggersText = _localization.GetString("Nav.Triggers");
        ConnectionsText = _localization.GetString("Nav.Connections");
        StatisticsText = _localization.GetString("Nav.Statistics");
        AboutText = _localization.GetString("Nav.About");
        OnPropertyChanged(nameof(ExitFailureTitleText));
        OnPropertyChanged(nameof(ExitFailureMessageText));
        OnPropertyChanged(nameof(SettingsRecoveryTitleText));
        OnPropertyChanged(nameof(SettingsRecoveryDescriptionText));
        OnPropertyChanged(nameof(OpenSettingsRecoveryText));
        OnPropertyChanged(nameof(InstallationPinTitleText));
        OnPropertyChanged(nameof(InstallationPinUnavailableText));
        OnPropertyChanged(nameof(LanPortalTitle));
        OnPropertyChanged(nameof(LanPortalAction));
        OnPropertyChanged(nameof(LanPortalDescription));
        SettingsText = _restartState.IsRestartPending
            ? $"{_localization.GetString("Nav.Settings")}*"
            : _localization.GetString("Nav.Settings");
    }

    /// <summary>Handles localization changes by refreshing navigation labels.</summary>
    /// <param name="sender">Localization provider that raised the event. May be null.</param>
    /// <param name="e">Empty event data.</param>
    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        RefreshLocalizedText();
    }

    /// <summary>Handles restart marker changes by refreshing the settings navigation label.</summary>
    private void OnRestartPendingChanged(object? sender, EventArgs e)
    {
        SettingsText = _restartState.IsRestartPending
            ? $"{_localization.GetString("Nav.Settings")}*"
            : _localization.GetString("Nav.Settings");
    }
}
