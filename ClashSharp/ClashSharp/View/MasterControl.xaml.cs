using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Components;
using ClashSharp.Presentation.Composition;
using ClashSharp.Presentation.Dialogs;
using ClashSharp.Presentation.Layout;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.ViewModel;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace ClashSharp.View;

/// <summary>Page for the master control panel displaying proxy status overview and primary takeover state actions.</summary>
/// <remarks>
/// Invariants: The page has a non-null <see cref="MasterControlViewModel"/> after construction.
/// Thread safety: Must be accessed from the UI thread only.
/// Side effects: Starts page-scoped loading and forwards commands to injected application services.
/// </remarks>
public sealed partial class MasterControl : Page
{
    /// <summary>Bindable view model for this page.</summary>
    private readonly MasterControlViewModel _viewModel;
    private readonly Windows.UI.ViewManagement.UISettings _uiSettings = new();
    private readonly Func<string, string> _getString;
    private readonly MasterControlTileActionSession _tileActions;
    private readonly MasterInfoTileEditorPresenter _tileEditor;
    private readonly MasterInfoTilePointerReorder _tileReorder;
    private readonly DataPackageDialogPresenter _dataPackages;
    private readonly IStartupGuidePresenter _startupGuide;
    private readonly Func<XamlRoot, CancellationToken, Task> _showStartupConflicts;
    private readonly MasterHeroStatusEditorPresenter _heroEditor;
    private readonly MasterControlDiagnosticsPresenter _diagnostics;

    /// <summary>Owns cancellable work for the current visit to this page.</summary>
    private CancellationTokenSource? _pageLifetime;

    /// <summary>Tracks the latest load so unload and a later reload can observe its completion.</summary>
    private Task _loadTask = Task.CompletedTask;

    private readonly PageLoadSession _refreshSession;
    private readonly PageLoadSession _loadSession;
    private readonly PageDataChangeSession _dataChanges;
    private readonly Func<Guid?> _getDataGenerationId;
    private Guid? _dataGenerationId;
    private bool _hasDataGeneration;
    private bool _dataReady;

    private double _heroStatusItemWidth = MasterControlTileSizingPolicy.PreferredHeroStatusItemWidth;
    private double _infoTileItemWidth = MasterControlTileSizingPolicy.PreferredInfoTileWidth;

    internal MasterControl(MasterControlPageDependencies dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        _viewModel = dependencies.ViewModel
            ?? throw new ArgumentException("A master-control view model is required.", nameof(dependencies));
        _getString = dependencies.GetString
            ?? throw new ArgumentException("A localization function is required.", nameof(dependencies));
        IApplicationErrorSink errorSink = dependencies.ErrorSink
            ?? throw new ArgumentException("An application error sink is required.", nameof(dependencies));
        _refreshSession = new PageLoadSession(errorSink, "master-live-refresh");
        _tileActions = dependencies.TileActions
            ?? throw new ArgumentException("A tile action session is required.", nameof(dependencies));
        _loadSession = new(errorSink, "master-data-load");
        _getDataGenerationId = dependencies.GetDataGenerationId
            ?? throw new ArgumentException("A data identity reader is required.", nameof(dependencies));
        _dataChanges = new(dependencies.SubscribeToDataChanges, action => DispatcherQueue.TryEnqueue(() => action()),
            [_loadSession.Cancel, _tileActions.Cancel], ReloadChangedDataAsync, errorSink, "master-data-change");
        _dataPackages = dependencies.DataPackages
            ?? throw new ArgumentException("A data-package presenter is required.", nameof(dependencies));
        _startupGuide = dependencies.StartupGuide
            ?? throw new ArgumentException("A startup-guide presenter is required.", nameof(dependencies));
        _showStartupConflicts = dependencies.ShowStartupConflicts
            ?? throw new ArgumentException("A startup-conflict presenter is required.", nameof(dependencies));
        _tileEditor = dependencies.TileEditor
            ?? throw new ArgumentException("A tile editor presenter is required.", nameof(dependencies));
        _heroEditor = dependencies.HeroEditor
            ?? throw new ArgumentException("A status editor presenter is required.", nameof(dependencies));
        _diagnostics = dependencies.Diagnostics
            ?? throw new ArgumentException("A diagnostics presenter is required.", nameof(dependencies));
        InitializeComponent();
        DataContext = _viewModel;
        _tileReorder = new(InfoTileGrid, RootScrollViewer,
            new MasterInfoTileDragPreview(InfoTileDragOverlay, InfoTileDragPreview, InfoTileDragScale, InfoTileDragContent),
            _viewModel, GetReadyTileLifetime, _getDataGenerationId,
            order => _tileActions.RunAsync(token => _viewModel.SetVisibleInfoTileIdsAsync(order, token)));
        _tileReorder.Attach();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>Starts runtime status loading when the page is loaded.</summary>
    /// <param name="sender">Loaded page instance. Not null.</param>
    /// <param name="e">Routed event arguments. Not null.</param>
    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_pageLifetime is not null)
        {
            return;
        }

