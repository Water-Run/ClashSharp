using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Presentation.Adapters;
using ClashSharp.Presentation.Composition;
using ClashSharp.Presentation.Dialogs;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.View;

/// <summary>Page for monitoring and managing active network connections.</summary>
/// <remarks>
/// Invariants: The page has a non-null <see cref="ConnectionsViewModel"/> after construction.
/// Thread safety: Must be accessed from the UI thread only.
/// Side effects: Opens a page-owned local-controller WebSocket while visible and can close connections.
/// </remarks>
public sealed partial class Connections : Page
{
    /// <summary>Bindable view model for this page.</summary>
    private readonly ConnectionsViewModel _viewModel;

    /// <summary>Owns the cancellable initial refresh while this page is loaded.</summary>
    private readonly PageLoadSession _loadSession;

    /// <summary>Owns the live WebSocket only while this page is visible.</summary>
    private readonly PageLoadSession _streamSession;

    private readonly PageOperationSession _operations;
    private readonly PageDataChangeSession _dataChanges;

    private readonly ConnectionTrafficTheme _trafficTheme = new();
    private bool _isLoaded;

    private int _visit;
    private bool _closeAllPending;

    /// <summary>Initializes the page from an explicit composition contract.</summary>
    internal Connections(ConnectionsPageComposition.Dependencies dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        _viewModel = dependencies.ViewModel;
        _loadSession = new PageLoadSession(dependencies.ErrorSink, "connections-page-refresh");
        _streamSession = new PageLoadSession(dependencies.ErrorSink, "connections-page-stream");
        _operations = new PageOperationSession(dependencies.ErrorSink, "connections-page-close");
        _dataChanges = new(dependencies.SubscribeToDataChanges, action => DispatcherQueue.TryEnqueue(() => action()),
            [_loadSession.Cancel, _streamSession.Cancel, _operations.Cancel], ReloadChangedDataAsync, dependencies.ErrorSink, "connections-data-change");
        InitializeComponent();
        DataContext = _viewModel;
    }

    /// <summary>Loads current connections when the page becomes visible.</summary>
    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        int visit = ++_visit;
        _isLoaded = true;
        _trafficTheme.Start();
        _dataChanges.Start();
        await Task.WhenAll(_operations.DrainAsync(), _dataChanges.DrainAsync());
        if (!_isLoaded || visit != _visit)
        {
            return;
        }

        Task streamTask = _streamSession.RunAsync(_viewModel.WatchConnectionsAsync);
        await RunRefreshAsync();
        await streamTask;
    }

    /// <summary>Cancels the page-owned refresh when navigation releases the page.</summary>
    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        _trafficTheme.Stop();
        _dataChanges.Stop();
        ++_visit;
        _loadSession.Cancel();
        _streamSession.Cancel();
        _operations.Cancel();
    }

    private async Task ReloadChangedDataAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(_loadSession.DrainAsync(), _streamSession.DrainAsync(), _operations.DrainAsync());
        cancellationToken.ThrowIfCancellationRequested();
        _viewModel.ResetDataObservation();
        await _loadSession.RunAsync(token => _viewModel.RefreshConnectionsAsync(token), cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // The stream session owns observation and errors until the next cancellation or page unload.
        _ = _streamSession.RunAsync(_viewModel.WatchConnectionsAsync, cancellationToken: CancellationToken.None);
    }

    private async void RefreshConnectionsButton_Click(object sender, RoutedEventArgs e)
    {
        await RunRefreshAsync();
    }

    private async void CloseAllConnectionsButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isLoaded || _dataChanges.IsInvalidated || _closeAllPending) { return; }
        _closeAllPending = true;
        try { await _operations.RunAsync(token => _viewModel.RequestCloseAllAsync(ConfirmCloseAllAsync, token)); }
        finally { _closeAllPending = false; }
    }

    private async Task<bool> ConfirmCloseAllAsync(CancellationToken cancellationToken)
    {
        TextBlock warning = new() { TextWrapping = TextWrapping.Wrap };
        ThemedContentDialog dialog = new()
        {
            OwnerXamlRoot = XamlRoot,
            DefaultButton = ContentDialogButton.Close,
            Content = warning,
        };
        void Localize()
        {
            dialog.Title = _viewModel.CloseAllConnectionsText;
            warning.Text = _viewModel.CloseAllWarningText;
            dialog.PrimaryButtonText = _viewModel.CloseAllConnectionsText;
            dialog.CloseButtonText = _viewModel.CancelText;
        }
        dialog.Localize(Localize);
        return await dialog.ShowManagedAsync(cancellationToken) == ContentDialogResult.Primary;
    }

    private async void CloseConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isLoaded && !_dataChanges.IsInvalidated && sender is FrameworkElement { DataContext: ActiveConnectionDisplayRow row }
            && _viewModel.Connections.Contains(row))
        {
            await _operations.RunAsync(
                cancellationToken => _viewModel.Connections.Contains(row)
                    ? _viewModel.CloseConnectionAsync(row.Connection, cancellationToken)
                    : Task.CompletedTask);
        }
    }

    private Task RunRefreshAsync()
    {
        if (!_isLoaded)
        {
            return Task.CompletedTask;
        }

        return _loadSession.RunAsync(async cancellationToken =>
        {
            _ = await _viewModel.RefreshConnectionsAsync(cancellationToken);
        });
    }
}
