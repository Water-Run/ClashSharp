using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Network;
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
            "master-transparent-proxy-setting");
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

        AsyncRelayCommand CreatePageCommand(Func<CancellationToken, Task> apply, string operationName) =>
            new(token => runTileOperationAsync(apply, token), errorSink, operationName: operationName);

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
            _log.Append("Error", "MasterControl", fallbackMessage, exception.Message);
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

    public Task SetHeroStatusSlotAsync(int slotIndex, MasterHeroStatusItemKind kind, CancellationToken cancellationToken)
    {
        return SaveTileLayoutAsync(async () =>
        {
            if (slotIndex < 0 || slotIndex >= _heroStatusItems.Count) { return; }
            MasterHeroStatusItemKind[] layout = _heroStatusItems.Select(static item => item.Kind).ToArray();
            int existingIndex = Array.IndexOf(layout, kind);
            if (existingIndex >= 0 && existingIndex != slotIndex) { layout[existingIndex] = layout[slotIndex]; }
            layout[slotIndex] = kind;
            ApplyHeroStatusLayout(await _heroStatusLayout.SaveLayoutAsync(layout, cancellationToken));
        }, () => ApplyHeroStatusLayout(_heroStatusLayout.GetLayout()), cancellationToken);
    }

    public Task ResetHeroStatusLayoutAsync(CancellationToken cancellationToken)
    {
        return SaveTileLayoutAsync(async () =>
            ApplyHeroStatusLayout(await _heroStatusLayout.ResetLayoutAsync(cancellationToken)),
            () => ApplyHeroStatusLayout(_heroStatusLayout.GetLayout()), cancellationToken);
    }

    /// <summary>Awaits persistence before publishing the selected tile layout.</summary>
    /// <summary>Gets the saved layout template list in display order.</summary>
    public IReadOnlyList<MasterInfoTilePresetEntry> InfoTilePresetEntries => _infoTileLayout.GetPresets();

    /// <summary>Persists the layout template list; independent of the visible tile layout.</summary>
    /// <param name="entries">Templates in display order.</param>
    /// <param name="cancellationToken">Editor operation lifetime.</param>
    public Task<IReadOnlyList<MasterInfoTilePresetEntry>> SaveInfoTilePresetsAsync(
        IEnumerable<MasterInfoTilePresetEntry> entries,
        CancellationToken cancellationToken) => _infoTileLayout.SavePresetsAsync(entries, cancellationToken);

    /// <summary>Restores the built-in layout template list, removing saved custom templates.</summary>
    /// <param name="cancellationToken">Editor operation lifetime.</param>
    public Task<IReadOnlyList<MasterInfoTilePresetEntry>> RestoreDefaultInfoTilePresetsAsync(CancellationToken cancellationToken) =>
        _infoTileLayout.RestoreDefaultPresetsAsync(cancellationToken);

    public Task SetVisibleInfoTileIdsAsync(IEnumerable<string> tileIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tileIds);
        string[] requested = tileIds.ToArray();
        string[] available = _infoTiles.Select(static tile => tile.Id).ToArray();
        return SaveTileLayoutAsync(async () =>
            ApplyInfoTileLayout(await _infoTileLayout.SaveLayoutAsync(requested, available, cancellationToken)),
            () => ApplyInfoTileLayout(_infoTileLayout.GetLayout(available)), cancellationToken);
    }

    /// <summary>Restores only uncommitted native drag order after an accepted page action finishes or is cancelled.</summary>
    public void RestoreCommittedInfoTileOrder()
    {
        ApplyInfoTileLayout(_committedInfoTileIds);
    }

    /// <summary>Moves one visible tile onto another tile's position without persisting the new order.</summary>
    /// <param name="tileId">Identifier of the tile the user is dragging.</param>
    /// <param name="targetTileId">Identifier of the tile whose position the dragged tile takes.</param>
    /// <returns>True when the published order changed.</returns>
    /// <remarks>
    /// Long-press reordering moves tiles while the pointer stays down and commits once on release,
    /// so this method only republishes the local order; persistence stays with
    /// <see cref="SetVisibleInfoTileIdsAsync"/>.
    /// </remarks>
    internal bool MoveVisibleInfoTile(string tileId, string targetTileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tileId);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetTileId);
        int sourceIndex = -1;
        int targetIndex = -1;
        for (int index = 0; index < _visibleInfoTiles.Count; index++)
        {
            string candidate = _visibleInfoTiles[index].Id;
            if (StringComparer.Ordinal.Equals(candidate, tileId))
            {
                sourceIndex = index;
            }
            else if (StringComparer.Ordinal.Equals(candidate, targetTileId))
            {
                targetIndex = index;
            }
        }

        if (sourceIndex < 0 || targetIndex < 0 || sourceIndex == targetIndex)
        {
            return false;
        }

        _visibleInfoTiles.Move(sourceIndex, targetIndex);
        return true;
    }

    private async Task SaveTileLayoutAsync(Func<Task> save, Action reconcile, CancellationToken cancellationToken)
    {
        await _layoutSaveGate.WaitAsync(cancellationToken);
        try
        {
            IsSavingTileLayout = true;
            SetLocalizedMessage(nameof(OperationErrorText), null);
            try
            {
                await save();
            }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                if (!ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
                {
                    SetLocalizedOperationError("Application.UnexpectedError");
                }
                try
                {
                    // A notification may fail after persistence. Re-read; never blindly restore old settings.
                    reconcile();
                }
                catch (Exception readFailure) when (!ExceptionGraphClassifier.IsProcessFatal(readFailure))
                {
                    SetLocalizedOperationError("Application.UnexpectedError");
                    throw new AggregateException(exception, readFailure);
                }
                throw;
            }
        }
        finally
        {
            try { IsSavingTileLayout = false; }
            finally { _layoutSaveGate.Release(); }
        }
    }

    /// <summary>Refreshes visible proxy and transparent-proxy status from current service state.</summary>
    private void RefreshProxyStatus()
    {
        try
        {
            WindowsProxyState proxyState = _windowsProxy.GetCurrentState();
            _systemProxyAddress = proxyState.IsEnabled ? proxyState.ProxyServer : string.Empty;
            SetLocalizedMessage(nameof(SystemProxyStatusText), proxyState.IsEnabled ? "Master.Status.On" : "Master.Status.Off");
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or UnauthorizedAccessException
            && !ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            SetLocalizedMessage(nameof(SystemProxyStatusText), "Master.Status.Unavailable");
            _systemProxyAddress = string.Empty;
        }
    }

    private async Task RefreshTrayStatusAsync(CancellationToken cancellationToken)
    {
        int revision = _statusRevision;
        TrayStatusSnapshot snapshot = await _trayStatus.GetSnapshotAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (revision != _statusRevision)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(snapshot.CurrentNodeName))
        { SetLocalizedMessage(nameof(CurrentNodeText), "Master.Status.CurrentNodeUnavailable"); }
        else
        {
            _localizedMessages.Remove(nameof(CurrentNodeText));
            CurrentNodeText = snapshot.CurrentNodeName;
        }
        if (snapshot.LatencyMilliseconds is int latency)
        { SetLocalizedMessage(nameof(LatencySummaryText), "Master.Status.Latency.Format", latency); }
        else
        { SetLocalizedMessage(nameof(LatencySummaryText), snapshot.HasCurrentNode ? "Master.Status.LatencyUnavailable" : "Master.Status.Unavailable"); }
    }

    private async Task RefreshRuntimeSnapshotAsync(CancellationToken cancellationToken)
    {
        int revision = _statusRevision;
        try
        {
            MasterControlRuntimeSnapshot snapshot =
                await _runtime.GetSnapshotAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _statusRevision)
            {
                return;
            }

            _runtimeSnapshot = snapshot.IsAvailable ? snapshot : MasterControlRuntimeSnapshot.Unavailable;
            NetworkStateSnapshot? network = snapshot.NetworkState;
            _isNetworkStateKnown = network is { IsKnown: true };
            _isCoreRunning = _isNetworkStateKnown && network!.CoreRunning;
            SelectedMode = _isNetworkStateKnown ? network!.Mode : ClashSharpMode.Faulted;
            if (_isNetworkStateKnown) { SetTransparentProxyStatus(network!.TransparentProxyEnabled, snapshot.TunRequested); }
            else { SetLocalizedMessage(nameof(TransparentProxyStatusText), "Master.Status.Unavailable"); }
        }
        catch (Exception exception) when (
            exception is MasterControlRuntimeUnavailableException
                or InvalidOperationException
                or IOException
                or UnauthorizedAccessException
                or TimeoutException
                or OperationCanceledException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _statusRevision)
            {
                return;
            }

            _runtimeSnapshot = MasterControlRuntimeSnapshot.Unavailable;
            _isCoreRunning = false;
            _isNetworkStateKnown = false;
            SelectedMode = ClashSharpMode.Faulted;
            SetLocalizedMessage(nameof(TransparentProxyStatusText), "Master.Status.Unavailable");
        }
    }

    private async Task RefreshRuntimeTrafficAsync(CancellationToken cancellationToken)
    {
        if (_getRuntimeTrafficAsync is null)
        {
            return;
        }

        int revision = _statusRevision;
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(800));
        RuntimeTrafficRateSnapshot snapshot;
        try
        {
            snapshot = await _getRuntimeTrafficAsync(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            // Clear live process data while preserving completed traffic in this application session.
            snapshot = new RuntimeTrafficRateSnapshot(0, 0, 0,
                RuntimeTraffic.SessionUploadBytes, RuntimeTraffic.SessionDownloadBytes);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (revision == _statusRevision)
        {
            _liveTraffic = snapshot;
        }
    }

    private void BuildInfoTiles()
    {
        _infoTiles.Clear();
        _visibleInfoTiles.Clear();
        IReadOnlyList<MasterTileDefinition> definitions = MasterTileCatalog.Create(this);
        foreach (MasterTileDefinition tile in definitions)
        {
            MasterControlTileNavigationTarget? destination = tile.Command is null && _navigateToPage is not null
                ? MasterControlTileNavigationCatalog.Resolve(tile.Id) : null;
            MasterControlInfoTileViewModel viewModel = new(
                tile.Id,
                tile.Title,
                string.Empty,
                string.Empty,
                tile.Glyph,
                tile.Description,
                tile.TypeText,
                tile.IsToggleVisible,
                tile.IsToggleOn,
                tile.Command)
            {
                ReorderHint = _localization.GetString("Master.Tile.ReorderHint"),
                ToggleOnText = _localization.GetString("Master.Status.On"),
                ToggleOffText = _localization.GetString("Master.Status.Off"),
                NavigationText = destination is null ? string.Empty : _localization.GetString(destination.LabelKey),
                NavigationCommand = destination is null ? null : new RelayCommand(() => _navigateToPage!(destination.Tag)),
            };
            _infoTiles.Add(viewModel);
        }

        string[] availableTileIds = definitions.Select(static tile => tile.Id).ToArray();
        ApplyInfoTileLayout(_infoTileLayout.GetLayout(availableTileIds));
    }

    private void ApplyInfoTileLayout(IReadOnlyList<string> tileIds)
    {
        Dictionary<string, MasterControlInfoTileViewModel> tilesById = _infoTiles
            .ToDictionary(static tile => tile.Id, StringComparer.Ordinal);
        HashSet<string> visibleIds = tileIds.ToHashSet(StringComparer.Ordinal);

        _committedInfoTileIds = tileIds.ToArray();
        foreach (MasterControlInfoTileViewModel tile in _infoTiles)
        {
            tile.IsVisible = visibleIds.Contains(tile.Id);
        }
        if (!_visibleInfoTiles.Select(static tile => tile.Id).SequenceEqual(tileIds))
        {
            _visibleInfoTiles.Clear();
            foreach (string tileId in tileIds)
            {
                if (tilesById.TryGetValue(tileId, out MasterControlInfoTileViewModel? tile))
                {
                    _visibleInfoTiles.Add(tile);
                }
            }
        }
        OnPropertyChanged(nameof(VisibleInfoTiles));
    }

    private void BuildHeroStatusItems()
    {
        _heroStatusItems.Clear();
        _heroStatusSlots.Clear();
        // The overview is fixed. Retain persisted legacy layout data without applying it.
        ApplyHeroStatusLayout(_heroStatusLayout.GetDefaultLayout());
    }

    private void ApplyHeroStatusLayout(IReadOnlyList<MasterHeroStatusItemKind> layout)
    {
        for (int index = 0; index < layout.Count; index++)
        {
            MasterHeroStatusItemKind kind = layout[index];
            string title = GetHeroStatusTitle(kind);
            string value = GetHeroStatusValue(kind);
            if (index < _heroStatusItems.Count)
            {
                _heroStatusItems[index].Kind = kind;
                _heroStatusItems[index].Title = title;
                _heroStatusItems[index].Value = value;
            }
            else
            {
                _heroStatusItems.Add(new MasterHeroStatusItemViewModel(kind, title, value));
            }

            if (index < _heroStatusSlots.Count)
            {
                _heroStatusSlots[index].SelectedKind = kind;
            }
            else
            {
                _heroStatusSlots.Add(new MasterHeroStatusSlotViewModel(index, GetHeroStatusSlotTitle(index), kind, _heroStatusOptions));
            }
        }

        while (_heroStatusItems.Count > layout.Count)
        {
            _heroStatusItems.RemoveAt(_heroStatusItems.Count - 1);
        }

        while (_heroStatusSlots.Count > layout.Count)
        {
            _heroStatusSlots.RemoveAt(_heroStatusSlots.Count - 1);
        }
    }

    private void RefreshTileValues(bool recordTrafficHistory = true)
    {
        string unavailable = _localization.GetString("Master.Status.Unavailable");
        SetTile("proxy-address", string.IsNullOrWhiteSpace(_systemProxyAddress) ? SystemProxyStatusText : _systemProxyAddress,
            $"HTTP / SOCKS · 127.0.0.1:{_settings.MixedPort}");
        SetTile("core-memory", RuntimeTraffic.CoreMemoryBytes is long memory ? FormatBytes(memory) : unavailable,
            _localization.GetString("Master.Tile.Description.CoreMemory"));
        SetTile("core-uptime", RuntimeTraffic.CoreStartedAt is DateTimeOffset startedAt && _getNow() >= startedAt
                ? (_getNow() - startedAt).ToString(@"d\.hh\:mm\:ss", CultureInfo.InvariantCulture) : unavailable,
            _localization.Formatter.Timestamp(RuntimeTraffic.CoreStartedAt) ?? string.Empty);
        SetTile("core-owner", _localization.GetString(!RuntimeOwnershipMatchesNetwork
                ? "Master.Status.Unavailable" : $"Master.Runtime.Owner.{_runtimeSnapshot.EffectiveOwner}"),
            GetMihomoServiceStatusText());
        SetTile("system-info", System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            $"{System.Runtime.InteropServices.RuntimeInformation.OSArchitecture} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}");
        RefreshSubscriptionTiles();
        SetTile("core", GetCoreTileStatusText(), string.Empty);
        SetTile("mihomo-version", _mihomoVersionText, string.Empty);
        SetTile("system-proxy", SystemProxyStatusText, string.Empty);
        SetTile("transparent-proxy", FormatSwitch(_settings.TransparentProxyEnabled),
            string.Format(CultureInfo.CurrentCulture,
                _localization.GetString("Master.Status.CurrentRuntime.Format"), TransparentProxyStatusText),
            _settings.TransparentProxyEnabled);
        SetTile("latency", LatencySummaryText, CurrentNodeText);
        SetTile("startup-launch", _settings.LaunchAtStartupEnabled
            ? _localization.GetString("Master.Status.StartupLaunchOn")
            : _localization.GetString("Master.Status.StartupLaunchOff"), string.Empty, _settings.LaunchAtStartupEnabled);
        SetTile("connection-sampling", _settings.ConnectionSamplingEnabled
            ? _localization.GetString("Master.Status.On")
            : _localization.GetString("Master.Status.Off"), string.Empty, _settings.ConnectionSamplingEnabled);
        SetTile("blocked-url", _settings.MainlandChinaUrlBlockingEnabled
            ? _localization.GetString("Master.Status.On")
            : _localization.GetString("Master.Status.Off"), string.Empty, _settings.MainlandChinaUrlBlockingEnabled);
        SetTile("active-profile", GetActiveProfileDisplayName(), string.Empty);
        SetTile("port", _settings.MixedPort.ToString(System.Globalization.CultureInfo.InvariantCulture), string.Empty);
        RefreshNetworkDiagnosticTiles();
        SetTile("app-update", UpdateStatus, _localization.Formatter.Timestamp(_updateCheckedAt)
            ?? string.Empty);
        SetTile("startup-prompt", _localization.GetString("Settings.StartupGuide.ShowNow"), string.Empty);
        SetTile("startup-conflicts", _localization.GetString("Settings.CheckStartupConflicts.Now"), string.Empty);
        SetTile("export-config", _localization.GetString("Command.Export"), string.Empty);
        SetTile("import-config", _localization.GetString("Command.Import"), string.Empty);
        SetTile("app-name", ApplicationDisplayName, _localization.GetString("About.App.Description"));
        SetTile("app-version", string.Format(CultureInfo.CurrentCulture, _localization.GetString("About.Version.Value.Format"), ApplicationVersionText), string.Empty);
        SetTile("app-runtime", _localization.GetString("About.Runtime.Value"), string.Empty);
        SetTile("current-mode", GetModeTitle(SelectedMode), BasicStatusText,
            description: GetModeDescription(SelectedMode));
        SetTile("current-node", CurrentNodeText, LatencySummaryText);
        SetTile("notification-enabled", FormatSwitch(_settings.NotificationEnabled), GetNotificationLevelText(_settings.NotificationLevel), _settings.NotificationEnabled);
        SetTile("notification-level", GetNotificationLevelText(_settings.NotificationLevel), FormatSwitch(_settings.NotificationEnabled));
        SetTile("triggers-enabled", FormatSwitch(_settings.TriggersEnabled), string.Empty, _settings.TriggersEnabled);
        SetTile("trigger-notifications", FormatSwitch(_settings.TriggerNotificationsEnabled), string.Empty, _settings.TriggerNotificationsEnabled);
        SetTile("tray-visible-features", FormatTrayVisibleFeatureCount(_settings.TrayVisibleFeatureIds), string.Empty);
        SetTile("tray-monochrome-icon", FormatSwitch(_settings.TrayUseMonochromeInactiveIcon), string.Empty, _settings.TrayUseMonochromeInactiveIcon);
        SetTile("close-behavior", GetCloseBehaviorText(_settings.CloseBehaviorMode), string.Empty);
        SetTile("startup-behavior", GetStartupBehaviorText(_settings.StartupBehaviorMode), string.Empty);
        SetTile("app-theme", GetAppThemeText(_settings.AppThemeMode), string.Empty);
        SetTile("display-language", GetDisplayLanguageText(_settings.DisplayLanguage), string.Empty);
        SetTile(
            "sampling-interval",
            string.Format(CultureInfo.CurrentCulture, _localization.GetString("Master.Status.Seconds.Format"), _settings.ConnectionSamplingIntervalSeconds),
            FormatSwitch(_settings.ConnectionSamplingEnabled));
        SetTile("app-accent", GetAppAccentColorText(_settings.AppAccentColorMode), _settings.AppAccentColorValue);
        SetTile("restore-proxy-on-exit", FormatSwitch(_settings.RestoreProxyOnExit), string.Empty, _settings.RestoreProxyOnExit);
        SetTile("stale-proxy-check", FormatSwitch(_settings.CheckStaleProxyOnStartup), string.Empty, _settings.CheckStaleProxyOnStartup);
        SetTile("startup-conflict-check", FormatSwitch(_settings.StartupConflictCheckEnabled), string.Empty, _settings.StartupConflictCheckEnabled);
        SetTile("startup-guide", FormatSwitch(_settings.ShowStartupGuideOnStartup), string.Empty, _settings.ShowStartupGuideOnStartup);
        SetTile("mainland-feature-mode", GetMainlandChinaFeatureText(_settings.MainlandChinaFeatureMode), string.Empty);
        SetTile("startup-restore-fallback", GetStartupRestoreFallbackStatusText(),
            _runtimeSnapshot.IsAvailable ? CompactPath(_runtimeSnapshot.StartupRestoreFallback.CommandLine) : string.Empty);
        SetTile("mihomo-service", GetMihomoServiceStatusText(), string.Empty);
        SetTile("core-config-file", GetCoreConfigurationStatusText(),
            _runtimeSnapshot.IsAvailable ? CompactPath(_runtimeSnapshot.CoreConfiguration.ConfigPath) : string.Empty);
        SetTile("upload-rate", FormatBytesPerSecond(RuntimeTraffic.UploadBytesPerSecond), _localization.GetString("Master.Tile.Detail.TrafficTrend"));
        SetTile("download-rate", FormatBytesPerSecond(RuntimeTraffic.DownloadBytesPerSecond), _localization.GetString("Master.Tile.Detail.TrafficTrend"));
        if (recordTrafficHistory) { RefreshTrafficHistory(); }
        SetTile("active-connections", FormatNumber(RuntimeTraffic.ActiveConnectionCount), _localization.GetString("Master.Tile.Detail.Realtime"));
        SetTile(
            "session-traffic",
            FormatBytes((decimal)RuntimeTraffic.SessionUploadBytes + RuntimeTraffic.SessionDownloadBytes),
            string.Format(
                CultureInfo.CurrentCulture,
                _localization.GetString("Statistics.TotalTraffic.Format"),
                FormatBytes(RuntimeTraffic.SessionUploadBytes),
                FormatBytes(RuntimeTraffic.SessionDownloadBytes)));
        RefreshRuntimeSummaryTiles();
        RefreshDnsTiles();
        RefreshHeroStatusValues();
    }

    private void RefreshRuntimeSummaryTiles()
    {
        if (!_runtimeSnapshot.IsAvailable)
        {
            string unavailable = _localization.GetString("Master.Status.Unavailable");
            foreach (string id in RuntimeSummaryTileIds) { SetTile(id, unavailable, string.Empty); }
            return;
        }

        SetTile("memory-usage", FormatBytes(_runtimeSnapshot.AppWorkingSetBytes), _localization.GetString("Master.Tile.Detail.AppProcess"));
        SetTile("profile-count", FormatNumber(_runtimeSnapshot.ProfileCount), GetActiveProfileDisplayName());
        SetTile("subscription-count", FormatNumber(_runtimeSnapshot.SubscriptionCount), string.Empty);
        bool currentProfile = !string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId);
        SetTile("proxy-node-count", currentProfile ? FormatNumber(_runtimeSnapshot.ProxyNodeCount)
            : _localization.GetString("Master.Status.Unavailable"), string.Empty);
        SetTile("rule-count", currentProfile ? FormatNumber(_runtimeSnapshot.RuleCount)
            : _localization.GetString("Master.Status.Unavailable"), string.Empty);
        SetTile("trigger-count", FormatEnabledCount(_runtimeSnapshot.EnabledTriggerTaskCount, _runtimeSnapshot.TriggerTaskCount), FormatSwitch(_settings.TriggersEnabled));
        string logDatabaseSize = string.Format(CultureInfo.CurrentCulture,
            _localization.GetString("Master.Tile.Detail.SharedLogDatabase.Format"),
            FormatBytes(_runtimeSnapshot.LogStorage.DatabaseSizeBytes));
        SetTile("system-log-count", FormatNumber(_runtimeSnapshot.LogStorage.LogCount), logDatabaseSize);
        SetTile("connection-records", FormatNumber(_runtimeSnapshot.LogStorage.ConnectionCount), logDatabaseSize);
        SetTile(
            "traffic-total",
            FormatBytes((decimal)_runtimeSnapshot.Traffic.TotalUploadBytes + _runtimeSnapshot.Traffic.TotalDownloadBytes),
            string.Format(
                CultureInfo.CurrentCulture,
                _localization.GetString("Statistics.TotalTraffic.Format"),
                FormatBytes(_runtimeSnapshot.Traffic.TotalUploadBytes),
                FormatBytes(_runtimeSnapshot.Traffic.TotalDownloadBytes)));
        SetTile("traffic-snapshots", FormatNumber(_runtimeSnapshot.Traffic.SnapshotCount), string.Empty);
        SetTile("node-health-records", FormatNumber(_runtimeSnapshot.Traffic.NodeHealthCount),
            string.Format(CultureInfo.CurrentCulture,
                _localization.GetString("Master.Tile.Detail.NodeTrafficRecords.Format"),
                FormatNumber(_runtimeSnapshot.Traffic.NodeCount)));
    }

    private void RefreshSubscriptionTiles()
    {
        bool current = !string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId);
        if (!_runtimeSnapshot.IsAvailable || !current)
        {
            string unavailable = _localization.GetString("Master.Status.Unavailable");
            SetTile("subscription-usage", unavailable, string.Empty);
            SetTile("subscription-expiry", unavailable, string.Empty);
            SetTile("profile-updated", unavailable, string.Empty);
            return;
        }

        ProfileSubscriptionLink? subscription = _runtimeSnapshot.ActiveSubscription;
        string missing = _localization.GetString(subscription is null ? "Master.Subscription.Local" : "Links.Metadata.NotProvided");
        SubscriptionUsage? usage = subscription?.Usage;
        string used = usage is { UploadBytes: >= 0, DownloadBytes: >= 0 }
            ? FormatBytes((decimal)usage.UploadBytes.Value + usage.DownloadBytes.Value) : missing;
        string quota = usage?.TotalBytes is >= 0 ? FormatBytes(usage.TotalBytes.Value) : missing;
        string expiry = usage?.ExpireUnixSeconds switch
        {
            0 => _localization.GetString("Links.Metadata.NoExpiry"),
            > 0 and <= 253402300799 => _localization.Formatter.Timestamp(DateTimeOffset.FromUnixTimeSeconds(usage.ExpireUnixSeconds.Value), includeSeconds: false),
            _ => missing,
        };
        string usageDetail = subscription?.Name ?? GetActiveProfileDisplayName();
        string expiryDetail = usageDetail;
        if (subscription is ProfileSubscriptionLink activeSubscription)
        {
            string transfer = string.Format(CultureInfo.CurrentCulture,
                _localization.GetString("Statistics.TotalTraffic.Format"),
                usage?.UploadBytes is >= 0 ? FormatBytes(usage.UploadBytes.Value) : missing,
                usage?.DownloadBytes is >= 0 ? FormatBytes(usage.DownloadBytes.Value) : missing);
            usageDetail = $"{transfer}\n{activeSubscription.Name}";
            if (usage is { UploadBytes: >= 0, DownloadBytes: >= 0, TotalBytes: >= 0 })
            {
                decimal remaining = (decimal)usage.TotalBytes.Value - usage.UploadBytes.Value - usage.DownloadBytes.Value;
                string balance = string.Format(CultureInfo.CurrentCulture,
                    _localization.GetString(remaining < 0 ? "Master.Subscription.Exceeded.Format" : "Master.Subscription.Remaining.Format"),
                    FormatBytes(Math.Abs(remaining)));
                usageDetail = $"{balance}\n{usageDetail}";
            }
            if (usage?.ExpireUnixSeconds is > 0 and <= 253402300799)
            {
                TimeSpan remaining = DateTimeOffset.FromUnixTimeSeconds(usage.ExpireUnixSeconds.Value) - _getNow();
                string status = remaining <= TimeSpan.Zero
                    ? _localization.GetString("Master.Subscription.Expired")
                    : string.Format(CultureInfo.CurrentCulture, _localization.GetString("Master.Subscription.DaysRemaining.Format"),
                        Math.Ceiling(remaining.TotalDays));
                expiryDetail = $"{status}\n{activeSubscription.Name}";
            }
        }
        SetTile("subscription-usage", subscription is null ? missing : $"{used} / {quota}", usageDetail);
        SetTile("subscription-expiry", expiry, expiryDetail);
        string updated = _runtimeSnapshot.ActiveProfileUpdatedAt is DateTimeOffset date && date > DateTimeOffset.UnixEpoch
            ? _localization.Formatter.Timestamp(date, includeSeconds: false) : _localization.GetString("Links.Metadata.NotProvided");
        string schedule = subscription is ProfileSubscriptionLink link
            ? link.IsEnabled
                ? string.Format(CultureInfo.CurrentCulture, _localization.GetString("Links.Schedule.Automatic.Format"), link.UpdateIntervalHours)
                : _localization.GetString("Links.Schedule.Manual")
            : GetActiveProfileDisplayName();
        SetTile("profile-updated", updated, schedule);
    }

    private void RefreshTrafficHistory()
    {
        DateTimeOffset now = _getNow();
        if (_lastHistoryAt is DateTimeOffset last && now - last < TimeSpan.FromSeconds(1) && now >= last) { return; }
        if (_lastHistoryAt is DateTimeOffset previous && (now < previous || now - previous > TimeSpan.FromSeconds(5)))
        {
            _uploadHistory.Clear();
            _downloadHistory.Clear();
        }
        _lastHistoryAt = now;
        _uploadHistory.Enqueue(Math.Max(0, RuntimeTraffic.UploadBytesPerSecond));
        _downloadHistory.Enqueue(Math.Max(0, RuntimeTraffic.DownloadBytesPerSecond));
        while (_uploadHistory.Count > 60) { _uploadHistory.Dequeue(); }
        while (_downloadHistory.Count > 60) { _downloadHistory.Dequeue(); }
        foreach (MasterControlInfoTileViewModel tile in _infoTiles)
        {
            if (tile.Id == "upload-rate") { tile.History = _uploadHistory.ToArray(); }
            else if (tile.Id == "download-rate") { tile.History = _downloadHistory.ToArray(); }
        }
    }

    private void RefreshHeroStatusValues()
    {
        foreach (MasterHeroStatusItemViewModel item in _heroStatusItems)
        {
            item.Title = GetHeroStatusTitle(item.Kind);
            item.Value = GetHeroStatusValue(item.Kind);
        }
    }

    private IReadOnlyList<MasterHeroStatusOptionViewModel> BuildHeroStatusOptions()
    {
        return _heroStatusLayout
            .GetCandidates()
            .Select(kind => new MasterHeroStatusOptionViewModel(kind, GetHeroStatusTitle(kind)))
            .ToArray();
    }

    private string GetHeroStatusSlotTitle(int slotIndex)
    {
        return slotIndex switch
        {
            0 => _localization.GetString("Master.Hero.Slot.Row1Left"),
            1 => _localization.GetString("Master.Hero.Slot.Row1Right"),
            2 => _localization.GetString("Master.Hero.Slot.Row2Left"),
            3 => _localization.GetString("Master.Hero.Slot.Row2Right"),
            4 => _localization.GetString("Master.Hero.Slot.Row3Left"),
            5 => _localization.GetString("Master.Hero.Slot.Row3Right"),
            6 => _localization.GetString("Master.Hero.Slot.Row4Left"),
            7 => _localization.GetString("Master.Hero.Slot.Row4Right"),
            _ => string.Empty,
        };
    }

    private string GetHeroStatusTitle(MasterHeroStatusItemKind kind)
    {
        return _localization.GetString($"Master.Hero.Item.{kind}");
    }

    private string GetHeroStatusValue(MasterHeroStatusItemKind kind)
    {
        return kind switch
        {
            MasterHeroStatusItemKind.CoreStatus => GetCoreTileStatusText(),
            MasterHeroStatusItemKind.SystemProxy => SystemProxyStatusText,
            MasterHeroStatusItemKind.TransparentProxy => TransparentProxyStatusText,
            MasterHeroStatusItemKind.CurrentNode => CurrentNodeText,
            MasterHeroStatusItemKind.Latency => LatencySummaryText,
            MasterHeroStatusItemKind.UploadRate => FormatBytesPerSecond(RuntimeTraffic.UploadBytesPerSecond),
            MasterHeroStatusItemKind.DownloadRate => FormatBytesPerSecond(RuntimeTraffic.DownloadBytesPerSecond),
            MasterHeroStatusItemKind.TotalTraffic => _runtimeSnapshot.IsAvailable
                ? FormatBytes((decimal)_runtimeSnapshot.Traffic.TotalUploadBytes + _runtimeSnapshot.Traffic.TotalDownloadBytes)
                : _localization.GetString("Master.Status.Unavailable"),
            MasterHeroStatusItemKind.ActiveConnections => FormatNumber(RuntimeTraffic.ActiveConnectionCount),
            MasterHeroStatusItemKind.CurrentMode => GetModeTitle(SelectedMode),
            MasterHeroStatusItemKind.ActiveProfile => GetActiveProfileDisplayName(),
            MasterHeroStatusItemKind.MihomoService => GetMihomoServiceStatusText(),
            MasterHeroStatusItemKind.StartupLaunch => _settings.LaunchAtStartupEnabled
                ? _localization.GetString("Master.Status.StartupLaunchOn")
                : _localization.GetString("Master.Status.StartupLaunchOff"),
            MasterHeroStatusItemKind.Availability => BasicStatusText,
            _ => string.Empty,
        };
    }

    private string GetActiveProfileDisplayName()
    {
        if (StringComparer.Ordinal.Equals(_runtimeSnapshot.ActiveProfileId, ProfileIdentifiers.BuiltInDirect))
        { return _localization.GetString("ProfileCatalog.BuiltInDirect.Name"); }
        return !string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId)
            && !string.IsNullOrWhiteSpace(_runtimeSnapshot.ActiveProfileName)
            ? _runtimeSnapshot.ActiveProfileName
            : string.IsNullOrEmpty(_runtimeSnapshot.ActiveProfileId) ? _localization.GetString("Master.Status.Unavailable") : _runtimeSnapshot.ActiveProfileId;
    }

    private string TileDescription(string key)
    {
        return _localization.GetString($"Master.Tile.Description.{key}");
    }

    private void SetTile(string id, string value, string detail, bool? toggleOn = null, string? description = null)
    {
        foreach (MasterControlInfoTileViewModel tile in _infoTiles)
        {
            if (!StringComparer.Ordinal.Equals(tile.Id, id))
            {
                continue;
            }

            tile.Value = value;
            tile.Detail = detail;
            if (description is not null)
            {
                tile.Description = description;
            }
            if (toggleOn is bool isToggleOn)
            {
                tile.IsToggleOn = isToggleOn;
            }

            return;
        }
    }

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
                : _localization.GetString("MihomoService.Status.NotDeployed");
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
