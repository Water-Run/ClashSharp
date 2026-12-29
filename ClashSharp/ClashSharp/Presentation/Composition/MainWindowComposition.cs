using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Data;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.ApplicationModel.Startup;
using ClashSharp.Hosting.Data;
using ClashSharp.Model;
using ClashSharp.Presentation.Adapters;
using ClashSharp.Presentation.Dialogs;
using ClashSharp.Presentation.Navigation;
using ClashSharp.Service;
using ClashSharp.Settings;
using ClashSharp.ViewModel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace ClashSharp.Presentation.Composition;

/// <summary>Composition root for the main WinUI shell.</summary>
/// <remarks>
/// This type is the only main-window boundary allowed to adapt process-wide legacy services.
/// The window receives shell-oriented operations and does not locate or construct concrete services.
/// </remarks>
internal sealed class MainWindowComposition
{
    private readonly AppSettingsService _settings;
    private readonly LocalizationService _localization;
    private readonly Action _restoreOwnedProxy;

    private MainWindowComposition(
        AppSettingsService settings,
        LocalizationService localization,
        Action restoreOwnedProxy)
    {
        _restoreOwnedProxy = restoreOwnedProxy ?? throw new ArgumentNullException(nameof(restoreOwnedProxy));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
    }

    /// <summary>Creates the startup-safe shell composition from explicit entry-point dependencies.</summary>
    public static MainWindowComposition CreateStartupShell(
        AppSettingsService settings,
        LocalizationService localization,
        Action restoreOwnedProxy)
    {
        return new MainWindowComposition(settings, localization, restoreOwnedProxy);
    }

    /// <summary>Handles session end before the runtime shell has been attached, without opening the log database.</summary>
    public void RestoreStartupProxyForEndingSession() =>
        SessionEndProxyRestoration.Run(() => _settings.RestoreProxyOnExit,
            _restoreOwnedProxy,
            failure => System.Diagnostics.Debug.WriteLine($"Clash# startup proxy recovery failed ({failure.GetType().Name})."));

    /// <summary>Creates UI-only placement tracking without accessing application data.</summary>
    public IWindowPlacementView CreateWindowPlacementView(AppWindow window, nint handle) => new WinUiWindowPlacementView(window, handle);

    /// <summary>Applies the persisted accent configuration before the window becomes interactive.</summary>
    public void ApplyStartupAccentColor()
    {
        AppThemeService.ApplyAccentColor(
            _settings.AppAccentColorMode,
            _settings.AppAccentColorValue);
    }

    /// <summary>Synchronizes native resource language before the shell creates framework controls.</summary>
    public void ApplyStartupLanguage() => WinUiLanguageResources.Apply(_localization, _settings.DisplayLanguage);

    /// <summary>Keeps the window text language and reading direction aligned with the active display language.</summary>
    /// <param name="root">Window content root. Must not be null.</param>
    /// <returns>A subscription that stops updating the root when disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is null.</exception>
    public IDisposable BindLayoutDirection(FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        EventHandler handler = (_, _) => ApplyLayoutDirection(root);
        _localization.LanguageChanged += handler;
        ApplyLayoutDirection(root);
        return new LayoutDirectionBinding(_localization, handler);
    }

    /// <summary>Refreshes the active page in place after an applied display-language change.</summary>
    public IDisposable BindCurrentPageLocalization(Func<ILocalizedPresentation?> current)
        => new CurrentPageLocalizationBinding(_localization, current);

    private void ApplyLayoutDirection(FrameworkElement root)
    {
        root.Language = LocalizationService.ResolveResourceLanguageTag(_localization.CurrentLanguage, CultureInfo.CurrentUICulture);
        root.FlowDirection = LocalizationService.IsRightToLeft(_localization.CurrentLanguage, CultureInfo.CurrentUICulture)
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;
    }

    /// <summary>Resolves startup text without allowing unavailable resources to prevent shell creation.</summary>
    public string ResolveStartupText(string key, string fallback)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(fallback);

