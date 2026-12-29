using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Lifecycle;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.ApplicationModel.Startup;
using ClashSharp.Hosting.Startup;
using ClashSharp.Model;
using ClashSharp.Presentation.Composition;
using ClashSharp.Presentation.Dialogs;
using ClashSharp.Presentation.Navigation;
using ClashSharp.Service;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;
using TriggerEventKind = global::ClashSharp.Model.Triggers.TriggerEventKind;

namespace ClashSharp;

/// <summary>Primary application window containing the NavigationView shell and content frame.</summary>
/// <remarks>
/// Invariants: The window enforces a minimum size of 800×600 DIP when native window-procedure subclassing is available.
/// Thread safety: Must be instantiated and accessed from the UI thread only.
/// Side effects: Best-effort native setup is capability-gated and restored on close when installed.
/// </remarks>
public sealed partial class MainWindow : Window, IPrimaryWindowActivationTarget
{
    /// <summary>Whether this window is the active foreground window; read by notification filtering on any thread.</summary>
    private bool _isForegroundActive;

    /// <summary>Command-line argument used by automated UI validation to skip startup modal dialogs.</summary>
    internal const string SkipStartupDialogsArgument = "--skip-startup-dialogs";

    /// <summary>Minimum window width in device-independent pixels.</summary>
    private const int MinWindowWidth = 800;

    /// <summary>Minimum window height in device-independent pixels.</summary>
    private const int MinWindowHeight = 600;

    /// <summary>Win32 index constant for replacing the window procedure pointer.</summary>
    private const int GwlpWndproc = -4;

    /// <summary>Win32 message identifier for querying minimum and maximum sizing information.</summary>
    private const uint WmGetminmaxinfo = 0x0024;
    private const uint WmEndsession = 0x0016;
    private const uint WmPowerbroadcast = 0x0218;
    private const nint PbtApmresumesuspend = 0x0007;
    private const nint PbtApmresumeautomatic = 0x0012;

    /// <summary>Registered shell message broadcast after Explorer recreates the taskbar.</summary>
    private const string TaskbarCreatedMessageName = "TaskbarCreated";

    /// <summary>Tray status polling interval when no network or tray setting changes.</summary>
    private static readonly TimeSpan MihomoServiceStatusProbeInterval =
        TimeSpan.FromSeconds(5);

    private readonly IApplicationLifetimeRequestSink _startupLifetimeRequests;
    private readonly StartupRecoveryPrompt _recoveryPrompt = new();

    private readonly MainWindowComposition _composition;

    private readonly Stack<ShellNavigationEntry> _navigationHistory = new();

    // The window lives for the whole session when it is closed to the tray, so its back stack is bounded.
    private const int MaximumNavigationHistory = 100;

    private ShellNavigationEntry? _currentNavigation;

    /// <summary>Delegate instance preventing garbage collection of the custom window procedure.</summary>
    private WndProcDelegate? _wndProcDelegate;

    /// <summary>Native capabilities available to optional shell decoration and tray integration.</summary>
    private readonly StartupShellNativeCapabilityState _nativeCapabilities = new();

    /// <summary>Runtime-only shell dependencies created after startup completes.</summary>
    private MainWindowComposition.Runtime? _runtime;
    private IDisposable? _settingsApplicationSubscription;
    private IDisposable? _notificationRegistration;

    /// <summary>Coordinates tray commands without coupling behavior to WinUI callbacks.</summary>
    private TrayCommandService _trayCommandService = null!;

    private ITriggerRuntimeEventPublisher _triggerEvents = null!;

    private ApplicationActionService _applicationActions = null!;

    private ApplicationLifecycleService _applicationLifecycle = null!;

    private StartupConflictSnapshot _startupConflicts = null!;

    /// <summary>Current app window used for close interception.</summary>
    private AppWindow? _appWindow;
    private IWindowPlacementView? _windowPlacementView;
    private WindowPlacementSession? _windowPlacement;
    private Task? _windowPlacementInitialization;

    /// <summary>Native system tray integration.</summary>
    private MainWindowComposition.ITray? _trayService;

    /// <summary>Registered identifier for Explorer notification-area recreation.</summary>
    private uint _taskbarCreatedMessage;

    /// <summary>True only while this window was deliberately hidden behind a confirmed tray icon.</summary>
    private bool _hiddenToTray;

    /// <summary>True while a window or tray exit request is owned by the App lifetime.</summary>
    private bool _exitRequested;
    private bool _dataMaintenanceActive;

    /// <summary>Allows the outer lifetime owner to close the window after shutdown completes.</summary>
    private bool _applicationExitApproved;

    private readonly WindowClosePrompt _closePrompt = new();

    /// <summary>Owns the once-only transition into post-startup dialogs and trigger publication.</summary>
    private readonly StartupFlowSchedulingGate _startupFlow = new();

    /// <summary>True after startup invariants have completed and runtime pages are safe to expose.</summary>
    private bool _runtimeReady;

    private readonly CancellationTokenSource _windowLifetime = new();
    private readonly SemaphoreSlim _trayStatusProbeWake = new(0, 1);
    /// <summary>Retains the live root so Closed can fence callbacks without querying a destroyed view.</summary>
    private XamlRoot? _dialogXamlRoot;
    internal CancellationToken WindowLifetime => _windowLifetime.Token;
    private Task? _mihomoServiceStatusMonitorTask;
    private Task? _installationPinsTask;
    private bool _startupDialogsComplete;
    private int _trayRefreshQueued;

    /// <summary>Keeps window FlowDirection aligned with the active display language.</summary>
    private IDisposable? _layoutDirection;
    private IDisposable? _pageLocalization;

