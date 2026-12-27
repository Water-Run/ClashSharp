using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable view model for active connection monitoring.</summary>
/// <remarks>
/// Invariants: <see cref="Connections"/> is never null after construction.
/// Thread safety: Not thread-safe; intended for UI-thread binding and command execution.
/// Side effects: Commands call injected services that query mihomo and append application logs.
/// </remarks>
internal sealed class ConnectionsViewModel : ObservableObject, ILocalizedPresentation
{
    /// <summary>Refreshes current page text without reloading data or changing user choices.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PageTitleText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(RefreshConnectionsText));
        OnPropertyChanged(nameof(CloseAllConnectionsText));
        OnPropertyChanged(nameof(CloseAllWarningText));
        OnPropertyChanged(nameof(CancelText));
        OnPropertyChanged(nameof(CloseConnectionText));
        OnPropertyChanged(nameof(SearchPlaceholderText));
        OnPropertyChanged(nameof(UploadText));
        OnPropertyChanged(nameof(DownloadText));
        OnPropertyChanged(nameof(EmptyStateText));
        OnPropertyChanged(nameof(FilterCountText));
        RefreshConnectionStatusText();
        foreach (ActiveConnectionDisplayRow row in _allConnections) { row.RefreshLocalization(_localization.GetString); }
        ApplyFilter();
    }

    private string? _connectionStatusKey;
    private object[] _connectionStatusArguments = [];

    private void SetConnectionStatus(string key, params object[] arguments)
    {
        _connectionStatusKey = key;
        _connectionStatusArguments = arguments;
        RefreshConnectionStatusText();
    }

    private void RefreshConnectionStatusText()
    {
        if (_connectionStatusKey is not null)
        {
            ConnectionStatusText = _connectionStatusArguments.Length == 0 ? _localization.GetString(_connectionStatusKey)
                : string.Format(CultureInfo.CurrentCulture, _localization.GetString(_connectionStatusKey), _connectionStatusArguments);
        }
    }

    private static readonly TimeSpan StreamReconnectDelay = TimeSpan.FromSeconds(1);

    /// <summary>Localization provider used by visible text.</summary>
    private readonly IConnectionsLocalization _localization;

    /// <summary>Active connection client used by refresh commands.</summary>
    private readonly IActiveConnectionClient _connectionClient;

    /// <summary>Log sink used by persistence and warning messages.</summary>
    private readonly IConnectionLog _log;
    private readonly INetworkStateObserver? _networkState;
    private readonly IApplicationErrorSink _errorSink;

    /// <summary>Text filter used for UI-only display policy.</summary>
    private readonly Func<string, string> _displayTextFilter;

    /// <summary>Backing field for <see cref="Connections"/>.</summary>
    private IReadOnlyList<ActiveConnectionDisplayRow> _connections = [];
    private IReadOnlyList<ActiveConnectionDisplayRow> _allConnections = [];
    private string _searchText = string.Empty;
    private int _refreshCount;
    private int _closeCount;
    private bool _hasObservation;
    private bool _isAvailable;
    private bool _isCoreStopped;

    /// <summary>Backing field for <see cref="ConnectionStatusText"/>.</summary>
    private string _connectionStatusText = string.Empty;

    // REST requests, live snapshots and availability transitions share one publication order.
    // A late REST response must not replace a newer request or an already observed stream snapshot.
    private long _snapshotRevision;

    /// <summary>Initializes a connections view model.</summary>
    /// <param name="localization">Localization provider. Must not be null.</param>
    /// <param name="connectionClient">Active connection client. Must not be null.</param>
    /// <param name="log">Log sink. Must not be null.</param>
    /// <param name="errorSink">Boundary sink for unexpected command failures. Must not be null.</param>
    /// <param name="displayTextFilter">Optional sanitizer applied to controller-sourced display text.</param>
    /// <param name="networkState">Optional verified runtime observer used to distinguish normal shutdown from controller failure.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public ConnectionsViewModel(
        IConnectionsLocalization localization,
        IActiveConnectionClient connectionClient,
        IConnectionLog log,
        IApplicationErrorSink errorSink,
        Func<string, string>? displayTextFilter = null,
        INetworkStateObserver? networkState = null)
    {
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        _connectionClient = connectionClient ?? throw new ArgumentNullException(nameof(connectionClient));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _errorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
        _networkState = networkState;
        _displayTextFilter = displayTextFilter ?? (static text => text);
        SetConnectionStatus("Connections.Status.NotRefreshed");
        RefreshConnectionsCommand = new AsyncRelayCommand(
            RefreshConnectionsAsync,
            errorSink,
            operationName: "connections-refresh");
        CloseConnectionCommand = new AsyncRelayCommand(
            CloseConnectionCommandAsync,
            errorSink,
            operationName: "connections-close");
        CloseAllConnectionsCommand = new AsyncRelayCommand(
            CloseAllConnectionsAsync,
            errorSink,
            operationName: "connections-close-all");
    }

    /// <summary>Gets the page title text.</summary>
    /// <value>Localized page title.</value>
    public string PageTitleText => _localization.GetString("Nav.Connections");

    /// <summary>Gets the page description text.</summary>
    /// <value>Localized page description.</value>
    public string DescriptionText => _localization.GetString("Page.Connections.Description");

    /// <summary>Gets the refresh command label.</summary>
    /// <value>Localized command label.</value>
    public string RefreshConnectionsText => _localization.GetString("Command.Refresh");

    /// <summary>Gets the close-all command label.</summary>
    /// <value>Localized command label.</value>
    public string CloseAllConnectionsText => _localization.GetString("Command.CloseAll");

    public string CloseAllWarningText => _localization.GetString("Connections.CloseAll.Warning");

    public string CancelText => _localization.GetString("Command.Cancel");

    /// <summary>Gets the close-one command label.</summary>
    /// <value>Localized command label.</value>
    public string CloseConnectionText => _localization.GetString("Command.Close");

    /// <summary>Gets the localized description of searchable connection fields.</summary>
    public string SearchPlaceholderText => _localization.GetString("Connections.Search");

    /// <summary>Gets the accessible description of uploaded traffic.</summary>
    public string UploadText => _localization.GetString("Connections.Upload");

    /// <summary>Gets the accessible description of downloaded traffic.</summary>
    public string DownloadText => _localization.GetString("Connections.Download");

    /// <summary>Gets or sets the local filter applied to visible, sanitized connection fields.</summary>
    public string SearchText
    {
        get => _searchText;
        set
        {
            string search = value ?? string.Empty;
            if (SetProperty(ref _searchText, search.Length > 256 ? search[..256] : search))
            {
                ApplyFilter();
            }
        }
    }

    /// <summary>Gets whether at least one explicit refresh is still running.</summary>
    public bool IsRefreshing => _refreshCount > 0;

    /// <summary>Gets whether a connection close operation is still running.</summary>
    public bool IsClosing => _closeCount > 0;

    private int _omittedConnectionCount;
    private int _observationEpoch;

    /// <summary>Gets close-action availability against the full snapshot, independently of the visible filter.</summary>
    public bool CanCloseConnections => _isAvailable && (_allConnections.Count > 0 || _omittedConnectionCount > 0) && !IsClosing;

    /// <summary>Gets whether the page should explain why no rows are displayed.</summary>
    public bool HasEmptyState => !IsRefreshing && Connections.Count == 0;

    /// <summary>Gets whether the populated list needs a separate status summary.</summary>
    public bool HasStatusSummary => !HasEmptyState;

    /// <summary>Gets a distinct explanation for initial, unavailable, empty, or filtered-empty state.</summary>
    public string EmptyStateText => _omittedConnectionCount > 0
        ? _localization.GetString("Connections.Status.DetailsOmitted") : !_hasObservation
        ? _localization.GetString("Connections.Status.NotRefreshed")
        : !_isAvailable
            ? _localization.GetString(_isCoreStopped ? "Connections.Status.CoreStopped" : "Connections.Status.Unavailable")
            : _localization.GetString(_allConnections.Count == 0 ? "Connections.Empty" : "Connections.NoMatches");

    /// <summary>Gets the displayed row count relative to the full snapshot.</summary>
    public string FilterCountText => string.Format(
        CultureInfo.CurrentCulture,
        _localization.GetString("Connections.FilterCount.Format"),
        Connections.Count,
        _omittedConnectionCount > 0 ? _omittedConnectionCount : _allConnections.Count);

    /// <summary>Gets active connection rows.</summary>
    /// <value>Active connection rows; never null.</value>
    public IReadOnlyList<ActiveConnectionDisplayRow> Connections
    {
        get => _connections;
        private set => SetProperty(ref _connections, value);
    }

    /// <summary>Gets the visible connection status text.</summary>
    /// <value>Status text; never null.</value>
    public string ConnectionStatusText
    {
        get => _connectionStatusText;
        private set => SetProperty(ref _connectionStatusText, value);
    }

    /// <summary>Gets the command that refreshes active connections.</summary>
    /// <value>Asynchronous refresh command.</value>
    public AsyncRelayCommand RefreshConnectionsCommand { get; }

    /// <summary>Gets the command that closes one active connection.</summary>
    /// <value>Asynchronous close-one command.</value>
    public AsyncRelayCommand CloseConnectionCommand { get; }

    /// <summary>Gets the command that closes all active connections.</summary>
    /// <value>Asynchronous close-all command.</value>
    public AsyncRelayCommand CloseAllConnectionsCommand { get; }

    /// <summary>Refreshes active connections from the local core API.</summary>
    /// <param name="cancellationToken">Cancels the refresh when requested.</param>
    /// <returns>Active connection rows; empty when refresh fails or is superseded.</returns>
    /// <remarks>
    /// Cancellation semantics: Passed through to the connection client.
    /// Thread / reentrancy: UI-thread calls may overlap; only the latest observation is published.
    /// </remarks>
    public async Task<IReadOnlyList<ActiveConnection>> RefreshConnectionsAsync(CancellationToken cancellationToken)
    {
        return await TryRefreshConnectionsAsync(cancellationToken) ?? [];
    }

    /// <summary>Invalidates old connection identities after their page-owned readers have drained.</summary>
    public void ResetDataObservation()
    {
        ++_observationEpoch;
        ++_snapshotRevision;
        _hasObservation = false;
        _isAvailable = false;
        _omittedConnectionCount = 0;
        _isCoreStopped = false;
        _allConnections = [];
        Connections = [];
        SetConnectionStatus("Connections.Status.Unavailable");
        NotifyViewState();
    }

    /// <summary>Consumes live controller snapshots until the page lifetime is canceled.</summary>
    /// <param name="cancellationToken">Cancels the active socket and reconnect delay.</param>
    /// <returns>A task that completes when cancellation stops the stream.</returns>
    public async Task WatchConnectionsAsync(CancellationToken cancellationToken)
    {
        bool unavailableLogged = false;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await foreach (IReadOnlyList<ActiveConnection> connections in
                    _connectionClient.StreamActiveConnectionsAsync(cancellationToken))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    ApplyConnections(connections);
                    unavailableLogged = false;
                }

                cancellationToken.ThrowIfCancellationRequested();
                if (!unavailableLogged || _isAvailable)
                {
                    await ApplyReadFailureAsync("The mihomo connection stream closed.", _snapshotRevision,
                        !unavailableLogged, cancellationToken);
                    unavailableLogged = !_isCoreStopped;
                }
            }
            catch (IncompleteConnectionSnapshotException limited)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ApplyOmittedConnections(limited.TotalCount);
                unavailableLogged = false;
            }
            catch (Exception exception) when (
                exception is HttpRequestException
                    or WebSocketException
                    or IOException
                    or JsonException
                    or TimeoutException
                    or OperationCanceledException
                    or InvalidOperationException
                && !ExceptionGraphClassifier.IsProcessFatal(exception)
                && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
            {
                if (!unavailableLogged || _isAvailable)
                {
                    await ApplyReadFailureAsync(exception.GetType().Name, _snapshotRevision,
                        !unavailableLogged, cancellationToken);
                    unavailableLogged = !_isCoreStopped;
                }
            }

            await Task.Delay(StreamReconnectDelay, cancellationToken);
        }
    }

    /// <summary>Refreshes active connections and distinguishes an unavailable controller from an empty list.</summary>
    private async Task<IReadOnlyList<ActiveConnection>?> TryRefreshConnectionsAsync(
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long revision = ++_snapshotRevision;
        _refreshCount++;
        NotifyViewState();
        try
        {
            IReadOnlyList<ActiveConnection> connections = await _connectionClient.GetActiveConnectionsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _snapshotRevision)
            {
                return null;
            }

            ApplyConnections(connections);
            return connections;
        }
        catch (IncompleteConnectionSnapshotException limited)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (revision == _snapshotRevision) { ApplyOmittedConnections(limited.TotalCount); }
            return [];
        }
        catch (Exception exception) when (
            exception is HttpRequestException or WebSocketException or IOException or JsonException
                or TimeoutException or OperationCanceledException or InvalidOperationException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            if (revision == _snapshotRevision)
            {
                await ApplyReadFailureAsync(exception.GetType().Name, revision, logWarning: true, cancellationToken);
            }

            return null;
        }
        finally
        {
            _refreshCount--;
            NotifyViewState();
        }
    }

    private void ApplyOmittedConnections(int count)
    {
        ++_snapshotRevision;
        _hasObservation = true;
        _isAvailable = true;
        _isCoreStopped = false;
        _omittedConnectionCount = count;
        _allConnections = [];
        ApplyFilter();
        SetConnectionStatus("Connections.Status.DetailsOmitted");
    }

    private void ApplyConnections(IReadOnlyList<ActiveConnection> connections)
    {
        // A traffic-only update must not reset a filtered ListView's scroll position or keyboard focus.
        // Check the entire ordered snapshot first, so a reused ID can never inherit another row's action.
        bool countersOnly = _isAvailable && _omittedConnectionCount == 0 && connections.Count == _allConnections.Count;
        for (int i = 0; countersOnly && i < connections.Count; i++)
        {
            countersOnly = _allConnections[i].HasSameMetadata(connections[i], _displayTextFilter);
        }
        _omittedConnectionCount = 0;
        ++_snapshotRevision;
        _hasObservation = true;
        _isAvailable = true;
        _isCoreStopped = false;
        if (countersOnly)
        {
            for (int i = 0; i < connections.Count; i++) { _allConnections[i].ApplyCounters(connections[i]); }
        }
        else
        {
            _allConnections = connections
                .Select(connection => new ActiveConnectionDisplayRow(connection, _displayTextFilter, _localization.Formatter, _localization.GetString))
                .ToArray();
            ApplyFilter();
        }
        SetConnectionStatus("Connections.Status.Active.Format", connections.Count);
    }

    /// <summary>Classifies a failed read without publishing over a newer connection observation.</summary>
    private async Task ApplyReadFailureAsync(string detail, long revision, bool logWarning, CancellationToken cancellationToken)
    {
        bool stopped = false;
        if (_networkState is not null)
        {
            try
            {
                NetworkStateSnapshot state = await _networkState.ObserveAsync(cancellationToken);
                stopped = state.IsKnown && state.Mode == ClashSharpMode.Disabled && !state.CoreRunning
                    && !state.SystemProxyEnabled && !state.TransparentProxyEnabled;
            }
            catch (Exception failure) when (ExceptionGraphClassifier.IsRecoverable(failure)
                && !ExceptionGraphClassifier.IsCallerCancellation(failure, cancellationToken))
            {
                await _errorSink.ReportAsync(new("connections-runtime-observation", failure), cancellationToken);
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (revision == _snapshotRevision) { ApplyUnavailableStatus(detail, logWarning, stopped); }
    }

    private void ApplyUnavailableStatus(string detail, bool logWarning = true, bool coreStopped = false)
    {
        ++_snapshotRevision;
        _hasObservation = true;
        _isAvailable = false;
        _omittedConnectionCount = 0;
        _isCoreStopped = coreStopped;
        _allConnections = [];
        ApplyFilter();
        SetConnectionStatus(coreStopped ? "Connections.Status.CoreStopped" : "Connections.Status.Unavailable");
        if (logWarning && !coreStopped)
        {
            _log.Append("Warning", "Connections", ConnectionStatusText, detail);
        }
    }

    private void ApplyFilter()
    {
        string query = SearchText.Trim();
        Connections = query.Length == 0
            ? _allConnections
            : _allConnections.Where(row =>
                row.ProcessNameDisplay.Contains(query, StringComparison.OrdinalIgnoreCase)
                || row.HostDisplay.Contains(query, StringComparison.OrdinalIgnoreCase)
                || row.RuleDisplay.Contains(query, StringComparison.OrdinalIgnoreCase)
                || row.ProxyNameDisplay.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        NotifyViewState();
    }

    private void NotifyViewState()
    {
        OnPropertyChanged(nameof(IsRefreshing));
        OnPropertyChanged(nameof(IsClosing));
        OnPropertyChanged(nameof(CanCloseConnections));
        OnPropertyChanged(nameof(HasEmptyState));
        OnPropertyChanged(nameof(HasStatusSummary));
        OnPropertyChanged(nameof(EmptyStateText));
        OnPropertyChanged(nameof(FilterCountText));
    }

    /// <summary>Closes one active connection and refreshes the visible list.</summary>
    /// <param name="connection">Connection to close.</param>
    /// <param name="cancellationToken">Cancels the close or refresh request.</param>
    /// <returns>A task that completes after close and refresh finish.</returns>
    public async Task CloseConnectionAsync(ActiveConnection connection, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long revision = _snapshotRevision;
        _closeCount++;
        NotifyViewState();
        try
        {
            await _connectionClient.CloseConnectionAsync(connection.Id, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryRefreshConnectionsAsync(cancellationToken) is null)
            {
                return;
            }

            SetConnectionStatus("Connections.Status.Closed");
            _log.Append("Info", "Connections", ConnectionStatusText, connection.Id);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or WebSocketException or IOException or JsonException
                or TimeoutException or OperationCanceledException or InvalidOperationException or ArgumentException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            ApplyCloseFailure(exception, revision);
        }
        finally
        {
            _closeCount--;
            NotifyViewState();
        }
    }

    /// <summary>Confirms the full scope when a search or a response limit may hide active connections.</summary>
    public async Task RequestCloseAllAsync(Func<CancellationToken, Task<bool>> confirm, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanCloseConnections) { return; }
        int epoch = _observationEpoch;
        if ((_omittedConnectionCount > 0 || !string.IsNullOrWhiteSpace(SearchText))
            && !await confirm(cancellationToken)) { return; }
        cancellationToken.ThrowIfCancellationRequested();
        if (epoch == _observationEpoch && CanCloseConnections) { await CloseAllConnectionsAsync(cancellationToken); }
    }

    /// <summary>Closes all active connections and refreshes the visible list.</summary>
    /// <param name="cancellationToken">Cancels the close or refresh request.</param>
    /// <returns>A task that completes after close and refresh finish.</returns>
    public async Task CloseAllConnectionsAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        long revision = _snapshotRevision;
        _closeCount++;
        NotifyViewState();
        try
        {
            await _connectionClient.CloseAllConnectionsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryRefreshConnectionsAsync(cancellationToken) is null)
            {
                return;
            }

            SetConnectionStatus("Connections.Status.ClosedAll");
            _log.Append("Info", "Connections", ConnectionStatusText, null);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or WebSocketException or IOException or JsonException
                or TimeoutException or OperationCanceledException or InvalidOperationException or ArgumentException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            ApplyCloseFailure(exception, revision);
        }
        finally
        {
            _closeCount--;
            NotifyViewState();
        }
    }

    private void ApplyCloseFailure(Exception exception, long revision)
    {
        // A newer refresh or stream observation may already have recovered from this failure.
        if (revision == _snapshotRevision)
        {
            ApplyUnavailableStatus(exception.GetType().Name);
        }
        else
        {
            _log.Append("Warning", "Connections", _localization.GetString("Connections.Status.Unavailable"), exception.GetType().Name);
        }
    }

    /// <summary>Closes one active connection from a command parameter.</summary>
    private Task CloseConnectionCommandAsync(object? parameter, CancellationToken cancellationToken)
    {
        return parameter switch
        {
            ActiveConnectionDisplayRow row => CloseConnectionAsync(row.Connection, cancellationToken),
            ActiveConnection connection => CloseConnectionAsync(connection, cancellationToken),
            _ => Task.CompletedTask,
        };
    }
}
