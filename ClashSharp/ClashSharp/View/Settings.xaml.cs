using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.Presentation.Adapters;
using ClashSharp.Presentation.Composition;
using ClashSharp.Presentation.Dialogs;
using ClashSharp.Presentation.Layout;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.Settings;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace ClashSharp.View;

/// <summary>Page for application-wide settings such as language, Windows proxy behavior, and core configuration.</summary>
/// <remarks>
/// Invariants: Loaded controls mirror the injected settings view model after construction.
/// Thread safety: Must be accessed from the UI thread only.
/// Side effects: Persists settings when user-facing controls change.
/// </remarks>
public sealed partial class Settings : Page, ILocalizedPresentation
{
    /// <summary>Owns settings state transitions and persistence.</summary>
    private readonly SettingsViewModel _viewModel;
    private readonly SettingsRecoveryViewModel _recovery;
    private readonly McpSettingsViewModel _mcp;
    private readonly Func<string, string> _getString;
    private readonly Action<bool> _setRestartPending;
    private readonly SettingsPreferenceEditors _preferenceEditors;
    private readonly SettingsNetworkRepairPresenter _networkRepair;
    private readonly McpConfigurationPresenter _configurationDialog;
    private readonly IApplicationErrorSink _errorSink;
    private readonly IStartupGuidePresenter _startupGuide;
    private readonly DataPackageDialogPresenter _dataPackages;
    private readonly PageOperationSession _pageOperations;
    private readonly PageOperationSession _connectionTestOperations;
    private ConnectionTestDisplay? _connectionTestDisplay;
    private readonly Func<Action, IDisposable> _subscribeToRuntimeSettingsChanges;
    private IDisposable? _runtimeSettingsSubscription;

    /// <summary>True while initial settings are being bound to controls.</summary>
    private bool _isLoadingSettings = true;

    private bool _isLoaded;
    private int _visit;
    private bool _isViewModelSubscribed;