        CancellationTokenSource lifetime = new();
        _pageLifetime = lifetime;
        ObserveInfoTileHostWindow();
        await Task.WhenAll(_tileActions.DrainAsync(), _refreshSession.DrainAsync());
        await _dataChanges.DrainAsync();
        if (!ReferenceEquals(_pageLifetime, lifetime))
        {
            return;
        }

        _dataChanges.Start();
        _tileActions.Activate(PresentTileActionAsync, () => _dataReady && !_dataChanges.IsInvalidated);
        await LoadForCurrentPageAsync();
        if (ReferenceEquals(_pageLifetime, lifetime))
        {
            await _refreshSession.RunAsync(async cancellationToken =>
            {
                using PeriodicTimer timer = new(TimeSpan.FromSeconds(1));
                while (await timer.WaitForNextTickAsync(cancellationToken))
                {
                    // Closing the window to the tray only hides it and keeps this page loaded. Its refresh
                    // aggregates the whole log database every few seconds, so it waits until the page shows.
                    if (_hostWindowShowsPage)
                    {
                        await LoadForCurrentPageAsync();
                    }
                }
            }, cancellationToken: lifetime.Token);
        }
    }

    private async Task LoadForCurrentPageAsync()
    {
        CancellationTokenSource? lifetime = _pageLifetime;
        if (lifetime is null || _dataChanges.IsInvalidated)
        {
            return;
        }

        Task previousLoad = _loadTask;
        await previousLoad;
        if (!ReferenceEquals(_pageLifetime, lifetime) || _dataChanges.IsInvalidated)
        {
            return;
        }

        if (_viewModel.LoadCommand.IsRunning)
        {
            await _loadTask;
            return;
        }

        _loadTask = _loadSession.RunAsync(async token =>
        {
            Guid? dataGenerationId = _getDataGenerationId();
            if (!_hasDataGeneration || _dataGenerationId != dataGenerationId)
            {
                _viewModel.InvalidateForDataChange();
                _dataGenerationId = dataGenerationId;
                _hasDataGeneration = true;
            }
            await _viewModel.LoadCommand.ExecuteObservedAsync(null, token);
            token.ThrowIfCancellationRequested();
            _dataReady = true;
        }, cancellationToken: lifetime.Token);
        await _loadTask;
    }

    private async Task ReloadChangedDataAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(_tileActions.DrainAsync(), _loadSession.DrainAsync());
        cancellationToken.ThrowIfCancellationRequested();
        _dataReady = false;
        _tileReorder.Cancel();
        _dataGenerationId = _getDataGenerationId();
        _hasDataGeneration = true;
        _viewModel.InvalidateForDataChange();
        await _viewModel.LoadAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        _dataReady = true;
    }

    private async void SetHeroStatusDisplayButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement && GetReadyTileLifetime() is CancellationToken lifetime)
        {
            await _heroEditor.ShowAsync(GetDialogXamlRoot(), (DataTemplate)Resources["MasterHeroStatusOptionTemplate"], lifetime);
        }
    }

    /// <summary>Handles functional information-tile actions requested by the view model.</summary>
    private async Task PresentTileActionAsync(MasterControlTileAction action, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (action)
        {
            case MasterControlTileAction.ShowStartupPrompt:
                await _startupGuide.ShowAsync(GetDialogXamlRoot(), cancellationToken);
                break;
            case MasterControlTileAction.CheckStartupConflicts:
                await _showStartupConflicts(GetDialogXamlRoot(), cancellationToken);
                break;
            case MasterControlTileAction.RunLatencyTest:
                await _diagnostics.ShowLatencyDialogAsync(GetDialogXamlRoot(), () => FlowDirection,
                    token => RefreshAfterActionAsync(token), cancellationToken);
                break;
            case MasterControlTileAction.ExportConfiguration:
                await _dataPackages.ExportAsync(GetDialogXamlRoot(), cancellationToken);
                break;
            case MasterControlTileAction.ImportConfiguration:
                await _dataPackages.ImportAsync(GetDialogXamlRoot(),
                    (_, token) => RefreshAfterActionAsync(token, settingsImported: true), cancellationToken,
                    completionCancellationToken: _pageLifetime?.Token ?? cancellationToken);
                break;
            case MasterControlTileAction.OpenConnectionTest:
            case MasterControlTileAction.RefreshPublicIp:
            case MasterControlTileAction.CheckUpdates:
                await _diagnostics.ShowNetworkCheckAsync(GetDialogXamlRoot(), action, cancellationToken);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported tile action.");
        }
    }

    /// <summary>Cancels and observes current-page loading when the page leaves the visual tree.</summary>
    private async void OnUnloaded(object sender, RoutedEventArgs e)
    {
        CancellationTokenSource? lifetime = _pageLifetime;
        if (lifetime is null)
        {
            return;
        }

        _pageLifetime = null;
        _dataReady = false;
        StopObservingInfoTileHostWindow();
        _openInfoTileContextMenu?.Hide();
        _openInfoTileContextMenu = null;
        _tileReorder.Cancel();
        _dataChanges.Stop();
        _tileActions.Deactivate();
        _loadSession.Cancel();
        _refreshSession.Cancel();
        lifetime.Cancel();
        try
        {
            await Task.WhenAll(_loadTask, _tileActions.DrainAsync(), _refreshSession.DrainAsync(), _dataChanges.DrainAsync());
        }
        finally
        {
            lifetime.Dispose();
        }
    }

    /// <summary>Returns the window-level XAML root so dialogs center in the visible window.</summary>
    /// <returns>Window root when available; otherwise the page root.</returns>
    private XamlRoot GetDialogXamlRoot()
    {
        return App.MainWindow?.Content is FrameworkElement root && root.XamlRoot is not null
            ? root.XamlRoot
            : XamlRoot;
    }

    private async Task RefreshAfterActionAsync(CancellationToken cancellationToken, bool settingsImported = false)
    {
        await _loadTask;
        cancellationToken.ThrowIfCancellationRequested();
        if (settingsImported)
        {
            // The data-change refresh waits for this owned dialog to finish. Refresh directly here
            // so completion is presented against the committed data without waiting on ourselves.
            _dataGenerationId = _getDataGenerationId();
            _hasDataGeneration = true;
            _viewModel.InvalidateForDataChange();
            await _viewModel.LoadAsync(cancellationToken);
        }
        else
        {
            _viewModel.InvalidateAfterAction();
            await LoadForCurrentPageAsync();
        }
    }

    /// <summary>Opens the tile editor from the dashboard's edit command.</summary>
    private async void EditInfoTilesButton_Click(object sender, RoutedEventArgs e)
    {
        await _tileActions.RunAsync(ShowInfoTilesEditorAsync);
    }
    private Task ShowInfoTilesEditorAsync(CancellationToken cancellationToken) =>
        _tileEditor.ShowAsync(GetDialogXamlRoot(), cancellationToken);

    private void HeroStatusItemGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateHeroStatusItemWidths(e.NewSize.Width);
    }

    private void HeroStatusItemGrid_ContainerContentChanging(
        ListViewBase sender,
        ContainerContentChangingEventArgs args)
    {
        ApplyHeroStatusItemWidth(args.ItemContainer);
    }

    private void UpdateHeroStatusItemWidths(double availableWidth)
    {
        if (MasterControlTileSizingPolicy.ResolveHeroStatusItemWidth(availableWidth) is not double itemWidth)
        {
            return;
        }

        _heroStatusItemWidth = itemWidth;
        foreach (MasterHeroStatusItemViewModel itemViewModel in _viewModel.HeroStatusItems)
        {
            if (HeroStatusItemGrid.ContainerFromItem(itemViewModel) is FrameworkElement item)
            {
                ApplyHeroStatusItemWidth(item);
            }
        }
    }

    private void ApplyHeroStatusItemWidth(FrameworkElement item)
    {
        item.Width = _heroStatusItemWidth;
    }

    private void InfoTileGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateInfoTileWidths(e.NewSize.Width);
    }

    private void InfoTileGrid_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        ApplyInfoTileContainerWidth(args.ItemContainer);
        if (args.InRecycleQueue)
        {
            args.ItemContainer.ContextFlyout = null;
            args.ItemContainer.ClearValue(AutomationProperties.NameProperty);
            args.ItemContainer.ClearValue(AutomationProperties.HelpTextProperty);
            args.ItemContainer.ClearValue(AutomationProperties.ItemStatusProperty);
        }
        else if (args.Item is MasterControlInfoTileViewModel tile)
        {
            args.ItemContainer.ContextFlyout = CreateInfoTileContextMenu(tile.Id);
            args.ItemContainer.SetBinding(AutomationProperties.NameProperty,
                new Binding { Source = tile, Path = new PropertyPath(nameof(tile.Title)), Mode = BindingMode.OneWay });
            args.ItemContainer.SetBinding(AutomationProperties.HelpTextProperty,
                new Binding { Source = tile, Path = new PropertyPath(nameof(tile.ReorderHint)), Mode = BindingMode.OneWay });
            // The tile surface is a raw automation view; announce its switch state on the focusable container.
            args.ItemContainer.SetBinding(AutomationProperties.ItemStatusProperty,
                new Binding { Source = tile, Path = new PropertyPath(nameof(tile.ToggleStateText)), Mode = BindingMode.OneWay });
        }
    }

    private CancellationToken? GetReadyTileLifetime() =>
        _dataReady && !_dataChanges.IsInvalidated ? _pageLifetime?.Token : null;

    private void InfoTileGrid_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (GetReadyTileLifetime() is null || _tileReorder.SuppressesItemClick)
        {
            return;
        }

        if (InfoTileGrid.ContainerFromItem(e.ClickedItem) is GridViewItem { ContentTemplateRoot: MasterInfoTile tile })
        {
            tile.Activate();
        }
    }

    private void UpdateInfoTileWidths(double availableWidth)
    {
        if (MasterControlTileSizingPolicy.ResolveInfoTileItemWidth(availableWidth) is not double tileWidth)
        {
            return;
        }

        _infoTileItemWidth = tileWidth;
        foreach (MasterControlInfoTileViewModel tile in _viewModel.VisibleInfoTiles)
        {
            if (InfoTileGrid.ContainerFromItem(tile) is FrameworkElement item)
            {
                ApplyInfoTileContainerWidth(item);
            }
        }
    }

    private void ApplyInfoTileContainerWidth(FrameworkElement item)
    {
        item.Width = _infoTileItemWidth;
    }

    private void RootScrollViewer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double contentWidth = e.NewSize.Width - RootScrollViewer.Padding.Left - RootScrollViewer.Padding.Right;
        if (!double.IsFinite(contentWidth) || contentWidth <= 0)
        {
            return;
        }

        // The content can retain a wider desired size when GridView containers resize.
        // Constrain it to the viewport before sizing the hero, modes and information tiles.
        ContentHost.Width = contentWidth;
        UpdateMasterLayout(contentWidth);
    }

    private void UpdateMasterLayout(double contentWidth)
    {
        MasterControlLayout layout = MasterControlLayoutPolicy.Resolve(contentWidth, _uiSettings.TextScaleFactor);
        ModeColumn.Width = layout.IsSideBySide
            ? new GridLength(layout.ModeColumnWidth)
            : new GridLength(0);

        Grid.SetRow(HeroStatusCard, 0);
        Grid.SetColumn(HeroStatusCard, 0);
        Grid.SetColumnSpan(HeroStatusCard, layout.IsSideBySide ? 1 : 2);

        Grid.SetRow(ModeButtonGrid, layout.IsSideBySide ? 0 : 1);
        Grid.SetColumn(ModeButtonGrid, layout.IsSideBySide ? 1 : 0);
        Grid.SetColumnSpan(ModeButtonGrid, layout.IsSideBySide ? 1 : 2);
        ModeButtonGrid.Margin = layout.IsSideBySide
            ? new Thickness(0)
            : new Thickness(0, 2, 0, 0);
        ArrangeModeButtons(layout.IsSideBySide);
    }

    private void ArrangeModeButtons(bool isSideBySide)
    {
        ModeButtonGrid.RowSpacing = isSideBySide ? 10 : 0;
        foreach (RowDefinition row in ModeButtonGrid.RowDefinitions)
        {
            row.Height = isSideBySide ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
        }
        Thickness narrowSecondRowMargin = isSideBySide
            ? new Thickness(0)
            : new Thickness(0, 10, 0, 0);
        DisabledModeButton.Margin = new Thickness(0);
        StandbyModeButton.Margin = new Thickness(0);
        RuleTakeoverModeButton.Margin = narrowSecondRowMargin;
        FullTakeoverModeButton.Margin = narrowSecondRowMargin;

        if (isSideBySide)
        {
            SetModeButtonLayout(DisabledModeButton, row: 0, column: 0, columnSpan: 2);
            SetModeButtonLayout(StandbyModeButton, row: 1, column: 0, columnSpan: 2);
            SetModeButtonLayout(RuleTakeoverModeButton, row: 2, column: 0, columnSpan: 2);
            SetModeButtonLayout(FullTakeoverModeButton, row: 3, column: 0, columnSpan: 2);
            return;
        }

        SetModeButtonLayout(DisabledModeButton, row: 0, column: 0, columnSpan: 1);
        SetModeButtonLayout(StandbyModeButton, row: 0, column: 1, columnSpan: 1);
        SetModeButtonLayout(RuleTakeoverModeButton, row: 1, column: 0, columnSpan: 1);
        SetModeButtonLayout(FullTakeoverModeButton, row: 1, column: 1, columnSpan: 1);
    }

    private static void SetModeButtonLayout(
        FrameworkElement button,
        int row,
        int column,
        int columnSpan)
    {
        Grid.SetRow(button, row);
        Grid.SetColumn(button, column);
        Grid.SetColumnSpan(button, columnSpan);
    }

    private AppWindow? _infoTileHostWindow;
    private bool _hostWindowShowsPage = true;
    private MenuFlyout? _openInfoTileContextMenu;

    private void ObserveInfoTileHostWindow()
    {
        if (XamlRoot is XamlRoot visualRoot
            && AppWindow.GetFromWindowId(visualRoot.ContentIslandEnvironment.AppWindowId) is AppWindow hostWindow)
        {
            _infoTileHostWindow = hostWindow;
            _hostWindowShowsPage = ShowsPage(hostWindow);
            hostWindow.Changed += InfoTileHostWindow_Changed;
        }
    }

    private void StopObservingInfoTileHostWindow()
    {
        if (_infoTileHostWindow is not AppWindow hostWindow) { return; }
        hostWindow.Changed -= InfoTileHostWindow_Changed;
        _infoTileHostWindow = null;
        _hostWindowShowsPage = true;
    }

    private static bool ShowsPage(AppWindow window) =>
        window.IsVisible && window.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    private void InfoTileHostWindow_Changed(AppWindow sender, AppWindowChangedEventArgs args)
    {
        _hostWindowShowsPage = ShowsPage(sender);
        if (!_hostWindowShowsPage)
        {
            _tileReorder.Cancel();
            _openInfoTileContextMenu?.Hide();
        }
    }

    private MenuFlyout CreateInfoTileContextMenu(string tileId)
    {
        MenuFlyout menu = new();
        MenuFlyoutItem unpin = new() { Text = _getString("Master.Tile.Unpin") };
        MenuFlyoutItem arrange = new() { Text = _viewModel.EditInfoTilesText };
        menu.Items.Add(unpin);
        menu.Items.Add(arrange);
        CancellationTokenSource? openedLifetime = null;
        Guid? openedGeneration = null;
        menu.Opening += (_, _) =>
        {
            unpin.Text = _getString("Master.Tile.Unpin");
            arrange.Text = _viewModel.EditInfoTilesText;
            _tileReorder.Cancel();
            _openInfoTileContextMenu = menu;
            bool ready = _pageLifetime is not null && _dataReady && !_dataChanges.IsInvalidated && _viewModel.CanEditTileLayout;
            unpin.IsEnabled = arrange.IsEnabled = ready;
            openedLifetime = ready ? _pageLifetime : null;
            openedGeneration = ready ? _getDataGenerationId() : null;
        };
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_openInfoTileContextMenu, menu)) { _openInfoTileContextMenu = null; }
        };
        unpin.Click += async (_, _) =>
        {
            if (openedLifetime is null || !ReferenceEquals(openedLifetime, _pageLifetime)
                || _dataChanges.IsInvalidated || openedGeneration != _getDataGenerationId()) { return; }
            string[] requested = _viewModel.VisibleInfoTiles.Where(tile => !StringComparer.Ordinal.Equals(tile.Id, tileId))
                .Select(static tile => tile.Id).ToArray();
            await _tileActions.RunAsync(token => _viewModel.SetVisibleInfoTileIdsAsync(requested, token));
        };
        arrange.Click += async (_, _) =>
        {
            if (openedLifetime is null || !ReferenceEquals(openedLifetime, _pageLifetime)
                || _dataChanges.IsInvalidated || openedGeneration != _getDataGenerationId()) { return; }
            await _tileActions.RunAsync(ShowInfoTilesEditorAsync);
        };
        return menu;
    }
}