    internal MainWindow(
        IApplicationLifetimeRequestSink startupLifetimeRequests,
        MainWindowComposition composition)
    {
        _startupLifetimeRequests = startupLifetimeRequests
            ?? throw new ArgumentNullException(nameof(startupLifetimeRequests));
        _composition = composition ?? throw new ArgumentNullException(nameof(composition));
        StartupShellSetupPolicy.TryRun(_composition.ApplyStartupLanguage);
        StartupShellSetupPolicy.TryRun(_composition.ApplyStartupAccentColor);
        InitializeComponent();
        _layoutDirection = _composition.BindLayoutDirection((FrameworkElement)Content);
        _pageLocalization = _composition.BindCurrentPageLocalization(() => ContentFrame.Content as ILocalizedPresentation
            ?? (ContentFrame.Content as FrameworkElement)?.DataContext as ILocalizedPresentation);
        Closed += OnWindowClosed;
        Activated += OnInstallationWindowActivated;
        Activated += OnWindowActivationChanged;
        StartupShellSetupPolicy.TryRun(InitializeStartupStatus);
        InitializeWindowNativeCapabilities();
        _nativeCapabilities.TryRunWindowHandleFeature(InitializeTitleBar);
    }

    /// <summary>Supplies runtime dependencies and unlocks navigation after critical startup steps finish.</summary>
    internal void CompleteStartup(
        MainWindowComposition.Runtime runtime,
        ITriggerRuntimeEventPublisher triggerEvents,
        ApplicationActionService applicationActions,
        ApplicationLifecycleService applicationLifecycle,
        TrayCommandService trayCommandService,
        StartupConflictSnapshot startupConflicts,
        NotificationService? notifications = null)
    {
        if (_runtimeReady)
        {
            throw new InvalidOperationException("The main window startup shell is already complete.");
        }

        _triggerEvents = triggerEvents ?? throw new ArgumentNullException(nameof(triggerEvents));
        _applicationActions = applicationActions ?? throw new ArgumentNullException(nameof(applicationActions));
        _applicationLifecycle = applicationLifecycle ?? throw new ArgumentNullException(nameof(applicationLifecycle));
        _trayCommandService = trayCommandService ?? throw new ArgumentNullException(nameof(trayCommandService));
        _startupConflicts = startupConflicts ?? throw new ArgumentNullException(nameof(startupConflicts));
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        notifications?.SetForegroundProbe(() => Volatile.Read(ref _isForegroundActive) || WindowDialogCoordinator.IsDialogForeground);
        _notificationRegistration = notifications?.Register(() =>
            DispatcherQueue.TryEnqueue(() => PrimaryWindowActivation.BringToFront(this)));
        if (_windowPlacementView is not null)
        {
            _windowPlacement = runtime.CreateWindowPlacementSession(_windowPlacementView);
            _windowPlacementInitialization = _windowPlacement.InitializeAsync(_windowLifetime.Token);
        }
        _runtime.Navigation.NavigationRequested += OnNavigationRequested;
        _runtime.TrayStateChanged += OnTrayStateChanged;
        _runtime.ApplyTheme((FrameworkElement)Content);
        NavView.DataContext = _runtime.ViewModel;
        _settingsApplicationSubscription = runtime.SubscribeToSettingsApplicationChanges(() => DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(_runtime, runtime)) { runtime.ViewModel.HasSettingsApplicationFailures = runtime.HasFailedSettingsApplications; }
        }));
        runtime.ViewModel.HasSettingsApplicationFailures = runtime.HasFailedSettingsApplications;

        _runtimeReady = true;
        StartupOverlay.Visibility = Visibility.Collapsed;
        NavView.Visibility = Visibility.Visible;
        NavView.IsEnabled = true;
        NavView.SelectedItem = NavMasterControlItem;
        _runtime.Navigation.Navigate(ShellRoute.MasterControl);
        _nativeCapabilities.TryCreateWindowMessageFeature(
            CreateTrayService,
            out _trayService);
        if (_trayService is not null)
        {
            _mihomoServiceStatusMonitorTask =
                MonitorMihomoServiceStatusForTrayAsync(_windowLifetime.Token);
        }

        _ = _startupFlow.TrySchedule(
            _runtimeReady,
            () => DispatcherQueue.TryEnqueue(RunStartupFlowOnDispatcher));
    }

    /// <summary>Keeps the startup shell visible and presents a stable diagnostic after startup stops.</summary>
    internal void ShowStartupFailure(string diagnostic)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(diagnostic);
        _runtimeReady = false;
        NavView.IsEnabled = false;
        NavView.Visibility = Visibility.Collapsed;
        StartupOverlay.Visibility = Visibility.Visible;
        StartupProgressRing.IsActive = false;
        StartupProgressRing.Visibility = Visibility.Collapsed;
        bool installerTransactionBlocked =
            InstallerTransactionStartupGate.IsBlockingDiagnosticCode(diagnostic);
        StartupStatusText.Text = _composition.ResolveStartupText(
            installerTransactionBlocked
                ? "Startup.Shell.InstallerTransactionPending"
                : "Startup.Shell.Failed",
            installerTransactionBlocked
                ? "Clash# detected an unfinished Installer transaction. Close Clash#, rerun the same ClashSharp Installer, and choose Repair. Clash# will not start the proxy core, transparent proxy (TUN), or Mihomo service until Repair finishes."
                : "Clash# could not finish starting.");
        StartupDiagnosticText.Text = diagnostic;
        StartupDiagnosticText.Visibility = Visibility.Visible;
        ShowStartupRecovery(diagnostic is DataGenerationSetAside.RecoveryRequiredDiagnosticCode
            or DataGenerationSetAsideStartupStep.FailedDiagnosticCode);
        PrimaryWindowActivation.BringToFront(this);
    }

    /// <summary>Offers to keep unreadable data aside and start again; see <see cref="DataGenerationSetAside"/>.</summary>
    private void ShowStartupRecovery(bool available)
    {
        StartupRecoveryText.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        StartupRecoveryButton.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        StartupRecoveryButton.IsEnabled = available;
        if (!available)
        {
            return;
        }

        StartupRecoveryText.Text = _composition.ResolveStartupText(
            "Startup.Recovery.Description",
            "Clash# cannot read its data. You can move the current data, unchanged, to a backup folder and start again with default settings. Nothing is deleted.");
        StartupRecoveryLabel.Text = _composition.ResolveStartupText(
            "Startup.Recovery.SetAside",
            "Keep the data aside and start again");
    }

    private async void StartupRecoveryButton_Click(object sender, RoutedEventArgs e)
    {
        if (_exitRequested || _runtimeReady || _windowLifetime.IsCancellationRequested || !StartupRecoveryButton.IsEnabled
            || StartupOverlay.XamlRoot is not { } owner) { return; }
        CancellationToken token = _windowLifetime.Token;
        StartupRecoveryButton.IsEnabled = false;
        bool recorded = false;
        try
        {
            string root = AppDataPathService.ResolveLocalDataDirectory();
            string? identity = DataGenerationSetAside.Observe(root);
            if (!await _recoveryPrompt.ConfirmAsync(owner, _composition.ResolveStartupText, token)
                || _exitRequested || _runtimeReady || StartupOverlay.XamlRoot != owner) { return; }
            token.ThrowIfCancellationRequested();
            DataGenerationSetAside.Request(root, identity);
            recorded = true;
            if (!_startupLifetimeRequests.TryRequest(ApplicationLifetimeRequest.Restart("data-generation-set-aside")))
            {
                StartupRecoveryText.Text = _composition.ResolveStartupText(
                    "Startup.Recovery.AppliedAtNextStart",
                    "The data will be moved aside the next time Clash# starts.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
        {
            if (token.IsCancellationRequested) { return; }
            StartupRecoveryText.Text = recorded
                ? _composition.ResolveStartupText("Startup.Recovery.AppliedAtNextStart",
                    "The data will be moved aside the next time Clash# starts.")
                : _composition.ResolveStartupText("Startup.Recovery.RequestFailed",
                    "Clash# could not record the request. Close programs that may be using its data folder and try again.");
        }
        finally
        {
            if (!recorded && !token.IsCancellationRequested && !_exitRequested && !_runtimeReady)
            {
                StartupRecoveryButton.IsEnabled = true;
                StartupRecoveryButton.Focus(FocusState.Programmatic);
            }
        }
    }

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Space &&
            InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu)
                .HasFlag(CoreVirtualKeyStates.Down))
        {
            // Alt+Space belongs to the native window menu, not the focused control.
            args.Handled = true;
        }
    }

    private void InitializeStartupStatus()
    {
        StartupStatusText.Text = _composition.ResolveStartupText(
            "Startup.Shell.Starting",
            "Clash# is starting…");
    }

    bool IPrimaryWindowActivationTarget.IsMinimized =>
        _appWindow?.Presenter is OverlappedPresenter
        {
            State: OverlappedPresenterState.Minimized,
        };

    void IPrimaryWindowActivationTarget.Show()
    {
        _hiddenToTray = false;
        _appWindow?.Show();
    }

    void IPrimaryWindowActivationTarget.Restore()
    {
        if (_appWindow?.Presenter is OverlappedPresenter presenter)
        {
            presenter.Restore();
        }
    }

    void IPrimaryWindowActivationTarget.Activate()
    {
        Activate();
    }

    /// <summary>Configures the custom title bar with transparent caption buttons.</summary>
    private void InitializeTitleBar(nint windowHandle)
    {
        var windowId = Win32Interop.GetWindowIdFromWindow(windowHandle);
        _appWindow = AppWindow.GetFromWindowId(windowId);
        // The 88 px tile and tray-state icons are the wrong shell asset. This hinted ICO matches the installer.
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Logo.ico");
        if (File.Exists(iconPath))
        {
            _appWindow.SetIcon(iconPath);
        }

        _appWindow.TitleBar.ExtendsContentIntoTitleBar = true;
        _appWindow.TitleBar.ButtonBackgroundColor = Colors.Transparent;
        _appWindow.TitleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        _appWindow.Title = "Clash#";
        _appWindow.Closing += OnAppWindowClosing;
        _windowPlacementView = _composition.CreateWindowPlacementView(_appWindow, windowHandle);
        _appWindow.Changed += OnWindowPlacementChanged;
        SetTitleBar(AppTitleBar);
        UpdateTitleBarTheme();
    }

    private void AppTitleBar_ActualThemeChanged(FrameworkElement sender, object args)
    {
        _nativeCapabilities.TryRunWindowHandleFeature(_ => UpdateTitleBarTheme());
    }

    private async void OnWindowPlacementChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        MainWindowComposition.Runtime? runtime = _runtime;
        try { _windowPlacementView?.Observe(); }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            if (runtime is not null) { await ReportShellOperationFailureAsync(runtime.ErrorSink, "window-placement-observe", exception); }
            else { Debug.WriteLine($"Window placement is unavailable ({exception.GetType().Name})."); }
        }
    }

    /// <summary>Drains placement work before host disposal; data-clearing exits do not rewrite local state.</summary>
    internal Task PrepareWindowPlacementShutdownAsync(bool save) =>
        _windowPlacement?.PrepareShutdownAsync(save, CancellationToken.None) ?? Task.CompletedTask;

    /// <summary>Keeps native caption buttons aligned with the effective in-app theme.</summary>
    private void UpdateTitleBarTheme()
    {
        if (_appWindow is null)
        {
            return;
        }

        _appWindow.TitleBar.PreferredTheme = AppTitleBar.ActualTheme is ElementTheme.Dark
            ? TitleBarTheme.Dark
            : TitleBarTheme.Light;
    }

    /// <summary>Subclasses the native window procedure to enforce minimum window dimensions.</summary>
    private void InitializeWindowNativeCapabilities()
    {
        if (!_nativeCapabilities.TryAcquireWindowHandle(
            () => WinRT.Interop.WindowNative.GetWindowHandle(this)))
        {
            return;
        }

        _wndProcDelegate = new WndProcDelegate(WindowProc);
        nint newWindowProcedure = Marshal.GetFunctionPointerForDelegate(_wndProcDelegate);
        if (!_nativeCapabilities.TryInstallWindowMessageHook(
            handle => SetWindowLong(handle, GwlpWndproc, newWindowProcedure)))
        {
            _wndProcDelegate = null;
            return;
        }

        if (SystemTrayAvailabilityPolicy.TryRegisterRecoveryMessage(
            () => RegisterWindowMessage(TaskbarCreatedMessageName),
            out uint taskbarCreatedMessage))
        {
            _taskbarCreatedMessage = taskbarCreatedMessage;
        }
    }

    /// <summary>Creates the native system tray icon and menu.</summary>
    private MainWindowComposition.ITray CreateTrayService(nint windowHandle)
    {
        return Runtime.CreateTray(
            windowHandle,
            tag => DispatcherQueue.TryEnqueue(() => NavigateFromTray(tag)),
            () => DispatcherQueue.TryEnqueue(RequestSafeExitFromTray),
            mode => DispatcherQueue.TryEnqueue(() => ApplyModeFromTray(mode)),
            isEnabled => DispatcherQueue.TryEnqueue(() => SetTransparentProxyFromTray(isEnabled)));
    }

    /// <summary>Handles NavigationView selection changes and navigates the content frame to the corresponding page.</summary>
    /// <param name="sender">The <see cref="NavigationView"/> raising the event. Not null.</param>
    /// <param name="args">Event data containing the newly selected item. Not null.</param>
    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (!_runtimeReady)
        {
            return;
        }

        if (args.SelectedItem is not NavigationViewItem { Tag: string tag })
        {
            return;
        }

        if (ShellRouteCatalog.TryParse(tag, out ShellRoute route))
        {
            if (_currentNavigation is ShellNavigationEntry current
                && ShellRouteCatalog.GetNavigationRoute(current.Route, current.Parameter) == route)
            {
                return;
            }

            Runtime.Navigation.Navigate(route);
        }
    }

    /// <summary>Returns to a selected navigation item's page when a child page is currently open.</summary>
    private void OpenSettingsRecovery_Click(object sender, RoutedEventArgs e)
    {
        if (_runtimeReady) { Runtime.Navigation.Navigate(ShellRoute.Settings); }
    }

    private void OnNavigationItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (!_runtimeReady || !ReferenceEquals(args.InvokedItemContainer, sender.SelectedItem))
        {
            return;
        }

        if (args.InvokedItemContainer is NavigationViewItem { Tag: string tag }
            && ShellRouteCatalog.TryParse(tag, out ShellRoute route))
        {
            Runtime.Navigation.Navigate(route);
        }
    }

    /// <summary>Toggles the navigation pane when the shell title bar pane button is requested.</summary>
    /// <param name="sender">Title bar that raised the request. Not null.</param>
    /// <param name="args">Event payload supplied by WinUI. Not null.</param>
    private void AppTitleBar_PaneToggleRequested(TitleBar sender, object args)
    {
        if (!_runtimeReady)
        {
            return;
        }

        NavView.IsPaneOpen = !NavView.IsPaneOpen;
    }

    /// <summary>Handles one typed navigation request from the shell or a composed page.</summary>
    private async void OnNavigationRequested(ShellNavigationRequest request)
    {
        MainWindowComposition.Runtime? runtime = _runtime;
        if (runtime is null || _dataMaintenanceActive)
        {
            return;
        }

        try
        {
            NavigateCore(runtime, request);
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            await ReportShellOperationFailureAsync(
                runtime.ErrorSink,
                $"shell-navigation-{ShellRouteCatalog.GetTag(request.Route)}",
                exception);
        }
    }

    private void NavigateCore(
        MainWindowComposition.Runtime runtime,
        ShellNavigationRequest request)
    {
        ShellNavigationEntry destination = new(request.Route, request.Parameter);
        ShellNavigationEntry previous = default;
        bool usesHistory = request.IsBackNavigation
            && _navigationHistory.TryPeek(out previous);
        if (usesHistory)
        {
            destination = previous;
        }

        if (_currentNavigation is ShellNavigationEntry current && current == destination)
        {
            SelectNavigationItem(destination);
            return;
        }

        Page page = runtime.PageFactory.Create(destination.Route, destination.Parameter);
        if (usesHistory)
        {
            _navigationHistory.Pop();
        }
        else if (!request.IsBackNavigation
            && _currentNavigation is ShellNavigationEntry currentEntry)
        {
            _navigationHistory.Push(currentEntry);
            TrimNavigationHistory();
        }

        ContentFrame.Content = page;
        _currentNavigation = destination;
        runtime.ViewModel.IsSettingsPageActive = destination.Route == ShellRoute.Settings;
        SelectNavigationItem(destination);
    }

    private void SelectNavigationItem(ShellNavigationEntry destination)
    {
        ShellRoute route = ShellRouteCatalog.GetNavigationRoute(destination.Route, destination.Parameter);
        if (FindNavigationItem(route) is NavigationViewItem item
            && !ReferenceEquals(NavView.SelectedItem, item))
        {
            NavView.SelectedItem = item;
        }
    }

    /// <summary>Navigates from tray callbacks and brings the window forward.</summary>
    private void NavigateFromTray(string tag)
    {
        if (ShellRouteCatalog.TryParse(tag, out ShellRoute route))
        {
            Runtime.Navigation.Navigate(route);
        }

        PrimaryWindowActivation.BringToFront(this);
    }

    private NavigationViewItem? FindNavigationItem(ShellRoute route)
    {
        return route switch
        {
            ShellRoute.MasterControl => NavMasterControlItem,
            ShellRoute.ProxyNodes => NavProxyNodesItem,
            ShellRoute.Profiles => NavProfilesItem,
            ShellRoute.Links => NavLinksItem,
            ShellRoute.Rules => NavRulesItem,
            ShellRoute.Triggers => NavTriggersItem,
            ShellRoute.Connections => NavConnectionsItem,
            ShellRoute.Statistics => NavStatisticsItem,
            ShellRoute.About => NavAboutItem,
            ShellRoute.Settings => NavSettingsItem,
            _ => throw new ArgumentOutOfRangeException(nameof(route), route, "Unsupported shell route."),
        };
    }

    /// <summary>Restores the original window procedure and releases native resources on window close.</summary>
    /// <param name="sender">The window being closed. Not null.</param>
    /// <param name="args">Window close event arguments. Not null.</param>
    private async void OnWindowClosed(object sender, WindowEventArgs args)
    {
        Activated -= OnInstallationWindowActivated;
        Activated -= OnWindowActivationChanged;
        Volatile.Write(ref _isForegroundActive, false);
        _ = StartupShellSetupPolicy.TryRun(() => _notificationRegistration?.Dispose());
        _notificationRegistration = null;
        WindowDialogCoordinator.MarkWindowClosing(_dialogXamlRoot);
        _dialogXamlRoot = null;
        Task? statusMonitorTask = _mihomoServiceStatusMonitorTask;
        Task? installationPinsTask = _installationPinsTask;
        _installationPinsTask = null;
        _mihomoServiceStatusMonitorTask = null;
        MainWindowComposition.ITray? trayService = _trayService;
        _trayService = null;
        _taskbarCreatedMessage = 0;
        _hiddenToTray = false;
        AppWindow? appWindow = _appWindow;
        _appWindow = null;
        Task? placementInitialization = _windowPlacementInitialization;
        _windowPlacementInitialization = null;
        _windowPlacement = null;
        _windowPlacementView = null;
        MainWindowComposition.Runtime? runtime = _runtime;
        _runtime = null;
        _settingsApplicationSubscription?.Dispose();
        _settingsApplicationSubscription = null;
        _pageLocalization?.Dispose();
        _pageLocalization = null;
        _currentNavigation = null;
        _navigationHistory.Clear();

        try
        {
            try
            {
                _ = StartupShellSetupPolicy.TryRun(_windowLifetime.Cancel);
                if (installationPinsTask is not null)
                {
                    try { await installationPinsTask; }
                    catch (OperationCanceledException) when (_windowLifetime.IsCancellationRequested) { }
                    catch (Exception exception) when (StartupCompletionFailurePolicy.IsRecoverable(exception))
                    {
                        Debug.WriteLine($"Clash# installation pin handoff closed ({exception.GetType().FullName}).");
                    }
                }
            }
            finally
            {
                try
                {
                    if (appWindow is not null)
                    {
                        _ = StartupShellSetupPolicy.TryRun(
                            () => appWindow.Closing -= OnAppWindowClosing);
                        _ = StartupShellSetupPolicy.TryRun(
                            () => appWindow.Changed -= OnWindowPlacementChanged);
                    }

                    if (trayService is not null)
                    {
                        _ = StartupShellSetupPolicy.TryRun(trayService.Dispose);
                    }

                    if (runtime is not null)
                    {
                        runtime.TrayStateChanged -= OnTrayStateChanged;
                        runtime.Navigation.NavigationRequested -= OnNavigationRequested;
                        _ = StartupShellSetupPolicy.TryRun(runtime.Dispose);
                    }
                }
                finally
                {
                    bool windowMessageHookReleased =
                        _nativeCapabilities.TryReleaseWindowMessageHook(
                            (handle, previousWindowProcedure) =>
                                SetWindowLong(handle, GwlpWndproc, previousWindowProcedure) != 0);
                    if (windowMessageHookReleased)
                    {
                        _wndProcDelegate = null;
                    }
                    else if (_wndProcDelegate is not null)
                    {
                        NativeWindowProcedureRoot.Retain(_wndProcDelegate);
                    }
                }
            }

            if (statusMonitorTask is not null)
            {
                await statusMonitorTask;
            }
            if (placementInitialization is not null) { await placementInitialization; }
        }
        finally
        {
            IDisposable? layoutDirection = _layoutDirection;
            _layoutDirection = null;
            if (layoutDirection is not null)
            {
                _ = StartupShellSetupPolicy.TryRun(layoutDirection.Dispose);
            }

            _ = StartupShellSetupPolicy.TryRun(_windowLifetime.Dispose);
            _ = StartupShellSetupPolicy.TryRun(_trayStatusProbeWake.Dispose);
        }
    }

    private async Task MonitorMihomoServiceStatusForTrayAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                if (!_dataMaintenanceActive)
                {
                    await Runtime.RefreshTrayRuntimeStatusAsync(cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (
                StartupCompletionFailurePolicy.IsRecoverable(exception))
            {
                TryReportMihomoStatusRefreshFailure(exception);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            RefreshTrayMenuPreservingReachability();

            try
            {
                await _trayStatusProbeWake.WaitAsync(MihomoServiceStatusProbeInterval, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    private static void TryReportMihomoStatusRefreshFailure(Exception exception)
    {
        try
        {
            Debug.WriteLine(
                $"ClashSharp tray status refresh failed ({exception.GetType().FullName}).");
        }
        catch (Exception diagnosticException) when (
            StartupCompletionFailurePolicy.IsRecoverable(diagnosticException))
        {
            // Best-effort diagnostics must not replace the status-refresh failure they describe.
        }
    }

    /// <summary>Runs post-startup work after runtime readiness and one dispatcher turn.</summary>
    private async void RunStartupFlowOnDispatcher()
    {
        if (!_runtimeReady || _windowLifetime.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await RunStartupFlowAsync();
        }
        catch (OperationCanceledException) when (_windowLifetime.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (
            StartupCompletionFailurePolicy.IsRecoverable(exception))
        {
            Debug.WriteLine(
                $"ClashSharp startup flow failed ({exception.GetType().FullName}).");
        }
    }

    /// <summary>Shows startup conflicts and applies the configured startup proxy behavior.</summary>
    private async Task RunStartupFlowAsync()
    {
        bool skipStartupDialogs = ShouldSkipStartupDialogs();

        _triggerEvents.Publish(new TriggerRuntimeEvent(TriggerEventKind.AppEntered));

        if (!skipStartupDialogs && _startupConflicts.Issues.Count > 0)
        {
            await ShowStartupConflictDialogAsync(_startupConflicts.Issues);
        }

        if (!skipStartupDialogs && Runtime.ShowStartupGuideOnStartup)
        {
            await ShowStartupPromptDialogAsync();
        }
        _startupDialogsComplete = true;
        await CompleteInstallationPinsAsync();
    }

    private Task CompleteInstallationPinsAsync()
    {
        if (!_runtimeReady || !_startupDialogsComplete || _windowLifetime.IsCancellationRequested) { return Task.CompletedTask; }
        if (_installationPinsTask is { IsCompleted: false } active) { return active; }
        return _installationPinsTask = Runtime.CompleteInstallationPinsAsync(this, _windowLifetime.Token);
    }

    /// <summary>Tracks whether the user is looking at Clash#; hidden, minimized and background windows are inactive.</summary>
    private void OnWindowActivationChanged(object sender, Microsoft.UI.Xaml.WindowActivatedEventArgs args)
    {
        Volatile.Write(ref _isForegroundActive,
            args.WindowActivationState != Microsoft.UI.Xaml.WindowActivationState.Deactivated);
    }

    private async void OnInstallationWindowActivated(object sender, Microsoft.UI.Xaml.WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == Microsoft.UI.Xaml.WindowActivationState.Deactivated) { return; }
        try { await CompleteInstallationPinsAsync(); }
        catch (OperationCanceledException) when (_windowLifetime.IsCancellationRequested) { }
        catch (Exception exception) when (StartupCompletionFailurePolicy.IsRecoverable(exception))
        {
            if (_runtime is { } runtime && !_windowLifetime.IsCancellationRequested)
            {
                await runtime.ErrorSink.ReportAsync(new ApplicationError("installation-native-pin", exception), CancellationToken.None);
            }
        }
    }

    private static bool ShouldSkipStartupDialogs()
    {
        foreach (string argument in Environment.GetCommandLineArgs())
        {
            if (string.Equals(argument, SkipStartupDialogsArgument, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Shows detected startup conflicts in a repairable dialog.</summary>
    private async Task ShowStartupConflictDialogAsync(IReadOnlyList<StartupConflictIssue> issues)
    {
        XamlRoot? xamlRoot = GetDialogXamlRoot();
        if (xamlRoot is null)
        {
            Runtime.LogStartupWarning("Startup.Log.ConflictDialogSkipped");
            return;
        }

        await StartupConflictDialogPresenter.ShowAsync(
            xamlRoot,
            issues,
            Runtime.GetString,
            Runtime.ErrorSink,
            _windowLifetime.Token);
    }

    /// <summary>Shows the startup health prompt when enabled by settings.</summary>
    private async Task ShowStartupPromptDialogAsync()
    {
        XamlRoot? xamlRoot = GetDialogXamlRoot();
        if (xamlRoot is null)
        {
            Runtime.LogStartupWarning("Startup.Log.PromptSkipped");
            return;
        }

        await Runtime.ShowStartupGuideAsync(xamlRoot, _windowLifetime.Token);
    }

    /// <summary>Returns the top-level XAML root so dialogs are centered in the whole app window.</summary>
    private XamlRoot? GetDialogXamlRoot()
    {
        _dialogXamlRoot = Content is FrameworkElement root && root.XamlRoot is not null
            ? root.XamlRoot
            : ContentFrame.XamlRoot;
        return _dialogXamlRoot;
    }

    /// <summary>Prompts when closing while proxy takeover is active.</summary>
    /// <param name="sender">App window. Not null.</param>
    /// <param name="args">Closing event arguments. Not null.</param>
    private async void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_applicationExitApproved)
        {
            return;
        }

        args.Cancel = true;
        if (!_runtimeReady)
        {
            if (!_exitRequested)
            {
                _exitRequested = _startupLifetimeRequests.TryRequest(
                    ApplicationLifetimeRequest.Exit("startup-shell"));
            }

            return;
        }

        if (_exitRequested || _closePrompt.ActiveDialog is not null || _windowLifetime.IsCancellationRequested
            || _runtime is not { } runtime || _appWindow != sender)
        {
            return;
        }

        CancellationToken cancellationToken = _windowLifetime.Token;
        try
        {
            CloseBehaviorMode closeBehavior = runtime.CloseBehavior;
            bool isTrayAvailable =
                closeBehavior is CloseBehaviorMode.MinimizeToTray && IsTrayAvailableForHide();
            WindowCloseDisposition closeDisposition =
                WindowCloseBehaviorPolicy.Resolve(closeBehavior, isTrayAvailable);
            if (closeDisposition is WindowCloseDisposition.HideToTray)
            {
                if (_windowPlacement is not null) { await _windowPlacement.CheckpointAsync(true, CancellationToken.None); }
                if (_appWindow != sender || cancellationToken.IsCancellationRequested || _applicationExitApproved
                    || _dataMaintenanceActive || _exitRequested || _windowPlacement?.IsStopping == true) { return; }
                sender.Hide();
                _hiddenToTray = true;
                return;
            }

            if (closeDisposition is WindowCloseDisposition.RequestSafeExit)
            {
                RequestApplicationExit("main-window");
                return;
            }

            if (GetDialogXamlRoot() is not { } owner) { return; }
            bool confirmed = await _closePrompt.ConfirmAsync(owner,
                runtime.IsProxyTakeoverActive, runtime.GetString, cancellationToken);
            if (confirmed && !_exitRequested && !_applicationExitApproved && _appWindow == sender
                && !cancellationToken.IsCancellationRequested)
            {
                RequestApplicationExit("main-window-confirmation");
            }
        }
        catch (Exception exception) when (ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            await ReportShellOperationFailureAsync(runtime.ErrorSink, "main-window-close", exception);
        }
    }

    private bool IsTrayAvailableForHide()
    {
        return SystemTrayAvailabilityPolicy.CanHideToTray(
            _taskbarCreatedMessage,
            () => _trayService?.TryEnsureAvailable() == true);
    }

    private void RecoverTrayAfterShellRestart()
    {
        if (_dataMaintenanceActive)
        {
            return;
        }

        _ = SystemTrayAvailabilityPolicy.TryRefreshAndPreserveReachability(
            () => _trayService?.TryEnsureAvailable() == true,
            _hiddenToTray,
            () => PrimaryWindowActivation.BringToFront(this));
    }

    private void RefreshTrayMenuPreservingReachability()
    {
        if (_dataMaintenanceActive)
        {
            return;
        }

        _ = SystemTrayAvailabilityPolicy.TryRefreshAndPreserveReachability(
            () => _trayService?.RefreshMenu() == true,
            _hiddenToTray,
            () => PrimaryWindowActivation.BringToFront(this));
    }

    private void OnTrayStateChanged(object? sender, EventArgs e)
    {
        if (Interlocked.Exchange(ref _trayRefreshQueued, 1) != 0)
        {
            return;
        }

        if (!DispatcherQueue.TryEnqueue(() =>
            {
                Interlocked.Exchange(ref _trayRefreshQueued, 0);
                if (!_windowLifetime.IsCancellationRequested)
                {
                    RefreshTrayMenuPreservingReachability();
                    if (_trayStatusProbeWake.CurrentCount == 0)
                    {
                        _trayStatusProbeWake.Release();
                    }
                }
            }))
        {
            Interlocked.Exchange(ref _trayRefreshQueued, 0);
        }
    }

    /// <summary>Applies a mode requested from the tray menu.</summary>
    private async void ApplyModeFromTray(ClashSharpMode mode)
    {
        MainWindowComposition.Runtime? runtime = _runtime;
        if (!_runtimeReady
            || _dataMaintenanceActive
            || runtime is null
            || _windowLifetime.IsCancellationRequested)
        {
            return;
        }

        CancellationToken cancellationToken = _windowLifetime.Token;
        try
        {
            if (mode == runtime.CurrentMode)
            {
                return;
            }

            if (await _trayCommandService.ApplyModeAsync(mode, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await NotifyAndTriggerModeAppliedAsync(
                    runtime.CurrentMode,
                    cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            RefreshTrayMenuPreservingReachability();
        }
        catch (Exception exception) when (
            ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            await ReportShellOperationFailureAsync(
                runtime.ErrorSink,
                "tray-apply-mode",
                exception);
        }
    }

    /// <summary>Sets transparent proxy preference from the tray menu.</summary>
    private async void SetTransparentProxyFromTray(bool isEnabled)
    {
        MainWindowComposition.Runtime? runtime = _runtime;
        if (!_runtimeReady
            || _dataMaintenanceActive
            || runtime is null
            || _windowLifetime.IsCancellationRequested)
        {
            return;
        }

        CancellationToken cancellationToken = _windowLifetime.Token;
        try
        {
            if (isEnabled == runtime.TransparentProxyEnabled)
            {
                return;
            }

            if (await _trayCommandService.SetTransparentProxyEnabledAsync(
                isEnabled,
                cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                await NotifyAndTriggerModeAppliedAsync(
                    runtime.CurrentMode,
                    cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            RefreshTrayMenuPreservingReachability();
        }
        catch (Exception exception) when (
            ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            await ReportShellOperationFailureAsync(
                runtime.ErrorSink,
                "tray-set-transparent-proxy",
                exception);
        }
    }

    private async Task NotifyAndTriggerModeAppliedAsync(
        ClashSharpMode mode,
        CancellationToken cancellationToken)
    {
        await _applicationActions.PublishProxyModeAppliedAsync(mode, cancellationToken);
    }

    private static async Task ReportShellOperationFailureAsync(
        IApplicationErrorSink errorSink,
        string operationName,
        Exception exception)
    {
        try
        {
            await errorSink.ReportAsync(
                new ApplicationError(operationName, exception),
                CancellationToken.None);
        }
        catch (Exception sinkException) when (
            !ExceptionGraphClassifier.IsProcessFatal(sinkException))
        {
            // This async-void shell boundary has no independent secondary diagnostic channel.
        }
    }

    /// <summary>Requests safe exit from the tray without showing the close confirmation prompt.</summary>
    private void RequestSafeExitFromTray()
    {
        RequestApplicationExit("system-tray");
    }

    private void RequestApplicationExit(string source)
    {
        if (_dataMaintenanceActive)
        {
            return;
        }

        Runtime.ViewModel.IsExitFailureVisible = false;
        _exitRequested = _applicationLifecycle.RequestExit(source);
    }

    /// <summary>Keeps the process-owned clearing operation visible and prevents new page or tray work.</summary>
    internal void BeginDataMaintenance(string title)
    {
        _dataMaintenanceActive = true;
        _exitRequested = true;
        NavView.IsEnabled = false;
        NavView.Visibility = Visibility.Collapsed;
        StartupStatusText.Text = title;
        StartupDiagnosticText.Visibility = Visibility.Collapsed;
        StartupProgressRing.Visibility = Visibility.Visible;
        StartupProgressRing.IsActive = true;
        StartupOverlay.Visibility = Visibility.Visible;
    }

    /// <summary>Stops the busy indicator while the final maintenance failure dialog is shown.</summary>
    internal void StopDataMaintenanceProgress()
    {
        StartupProgressRing.IsActive = false;
        StartupProgressRing.Visibility = Visibility.Collapsed;
    }

    /// <summary>Re-enables window and tray exit commands after outer shutdown could not prepare disposal.</summary>
    internal void NotifyExitRequestFailed()
    {
        _windowPlacement?.ResumeAfterShutdownFailure();
        if (_dataMaintenanceActive)
        {
            _dataMaintenanceActive = false;
            StartupOverlay.Visibility = Visibility.Collapsed;
            StartupProgressRing.IsActive = false;
            NavView.Visibility = Visibility.Visible;
            NavView.IsEnabled = _runtimeReady;
        }

        _exitRequested = false;
        RefreshTrayMenuPreservingReachability();
        if (_runtime is not null)
        {
            _runtime.ViewModel.IsExitFailureVisible = true;
        }
        PrimaryWindowActivation.BringToFront(this);
    }

    /// <summary>Allows the App-owned lifetime to close this window after host shutdown succeeds.</summary>
    internal void ApproveApplicationExit()
    {
        WindowDialogCoordinator.MarkWindowClosing(GetDialogXamlRoot());
        _applicationExitApproved = true;
    }

    private MainWindowComposition.Runtime Runtime =>
        _runtime ?? throw new InvalidOperationException("The main window runtime is not ready.");

    /// <summary>Custom window procedure that enforces minimum window size by handling WM_GETMINMAXINFO.</summary>
    /// <param name="hWnd">Native window handle.</param>
    /// <param name="uMsg">Win32 message identifier.</param>
    /// <param name="wParam">Message-specific parameter.</param>
    /// <param name="lParam">Message-specific parameter; points to <see cref="MINMAXINFO"/> for WM_GETMINMAXINFO.</param>
    /// <returns>The result of message processing.</returns>
    private nint WindowProc(nint hWnd, uint uMsg, nint wParam, nint lParam)
    {
        try
        {
            if (_taskbarCreatedMessage != 0 && uMsg == _taskbarCreatedMessage)
            {
                RecoverTrayAfterShellRestart();
            }

            if (!_dataMaintenanceActive && !_windowLifetime.IsCancellationRequested
                && _trayService?.TryHandleWindowMessage(uMsg, wParam, lParam) == true)
            {
                return 0;
            }

            // A nonzero wParam means the session is ending; the process is terminated after this returns.
            if (uMsg == WmEndsession && wParam != 0)
            {
                if (_runtime is not null) { _runtime.RestoreProxyForEndingSession(); }
                else { _composition.RestoreStartupProxyForEndingSession(); }
            }

            // Wake overdue schedulers and refresh live tray status immediately after Windows resumes from sleep.
            if (uMsg == WmPowerbroadcast
                && (wParam == PbtApmresumeautomatic || wParam == PbtApmresumesuspend)
                && !_dataMaintenanceActive && !_windowLifetime.IsCancellationRequested)
            {
                _runtime?.NotifySystemResumeOrNetworkChange(bypassDebounce: true);
            }

            if (uMsg == WmGetminmaxinfo)
            {
                uint dpi = GetDpiForWindow(hWnd);
                if (dpi == 0) { dpi = 96; }
                MINMAXINFO info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
                int width = (MinWindowWidth * (int)dpi + 48) / 96;
                int height = (MinWindowHeight * (int)dpi + 48) / 96;
                (int Width, int Height) minimum = _windowPlacementView?.ConstrainMinimumSize(width, height) ?? (width, height);
                info.ptMinTrackSize.x = minimum.Width;
                info.ptMinTrackSize.y = minimum.Height;
                Marshal.StructureToPtr(info, lParam, true);
            }
        }
        catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
        {
            // Win32 must never receive a managed callback exception. Do not reenter the UI
            // or the log repository while a modal menu or shutdown is unwinding.
            Debug.WriteLine($"Clash# window message {uMsg} failed ({failure.GetType().Name}).");
        }

        nint previousWindowProcedure = _nativeCapabilities.PreviousWindowProcedure;
        return previousWindowProcedure != 0
            ? CallWindowProc(previousWindowProcedure, hWnd, uMsg, wParam, lParam)
            : DefWindowProc(hWnd, uMsg, wParam, lParam);
    }

    /// <summary>Keeps the newest entries once the back stack is twice its bound, so trimming stays rare.</summary>
    private void TrimNavigationHistory()
    {
        if (_navigationHistory.Count <= MaximumNavigationHistory * 2)
        {
            return;
        }

        ShellNavigationEntry[] newestFirst = [.. _navigationHistory.Take(MaximumNavigationHistory)];
        _navigationHistory.Clear();
        for (int index = newestFirst.Length - 1; index >= 0; index--)
        {
            _navigationHistory.Push(newestFirst[index]);
        }
    }

    private readonly record struct ShellNavigationEntry(
        ShellRoute Route,
        string? Parameter);

    #region Win32 Interop Declarations

    /// <summary>Delegate matching the Win32 WNDPROC signature for window procedure subclassing.</summary>
    private delegate nint WndProcDelegate(nint hWnd, uint msg, nint wParam, nint lParam);

    /// <summary>Represents a point on screen in pixel coordinates.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        /// <summary>Horizontal coordinate.</summary>
        public int x;

        /// <summary>Vertical coordinate.</summary>
        public int y;
    }

    /// <summary>Contains minimum/maximum sizing and position information for a window.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        /// <summary>Reserved; do not use.</summary>
        public POINT ptReserved;

        /// <summary>Maximum width and height of the window when maximized.</summary>
        public POINT ptMaxSize;

        /// <summary>Position of the top-left corner when maximized.</summary>
        public POINT ptMaxPosition;

        /// <summary>Minimum tracking width and height of the window.</summary>
        public POINT ptMinTrackSize;

        /// <summary>Maximum tracking width and height of the window.</summary>
        public POINT ptMaxTrackSize;
    }

    /// <summary>Sets a window attribute identified by <paramref name="nIndex"/>, dispatching to the correct 32/64-bit API.</summary>
    /// <param name="hWnd">Target window handle.</param>
    /// <param name="nIndex">Attribute index (e.g. GWLP_WNDPROC).</param>
    /// <param name="dwNewLong">New attribute value.</param>
    /// <returns>The previous attribute value.</returns>
    private static nint SetWindowLong(nint hWnd, int nIndex, nint dwNewLong)
    {
        if (nint.Size == 8)
        {
            return SetWindowLongPtr64(hWnd, nIndex, dwNewLong);
        }

        return new nint(SetWindowLong32(hWnd, nIndex, (int)dwNewLong));
    }

    /// <summary>32-bit SetWindowLong entry point.</summary>
    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int SetWindowLong32(nint hWnd, int nIndex, int dwNewLong);

    /// <summary>64-bit SetWindowLongPtr entry point.</summary>
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint SetWindowLongPtr64(nint hWnd, int nIndex, nint dwNewLong);

    /// <summary>Passes a message to the specified previous window procedure.</summary>
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint CallWindowProc(nint lpPrevWndFunc, nint hWnd, uint msg, nint wParam, nint lParam);

    /// <summary>Provides safe default processing when a previous window procedure is unavailable.</summary>
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern nint DefWindowProc(nint hWnd, uint msg, nint wParam, nint lParam);

    /// <summary>Registers the Explorer taskbar-recreation message for this process.</summary>
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint RegisterWindowMessage(string lpString);

    /// <summary>Retrieves the DPI for the specified window.</summary>
    [DllImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern uint GetDpiForWindow(nint hwnd);

    #endregion
}