    internal Settings(SettingsPageDependencies dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        _viewModel = dependencies.ViewModel
            ?? throw new ArgumentException("A settings view model is required.", nameof(dependencies));
        _recovery = dependencies.Recovery ?? throw new ArgumentException("Settings recovery state is required.", nameof(dependencies));
        _mcp = dependencies.Mcp ?? throw new ArgumentException("MCP management state is required.", nameof(dependencies));
        _getString = dependencies.GetString
            ?? throw new ArgumentException("A localization function is required.", nameof(dependencies));
        _setRestartPending = dependencies.SetRestartPending
            ?? throw new ArgumentException("A restart-state publisher is required.", nameof(dependencies));
        _preferenceEditors = dependencies.PreferenceEditors
            ?? throw new ArgumentException("The preference editors are required.", nameof(dependencies));
        _networkRepair = dependencies.NetworkRepair
            ?? throw new ArgumentException("A network repair presenter is required.", nameof(dependencies));
        _configurationDialog = dependencies.ConfigurationDialog
            ?? throw new ArgumentException("An MCP configuration presenter is required.", nameof(dependencies));
        _errorSink = dependencies.ErrorSink
            ?? throw new ArgumentException("An application error sink is required.", nameof(dependencies));
        _startupGuide = dependencies.StartupGuide
            ?? throw new ArgumentException("A startup-guide presenter is required.", nameof(dependencies));
        _dataPackages = dependencies.DataPackages
            ?? throw new ArgumentException("A data-package presenter is required.", nameof(dependencies));
        _pageOperations = new PageOperationSession(_errorSink, "settings-page-operation");
        _connectionTestOperations = new PageOperationSession(_errorSink, "settings-connection-test");
        _subscribeToRuntimeSettingsChanges = dependencies.SubscribeToRuntimeSettingsChanges
            ?? throw new ArgumentException("A runtime settings subscription is required.", nameof(dependencies));
        InitializeComponent();
        ApplicationRecoveryPanel.DataContext = _recovery;
        McpPanel.DataContext = _mcp;
        McpFeedbackHost.DataContext = _mcp;
        _recovery.Refresh();
        // Bind persisted choices on the first frame, before the asynchronous page queue runs.
        _viewModel.Load();
        DataContext = _viewModel;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>Loads persisted settings into visible controls.</summary>
    private void LoadSettings()
    {
        _viewModel.Load();
        _recovery.Refresh();
        RefreshPreferenceControls();
        UpdateRestartRequiredState();
    }

    /// <summary>Updates shell restart-required state when settings requiring restart change.</summary>
    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsViewModel.HasRestartRequiredSettings))
        {
            UpdateRestartRequiredState();
        }
    }

    /// <summary>Publishes the current restart-required settings state to the shell.</summary>
    private void UpdateRestartRequiredState()
    {
        _setRestartPending(_viewModel.HasRestartRequiredSettings);
    }

    /// <summary>Restores page-scoped subscriptions and cancellation after navigation back to this instance.</summary>
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isLoaded)
        {
            return;
        }

        _isLoaded = true;
        int visit = ++_visit;
        await Task.WhenAll(_pageOperations.DrainAsync(), _connectionTestOperations.DrainAsync());
        if (!_isLoaded || visit != _visit)
        {
            return;
        }
        ConnectionTestButton.IsEnabled = true;
        EditConnectionTestUrlsButton.IsEnabled = true;
        ConnectionTestBusyPanel.Visibility = Visibility.Collapsed;

        await RunPageOperationAsync(async token =>
        {
            SubscribeToViewModel();
            var dispatcher = DispatcherQueue;
            _runtimeSettingsSubscription = _subscribeToRuntimeSettingsChanges(
                () => dispatcher.TryEnqueue(() => RefreshRuntimeSettings(visit)));
            CheckStartupConflictsButton.IsEnabled = true;
            _isLoadingSettings = true;
            try
            {
                LoadSettings();
            }
            finally
            {
                _isLoadingSettings = false;
            }

            await _viewModel.RefreshMihomoServiceStatusCommand.ExecuteObservedAsync(null, token);
            await _viewModel.RefreshStartupRestoreFallbackStatusAsync(token);
            await _mcp.RefreshAsync(token);
        });
    }

    /// <summary>Stops page work and view-model notifications while the page is outside the visual tree.</summary>
    private async void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _runtimeSettingsSubscription?.Dispose();
        _runtimeSettingsSubscription = null;
        if (_isViewModelSubscribed)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.ApplyLaunchAtStartupCommand.PropertyChanged -= OnRuntimeCommandPropertyChanged;
            _viewModel.ApplyNetworkSettingsCommand.PropertyChanged -= OnRuntimeCommandPropertyChanged;
            _viewModel.RestartConnectionSamplingCommand.PropertyChanged -= OnRuntimeCommandPropertyChanged;
            _isViewModelSubscribed = false;
        }

        _isLoaded = false;
        _visit++;
        _pageOperations.Cancel();
        _connectionTestOperations.Cancel();
        await Task.WhenAll(_pageOperations.DrainAsync(), _connectionTestOperations.DrainAsync());
    }

    /// <summary>Refreshes visible text immediately under the input guard, including behind an open modal editor.</summary>
    public void RefreshLocalization()
    {
        RefreshRuntimeSettings(_visit, projectCommitted: false);
        _connectionTestDisplay?.RefreshLocalization();
    }

    private async void RefreshRuntimeSettings(int visit, bool projectCommitted = true)
    {
        if (!_isLoaded || visit != _visit)
        {
            return;
        }

        try { RefreshRuntimePresentation(projectCommitted); }
        catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
        {
            await RunPageOperationAsync(token => _errorSink.ReportAsync(
                new ApplicationError("settings-runtime-presentation", failure), token));
            return;
        }

        // Language changes can arrive before a replacement commits. Refreshing the existing
        // labels must not query that generation or queue another page operation.
        if (!projectCommitted) { return; }
        await RunPageOperationAsync(async token =>
        {
            _recovery.Refresh();
            await _mcp.RefreshObservedAsync(token);
        });
    }

    private void RefreshRuntimePresentation(bool projectCommitted)
    {
        bool wasLoadingSettings = _isLoadingSettings;
        _isLoadingSettings = true;
        try
        {
            // Projection preserves in-flight choices. Text and selector binding notifications must
            // not wait for a modal operation, or be submitted as new user edits.
            // A language notification can occur inside the appearance transaction. Only the
            // separately dispatched committed-state notification reads authoritative choices.
            if (projectCommitted) { _viewModel.RefreshCommittedRuntimeSettings(); }
            _viewModel.RefreshLocalization();
            RefreshPreferenceControls();
            _recovery.RefreshLocalization();
            _mcp.RefreshLocalization();
        }
        finally { _isLoadingSettings = wasLoadingSettings; }
    }

    private void SubscribeToViewModel()
    {
        if (_isViewModelSubscribed)
        {
            return;
        }

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.ApplyLaunchAtStartupCommand.PropertyChanged += OnRuntimeCommandPropertyChanged;
        _viewModel.ApplyNetworkSettingsCommand.PropertyChanged += OnRuntimeCommandPropertyChanged;
        _viewModel.RestartConnectionSamplingCommand.PropertyChanged += OnRuntimeCommandPropertyChanged;
        _isViewModelSubscribed = true;
    }

    private void OnRuntimeCommandPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AsyncRelayCommand.IsRunning)
            && sender is AsyncRelayCommand { IsRunning: false })
        {
            // A background commit may have arrived while this page's request was still running.
            RefreshRuntimeSettings(_visit);
        }
    }

    private async void PreferenceToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_isLoadingSettings || !_isLoaded || !_viewModel.IsPreferenceInputEnabled || sender is not ToggleSwitch toggle) { return; }
        (SettingKey Key, bool Current) setting = toggle.Name switch
        {
            "StartupConflictCheckToggle" => (SettingsRegistry.Keys.StartupConflictCheckEnabled, _viewModel.StartupConflictCheckEnabled),
            "ShowStartupGuideToggle" => (SettingsRegistry.Keys.ShowStartupGuideOnStartup, _viewModel.ShowStartupGuideOnStartup),
            "CheckStaleProxyToggle" => (SettingsRegistry.Keys.CheckStaleProxyOnStartup, _viewModel.CheckStaleProxyOnStartup),
            "RestoreProxyOnExitToggle" => (SettingsRegistry.Keys.RestoreProxyOnExit, _viewModel.RestoreProxyOnExit),
            "NotificationEnabledToggle" => (SettingsRegistry.Keys.NotificationEnabled, _viewModel.NotificationEnabled),
            "TrayUseMonochromeInactiveIconToggle" => (SettingsRegistry.Keys.TrayUseMonochromeInactiveIcon, _viewModel.TrayUseMonochromeInactiveIcon),
            "MainlandChinaUrlBlockingToggle" => (SettingsRegistry.Keys.MainlandChinaUrlBlockingEnabled, _viewModel.MainlandChinaUrlBlockingEnabled),
            "TriggersEnabledToggle" => (SettingsRegistry.Keys.TriggersEnabled, _viewModel.TriggersEnabled),
            "TriggerNotificationsEnabledToggle" => (SettingsRegistry.Keys.TriggerNotificationsEnabled, _viewModel.TriggerNotificationsEnabled),
            _ => throw new InvalidOperationException("The preference toggle is not mapped."),
        };
        bool requested = toggle.IsOn;
        if (requested == setting.Current) { return; }
        await ApplyPagePreferenceAsync(token => _viewModel.ApplyPreferenceAsync(setting.Key, requested, token));
    }

    private async void PreferenceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingSettings || !_isLoaded || !_viewModel.IsPreferenceInputEnabled || sender is not ComboBox combo) { return; }
        int index = combo.SelectedIndex;
        Func<CancellationToken, Task>? apply = combo.Name switch
        {
            "LanguageBox" when index != _viewModel.DisplayLanguageIndex && (index == 0 || index > 0 && Enum.IsDefined((AppLanguage)(index - 1))) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.DisplayLanguage, index == 0 ? AppLanguage.AutoDetect : (AppLanguage)(index - 1), token),
            "AppThemeModeBox" when index != _viewModel.AppThemeModeIndex && Enum.IsDefined((AppThemeMode)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.AppThemeMode, (AppThemeMode)index, token),
            "DataUnitStyleBox" when index != _viewModel.DataUnitStyleIndex && Enum.IsDefined((DataUnitStyle)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.DataUnitStyle, (DataUnitStyle)index, token),
            "RateUnitBox" when index != _viewModel.RateUnitIndex && Enum.IsDefined((RateUnit)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.RateUnit, (RateUnit)index, token),
            "ClockFormatBox" when index != _viewModel.ClockFormatIndex && Enum.IsDefined((ClockFormat)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.ClockFormat, (ClockFormat)index, token),
            "AppAccentColorModeBox" when index != _viewModel.AppAccentColorModeIndex && Enum.IsDefined((AppAccentColorMode)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.AppAccentColorMode, (AppAccentColorMode)index, token),
            "CloseBehaviorModeBox" when index != _viewModel.CloseBehaviorModeIndex && Enum.IsDefined((CloseBehaviorMode)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.CloseBehaviorMode, (CloseBehaviorMode)index, token),
            "StartupBehaviorModeBox" when index != _viewModel.StartupBehaviorModeIndex && Enum.IsDefined((StartupBehaviorMode)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.StartupBehaviorMode, (StartupBehaviorMode)index, token),
            "NotificationLevelBox" when index != _viewModel.NotificationLevelIndex && Enum.IsDefined((NotificationLevel)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.NotificationLevel, (NotificationLevel)index, token),
            "MainlandChinaFeatureModeBox" when index != _viewModel.MainlandChinaFeatureModeIndex && Enum.IsDefined((MainlandChinaFeatureMode)index) =>
                token => _viewModel.ApplyPreferenceAsync(SettingsRegistry.Keys.MainlandChinaFeatureMode, (MainlandChinaFeatureMode)index, token),
            _ => null,
        };
        if (apply is not null)
        {
            await ApplyPagePreferenceAsync(apply);
        }
    }

    private Task ApplyPagePreferenceAsync(Func<CancellationToken, Task> apply)
    {
        int visit = _visit;
        return RunPageOperationAsync(async token =>
        {
            try { await apply(token); }
            finally
            {
                if (_isLoaded && visit == _visit) { RefreshPreferenceControls(); }
            }
        });
    }

    private void RefreshPreferenceControls()
    {
        // Rebind only these choices. Loading the whole page would reset its restart baseline
        // and overwrite unrelated staged network or sampling requests.
        bool wasLoadingSettings = _isLoadingSettings;
        _isLoadingSettings = true;
        try
        {
            RebindPreference(StartupConflictCheckToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.StartupConflictCheckEnabled));
            RebindPreference(ShowStartupGuideToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.ShowStartupGuideOnStartup));
            RebindPreference(CheckStaleProxyToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.CheckStaleProxyOnStartup));
            RebindPreference(RestoreProxyOnExitToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.RestoreProxyOnExit));
            RebindPreference(NotificationEnabledToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.NotificationEnabled));
            RebindPreference(TrayUseMonochromeInactiveIconToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.TrayUseMonochromeInactiveIcon));
            RebindPreference(MainlandChinaUrlBlockingToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.MainlandChinaUrlBlockingEnabled));
            RebindPreference(TriggersEnabledToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.TriggersEnabled));
            RebindPreference(TriggerNotificationsEnabledToggle, ToggleSwitch.IsOnProperty, nameof(SettingsViewModel.TriggerNotificationsEnabled));
            RebindPreference(LanguageBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.DisplayLanguageIndex));
            RebindPreference(AppThemeModeBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.AppThemeModeIndex));
            RebindPreference(DataUnitStyleBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.DataUnitStyleIndex));
            RebindPreference(RateUnitBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.RateUnitIndex));
            RebindPreference(ClockFormatBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.ClockFormatIndex));
            RebindPreference(AppAccentColorModeBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.AppAccentColorModeIndex));
            RebindPreference(CloseBehaviorModeBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.CloseBehaviorModeIndex));
            RebindPreference(StartupBehaviorModeBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.StartupBehaviorModeIndex));
            RebindPreference(NotificationLevelBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.NotificationLevelIndex));
            RebindPreference(MainlandChinaFeatureModeBox, ComboBox.SelectedIndexProperty, nameof(SettingsViewModel.MainlandChinaFeatureModeIndex));
        }
        finally { _isLoadingSettings = wasLoadingSettings; }
    }

    private static void RebindPreference(FrameworkElement control, DependencyProperty property, string sourceProperty)
    {
        control.ClearValue(property);
        control.SetBinding(property, new Binding
        {
            Path = new PropertyPath(sourceProperty),
            Mode = BindingMode.OneWay,
        });
    }

    /// <summary>Returns the window-level XAML root so dialogs center in the visible window.</summary>
    /// <returns>Window root when available; otherwise the page root.</returns>
    private XamlRoot GetDialogXamlRoot()
    {
        return App.MainWindow?.Content is FrameworkElement root && root.XamlRoot is not null
            ? root.XamlRoot
            : XamlRoot;
    }

    /// <summary>Runs a connection test against the configured test URL.</summary>
    private async void ConnectionTestButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isLoaded || _viewModel.IsConnectionTestRunning || !ConnectionTestButton.IsEnabled) { return; }
        int visit = _visit;
        ConnectionTestButton.IsEnabled = false;
        EditConnectionTestUrlsButton.IsEnabled = false;
        await _connectionTestOperations.RunAsync(async cancellationToken =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ConnectionTestFeedback.Visibility = Visibility.Visible;
                ConnectionTestBusyPanel.Visibility = Visibility.Visible;
                ConnectionTestResults.Children.Clear();
                _connectionTestDisplay = null;
                ConnectionTestReport report = await _viewModel.RunConnectionTestAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (!_isLoaded || visit != _visit) { return; }
                _connectionTestDisplay = new(report, _getString);
                ConnectionTestResults.Children.Add(ConnectionTestResultsPanel.Build(_connectionTestDisplay, _viewModel));
            }
            finally
            {
                if (_isLoaded && visit == _visit)
                {
                    ConnectionTestBusyPanel.Visibility = Visibility.Collapsed;
                    ConnectionTestButton.IsEnabled = true;
                    EditConnectionTestUrlsButton.IsEnabled = true;
                }
            }
        });
    }

    /// <summary>Opens the Windows-native network repair dialog.</summary>
    /// <param name="sender">Clicked button. Not null.</param>
    /// <param name="e">Routed event arguments. Not null.</param>
    private async void OpenNetworkRepairButton_Click(object sender, RoutedEventArgs e) =>
        await RunPageOperationAsync(token => _networkRepair.ShowAsync(GetDialogXamlRoot(), token));

    /// <summary>Opens the application accent color picker and persists the selected color.</summary>
    /// <param name="sender">Clicked color swatch button. Not null.</param>
    /// <param name="e">Routed event arguments. Not null.</param>
    private async void AppAccentColorSwatchButton_Click(object sender, RoutedEventArgs e) =>
        await RunPageOperationAsync(token => _preferenceEditors.EditAccentAsync(GetDialogXamlRoot(), token));

    /// <summary>Opens the connection-test URL editor dialog.</summary>
    private async void EditConnectionTestUrlsButton_Click(object sender, RoutedEventArgs e) =>
        await RunPageOperationAsync(token =>
        {
            SettingsConnectionTestUrlEditor editor = new(GetDialogXamlRoot(), _getString,
                _viewModel.ConnectionTestProxyUrl1, _viewModel.ConnectionTestProxyUrl2, _viewModel.ConnectionTestDirectUrl);
            return editor.ShowAsync(_viewModel.ApplyConnectionTestUrlsAsync, token);
        });

    private async void ResetBasicSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(token => _viewModel.ResetPreferenceGroupAsync(SettingsResetScope.Basic, token));
    }

    private async void ResetUnitsSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(token => _viewModel.ResetPreferenceGroupAsync(SettingsResetScope.Units, token));
    }

    private async void ResetStartupSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(_viewModel.ResetStartupSettingsToDefaultsAsync);
    }

    private async void ResetNotificationSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(token => _viewModel.ResetPreferenceGroupAsync(SettingsResetScope.Notifications, token));
    }

    private async void ResetTriggerSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(token => _viewModel.ResetPreferenceGroupAsync(SettingsResetScope.Triggers, token));
    }

    private async void ResetTraySettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(token => _viewModel.ResetPreferenceGroupAsync(SettingsResetScope.Tray, token));
    }

    private async void ResetTransparentProxySettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(_viewModel.ResetTransparentProxySettingsToDefaultsAsync, includeServiceDeploymentNote: true);
    }

    private async void ResetProxySettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(_viewModel.ResetProxySettingsToDefaultsAsync, includeServiceDeploymentNote: true);
    }

    private async void ResetWindowsNativeSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(token => _viewModel.ResetPreferenceGroupAsync(SettingsResetScope.WindowsNative, token), includeServiceDeploymentNote: true);
    }

    private async void ResetMainlandChinaSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await ResetSettingsGroupAsync(token => _viewModel.ResetPreferenceGroupAsync(SettingsResetScope.MainlandChina, token));
    }

    /// <summary>Owns an asynchronous group reset until its activation or compensation has drained.</summary>
    private Task ResetSettingsGroupAsync(
        Func<CancellationToken, Task> resetAction,
        bool includeServiceDeploymentNote = false)
    {
        return RunPageOperationAsync(token => ResetSettingsGroupCoreAsync(resetAction, includeServiceDeploymentNote, token));
    }

    private async Task ResetSettingsGroupCoreAsync(Func<CancellationToken, Task> resetAction, bool includeServiceDeploymentNote, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resetAction);
        ThemedContentDialog dialog = SettingsConfirmationDialog.ForGroup(GetDialogXamlRoot(), _viewModel, _getString, includeServiceDeploymentNote);
        if (await dialog.ShowManagedAsync(cancellationToken) is ContentDialogResult.Primary)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await resetAction(cancellationToken);
            RefreshPreferenceControls();
        }
    }

    /// <summary>Opens the searchable tray feature selector.</summary>
    private async void EditTrayVisibleFeaturesButton_Click(object sender, RoutedEventArgs e) =>
        await RunPageOperationAsync(token => _preferenceEditors.EditTrayAsync(GetDialogXamlRoot(), token));

    /// <summary>Runs startup conflict detection immediately and shows the shared result dialog.</summary>
    /// <param name="sender">Clicked button. Not null.</param>
    /// <param name="e">Routed event arguments. Not null.</param>
    private async void CheckStartupConflictsButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(async cancellationToken =>
        {
            IReadOnlyList<StartupConflictIssue> issues = await _viewModel.CheckStartupConflictsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            await StartupConflictDialogPresenter.ShowAsync(
                GetDialogXamlRoot(), issues, _getString, _errorSink, cancellationToken);
        });
    }

    /// <summary>Shows the startup prompt immediately.</summary>
    private async void ShowStartupPromptButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(async cancellationToken =>
        {
            await _startupGuide.ShowAsync(GetDialogXamlRoot(), cancellationToken);
        });
    }

    /// <summary>Registers the startup restore fallback helper.</summary>
    private async void RegisterStartupRestoreFallbackButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(_viewModel.RegisterStartupRestoreFallbackAsync);
    }

    /// <summary>Refreshes startup restore fallback registration status.</summary>
    private async void DetectStartupRestoreFallbackButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(_viewModel.DetectStartupRestoreFallbackAsync);
    }

    /// <summary>Removes the startup restore fallback registration.</summary>
    private async void RemoveStartupRestoreFallbackRegistrationButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(_viewModel.RemoveStartupRestoreFallbackRegistrationAsync);
    }

    /// <summary>Exports settings through the shared, page-owned backup workflow.</summary>
    private async void ExportDataPackageButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(token => _dataPackages.ExportAsync(GetDialogXamlRoot(), token));
    }

    /// <summary>Imports settings through the shared transaction and reloads only after successful completion.</summary>
    private async void ImportDataPackageButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(async token =>
        {
            await _dataPackages.ImportAsync(GetDialogXamlRoot(), async (result, refreshToken) =>
            {
                refreshToken.ThrowIfCancellationRequested();
                bool wasLoadingSettings = _isLoadingSettings;
                _isLoadingSettings = true;
                try
                {
                    _viewModel.ReloadAfterDataImport(result);
                    RefreshPreferenceControls();
                }
                finally { _isLoadingSettings = wasLoadingSettings; }
                await _viewModel.RefreshStartupRestoreFallbackStatusAsync(refreshToken);
            }, token);
        });
    }

    private Task RunPageOperationAsync(Func<CancellationToken, Task> operation)
    {
        return !_isLoaded
            ? Task.CompletedTask
            : _pageOperations.RunAsync(async token =>
            {
                Control? focusedControl = GetPageFocusedControl();
                FocusState focusState = focusedControl?.FocusState ?? FocusState.Programmatic;
                IsEnabled = false;
                try
                {
                    await operation(token);
                }
                finally
                {
                    IsEnabled = true;
                    if (_isLoaded && !token.IsCancellationRequested
                        && focusedControl is { IsEnabled: true, Visibility: Visibility.Visible }
                        && focusedControl.XamlRoot == XamlRoot)
                    {
                        focusedControl.Focus(focusState);
                    }
                }
            });
    }

    private Control? GetPageFocusedControl()
    {
        Control? focusedControl = XamlRoot is null ? null : FocusManager.GetFocusedElement(XamlRoot) as Control;
        for (DependencyObject? element = focusedControl; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (ReferenceEquals(element, this))
            {
                return focusedControl;
            }
        }

        return null;
    }

    /// <summary>Retries the failed settings applications still identified by the page.</summary>
    private async void RetryApplication_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SettingsApplicationIssue issue })
        {
            await RunPageOperationAsync(token => _recovery.RetryAsync(issue, token));
        }
    }

    /// <summary>Retries the failed settings applications still identified by the page.</summary>
    private async void RetryRuntimeSettingsReset_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(_viewModel.RetryRuntimeSettingsResetAsync);
    }

    /// <summary>Confirms the effect of restoring all settings before changing them.</summary>
    private async void ResetAllSettingsButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(async cancellationToken =>
        {
            ThemedContentDialog dialog = SettingsConfirmationDialog.ForResetAll(GetDialogXamlRoot(), _getString);
            if (await dialog.ShowManagedAsync(cancellationToken) != ContentDialogResult.Primary)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            await _viewModel.ResetAllSettingsAsync(cancellationToken);
            RefreshPreferenceControls();
        });
    }

    /// <summary>Confirms permanent data removal and the ensuing application restart.</summary>
    private async void ClearAllDataButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(async cancellationToken =>
        {
            ThemedContentDialog dialog = SettingsConfirmationDialog.ForClearData(GetDialogXamlRoot(), _getString);
            if (await dialog.ShowManagedAsync(cancellationToken) != ContentDialogResult.Primary)
            {
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            await _viewModel.ClearAllDataAsync(cancellationToken);
        });
    }

    private async void McpApply_Click(object sender, RoutedEventArgs args) => await RunPageOperationAsync(_mcp.ApplyAsync);
    private async void McpRefresh_Click(object sender, RoutedEventArgs args) => await RunPageOperationAsync(_mcp.RefreshStatusAsync);
    private async void McpRotate_Click(object sender, RoutedEventArgs args) => await RunPageOperationAsync(_mcp.RotateAsync);
    private async void McpReset_Click(object sender, RoutedEventArgs args) => await RunPageOperationAsync(_mcp.ResetAsync);
    private async void McpCopy_Click(object sender, RoutedEventArgs args) => await RunPageOperationAsync(token =>
        _mcp.CopyAsync((configuration, cancellationToken) =>
            McpClientClipboard.TryCopyAsync(configuration, DispatcherQueue, cancellationToken), token));
    private async void McpShow_Click(object sender, RoutedEventArgs args) => await RunPageOperationAsync(token =>
        _mcp.ShowConfigurationAsync((configuration, lifetime) => _configurationDialog.ShowAsync(GetDialogXamlRoot(), configuration, lifetime), token));
}
