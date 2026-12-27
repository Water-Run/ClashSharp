using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Infrastructure.Networking;
using ClashSharp.Model;
using ClashSharp.Settings;

namespace ClashSharp.ViewModel;

/// <summary>Bindable view model for the master control page.</summary>
/// <remarks>
/// Invariants: Exactly one primary mode flag is true when <see cref="SelectedMode"/> is not faulted.
/// Thread safety: Not thread-safe; intended for UI-thread binding and command execution.
/// Side effects: Commands call injected services that can mutate runtime proxy and core state.
/// </remarks>
internal sealed partial class MasterControlViewModel : ObservableObject, ILocalizedPresentation
{
    /// <summary>Refreshes current page text without reloading data or changing user choices.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PageTitleText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(StatusControlTitleText));
        OnPropertyChanged(nameof(StatusControlDescriptionText));
        OnPropertyChanged(nameof(DisabledModeTitleText));
        OnPropertyChanged(nameof(DisabledModeDescriptionText));
        OnPropertyChanged(nameof(StandbyModeTitleText));
        OnPropertyChanged(nameof(StandbyModeDescriptionText));
        OnPropertyChanged(nameof(RuleTakeoverModeTitleText));
        OnPropertyChanged(nameof(RuleTakeoverModeDescriptionText));
        OnPropertyChanged(nameof(FullTakeoverModeTitleText));
        OnPropertyChanged(nameof(FullTakeoverModeDescriptionText));
        OnPropertyChanged(nameof(CoreStatusTitleText));
        OnPropertyChanged(nameof(SystemProxyTitleText));
        OnPropertyChanged(nameof(TransparentProxyTitleText));
        OnPropertyChanged(nameof(CurrentNodeTitleText));
        OnPropertyChanged(nameof(LatencyTitleText));
        OnPropertyChanged(nameof(LatencyTestFailedText));
        OnPropertyChanged(nameof(EditInfoTilesText));
        OnPropertyChanged(nameof(SearchInfoTilesPlaceholderText));
        OnPropertyChanged(nameof(InfoTileSelectionDescriptionText));
        OnPropertyChanged(nameof(VisibleTileText));
        OnPropertyChanged(nameof(SetHeroStatusDisplayText));
        OnPropertyChanged(nameof(RestoreDefaultHeroStatusLayoutText));
        OnPropertyChanged(nameof(UpdateDetails));
        OnPropertyChanged(nameof(WebsiteDetails));
        OnPropertyChanged(nameof(PublicIpDetails));
        OnPropertyChanged(nameof(BasicStatusText));
        foreach ((string property, Func<string> render) in _localizedMessages.ToArray())
        {
            if (_localizedMessages.TryGetValue(property, out Func<string>? current) && ReferenceEquals(current, render))
            { PublishLocalizedMessage(property, render()); }
        }
        if (!_isInitialized) { return; }
        if (_lastCoreRefreshAt is not null && !_isCoreAvailable) { _mihomoVersionText = _localization.GetString("Master.Status.Unavailable"); }
        foreach (MasterHeroStatusOptionViewModel option in _heroStatusOptions) { option.Title = GetHeroStatusTitle(option.Kind); }
        foreach (MasterHeroStatusSlotViewModel slot in _heroStatusSlots) { slot.Title = GetHeroStatusSlotTitle(slot.Index); }
        Dictionary<string, MasterTileDefinition> definitions = MasterTileCatalog.Create(this).ToDictionary(tile => tile.Id, StringComparer.Ordinal);
        foreach (MasterControlInfoTileViewModel tile in _infoTiles)
        {
            MasterTileDefinition definition = definitions[tile.Id];
            MasterControlTileNavigationTarget? destination = tile.NavigationCommand is not null
                ? MasterControlTileNavigationCatalog.Resolve(tile.Id) : null;
            tile.RefreshLocalization(definition.Title, definition.Description, definition.TypeText,
                _localization.GetString("Master.Tile.ReorderHint"), destination is null ? string.Empty : _localization.GetString(destination.LabelKey));
            tile.RefreshToggleStateLocalization(_localization.GetString("Master.Status.On"), _localization.GetString("Master.Status.Off"));
        }
        RefreshTileValues(recordTrafficHistory: false);
    }

    private readonly Dictionary<string, Func<string>> _localizedMessages = new(StringComparer.Ordinal);

    private void SetLocalizedMessage(string property, string? key, params object[] arguments)
    {
        if (key is null) { _localizedMessages.Remove(property); PublishLocalizedMessage(property, string.Empty); return; }
        Func<string> render = () => arguments.Length == 0 ? _localization.GetString(key)
            : string.Format(CultureInfo.CurrentCulture, _localization.GetString(key), arguments);
        _localizedMessages[property] = render;
        PublishLocalizedMessage(property, render());
    }

    private void SetLocalizedOperationError(string key, string? diagnosticCode = null)
    {
        Func<string> render = () => diagnosticCode is null ? _localization.GetString(key)
            : RuntimeFailureDiagnostics.Format(diagnosticCode, _localization.GetString, _localization.GetString(key));
        _localizedMessages[nameof(OperationErrorText)] = render;
        OperationErrorText = render();
    }

    private void PublishLocalizedMessage(string property, string value)
    {
        switch (property)
        {
            case nameof(CoreStatusText): CoreStatusText = value; break;
            case nameof(SystemProxyStatusText): SystemProxyStatusText = value; break;
            case nameof(TransparentProxyStatusText): TransparentProxyStatusText = value; break;
            case nameof(CurrentNodeText): CurrentNodeText = value; break;
            case nameof(LatencySummaryText): LatencySummaryText = value; break;
            case nameof(OperationErrorText): OperationErrorText = value; break;
            default: throw new ArgumentOutOfRangeException(nameof(property));
        }
    }

    private readonly Action<string>? _navigateToPage;

    /// <summary>Localization provider used by visible text.</summary>
    private readonly IMasterControlLocalization _localization;

    /// <summary>Core service used for version probing.</summary>
    private readonly IMasterControlCore _core;

    /// <summary>Windows proxy service used for current state reads.</summary>
    private readonly IMasterControlWindowsProxy _windowsProxy;

    /// <summary>Settings store used for persisted mode and transparent-proxy state.</summary>
    private readonly IMasterControlSettings _settings;

    /// <summary>Durable network action used to apply selected modes.</summary>
    private readonly IMasterControlTakeover _takeover;

    /// <summary>Log sink used by mode application.</summary>
    private readonly IMasterControlLog _log;

    /// <summary>Tray status provider used for current node and latency details.</summary>
    private readonly IMasterControlTrayStatus _trayStatus;

    /// <summary>Runtime summary provider used for count and storage tiles.</summary>
    private readonly IMasterControlRuntime _runtime;

    /// <summary>Shared application action dispatcher used by functional tiles.</summary>
    private readonly IMasterControlActions _actions;

    private readonly IReadOnlyDictionary<MasterControlTileAction, AsyncRelayCommand> _tileActionCommands;

    private readonly AsyncRelayCommand _toggleTransparentProxyCommand;

    private readonly AsyncRelayCommand _toggleStartupLaunchCommand;

    private readonly AsyncRelayCommand _toggleConnectionSamplingCommand;

    private readonly IReadOnlyDictionary<SettingKey, AsyncRelayCommand> _togglePreferenceCommands;

    private readonly IMasterHeroStatusLayoutService _heroStatusLayout;

    private readonly IMasterInfoTileLayoutService _infoTileLayout;

    private readonly Func<DateTimeOffset> _getNow;

    /// <summary>Callback invoked after a runtime mode is successfully applied.</summary>
    private readonly Func<ClashSharpMode, Task> _modeApplied;

    /// <summary>Backing field for <see cref="SelectedMode"/>.</summary>
    private ClashSharpMode _selectedMode = ClashSharpMode.Faulted;
    private bool _isNetworkStateKnown;

    /// <summary>Backing field for <see cref="CoreStatusText"/>.</summary>
    private string _coreStatusText = string.Empty;

    /// <summary>Backing field for <see cref="SystemProxyStatusText"/>.</summary>
    private string _systemProxyStatusText = string.Empty;

    private string _systemProxyAddress = string.Empty;

    /// <summary>Backing field for <see cref="TransparentProxyStatusText"/>.</summary>
    private string _transparentProxyStatusText = string.Empty;

    private string _operationErrorText = string.Empty;

    private bool _isApplyingMode;

    /// <summary>Backing field for <see cref="CurrentNodeText"/>.</summary>
    private string _currentNodeText = string.Empty;

    /// <summary>Backing field for <see cref="LatencySummaryText"/>.</summary>
    private string _latencySummaryText = string.Empty;

    /// <summary>Backing field for the latest formatted mihomo version tile value.</summary>
    private string _mihomoVersionText = string.Empty;

    private const string ApplicationDisplayName = "Clash#";

    private static readonly string ApplicationVersionText = ApplicationVersion.Current;

    /// <summary>Whether the bundled core was available during the latest status refresh.</summary>
    private bool _isCoreAvailable = true;

    /// <summary>Whether the latest runtime observation or verified mode result confirmed a running core.</summary>
    private bool _isCoreRunning;

    /// <summary>Latest runtime snapshot backing count and storage tiles.</summary>
    private MasterControlRuntimeSnapshot _runtimeSnapshot = MasterControlRuntimeSnapshot.Unavailable;

    /// <summary>Information tiles displayed in the lower grid.</summary>
    private readonly ObservableCollection<MasterControlInfoTileViewModel> _infoTiles = [];

    /// <summary>Currently visible information tiles displayed in the lower grid.</summary>
    private readonly ObservableCollection<MasterControlInfoTileViewModel> _visibleInfoTiles = [];

    private readonly SemaphoreSlim _layoutSaveGate = new(1, 1);
    private IReadOnlyList<string> _committedInfoTileIds = [];
    private bool _isSavingTileLayout;

    private readonly ObservableCollection<MasterHeroStatusItemViewModel> _heroStatusItems = [];

    private readonly ObservableCollection<MasterHeroStatusSlotViewModel> _heroStatusSlots = [];

    private IReadOnlyList<MasterHeroStatusOptionViewModel> _heroStatusOptions = [];

    /// <summary>Whether persisted layout and settings state have been loaded for this page lifetime.</summary>
    private bool _isInitialized;

    private DateTimeOffset? _lastHeavyRefreshAt;

    private DateTimeOffset? _lastCoreRefreshAt;

    private readonly Func<CancellationToken, Task<RuntimeTrafficRateSnapshot>>? _getRuntimeTrafficAsync;

    private RuntimeTrafficRateSnapshot? _liveTraffic;

    private readonly Queue<double> _uploadHistory = new();
    private readonly Queue<double> _downloadHistory = new();
    private DateTimeOffset? _lastHistoryAt;

    private RuntimeTrafficRateSnapshot RuntimeTraffic
    {
        get
        {
            RuntimeTrafficRateSnapshot traffic = _liveTraffic ?? _runtimeSnapshot.RuntimeTraffic;
            // The shared sampler outlives page visits and may capture final bytes before a core stops.
            return traffic with
            {
                SessionUploadBytes = Math.Max(traffic.SessionUploadBytes, _runtimeSnapshot.RuntimeTraffic.SessionUploadBytes),
                SessionDownloadBytes = Math.Max(traffic.SessionDownloadBytes, _runtimeSnapshot.RuntimeTraffic.SessionDownloadBytes),
            };
        }
    }

    // A read admitted before a network mutation must not overwrite its result.
    private int _statusRevision;
    private int _dataRevision;

    private static readonly TimeSpan LoadRefreshThrottle = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan CoreRefreshThrottle = TimeSpan.FromMinutes(1);

    private static readonly string[] RuntimeSummaryTileIds =
    [
        "memory-usage", "profile-count", "subscription-count", "proxy-node-count", "rule-count",
        "trigger-count", "system-log-count", "connection-records", "traffic-total", "traffic-snapshots",
        "node-health-records",
    ];

    /// <summary>Initializes a master control view model.</summary>
    /// <param name="localization">Localization provider. Must not be null.</param>
    /// <param name="core">Core runtime provider. Must not be null.</param>
    /// <param name="windowsProxy">Windows proxy provider. Must not be null.</param>
    /// <param name="settings">Settings store. Must not be null.</param>
    /// <param name="takeover">Network takeover provider. Must not be null.</param>
    /// <param name="log">Log sink. Must not be null.</param>
    /// <param name="infoTileLayout">Persistent information-tile layout service. Must not be null.</param>
    /// <param name="heroStatusLayout">Persistent hero-status slot layout service. Must not be null.</param>
    /// <param name="errorSink">Boundary sink for unexpected command failures. Must not be null.</param>
    /// <param name="presentTileActionAsync">Awaitable page interaction port. Must not be null.</param>
    /// <param name="runTileOperationAsync">Orders mutations with page interactions and owns their lifetime. Must not be null.</param>
    /// <param name="trayStatus">Optional effective tray-state reader; unavailable state is used when omitted.</param>
    /// <param name="runtime">Optional runtime status provider; unavailable state is used when omitted.</param>
    /// <param name="actions">Optional application action dispatcher; no-op actions are used when omitted.</param>
    /// <param name="modeApplied">Optional observer invoked after a mode transition is committed.</param>
    /// <param name="getNow">Optional clock used for deterministic refresh throttling.</param>
    /// <param name="getRuntimeTrafficAsync">Optional cancellable traffic sampler owned by this page.</param>
    /// <param name="probeWebsiteAsync">Optional explicit website check using the current network route.</param>
    /// <param name="probePublicIpAsync">Optional explicit public egress metadata check.</param>
    /// <param name="updateChecker">Optional read-only release checker.</param>
    /// <param name="notifications">User-policy results of explicit dashboard checks.</param>
    /// <param name="navigateToPage">Optional shell navigation for information-tile detail links.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public MasterControlViewModel(
        IMasterControlLocalization localization,
        IMasterControlCore core,
        IMasterControlWindowsProxy windowsProxy,
        IMasterControlSettings settings,
        IMasterControlTakeover takeover,
        IMasterControlLog log,
        IMasterInfoTileLayoutService infoTileLayout,
        IMasterHeroStatusLayoutService heroStatusLayout,
        IApplicationErrorSink errorSink,
        Func<MasterControlTileAction, CancellationToken, Task> presentTileActionAsync,
        Func<Func<CancellationToken, Task>, CancellationToken, Task> runTileOperationAsync,
        IMasterControlTrayStatus? trayStatus = null,
        IMasterControlRuntime? runtime = null,
        IMasterControlActions? actions = null,
        Func<ClashSharpMode, Task>? modeApplied = null,
        Func<DateTimeOffset>? getNow = null,
        Func<CancellationToken, Task<RuntimeTrafficRateSnapshot>>? getRuntimeTrafficAsync = null,
        Func<string, CancellationToken, Task<WebsiteProbeResult>>? probeWebsiteAsync = null,
        Func<CancellationToken, Task<PublicIpInformation>>? probePublicIpAsync = null,
        IApplicationUpdateChecker? updateChecker = null,
        Action<string>? navigateToPage = null,
        IUserOperationNotifications? notifications = null)
    {
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        _core = core ?? throw new ArgumentNullException(nameof(core));
        _windowsProxy = windowsProxy ?? throw new ArgumentNullException(nameof(windowsProxy));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _takeover = takeover ?? throw new ArgumentNullException(nameof(takeover));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _infoTileLayout = infoTileLayout ?? throw new ArgumentNullException(nameof(infoTileLayout));
        _heroStatusLayout = heroStatusLayout ?? throw new ArgumentNullException(nameof(heroStatusLayout));
        ArgumentNullException.ThrowIfNull(errorSink);
        ArgumentNullException.ThrowIfNull(presentTileActionAsync);
        ArgumentNullException.ThrowIfNull(runTileOperationAsync);
        _tileActionCommands = Enum.GetValues<MasterControlTileAction>().ToDictionary(
            static action => action,
            action => new AsyncRelayCommand(
                token => presentTileActionAsync(action, token),
                errorSink,
                operationName: $"master-tile-{action}"));
        _trayStatus = trayStatus ?? UnavailableMasterControlTrayStatus.Instance;
        _runtime = runtime ?? UnavailableMasterControlRuntime.Instance;
        _actions = actions ?? NoMasterControlApplicationActionDispatcher.Instance;
        _getNow = getNow ?? (() => DateTimeOffset.Now);
        _getRuntimeTrafficAsync = getRuntimeTrafficAsync;
        _probeWebsiteAsync = probeWebsiteAsync;
        _probePublicIpAsync = probePublicIpAsync;
        _updateChecker = updateChecker;
        _notifications = notifications;
        _navigateToPage = navigateToPage;
        _modeApplied = modeApplied ?? (_ => Task.CompletedTask);
        DisabledModeCommand = CreatePageCommand(
            token => ApplyModeAsync(ClashSharpMode.Disabled, token),
            "master-mode-disabled");
        StandbyModeCommand = CreatePageCommand(
            token => ApplyModeAsync(ClashSharpMode.Standby, token),
            "master-mode-standby");
        RuleTakeoverModeCommand = CreatePageCommand(
            token => ApplyModeAsync(ClashSharpMode.RuleTakeover, token),
            "master-mode-rule-takeover");
        FullTakeoverModeCommand = CreatePageCommand(
            token => ApplyModeAsync(ClashSharpMode.FullTakeover, token),
            "master-mode-full-takeover");
        LoadCommand = new AsyncRelayCommand(
            LoadAsync,
            errorSink,
            operationName: "master-load");
        _toggleTransparentProxyCommand = CreatePageCommand(
            ToggleTransparentProxyAsync,
            "master-transparent-proxy-setting", () => !Distribution.AppDistribution.IsStore);
        _toggleStartupLaunchCommand = CreatePageCommand(
            ToggleStartupLaunchAsync,
            "master-startup-launch-setting");
        _toggleConnectionSamplingCommand = CreatePageCommand(
            ToggleConnectionSamplingAsync,
            "master-connection-sampling-setting");
        SettingKey[] preferences =
        [
            SettingsRegistry.Keys.MainlandChinaUrlBlockingEnabled,
            SettingsRegistry.Keys.RestoreProxyOnExit,
            SettingsRegistry.Keys.CheckStaleProxyOnStartup,
            SettingsRegistry.Keys.StartupConflictCheckEnabled,
            SettingsRegistry.Keys.ShowStartupGuideOnStartup,
        ];
        _togglePreferenceCommands = preferences.ToDictionary(
            key => key,
            key => CreatePageCommand(
                token => TogglePreferenceAsync(key, token),
                $"master-preference-{key.Value}"));

        AsyncRelayCommand CreatePageCommand(Func<CancellationToken, Task> apply, string operationName, Func<bool>? canExecute = null) =>
            new(token => runTileOperationAsync(apply, token), errorSink, canExecute, operationName: operationName);

        CoreStatusText = string.Empty;
        SystemProxyStatusText = string.Empty;
        TransparentProxyStatusText = string.Empty;
        SetLocalizedMessage(nameof(CurrentNodeText), "Master.Status.CurrentNodeUnavailable");
        SetLocalizedMessage(nameof(LatencySummaryText), "Master.Status.LatencyUnavailable");
    }

    /// <summary>Gets the page title text.</summary>
    /// <value>Localized page title; never null.</value>
    public string PageTitleText => _localization.GetString("Nav.MasterControl");

    /// <summary>Gets the page description text.</summary>
    /// <value>Localized page description; never null.</value>
    public string DescriptionText => _localization.GetString("Page.MasterControl.Description");

    /// <summary>Gets the status-control section title.</summary>
    /// <value>Localized section title; never null.</value>
    public string StatusControlTitleText => _localization.GetString("Master.StatusControl.Title");

    /// <summary>Gets the status-control section description.</summary>
    /// <value>Localized section description; never null.</value>
    public string StatusControlDescriptionText => _localization.GetString("Master.StatusControl.Description");

    /// <summary>Gets the disabled-mode title.</summary>
    /// <value>Localized mode title; never null.</value>
    public string DisabledModeTitleText => _localization.GetString("Master.Mode.Disabled.Title");

    /// <summary>Gets the disabled-mode description.</summary>
    /// <value>Localized mode description; never null.</value>
    public string DisabledModeDescriptionText => _localization.GetString("Master.Mode.Disabled.Description");

    /// <summary>Gets the standby-mode title.</summary>
    /// <value>Localized mode title; never null.</value>
    public string StandbyModeTitleText => _localization.GetString("Master.Mode.Standby.Title");

    /// <summary>Gets the standby-mode description.</summary>
    /// <value>Localized mode description; never null.</value>
    public string StandbyModeDescriptionText => _localization.GetString("Master.Mode.Standby.Description");

    /// <summary>Gets the rule-takeover mode title.</summary>
    /// <value>Localized mode title; never null.</value>
    public string RuleTakeoverModeTitleText => _localization.GetString("Master.Mode.RuleTakeover.Title");

    /// <summary>Gets the rule-takeover mode description.</summary>
    /// <value>Localized mode description; never null.</value>
    public string RuleTakeoverModeDescriptionText => _localization.GetString("Master.Mode.RuleTakeover.Description");

    /// <summary>Gets the full-takeover mode title.</summary>
    /// <value>Localized mode title; never null.</value>
    public string FullTakeoverModeTitleText => _localization.GetString("Master.Mode.FullTakeover.Title");

    /// <summary>Gets the full-takeover mode description.</summary>
    /// <value>Localized mode description; never null.</value>
    public string FullTakeoverModeDescriptionText => _localization.GetString("Master.Mode.FullTakeover.Description");

    /// <summary>Gets the core status card title.</summary>
    /// <value>Localized status title; never null.</value>
    public string CoreStatusTitleText => _localization.GetString("Master.Status.Core");

    /// <summary>Gets the system-proxy status card title.</summary>
    /// <value>Localized status title; never null.</value>
    public string SystemProxyTitleText => _localization.GetString("Master.Status.SystemProxy");

    /// <summary>Gets the transparent-proxy status card title.</summary>
    /// <value>Localized status title; never null.</value>
    public string TransparentProxyTitleText => _localization.GetString("Master.Status.TransparentProxy");

    /// <summary>Gets compact basic status text for the redesigned control header.</summary>
    public string BasicStatusText
    {
        get
        {
            if (!_isNetworkStateKnown || SelectedMode == ClashSharpMode.Faulted)
            {
                return _localization.GetString("Master.BasicStatus.Unknown");
            }

            if ((!_isCoreAvailable && !_isCoreRunning)
                || (SelectedMode is ClashSharpMode.Standby or ClashSharpMode.RuleTakeover or ClashSharpMode.FullTakeover
                    && !_isCoreRunning))
            {
                return _localization.GetString("Master.BasicStatus.Unavailable");
            }

            return SelectedMode is ClashSharpMode.RuleTakeover or ClashSharpMode.FullTakeover
                ? _localization.GetString("Master.BasicStatus.Active")
                : _localization.GetString("Master.BasicStatus.Ready");
        }
    }

    public string CurrentNodeTitleText => _localization.GetString("Tray.Status.Node.Format").Replace("{0}", string.Empty, StringComparison.Ordinal).Trim();

    public string LatencyTitleText => _localization.GetString("Master.Tile.Latency");

    /// <summary>Gets the localized message shown when an on-demand latency test fails.</summary>
    public string LatencyTestFailedText => _localization.GetString("Master.LatencyDialog.Failed");

    public string EditInfoTilesText => _localization.GetString("Master.Tile.Edit");

    public string SearchInfoTilesPlaceholderText => _localization.GetString("Master.Tile.SearchPlaceholder");

    public string InfoTileSelectionDescriptionText =>
        _localization.GetString("Master.Tile.SelectionDescription");

    public string VisibleTileText => _localization.GetString("Master.Tile.Visible");

    public IReadOnlyList<MasterControlInfoTileViewModel> InfoTiles => _infoTiles;

    public IReadOnlyList<string> RecommendedInfoTileIds => _infoTileLayout.GetRecommendedLayout(
        _infoTiles.Select(static tile => tile.Id).ToArray());

    public IReadOnlyList<MasterControlInfoTileViewModel> VisibleInfoTiles => _visibleInfoTiles;

    public IReadOnlyList<MasterHeroStatusItemViewModel> HeroStatusItems => _heroStatusItems;

    public IReadOnlyList<MasterHeroStatusSlotViewModel> HeroStatusSlots => _heroStatusSlots;

    public IReadOnlyList<MasterHeroStatusOptionViewModel> HeroStatusOptions => _heroStatusOptions;

    public string SetHeroStatusDisplayText => _localization.GetString("Master.Hero.SetDisplay");

    public string RestoreDefaultHeroStatusLayoutText => _localization.GetString("Master.Hero.RestoreDefault");

    /// <summary>Gets the independently observed takeover mode highlighted by the page.</summary>
    /// <value>Verified effective mode, or faulted while runtime state cannot be confirmed.</value>
    public ClashSharpMode SelectedMode
    {
        get => _selectedMode;
        private set
        {
            if (SetProperty(ref _selectedMode, value))
            {
                OnPropertyChanged(nameof(IsDisabledModeSelected));
                OnPropertyChanged(nameof(IsStandbyModeSelected));
                OnPropertyChanged(nameof(IsRuleTakeoverModeSelected));
                OnPropertyChanged(nameof(IsFullTakeoverModeSelected));
                OnPropertyChanged(nameof(BasicStatusText));
                RefreshTileValues();
            }
        }
    }

    /// <summary>Gets whether the disabled mode is selected.</summary>
    /// <value>True when <see cref="SelectedMode"/> is <see cref="ClashSharpMode.Disabled"/>.</value>
    public bool IsDisabledModeSelected => SelectedMode == ClashSharpMode.Disabled;

    /// <summary>Gets whether the standby mode is selected.</summary>
    /// <value>True when <see cref="SelectedMode"/> is <see cref="ClashSharpMode.Standby"/>.</value>
    public bool IsStandbyModeSelected => SelectedMode == ClashSharpMode.Standby;

    /// <summary>Gets whether the rule-takeover mode is selected.</summary>
    /// <value>True when <see cref="SelectedMode"/> is <see cref="ClashSharpMode.RuleTakeover"/>.</value>
    public bool IsRuleTakeoverModeSelected => SelectedMode == ClashSharpMode.RuleTakeover;

    /// <summary>Gets whether the full-takeover mode is selected.</summary>
    /// <value>True when <see cref="SelectedMode"/> is <see cref="ClashSharpMode.FullTakeover"/>.</value>
    public bool IsFullTakeoverModeSelected => SelectedMode == ClashSharpMode.FullTakeover;

    /// <summary>Gets the visible core status.</summary>
    /// <value>User-facing status text; may be empty before loading.</value>
    public string CoreStatusText
    {
        get => _coreStatusText;
        private set => SetProperty(ref _coreStatusText, value);
    }

    /// <summary>Gets the visible Windows system proxy status.</summary>
    /// <value>User-facing status text; may be empty before loading.</value>
    public string SystemProxyStatusText
    {
        get => _systemProxyStatusText;
        private set => SetProperty(ref _systemProxyStatusText, value);
    }

    /// <summary>Gets the visible transparent proxy status.</summary>
    /// <value>User-facing status text; may be empty before loading.</value>
    public string TransparentProxyStatusText
    {
        get => _transparentProxyStatusText;
        private set => SetProperty(ref _transparentProxyStatusText, value);
    }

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

    /// <summary>Gets whether a mode change is awaiting verified completion.</summary>
    public bool IsApplyingMode
    {
        get => _isApplyingMode;
        private set
        {
            if (SetProperty(ref _isApplyingMode, value))
            {
                OnPropertyChanged(nameof(IsModeSelectionEnabled));
            }
        }
    }

    /// <summary>Gets whether another mode can be selected.</summary>
    public bool IsModeSelectionEnabled => !IsApplyingMode;

    public string CurrentNodeText
    {
        get => _currentNodeText;
        private set => SetProperty(ref _currentNodeText, value);
    }

    public string LatencySummaryText
    {
        get => _latencySummaryText;
        private set => SetProperty(ref _latencySummaryText, value);
    }

    /// <summary>Gets the command that loads runtime status.</summary>
    /// <value>Asynchronous load command.</value>
    public AsyncRelayCommand LoadCommand { get; }

    /// <summary>Gets the command that applies disabled mode.</summary>
    /// <value>Asynchronous mode command.</value>
    public AsyncRelayCommand DisabledModeCommand { get; }

    /// <summary>Gets the command that applies standby mode.</summary>
    /// <value>Asynchronous mode command.</value>
    public AsyncRelayCommand StandbyModeCommand { get; }

    /// <summary>Gets the command that applies rule-takeover mode.</summary>
    /// <value>Asynchronous mode command.</value>
    public AsyncRelayCommand RuleTakeoverModeCommand { get; }

    /// <summary>Gets the command that applies full-takeover mode.</summary>
    /// <value>Asynchronous mode command.</value>
    public AsyncRelayCommand FullTakeoverModeCommand { get; }

    /// <summary>Loads core and proxy status for the page.</summary>
    /// <param name="cancellationToken">Cancels all runtime status probes when requested.</param>
    /// <returns>A task that completes after status text is refreshed.</returns>
    /// <remarks>
    /// Cancellation semantics: Cancellation propagates from every probe and prevents stale results from being committed.
    /// Thread / reentrancy: Not guarded; callers should use <see cref="LoadCommand"/> for UI invocation.
    /// </remarks>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (IsApplyingMode || _toggleTransparentProxyCommand.IsRunning)
        {
            return;
        }

        EnsureInitialized();
        DateTimeOffset now = _getNow();
        int revision = _statusRevision;
        await RefreshRuntimeTrafficAsync(cancellationToken);
        if (revision != _statusRevision)
        {
            return;
        }

        if (_lastHeavyRefreshAt is DateTimeOffset lastRefresh && now - lastRefresh < LoadRefreshThrottle)
        {
            RefreshTileValues();
            return;
        }

        RefreshProxyStatus();
        await Task.WhenAll(
            _lastCoreRefreshAt is DateTimeOffset coreRefresh && now - coreRefresh < CoreRefreshThrottle
                ? Task.CompletedTask
                : RefreshCoreStatusAsync(cancellationToken),
            RefreshRuntimeSnapshotAsync(cancellationToken),
            RefreshTrayStatusAsync(cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        if (revision != _statusRevision)
        {
            return;
        }

        OnPropertyChanged(nameof(BasicStatusText));
        RefreshTileValues();
        _lastHeavyRefreshAt = now;
    }

    /// <summary>Invalidates cached summaries after a completed action, optionally reloading imported presentation settings.</summary>
    /// <remarks>UI-thread callers invalidate before and after mutations; older asynchronous reads discard their results.</remarks>
    public void InvalidateAfterAction(bool settingsImported = false)
    {
        ++_statusRevision;
        _lastHeavyRefreshAt = null;
        if (settingsImported)
        {
            _isInitialized = false;
        }
    }

    /// <summary>Forgets data-owned summaries and diagnostics even when the replacement reuses profile identifiers.</summary>
    public void InvalidateForDataChange()
    {
        ++_dataRevision;
        InvalidateAfterAction(settingsImported: true);
        _lastCoreRefreshAt = null;
        _runtimeSnapshot = MasterControlRuntimeSnapshot.Unavailable;
        _liveTraffic = null;
        _uploadHistory.Clear();
        _downloadHistory.Clear();
        _lastHistoryAt = null;
        _isCoreAvailable = false;
        _isCoreRunning = false;
        _isNetworkStateKnown = false;
        SelectedMode = ClashSharpMode.Faulted;
        _mihomoVersionText = string.Empty;
        SetLocalizedMessage(nameof(CoreStatusText), "Master.Status.Unavailable");
        SetLocalizedMessage(nameof(SystemProxyStatusText), "Master.Status.Unavailable");
        SetLocalizedMessage(nameof(TransparentProxyStatusText), "Master.Status.Unavailable");
        SetLocalizedMessage(nameof(CurrentNodeText), "Master.Status.CurrentNodeUnavailable");
        SetLocalizedMessage(nameof(LatencySummaryText), "Master.Status.LatencyUnavailable");
        SetLocalizedMessage(nameof(OperationErrorText), null);
        OnPropertyChanged(nameof(BasicStatusText));
        RefreshTileValues();
    }

    /// <summary>Loads persisted page state once without recreating collections on repeated Loaded events.</summary>
    private void EnsureInitialized()
    {
        if (_isInitialized)
        {
            return;
        }

        _heroStatusOptions = BuildHeroStatusOptions();
        OnPropertyChanged(nameof(SelectedMode));
        OnPropertyChanged(nameof(IsDisabledModeSelected));
        OnPropertyChanged(nameof(IsStandbyModeSelected));
        OnPropertyChanged(nameof(IsRuleTakeoverModeSelected));
        OnPropertyChanged(nameof(IsFullTakeoverModeSelected));
        OnPropertyChanged(nameof(HeroStatusOptions));
        BuildHeroStatusItems();
        BuildInfoTiles();
        _isInitialized = true;
        RefreshTileValues();
    }

    private async Task RefreshCoreStatusAsync(CancellationToken cancellationToken)
    {
        int revision = _statusRevision;
        try
        {
            string versionText = CoreVersionDisplayFormatter.Format(
                await _core.GetVersionTextAsync(cancellationToken));
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _statusRevision)
            {
                return;
            }

            _lastCoreRefreshAt = _getNow();
            _mihomoVersionText = versionText;
            SetLocalizedMessage(nameof(CoreStatusText), "Master.Status.CoreReady.Format", versionText);
            _isCoreAvailable = true;
        }
        catch (Exception exception) when (
            exception is FileNotFoundException or InvalidOperationException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _statusRevision)
            {
                return;
            }

            _lastCoreRefreshAt = _getNow();
            _mihomoVersionText = _localization.GetString("Master.Status.Unavailable");
            SetLocalizedMessage(nameof(CoreStatusText), "Master.Status.CoreUnavailable");
            _isCoreAvailable = false;
        }
    }

    /// <summary>Applies a selected takeover mode and refreshes visible status.</summary>
    /// <param name="mode">Mode to apply.</param>
    /// <param name="cancellationToken">Cancels admission or pre-side-effect work.</param>
    /// <returns>A task that completes after verified success or invalidation pending a fresh observation.</returns>
    /// <remarks>
    /// Cancellation semantics: Cancellation is propagated to the durable network coordinator.
    /// Thread / reentrancy: UI-thread calls are serialized while a mode change is pending.
    /// </remarks>
    public async Task ApplyModeAsync(ClashSharpMode mode, CancellationToken cancellationToken)
    {
        if (IsApplyingMode
            || (mode == ClashSharpMode.Disabled && mode == SelectedMode && mode == _settings.CurrentMode))
        {
            return;
        }

        SetLocalizedMessage(nameof(OperationErrorText), null);
        IsApplyingMode = true;
        InvalidateAfterAction();
        try
        {
            NetworkTakeoverResult result = await _takeover
                .ApplyModeAsync(mode, cancellationToken);
            _isNetworkStateKnown = true;
            _isCoreRunning = result.CoreRunning;
            _runtimeSnapshot = _runtimeSnapshot with { NetworkState = null };
            SelectedMode = result.Mode;
            SetLocalizedMessage(nameof(CoreStatusText), result.CoreRunning ? "Master.Status.Running" : "Master.Status.NotRunning");
            SetLocalizedMessage(nameof(SystemProxyStatusText), result.SystemProxyEnabled ? "Master.Status.On" : "Master.Status.Off");
            SetTransparentProxyStatus(
                result.TunEffective,
                result.TunRequested);
            _log.Append("Info", "MasterControl", result.Message, null);
            await _modeApplied(result.Mode);
            _isCoreAvailable = true;
            _isCoreRunning = result.CoreRunning;
        }
        catch (Exception exception) when (
            exception is FileNotFoundException or InvalidOperationException or Win32Exception or UnauthorizedAccessException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            InvalidateModePresentation();
            string fallbackMessage = _localization.GetString("Master.Log.ApplyModeFailed");
            SetLocalizedOperationError("Master.Log.ApplyModeFailed",
                RuntimeFailureDiagnostics.TryExtractCode(exception, out string? diagnosticCode) ? diagnosticCode : null);
            _log.Append("Error", "MasterControl", fallbackMessage, exception.GetType().Name);
        }
        catch (OperationCanceledException)
        {
            InvalidateModePresentation();
            throw;
        }
        catch
        {
            InvalidateModePresentation();
            SetLocalizedOperationError("Application.UnexpectedError");
            throw;
        }
        finally
        {
            InvalidateAfterAction();
            IsApplyingMode = false;
            OnPropertyChanged(nameof(BasicStatusText));
            RefreshTileValues();
        }
    }

    private void InvalidateModePresentation()
    {
        // A failure may occur after a committed transition or during compensation. The next
        // observation must establish its outcome before any previous mode is highlighted.
        _isNetworkStateKnown = false;
        _isCoreRunning = false;
        SelectedMode = ClashSharpMode.Faulted;
        SetLocalizedMessage(nameof(CoreStatusText), "Master.Status.Unavailable");
        SetLocalizedMessage(nameof(SystemProxyStatusText), "Master.Status.Unavailable");
        SetLocalizedMessage(nameof(TransparentProxyStatusText), "Master.Status.Unavailable");
    }

    public bool IsSavingTileLayout
    {
        get => _isSavingTileLayout;
        private set
        {
            if (SetProperty(ref _isSavingTileLayout, value)) { OnPropertyChanged(nameof(CanEditTileLayout)); }
        }
    }

    public bool CanEditTileLayout => !IsSavingTileLayout;

    /// <summary>Resolves transparent proxy status after mode application.</summary>
    /// <param name="isTransparentProxyRunning">True when the takeover result reports TUN as running.</param>
    /// <param name="tunRequested">True when the transition requested service-owned TUN.</param>
    private void SetTransparentProxyStatus(
        bool isTransparentProxyRunning,
        bool tunRequested)
    {
        SetLocalizedMessage(nameof(TransparentProxyStatusText), isTransparentProxyRunning
            ? "Master.Status.Running" : tunRequested ? "Master.Status.Fallback" : "Master.Status.Off");
    }

    private sealed record MasterTileDefinition(
        string Id,
        string Title,
        string Glyph,
        string Description,
        string TypeText,
        bool IsToggleVisible = false,
        bool IsToggleOn = false,
        ICommand? Command = null);

    private static class MasterTileCatalog
    {
        public static IReadOnlyList<MasterTileDefinition> Create(MasterControlViewModel owner)
        {
            string infoType = owner._localization.GetString("Master.Tile.Type.Information");
            string controllableType = owner._localization.GetString("Master.Tile.Type.Controllable");
            string actionType = owner._localization.GetString("Master.Tile.Type.Action");

            return
            [
                owner.CreateTile("core", "Core", "\uE950", infoType),
                owner.CreateTile("core-memory", "CoreMemory", "\uE950", infoType),
                owner.CreateTile("core-uptime", "CoreUptime", "\uE916", infoType),
                owner.CreateTile("core-owner", "CoreOwner", "\uE95A", infoType),
                owner.CreateTile("proxy-address", "ProxyAddress", "\uE968", infoType),
                owner.CreateTile("dns-mode", "DnsMode", "\uE774", infoType),
                owner.CreateTile("dns-listen", "DnsListen", "\uE968", infoType),
                owner.CreateTile("dns-ipv6", "DnsIpv6", "\uE774", infoType),
                owner.CreateTile("dns-upstream", "DnsUpstream", "\uE774", infoType),
                owner.CreateTile("dns-fallback", "DnsFallback", "\uE774", infoType),
                owner.CreateTile("dns-bootstrap", "DnsBootstrap", "\uE774", infoType),
                owner.CreateTile("system-info", "SystemInfo", "\uE7F8", infoType),
                owner.CreateTile("subscription-usage", "SubscriptionUsage", "\uE9D2", infoType),
                owner.CreateTile("subscription-expiry", "SubscriptionExpiry", "\uE787", infoType),
                owner.CreateTile("profile-updated", "ProfileUpdated", "\uE895", infoType),
                owner.CreateTile("public-ip", "PublicIp", "\uE774", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.RefreshPublicIp]),
                new MasterTileDefinition("app-update", owner._localization.GetString("About.Update.Title"), "\uE895",
                    owner._localization.GetString("About.Update.Description"), actionType,
                    Command: owner._tileActionCommands[MasterControlTileAction.CheckUpdates]),
                owner.CreateTile("upload-rate", "UploadRate", "\uE898", infoType),
                owner.CreateTile("download-rate", "DownloadRate", "\uE896", infoType),
                owner.CreateTile("active-connections", "ActiveConnections", "\uE839", infoType),
                owner.CreateTile("session-traffic", "SessionTraffic", "\uE9D2", infoType),
                owner.CreateTile("memory-usage", "MemoryUsage", "\uE950", infoType),
                owner.CreateTile("mihomo-version", "MihomoVersion", "\uE950", infoType),
                owner.CreateTile("system-proxy", "SystemProxy", "\uE968", infoType),
                owner.CreateTile("transparent-proxy", "TransparentProxy", "\uE8A7", controllableType, true, owner._settings.TransparentProxyEnabled, trackedCommand: owner._toggleTransparentProxyCommand),
                owner.CreateTile("latency", "Latency", "\uEC4A", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.RunLatencyTest]),
                owner.CreateTile("startup-launch", "StartupLaunch", "\uE7C3", controllableType, true, owner._settings.LaunchAtStartupEnabled, trackedCommand: owner._toggleStartupLaunchCommand),
                owner.CreateTile("connection-sampling", "ConnectionSampling", "\uE81C", controllableType, true, owner._settings.ConnectionSamplingEnabled, trackedCommand: owner._toggleConnectionSamplingCommand),
                owner.CreateTile("blocked-url", "BlockedUrl", "\uE8A7", controllableType, true, owner._settings.MainlandChinaUrlBlockingEnabled, trackedCommand: owner._togglePreferenceCommands[SettingsRegistry.Keys.MainlandChinaUrlBlockingEnabled]),
                owner.CreateTile("active-profile", "ActiveProfile", "\uE8A5", infoType),
                owner.CreateTile("port", "Port", "\uE839", infoType),
                owner.CreateTile("connection-test", "ConnectionTest", "\uE9D9", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.OpenConnectionTest]),
                owner.CreateTile("connection-test-proxy-url-1", "ConnectionTestProxyUrl1", "\uE774", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.OpenConnectionTest]),
                owner.CreateTile("connection-test-proxy-url-2", "ConnectionTestProxyUrl2", "\uE774", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.OpenConnectionTest]),
                owner.CreateTile("connection-test-direct-url", "ConnectionTestDirectUrl", "\uE8A7", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.OpenConnectionTest]),
                owner.CreateTile("startup-prompt", "StartupPrompt", "\uE946", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.ShowStartupPrompt]),
                owner.CreateTile("startup-conflicts", "StartupConflicts", "\uE9D9", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.CheckStartupConflicts]),
                owner.CreateTile("export-config", "ExportConfig", "\uE74E", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.ExportConfiguration]),
                owner.CreateTile("import-config", "ImportConfig", "\uE8B5", actionType, trackedCommand: owner._tileActionCommands[MasterControlTileAction.ImportConfiguration]),
                owner.CreateTile("app-name", "AppName", "\uE946", infoType),
                owner.CreateTileFromKeys("app-version", "About.Version.Title", "\uE946", "Master.Tile.Description.AppVersion", infoType),
                owner.CreateTileFromKeys("app-runtime", "About.Runtime.Title", "\uE7F8", "Master.Tile.Description.AppRuntime", infoType),
                owner.CreateTileFromKeys("current-mode", "Tray.Menu.Mode", "\uE8AB", "Master.StatusControl.Description", infoType),
                owner.CreateTileFromKeys("current-node", "Tray.Status.Node.Format", "\uE8A5", "Settings.Tray.Feature.Status.Description", infoType),
                owner.CreateTileFromKeys("notification-enabled", "Settings.Notification.Enabled.Title", "\uE7F4", "Settings.Notification.Enabled.Description", infoType),
                owner.CreateTileFromKeys("notification-level", "Settings.Notification.Title", "\uE7F4", "Settings.Notification.Description", infoType),
                owner.CreateTileFromKeys("triggers-enabled", "Settings.Triggers.Enabled.Title", "\uE9F5", "Settings.Triggers.Enabled.Description", infoType),
                owner.CreateTileFromKeys("trigger-notifications", "Settings.Triggers.Notifications.Title", "\uE7F4", "Settings.Triggers.Notifications.Description", infoType),
                owner.CreateTileFromKeys("tray-visible-features", "Settings.Tray.VisibleFeatures.Title", "\uE8A7", "Settings.Tray.VisibleFeatures.Description", infoType),
                owner.CreateTileFromKeys("tray-monochrome-icon", "Settings.Tray.MonochromeInactiveIcon.Title", "\uE790", "Settings.Tray.MonochromeInactiveIcon.Description", infoType),
                owner.CreateTileFromKeys("close-behavior", "Settings.CloseBehavior.Title", "\uE8BB", "Settings.CloseBehavior.Description", infoType),
                owner.CreateTileFromKeys("startup-behavior", "Settings.StartupBehavior.Title", "\uE7C3", "Settings.StartupBehavior.Description", infoType),
                owner.CreateTileFromKeys("app-theme", "Settings.AppTheme.Title", "\uE790", "Settings.AppTheme.Description", infoType),
                owner.CreateTileFromKeys("display-language", "Settings.Language.Title", "\uE774", "Settings.Language.Description", infoType),
                owner.CreateTileFromKeys("sampling-interval", "Settings.SamplingInterval.Title", "\uE916", "Settings.SamplingInterval.Description", infoType),
                owner.CreateTileFromKeys("app-accent", "Settings.AppAccentColor.Title", "\uE790", "Settings.AppAccentColor.Description", infoType),
                owner.CreateTileFromKeys("restore-proxy-on-exit", "Settings.RestoreProxyOnExit.Title", "\uE8BB", "Settings.RestoreProxyOnExit.Description", controllableType, true, owner._settings.RestoreProxyOnExit, trackedCommand: owner._togglePreferenceCommands[SettingsRegistry.Keys.RestoreProxyOnExit]),
                owner.CreateTileFromKeys("stale-proxy-check", "Settings.CheckStaleProxy.Title", "\uE9D9", "Settings.CheckStaleProxy.Description", controllableType, true, owner._settings.CheckStaleProxyOnStartup, trackedCommand: owner._togglePreferenceCommands[SettingsRegistry.Keys.CheckStaleProxyOnStartup]),
                owner.CreateTileFromKeys("startup-conflict-check", "Settings.StartupConflictCheck.Title", "\uE9D9", "Settings.StartupConflictCheck.Description", controllableType, true, owner._settings.StartupConflictCheckEnabled, trackedCommand: owner._togglePreferenceCommands[SettingsRegistry.Keys.StartupConflictCheckEnabled]),
                owner.CreateTileFromKeys("startup-guide", "Settings.StartupGuide.Title", "\uE946", "Settings.StartupGuide.Description", controllableType, true, owner._settings.ShowStartupGuideOnStartup, trackedCommand: owner._togglePreferenceCommands[SettingsRegistry.Keys.ShowStartupGuideOnStartup]),
                owner.CreateTileFromKeys("mainland-feature-mode", "Settings.MainlandChinaDisplay.Title", "\uE7B5", "Settings.MainlandChinaDisplay.Description", infoType),
                owner.CreateTileFromKeys("startup-restore-fallback", "Settings.StartupRestoreFallback.Title", "\uE7C3", "Settings.StartupRestoreFallback.Description", infoType),
                owner.CreateTileFromKeys("mihomo-service", "Settings.TransparentProxy.Service.Title", "\uE95A", "Settings.TransparentProxy.Service.Description", infoType),
                owner.CreateTileFromKeys("core-config-file", "Master.Status.CoreConfiguration", "\uE8A5", "Settings.ProxyInformation.Description", infoType),
                owner.CreateTileFromKeys("profile-count", "Master.Tile.ProfileCount", "\uE8A5", "Page.Profiles.Description", infoType),
                owner.CreateTileFromKeys("subscription-count", "Master.Tile.SubscriptionCount", "\uE774", "Page.Links.Description", infoType),
                owner.CreateTileFromKeys("proxy-node-count", "Master.Tile.ProxyNodeCount", "\uE8A5", "Page.ProxyNodes.Description", infoType),
                owner.CreateTileFromKeys("rule-count", "Master.Tile.RuleCount", "\uE8D7", "Page.Rules.Description", infoType),
                owner.CreateTileFromKeys("trigger-count", "Master.Tile.TriggerCount", "\uE9F5", "Page.Triggers.Description", infoType),
                owner.CreateTile("system-log-count", "SystemLogRecords", "\uE9D9", infoType),
                owner.CreateTile("connection-records", "ConnectionRecords", "\uE839", infoType),
                owner.CreateTileFromKeys("traffic-total", "Statistics.Total.Title", "\uE9D2", "Page.Statistics.Description", infoType),
                owner.CreateTile("traffic-snapshots", "TrafficSnapshots", "\uE121", infoType),
                owner.CreateTile("node-health-records", "NodeHealthRecords", "\uE8A5", infoType),
            ];
        }
    }

    private MasterTileDefinition CreateTile(
        string id,
        string key,
        string glyph,
        string typeText,
        bool isToggleVisible = false,
        bool isToggleOn = false,
        ICommand? trackedCommand = null)
    {
        return new MasterTileDefinition(
            id,
            _localization.GetString($"Master.Tile.{key}"),
            glyph,
            TileDescription(key),
            typeText,
            isToggleVisible,
            isToggleOn,
            trackedCommand);
    }

    private MasterTileDefinition CreateTileFromKeys(
        string id,
        string titleKey,
        string glyph,
        string descriptionKey,
        string typeText,
        bool isToggleVisible = false,
        bool isToggleOn = false,
        ICommand? trackedCommand = null)
    {
        return new MasterTileDefinition(
            id,
            CleanTileTitle(_localization.GetString(titleKey)),
            glyph,
            _localization.GetString(descriptionKey),
            typeText,
            isToggleVisible,
            isToggleOn,
            trackedCommand);
    }

    private static string CleanTileTitle(string title)
    {
        return title.Replace("{0}", string.Empty, StringComparison.Ordinal).Trim().TrimEnd(':', '：');
    }

    private sealed class NoMasterControlApplicationActionDispatcher : IMasterControlActions
    {
        public static NoMasterControlApplicationActionDispatcher Instance { get; } = new();

        public Task DispatchAsync(ApplicationActionKind kind, string value, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