        try
        {
            string value = _localization.GetString(key);
            return string.IsNullOrWhiteSpace(value) || StringComparer.Ordinal.Equals(value, key)
                ? fallback
                : value;
        }
        catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException)
        {
            return fallback;
        }
    }

    /// <summary>Runtime operations exposed to the WinUI shell after startup readiness.</summary>
    internal sealed class Runtime : IDisposable
    {
        private static readonly HashSet<string> TrayNetworkSettingKeys = new(StringComparer.Ordinal)
        {
            SettingsRegistry.Keys.CurrentMode.Value,
            SettingsRegistry.Keys.TransparentProxyEnabled.Value,
            SettingsRegistry.Keys.ActiveProfileId.Value,
            SettingsRegistry.Keys.MixedPort.Value,
        };

        private readonly AppSettingsService _settings;
        private readonly LocalizationService _localization;
        private readonly MihomoCoreService _mihomoCore;
        private readonly MihomoServiceManager _mihomoService;
        private readonly NetworkStateCoordinator _networkState;
        private readonly INetworkStateObserver _networkObserver;
        private readonly ILogStorage _logs;
        private readonly TrayStatusService _trayStatus;
        private readonly IStartupGuidePresenter _startupGuide;
        private readonly ShellNavigationService _navigation;
        private readonly IWindowPlacementStore _windowPlacementStore;
        private readonly InstallationPinningService _installationPins = new();
        private readonly NotificationService? _notifications;
        private readonly WindowsProxyService _windowsProxy;
        private readonly DataGenerationManager? _generations;
        private const long NetworkChangeDebounceMilliseconds = 5_000;
        private long _lastEnvironmentWakeTick;
        private TrayNetworkObservation? _trayNetworkObservation;
        private int _trayNetworkRevision;
        private string? _networkApplicationIdentity;
        private bool _observedTunRequirement;
        private bool _serviceFailureReported;
        private int _disposed;

        public Runtime(
            AppSettingsService settings,
            LocalizationService localization,
            MihomoCoreService mihomoCore,
            MihomoServiceManager mihomoService,
            NetworkStateCoordinator networkState,
            INetworkStateObserver networkObserver,
            ILogStorage logs,
            TrayStatusService trayStatus,
            RestartRequiredStateService restartState,
            IApplicationErrorSink errorSink,
            StartupGuideComposition startupGuideComposition,
            IPageFactory pageFactory,
            ShellNavigationService navigation,
            IWindowPlacementStore windowPlacementStore,
            WindowsProxyService windowsProxy,
            NotificationService? notifications = null,
            DataGenerationManager? generations = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _localization = localization ?? throw new ArgumentNullException(nameof(localization));
            _mihomoCore = mihomoCore ?? throw new ArgumentNullException(nameof(mihomoCore));
            _mihomoService = mihomoService ?? throw new ArgumentNullException(nameof(mihomoService));
            _networkState = networkState ?? throw new ArgumentNullException(nameof(networkState));
            _networkObserver = networkObserver ?? throw new ArgumentNullException(nameof(networkObserver));
            _logs = logs ?? throw new ArgumentNullException(nameof(logs));
            _trayStatus = trayStatus ?? throw new ArgumentNullException(nameof(trayStatus));
            ArgumentNullException.ThrowIfNull(restartState);
            ErrorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
            ArgumentNullException.ThrowIfNull(startupGuideComposition);
            PageFactory = pageFactory ?? throw new ArgumentNullException(nameof(pageFactory));
            _navigation = navigation ?? throw new ArgumentNullException(nameof(navigation));
            _windowPlacementStore = windowPlacementStore ?? throw new ArgumentNullException(nameof(windowPlacementStore));
            _windowsProxy = windowsProxy ?? throw new ArgumentNullException(nameof(windowsProxy));
            _notifications = notifications;
            _generations = generations;
            _startupGuide = startupGuideComposition.Create(errorSink, tag =>
            {
                if (ShellRouteCatalog.TryParse(tag, out ShellRoute route)) { _navigation.Navigate(route); }
            });

            ViewModel = new MainWindowViewModel(
                new ShellLocalizationAdapter(_localization),
                new ShellRestartStateAdapter(restartState));
            _settings.SettingChanged += Settings_SettingChanged;
            _settings.DataGenerationChanged += Settings_DataGenerationChanged;
            _networkApplicationIdentity = _settings.CaptureNetworkApplicationIdentity();
            _settings.SettingsApplicationStateChanged += Settings_ApplicationStateChanged;
            _networkState.VerifiedStateChanged += NetworkState_VerifiedStateChanged;
            _mihomoCore.UnexpectedExit += MihomoCore_UnexpectedExit;
            NetworkChange.NetworkAddressChanged += NetworkChange_NetworkAddressChanged;
            NetworkChange.NetworkAvailabilityChanged += NetworkChange_NetworkAvailabilityChanged;
        }

        /// <summary>Bindable shell state and navigation resolution.</summary>
        public MainWindowViewModel ViewModel { get; }
        public async Task CompleteInstallationPinsAsync(Microsoft.UI.Xaml.Window owner, CancellationToken cancellationToken)
        {
            InstallationPinningStatus result = await _installationPins.CompleteAsync(owner, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result == InstallationPinningStatus.Unavailable) { ViewModel.IsInstallationPinUnavailableVisible = true; }
        }
        public bool HasFailedSettingsApplications => _settings.HasFailedSettingsApplications;
        public IDisposable SubscribeToSettingsApplicationChanges(Action changed) => new SettingsApplicationSubscription(_settings, changed);

        /// <summary>Window-scoped page activator for typed routes.</summary>
        public IPageFactory PageFactory { get; }

        /// <summary>Window-scoped semantic navigation publisher.</summary>
        public IShellNavigationService Navigation => _navigation;

        /// <summary>Application diagnostic sink used by shell-owned asynchronous UI boundaries.</summary>
        public IApplicationErrorSink ErrorSink { get; }

        /// <summary>Creates the window-owned placement load/checkpoint session after startup admission.</summary>
        public WindowPlacementSession CreateWindowPlacementSession(IWindowPlacementView view) =>
            new(_windowPlacementStore, view, ErrorSink);

        /// <summary>Raised after a relevant persisted setting or verified network state changes.</summary>
        public event EventHandler? TrayStateChanged;

        /// <summary>Whether the startup health guide is enabled.</summary>
        public bool ShowStartupGuideOnStartup => _settings.ShowStartupGuideOnStartup;

        /// <summary>Configured close behavior.</summary>
        public CloseBehaviorMode CloseBehavior => _settings.CloseBehaviorMode;

        /// <summary>Currently applied proxy mode.</summary>
        public ClashSharpMode CurrentMode => _settings.CurrentMode;

        /// <summary>Whether transparent proxy is currently enabled.</summary>
        public bool TransparentProxyEnabled => _settings.TransparentProxyEnabled;

        /// <summary>Applies the persisted theme to the supplied window root.</summary>
        public void ApplyTheme(FrameworkElement root)
        {
            ArgumentNullException.ThrowIfNull(root);
            AppThemeService.Apply(root, _settings.AppThemeMode);
            if (AppThemeService.ReadAccentConfiguration() != new AccentColorConfiguration(_settings.AppAccentColorMode, _settings.AppAccentColorValue))
            {
                throw new InvalidOperationException("The startup accent resources do not match the selected configuration.");
            }
        }

        /// <summary>Gets a localized string for shell-owned UI.</summary>
        public string GetString(string key)
        {
            return _localization.GetString(key);
        }

        /// <summary>Collects and presents one startup-health guide for the window lifetime.</summary>
        public Task ShowStartupGuideAsync(
            XamlRoot xamlRoot,
            CancellationToken cancellationToken)
        {
            return _startupGuide.ShowAsync(xamlRoot, cancellationToken);
        }

        /// <summary>Refreshes the live network and service observations used by the tray.</summary>
        public async Task RefreshTrayRuntimeStatusAsync(CancellationToken cancellationToken)
        {
            int revision = Volatile.Read(ref _trayNetworkRevision);
            NetworkStateSnapshot? observed = null;
            try
            {
                MihomoServiceStatus status = await _mihomoService.GetStatusAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                ReportMihomoAvailability(status);
                if (!IsProxyTakeoverActive()) { return; }

                // Settings transactions use the generation's runtime directly. Read the same live
                // observer as Master Control rather than the legacy transition coordinator's cache.
                using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                deadline.CancelAfter(TimeSpan.FromSeconds(2));
                try
                {
                    NetworkStateSnapshot state = await _networkObserver.ObserveAsync(deadline.Token).ConfigureAwait(false);
                    deadline.Token.ThrowIfCancellationRequested();
                    observed = state.IsKnown ? state : null;
                }
                catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                {
                    // Leave the tray neutral until a later observation can establish the state.
                }
            }
            finally
            {
                Volatile.Write(ref _trayNetworkObservation, observed is null ? null : new(revision, observed));
            }
        }

        private void ReportMihomoAvailability(MihomoServiceStatus status)
        {
            bool intended = _settings.CurrentMode is ClashSharpMode.RuleTakeover or ClashSharpMode.FullTakeover
                && _settings.TransparentProxyEnabled;
            if (!intended) { _observedTunRequirement = false; _serviceFailureReported = false; return; }
            _observedTunRequirement |= status.IsReady || GetLatestTrayNetworkState()?.TransparentProxyEnabled == true;
            if (!_observedTunRequirement) { return; }
            if (!status.IsReady && !_serviceFailureReported)
            {
                _serviceFailureReported = true;
                _notifications?.ReportAvailability("Notification.Runtime.Title", "Notification.Runtime.ServiceUnavailable", true);
            }
            else if (status.IsReady && _serviceFailureReported)
            {
                _serviceFailureReported = false;
                _notifications?.ReportAvailability("Notification.Runtime.Title", "Notification.Runtime.Recovered", false);
            }
        }

        /// <summary>Logs a localized warning emitted by startup-shell presentation.</summary>
        public void LogStartupWarning(string localizationKey)
        {
            _logs.AppendLog(
                "Warning",
                "Startup",
                _localization.GetString(localizationKey),
                null);
        }

        /// <summary>Wakes overdue background schedulers and tray status probes after OS resume or network changes.</summary>
        public void NotifySystemResumeOrNetworkChange(bool bypassDebounce = false)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return;
            }

            long nowTick = Environment.TickCount64;
            long previousTick = Volatile.Read(ref _lastEnvironmentWakeTick);
            if (!bypassDebounce && previousTick != 0 && nowTick - previousTick < NetworkChangeDebounceMilliseconds)
            {
                return;
            }

            if (Interlocked.CompareExchange(ref _lastEnvironmentWakeTick, nowTick, previousTick) != previousTick
                && !bypassDebounce)
            {
                return;
            }

            InvalidateTrayNetworkState();
            if (_generations is null)
            {
                return;
            }

            try
            {
                _generations.Execute<AppDataGenerationRuntime>((generationRuntime, _) =>
                {
                    generationRuntime.Subscriptions.SignalWake();
                    generationRuntime.TriggerSettings.Scheduler.SignalPeriodicWake();
                });
            }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                // Ignore transient startup/drain windows while the generation is not active.
            }
        }

        /// <summary>Restores the Clash#-owned system proxy because Windows is ending the session.</summary>
        /// <remarks>Called from the window procedure for WM_ENDSESSION; see <see cref="SessionEndProxyRestoration"/>.</remarks>
        public void RestoreProxyForEndingSession()
        {
            SessionEndProxyRestoration.Run(
                () => _settings.RestoreProxyOnExit,
                _windowsProxy.RestoreOwnedProxyForEndingSession,
                failure => _logs.AppendLog(
                    "Warning",
                    "ProxyRecovery",
                    "The system proxy could not be restored as the Windows session ended.",
                    failure.GetType().Name));
        }

        /// <summary>Returns whether the current mode owns proxy routing.</summary>
        public bool IsProxyTakeoverActive()
        {
            return CurrentMode is ClashSharpMode.RuleTakeover or ClashSharpMode.FullTakeover;
        }

        /// <summary>Builds a current tray-menu snapshot.</summary>
        public TrayMenuState BuildTrayMenuState()
        {
            MihomoServiceStatus serviceStatus = _mihomoService.GetLatestStatus();
            NetworkStateSnapshot? networkState = GetLatestTrayNetworkState();
            ClashSharpMode mode = CurrentMode;
            bool runtimeKnown = networkState is not null && networkState.Mode == mode;
            TrayMenuState state = TrayMenuStateBuilder.Build(
                mode,
                TransparentProxyEnabled,
                serviceStatus.IsInstalled,
                runtimeKnown,
                systemProxyEffective: runtimeKnown
                    && networkState!.SystemProxyEnabled
                    && _mihomoCore.IsRunning,
                tunEffective: runtimeKnown
                    && networkState!.TransparentProxyEnabled
                    && serviceStatus.IsReady,
                _trayStatus.GetLatestSnapshot(),
                _settings.TrayVisibleFeatureIds.Split(
                    ',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                _localization.GetString);
            return state with
            {
                IsRightToLeft = LocalizationService.IsRightToLeft(_localization.CurrentLanguage, CultureInfo.CurrentUICulture),
            };
        }

        private NetworkStateSnapshot? GetLatestTrayNetworkState()
        {
            TrayNetworkObservation? observation = Volatile.Read(ref _trayNetworkObservation);
            return observation is not null && observation.Revision == Volatile.Read(ref _trayNetworkRevision)
                ? observation.State
                : null;
        }

        /// <summary>Creates the native tray adapter for this window.</summary>
        public ITray CreateTray(
            nint windowHandle,
            Action<string> openPage,
            Action safeExit,
            Action<ClashSharpMode> applyMode,
            Action<bool> setTransparentProxy)
        {
            return new TrayAdapter(
                new SystemTrayService(
                    windowHandle,
                    BuildTrayMenuState,
                    () => _settings.TrayUseMonochromeInactiveIcon,
                    openPage,
                    safeExit,
                    applyMode,
                    setTransparentProxy));
        }

        /// <summary>Releases shell subscriptions owned by the view model.</summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _settings.SettingChanged -= Settings_SettingChanged;
            _settings.DataGenerationChanged -= Settings_DataGenerationChanged;
            _settings.SettingsApplicationStateChanged -= Settings_ApplicationStateChanged;
            _networkState.VerifiedStateChanged -= NetworkState_VerifiedStateChanged;
            _mihomoCore.UnexpectedExit -= MihomoCore_UnexpectedExit;
            NetworkChange.NetworkAddressChanged -= NetworkChange_NetworkAddressChanged;
            NetworkChange.NetworkAvailabilityChanged -= NetworkChange_NetworkAvailabilityChanged;
            ViewModel.Dispose();
            _navigation.Dispose();
        }

        private void NetworkChange_NetworkAddressChanged(object? sender, EventArgs e)
        {
            NotifySystemResumeOrNetworkChange(bypassDebounce: false);
        }

        private void NetworkChange_NetworkAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e)
        {
            if (e.IsAvailable)
            {
                NotifySystemResumeOrNetworkChange(bypassDebounce: false);
            }
        }

        private void Settings_SettingChanged(object? sender, AppSettingChangedEventArgs e)
        {
            if (TrayNetworkSettingKeys.Contains(e.Key))
            {
                InvalidateTrayNetworkState();
            }
            else if (e.Key == SettingsRegistry.Keys.TrayUseMonochromeInactiveIcon.Value
                || e.Key == SettingsRegistry.Keys.TrayVisibleFeatureIds.Value)
            {
                TrayStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void Settings_DataGenerationChanged(object? sender, EventArgs e) => InvalidateTrayNetworkState();

        private void Settings_ApplicationStateChanged(object? sender, EventArgs e)
        {
            string? current = _settings.CaptureNetworkApplicationIdentity();
            if (!StringComparer.Ordinal.Equals(Interlocked.Exchange(ref _networkApplicationIdentity, current), current))
            {
                InvalidateTrayNetworkState();
            }
        }

        private void NetworkState_VerifiedStateChanged(object? sender, EventArgs e)
        {
            InvalidateTrayNetworkState();
        }

        private void MihomoCore_UnexpectedExit(object? sender, MihomoCoreUnexpectedExitEventArgs e)
        {
            _notifications?.NotifyRuntimeFailure();
            InvalidateTrayNetworkState();
        }

        private void InvalidateTrayNetworkState()
        {
            Interlocked.Increment(ref _trayNetworkRevision);
            TrayStateChanged?.Invoke(this, EventArgs.Empty);
        }

        private sealed record TrayNetworkObservation(int Revision, NetworkStateSnapshot State);
    }

    /// <summary>Narrow native-tray contract required by the window message shell.</summary>
    internal interface ITray : IDisposable
    {
        bool TryEnsureAvailable();

        bool RefreshMenu();

        bool TryHandleWindowMessage(uint message, nint wParam, nint lParam);
    }

    private sealed class TrayAdapter : ITray
    {
        private readonly SystemTrayService _tray;

        public TrayAdapter(SystemTrayService tray)
        {
            _tray = tray ?? throw new ArgumentNullException(nameof(tray));
        }

        public bool TryEnsureAvailable()
        {
            return _tray.TryEnsureAvailable();
        }

        public bool RefreshMenu()
        {
            return _tray.RefreshMenu();
        }

        public bool TryHandleWindowMessage(uint message, nint wParam, nint lParam)
        {
            return _tray.TryHandleWindowMessage(message, wParam, lParam);
        }

        public void Dispose()
        {
            _tray.Dispose();
        }
    }

    private sealed class ShellRestartStateAdapter : IShellRestartState
    {
        private readonly RestartRequiredStateService _state;

        public ShellRestartStateAdapter(RestartRequiredStateService state)
        {
            _state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public event EventHandler? RestartPendingChanged
        {
            add => _state.RestartPendingChanged += value;
            remove => _state.RestartPendingChanged -= value;
        }

        public bool IsRestartPending => _state.IsRestartPending;
    }

    private sealed class LayoutDirectionBinding : IDisposable
    {
        private readonly LocalizationService _localization;
        private readonly EventHandler _handler;
        private int _disposed;

        public LayoutDirectionBinding(LocalizationService localization, EventHandler handler)
        {
            _localization = localization;
            _handler = handler;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            _localization.LanguageChanged -= _handler;
        }
    }
}
