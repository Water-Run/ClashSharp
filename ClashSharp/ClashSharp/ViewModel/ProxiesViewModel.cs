using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Bindable view model for proxy node management.</summary>
/// <remarks>
/// Invariants: <see cref="ProxyNodes"/> is never null after construction.
/// Thread safety: Not thread-safe; intended for UI-thread binding and command execution.
/// Side effects: Commands call injected services that may read profiles, open network sockets, and write logs.
/// </remarks>
internal sealed class ProxiesViewModel : ObservableObject, ILocalizedPresentation
{
    /// <summary>Refreshes current page text without reloading data or changing user choices.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(PageTitleText));
        OnPropertyChanged(nameof(DescriptionText));
        OnPropertyChanged(nameof(RefreshNodesText));
        OnPropertyChanged(nameof(RefreshRuntimeText));
        OnPropertyChanged(nameof(TestLatencyText));
        OnPropertyChanged(nameof(CancelLatencyText));
        OnPropertyChanged(nameof(ProxyGroupsSectionTitleText));
        OnPropertyChanged(nameof(ProviderResourcesSectionTitleText));
        OnPropertyChanged(nameof(EmptyNodesText));
        OnPropertyChanged(nameof(EmptyGroupsText));
        OnPropertyChanged(nameof(EmptyResourcesText));
        OnPropertyChanged(nameof(PageStatusText));
        if (_runtimeStatusFactory is not null) { RuntimeStatusText = _runtimeStatusFactory(); }
        foreach (ProxyNodeDisplay row in ProxyNodes) { row.LatencyDisplay = ProxyNodeDisplay.FormatLatency(row.Model, _localization.GetString); }
        foreach (MihomoProxyGroupDisplay row in ProxyGroups) { row.TypeDisplay = FormatGroupType(row.Model); }
        ApplyProviderResources(MapProviderResources(_providerResources.Select(row => row.Model).ToArray()));
    }

    private Func<string>? _runtimeStatusFactory;
    private CancellationTokenSource? _latencyLifetime;
    private string _latencyProgress = string.Empty;

    private void SetRuntimeStatus(string key, string? diagnosticCode = null)
    {
        _runtimeStatusFactory = () => diagnosticCode is null ? _localization.GetString(key)
            : RuntimeFailureDiagnostics.Format(diagnosticCode, _localization.GetString, _localization.GetString(key));
        RuntimeStatusText = _runtimeStatusFactory();
    }

    /// <summary>Localization provider used by visible text.</summary>
    private readonly IProxiesLocalization _localization;

    /// <summary>Proxy node catalog used for refreshes.</summary>
    private readonly IProxyNodeCatalog _catalog;

    /// <summary>Latency tester used by the test-latency command.</summary>
    private readonly IProxyLatencyTester _latencyTester;

    /// <summary>Runtime controller used for strategy groups and provider resources.</summary>
    private readonly IProxyRuntimeController _runtimeController;

    /// <summary>Log sink used for command outcomes.</summary>
    private readonly IProxiesLog _log;

    /// <summary>Reports unexpected page-load failures.</summary>
    private readonly IApplicationErrorSink _errorSink;

    /// <summary>Maps runtime and catalog models to UI-only display rows.</summary>
    private readonly IModelDisplayMapper _displayMapper;

    /// <summary>Raw proxy node state retained for latency commands.</summary>
    private IReadOnlyList<ProxyNode> _proxyNodeModels = [];
    private IReadOnlyList<ProxyNode> _catalogNodes = [];

    /// <summary>Backing field for <see cref="ProxyNodes"/>.</summary>
    private IReadOnlyList<ProxyNodeDisplay> _proxyNodes = [];

    /// <summary>Backing field for <see cref="ProxyGroups"/>.</summary>
    private IReadOnlyList<MihomoProxyGroupDisplay> _proxyGroups = [];

    /// <summary>Backing field for <see cref="ProviderResources"/>.</summary>
    private readonly ObservableCollection<MihomoProviderResourceDisplay> _providerResources = [];

    /// <summary>Backing field for <see cref="RuntimeStatusText"/>.</summary>
    private string _runtimeStatusText = string.Empty;

    /// <summary>Initializes a proxies view model.</summary>
    /// <param name="localization">Localization provider. Must not be null.</param>
    /// <param name="catalog">Proxy node catalog. Must not be null.</param>
    /// <param name="latencyTester">Latency tester. Must not be null.</param>
    /// <param name="log">Log sink. Must not be null.</param>
    /// <param name="errorSink">Unexpected error sink. Must not be null.</param>
    /// <param name="displayMapper">UI display row mapper. Must not be null.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public ProxiesViewModel(
        IProxiesLocalization localization,
        IProxyNodeCatalog catalog,
        IProxyLatencyTester latencyTester,
        IProxiesLog log,
        IApplicationErrorSink errorSink,
        IModelDisplayMapper displayMapper)
        : this(
            localization,
            catalog,
            latencyTester,
            EmptyProxyRuntimeController.Instance,
            log,
            errorSink,
            displayMapper)
    {
    }

    /// <summary>Initializes a proxies view model.</summary>
    /// <param name="localization">Localization provider. Must not be null.</param>
    /// <param name="catalog">Proxy node catalog. Must not be null.</param>
    /// <param name="latencyTester">Latency tester. Must not be null.</param>
    /// <param name="runtimeController">Runtime controller. Must not be null.</param>
    /// <param name="log">Log sink. Must not be null.</param>
    /// <param name="errorSink">Unexpected error sink. Must not be null.</param>
    /// <param name="displayMapper">UI display row mapper. Must not be null.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public ProxiesViewModel(
        IProxiesLocalization localization,
        IProxyNodeCatalog catalog,
        IProxyLatencyTester latencyTester,
        IProxyRuntimeController runtimeController,
        IProxiesLog log,
        IApplicationErrorSink errorSink,
        IModelDisplayMapper displayMapper)
    {
        _localization = localization ?? throw new ArgumentNullException(nameof(localization));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _latencyTester = latencyTester ?? throw new ArgumentNullException(nameof(latencyTester));
        _runtimeController = runtimeController ?? throw new ArgumentNullException(nameof(runtimeController));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _errorSink = errorSink ?? throw new ArgumentNullException(nameof(errorSink));
        _displayMapper = displayMapper ?? throw new ArgumentNullException(nameof(displayMapper));

        RefreshNodesCommand = new AsyncRelayCommand(
            RefreshNodesAsync,
            _errorSink,
            operationName: "proxies-refresh-nodes");
        TestLatencyCommand = new AsyncRelayCommand(
            TestLatencyAsync,
            _errorSink,
            operationName: "proxies-test-latency");
        // A stop request must not queue behind the measurement it is meant to cancel.
        CancelLatencyCommand = new AsyncRelayCommand(
            _ => _latencyLifetime?.CancelAsync() ?? Task.CompletedTask, _errorSink, operationName: "proxies-cancel-latency");
        TestLatencyCommand.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AsyncRelayCommand.IsRunning))
            {
                OnPropertyChanged(nameof(PageStatusText));
            }
        };
        _providerResources.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasProviderResources));
            OnPropertyChanged(nameof(HasNoProviderResources));
        };
        RefreshRuntimeCommand = new AsyncRelayCommand(
            RefreshRuntimeAsync,
            _errorSink,
            operationName: "proxies-refresh-runtime");
        SelectProxyCommand = new AsyncRelayCommand(
            SelectProxyCommandAsync,
            _errorSink,
            operationName: "proxies-select");
        UpdateProviderCommand = new AsyncRelayCommand(
            UpdateProviderCommandAsync,
            _errorSink,
            operationName: "proxies-update-provider");
        SetRuntimeStatus("ProxyNodes.Status.RuntimeNotRefreshed");
    }

    /// <summary>Gets the page title text.</summary>
    /// <value>Localized page title; never null.</value>
    public string PageTitleText => _localization.GetString("Nav.ProxyNodes");

    /// <summary>Gets the page description text.</summary>
    /// <value>Localized page description; never null.</value>
    public string DescriptionText => _localization.GetString("Page.ProxyNodes.Description");

    /// <summary>Gets the refresh command label.</summary>
    /// <value>Localized command label; never null.</value>
    public string RefreshNodesText => _localization.GetString("Command.Refresh");

    /// <summary>Gets the runtime refresh command label.</summary>
    /// <value>Localized command label; never null.</value>
    public string RefreshRuntimeText => _localization.GetString("ProxyNodes.Command.RefreshRuntime");

    /// <summary>Gets the latency-test command label.</summary>
    /// <value>Localized command label; never null.</value>
    public string TestLatencyText => _localization.GetString("Command.TestLatency");

    public string CancelLatencyText => _localization.GetString("Command.Cancel");

    public AsyncRelayCommand CancelLatencyCommand { get; }

    /// <summary>Gets the runtime strategy groups section title.</summary>
    /// <value>Localized section title.</value>
    public string ProxyGroupsSectionTitleText => _localization.GetString("ProxyNodes.Section.StrategyGroups");

    /// <summary>Gets the provider resources section title.</summary>
    /// <value>Localized section title.</value>
    public string ProviderResourcesSectionTitleText => _localization.GetString("ProxyNodes.Section.Resources");

    /// <summary>Gets the localized empty-state explanations for each list.</summary>
    public string EmptyNodesText => _localization.GetString("ProxyNodes.Empty.Nodes");

    /// <summary>Gets the explanation shown when no strategy groups are available.</summary>
    public string EmptyGroupsText => _localization.GetString("ProxyNodes.Empty.Groups");

    /// <summary>Gets the explanation shown when no resources are available.</summary>
    public string EmptyResourcesText => _localization.GetString("ProxyNodes.Empty.Resources");

    /// <summary>Gets whether the node list contains any rows.</summary>
    public bool HasProxyNodes => ProxyNodes.Count > 0;

    /// <summary>Gets whether the node empty state is visible.</summary>
    public bool HasNoProxyNodes => !HasProxyNodes;

    /// <summary>Gets whether the strategy group list contains any rows.</summary>
    public bool HasProxyGroups => ProxyGroups.Count > 0;

    /// <summary>Gets whether the strategy group empty state is visible.</summary>
    public bool HasNoProxyGroups => !HasProxyGroups;

    /// <summary>Gets whether the resource list contains any rows.</summary>
    public bool HasProviderResources => ProviderResources.Count > 0;

    /// <summary>Gets whether the resource empty state is visible.</summary>
    public bool HasNoProviderResources => !HasProviderResources;

    /// <summary>Shows ongoing latency work without replacing the last runtime observation.</summary>
    public string PageStatusText => TestLatencyCommand.IsRunning
        ? _localization.GetString("Master.LatencyDialog.Running") + _latencyProgress
        : RuntimeStatusText;

    /// <summary>Gets the visible proxy nodes.</summary>
    /// <value>Read-only node list; never null.</value>
    public IReadOnlyList<ProxyNodeDisplay> ProxyNodes
    {
        get => _proxyNodes;
        private set
        {
            if (SetProperty(ref _proxyNodes, value))
            {
                OnPropertyChanged(nameof(HasProxyNodes));
                OnPropertyChanged(nameof(HasNoProxyNodes));
            }
        }
    }

    /// <summary>Gets runtime strategy groups.</summary>
    /// <value>Runtime strategy groups; never null.</value>
    public IReadOnlyList<MihomoProxyGroupDisplay> ProxyGroups
    {
        get => _proxyGroups;
        private set
        {
            if (SetProperty(ref _proxyGroups, value))
            {
                OnPropertyChanged(nameof(HasProxyGroups));
                OnPropertyChanged(nameof(HasNoProxyGroups));
            }
        }
    }

    /// <summary>Gets runtime provider resources.</summary>
    /// <value>Runtime provider resources; never null.</value>
    public IReadOnlyList<MihomoProviderResourceDisplay> ProviderResources => _providerResources;

    /// <summary>Gets runtime operation status text.</summary>
    /// <value>Status text; never null.</value>
    public string RuntimeStatusText
    {
        get => _runtimeStatusText;
        private set
        {
            if (SetProperty(ref _runtimeStatusText, value))
            {
                OnPropertyChanged(nameof(PageStatusText));
            }
        }
    }

    /// <summary>Gets the command that refreshes nodes from the catalog.</summary>
    /// <value>Asynchronous refresh command.</value>
    public AsyncRelayCommand RefreshNodesCommand { get; }

    /// <summary>Gets the command that tests latency for visible nodes.</summary>
    /// <value>Asynchronous latency command.</value>
    public AsyncRelayCommand TestLatencyCommand { get; }

    /// <summary>Gets the command that refreshes runtime strategy groups and providers.</summary>
    /// <value>Asynchronous runtime refresh command.</value>
    public AsyncRelayCommand RefreshRuntimeCommand { get; }

    /// <summary>Gets the command that selects a proxy for a runtime strategy group.</summary>
    /// <value>Asynchronous runtime selection command.</value>
    public AsyncRelayCommand SelectProxyCommand { get; }

    /// <summary>Gets the command that updates a provider resource.</summary>
    /// <value>Asynchronous provider update command.</value>
    public AsyncRelayCommand UpdateProviderCommand { get; }

    /// <summary>Loads catalog and runtime state through the explicit page lifecycle.</summary>
    /// <param name="cancellationToken">Cancels this page-load attempt.</param>
    /// <returns>A task that completes after both snapshots have been applied.</returns>
    public async Task LoadAsync(CancellationToken cancellationToken)
    {
        await RefreshNodesAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        await RefreshRuntimeAsync(cancellationToken);
    }

    /// <summary>Forgets old proxy and provider objects before loading the new data directory.</summary>
    public Task ReloadForDataChangeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _proxyNodeModels = [];
        _catalogNodes = [];
        ProxyNodes = [];
        ProxyGroups = [];
        _providerResources.Clear();
        SetRuntimeStatus("ProxyNodes.Status.RuntimeNotRefreshed");
        return LoadAsync(cancellationToken);
    }

    /// <summary>Refreshes visible proxy nodes without blocking the UI thread.</summary>
    /// <param name="cancellationToken">Cancels this catalog read.</param>
    /// <returns>A task that completes after the isolated snapshot is applied.</returns>
    public Task RefreshNodesAsync(CancellationToken cancellationToken)
    {
        return ViewModelLoadExecutor.ExecuteAsync(
            _catalog.GetNodes,
            nodes =>
            {
                _catalogNodes = nodes;
                ApplyProxyNodes(nodes);
            },
            _errorSink,
            "proxies-refresh-nodes",
            cancellationToken);
    }

    /// <summary>Tests latency for visible proxy nodes and updates the list.</summary>
    /// <param name="cancellationToken">Cancels remaining latency tests when requested.</param>
    /// <returns>A task that completes after latency testing and logging finish.</returns>
    /// <remarks>
    /// Cancellation semantics: Passed through to the latency tester.
    /// Thread / reentrancy: UI callers should use <see cref="TestLatencyCommand"/> to prevent reentrancy.
    /// </remarks>
    public async Task TestLatencyAsync(CancellationToken cancellationToken)
    {
        if (_latencyLifetime is not null) { return; }
        cancellationToken.ThrowIfCancellationRequested();
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _latencyLifetime = lifetime;
        try
        {
            IReadOnlyList<ProxyNode> original = _proxyNodeModels;
            ProxyLatencyProgress progress = new();
            Task<IReadOnlyList<ProxyNode>> batch = _latencyTester.TestNodesAsync(original, progress, lifetime.Token);
            // Sample on the UI context. Do not queue one dispatcher callback per node.
            int displayed = -1;
            while (!batch.IsCompleted)
            {
                await Task.WhenAny(batch, Task.Delay(TimeSpan.FromMilliseconds(250), CancellationToken.None));
                int completed = progress.Completed;
                int total = progress.Total;
                if (batch.IsCompleted || lifetime.IsCancellationRequested || total <= 0 || displayed == completed) { continue; }
                displayed = completed;
                _latencyProgress = string.Create(CultureInfo.CurrentCulture, $" {completed:N0} / {total:N0}");
                OnPropertyChanged(nameof(PageStatusText));
            }
            IReadOnlyList<ProxyNode> testedNodes = await batch;
            lifetime.Token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(original, _proxyNodeModels)) { return; }
            ApplyProxyNodes(testedNodes);
            _log.Append("Info", "ProxyNodes", string.Format(CultureInfo.CurrentCulture, _localization.GetString("Master.LatencyDialog.Completed.Format"), testedNodes.Count), null);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            // The explicit Cancel button keeps the last completed batch and the runtime status.
        }
        catch (Exception exception) when (
            exception is OperationCanceledException or InvalidOperationException or TimeoutException or System.IO.IOException or System.Net.Http.HttpRequestException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            SetRuntimeStatus("Master.LatencyDialog.Failed");
            _log.Append("Warning", "ProxyNodes", _localization.GetString("Master.LatencyDialog.Failed"), exception.GetType().Name);
        }
        finally
        {
            _latencyLifetime = null;
            _latencyProgress = string.Empty;
        }
    }

    /// <summary>Refreshes runtime strategy groups and provider resources from mihomo.</summary>
    /// <param name="cancellationToken">Cancels the refresh.</param>
    /// <returns>A task that completes after the runtime state is loaded.</returns>
    public async Task RefreshRuntimeAsync(CancellationToken cancellationToken)
    {
        try
        {
            bool isActive = await _runtimeController.IsRuntimeActiveAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!isActive)
            {
                RestoreCatalogNodes();
                ProxyGroups = [];
                _providerResources.Clear();
                SetRuntimeStatus("ProxyNodes.Status.RuntimeStopped");
                return;
            }

            await LoadRuntimeAsync(cancellationToken);
            SetRuntimeStatus("ProxyNodes.Status.RuntimeRefreshed");
        }
        catch (Exception exception) when (
            exception is OperationCanceledException
                or InvalidOperationException
                or System.Net.Http.HttpRequestException
                or System.Text.Json.JsonException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            RestoreCatalogNodes();
            ProxyGroups = [];
            _providerResources.Clear();
            SetRuntimeStatus("ProxyNodes.Status.RuntimeUnavailable");
            _log.Append("Warning", "ProxyNodes", RuntimeStatusText, exception.Message);
        }
    }

    /// <summary>Selects a proxy for a runtime strategy group and refreshes runtime state.</summary>
    /// <param name="group">Strategy group.</param>
    /// <param name="proxyName">Selected proxy name. Must not be null.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>A task that completes after selection and refresh finish.</returns>
    /// <remarks>
    /// The selector control changes its own value before the request runs. After any failure the
    /// published rows are rebuilt from the best available evidence: a fresh runtime read when the
    /// request itself failed, otherwise the selection mihomo accepted. A selector therefore never
    /// keeps showing an unapplied value, and a later switch back to the previous proxy is not
    /// mistaken for a no-op against a stale <see cref="MihomoProxyGroupDisplay.CurrentSelection"/>.
    /// </remarks>
    public async Task SelectProxyAsync(MihomoProxyGroup group, string proxyName, CancellationToken cancellationToken)
    {
        bool accepted = false;
        try
        {
            await _runtimeController.SelectProxyAsync(group.Name, proxyName, cancellationToken);
            accepted = true;
            await LoadRuntimeAsync(cancellationToken);
            SetRuntimeStatus("ProxyNodes.Status.SelectionApplied");
            _log.Append("Info", "ProxyNodes", RuntimeStatusText, $"{group.Name} -> {proxyName}");
        }
        catch (Exception exception) when (
            IsExpectedSelectionFailure(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            string code = RuntimeFailureDiagnostics.ExtractCode(
                exception,
                RuntimeFailureDiagnostics.ControllerUnavailable);
            await RestoreObservedSelectionAsync(group.Name, accepted ? proxyName : null, cancellationToken);
            SetRuntimeStatus("ProxyNodes.Status.RuntimeUnavailable", code);
            _log.Append("Warning", "ProxyNodes", RuntimeStatusText, code);
        }
    }

    private static bool IsExpectedSelectionFailure(Exception exception) =>
        exception is OperationCanceledException
            or InvalidOperationException
            or ArgumentException
            or System.IO.IOException
            or UnauthorizedAccessException
            or System.Net.Http.HttpRequestException
            or System.Text.Json.JsonException
        && !ExceptionGraphClassifier.IsProcessFatal(exception);

    /// <summary>Republishes strategy rows after a selection failure so every selector rebinds to observed state.</summary>
    /// <param name="groupName">Group whose selection was requested.</param>
    /// <param name="acceptedSelection">Selection mihomo accepted before the refresh failed, or null when the request failed.</param>
    /// <param name="cancellationToken">Page cancellation; caller cancellation propagates without publishing.</param>
    private async Task RestoreObservedSelectionAsync(string groupName, string? acceptedSelection, CancellationToken cancellationToken)
    {
        if (acceptedSelection is null)
        {
            // The request may or may not have reached mihomo; only a fresh read can tell.
            try
            {
                await LoadRuntimeAsync(cancellationToken);
                return;
            }
            catch (Exception exception) when (
                IsExpectedSelectionFailure(exception)
                && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
            {
                // Fall back to the last observed rows below; the original failure remains the reported cause.
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        List<MihomoProxyGroup> observed = new(ProxyGroups.Count);
        foreach (MihomoProxyGroupDisplay row in ProxyGroups)
        {
            observed.Add(acceptedSelection is not null && string.Equals(row.Model.Name, groupName, StringComparison.Ordinal)
                ? row.Model with { CurrentSelection = acceptedSelection }
                : row.Model);
        }

        // New row instances make each selector re-read CurrentSelection instead of keeping its local value.
        ProxyGroups = MapProxyGroups(observed);
    }

    /// <summary>Updates one provider and refreshes runtime resources.</summary>
    /// <param name="provider">Provider resource to update.</param>
    /// <param name="cancellationToken">Cancels the update.</param>
    /// <returns>A task that completes after update and refresh finish.</returns>
    public async Task UpdateProviderAsync(MihomoProviderResource provider, CancellationToken cancellationToken)
    {
        try
        {
            await _runtimeController.UpdateProviderAsync(provider, cancellationToken);
            await LoadRuntimeAsync(cancellationToken);
            MihomoProviderResourceDisplay? updated = ProviderResources.FirstOrDefault(row =>
                row.Model.Kind == provider.Kind && StringComparer.Ordinal.Equals(row.Model.Name, provider.Name));
            if (updated is null)
            {
                throw new StableRuntimeDiagnosticException(RuntimeFailureDiagnostics.ProviderUpdateFailed,
                    "The updated provider is absent from the runtime snapshot.");
            }

            bool empty = updated.Model.ItemCount == 0;
            SetRuntimeStatus(empty ? "ProxyNodes.Status.ProviderUpdatedEmpty" : "ProxyNodes.Status.ProviderUpdated");
            _log.Append(empty ? "Warning" : "Info", "ProxyNodes", RuntimeStatusText, provider.Name);
        }
        catch (Exception exception) when (
            exception is OperationCanceledException
                or InvalidOperationException
                or ArgumentException
                or System.Net.Http.HttpRequestException
                or System.Text.Json.JsonException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            string code = RuntimeFailureDiagnostics.ExtractCode(
                exception,
                RuntimeFailureDiagnostics.ProviderUpdateFailed);
            SetRuntimeStatus("ProxyNodes.Status.RuntimeUnavailable", code);
            _log.Append("Warning", "ProxyNodes", RuntimeStatusText, code);
        }
    }

    private void RestoreCatalogNodes()
    {
        if (_catalogNodes.Any(node => node.Protocol.StartsWith("PROVIDER/", StringComparison.Ordinal))
            && _proxyNodeModels.Any(node => node.ProviderName is not null))
        {
            ApplyProxyNodes(_catalogNodes);
        }
    }

    private async Task LoadRuntimeAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<MihomoProxyGroup> groups =
            await _runtimeController.GetProxyGroupsAsync(cancellationToken);
        IReadOnlyList<MihomoProviderResource> providers =
            await _runtimeController.GetProviderResourcesAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        ProxyGroups = MapProxyGroups(groups);
        ApplyProviderResources(MapProviderResources(providers));
        if (_catalogNodes.Any(node => node.Protocol.StartsWith("PROVIDER/", StringComparison.Ordinal)))
        {
            ApplyProxyNodes([.. ProxyNode.ExpandProviderMembers(_catalogNodes, providers).Select(_latencyTester.ApplyLastMeasurement)]);
        }
    }

    /// <summary>Selects a proxy from a command parameter tuple.</summary>
    private Task SelectProxyCommandAsync(object? parameter, CancellationToken cancellationToken)
    {
        return parameter is ProxyGroupSelectionRequest request
            ? SelectProxyAsync(request.Group, request.ProxyName, cancellationToken)
            : Task.CompletedTask;
    }

    /// <summary>Updates one provider from a command parameter.</summary>
    private Task UpdateProviderCommandAsync(object? parameter, CancellationToken cancellationToken)
    {
        return parameter is MihomoProviderResourceDisplay provider
            ? UpdateProviderAsync(provider.Model, cancellationToken)
            : Task.CompletedTask;
    }

    private void ApplyProxyNodes(IReadOnlyList<ProxyNode> nodes)
    {
        _proxyNodeModels = nodes;
        List<ProxyNodeDisplay> rows = new(nodes.Count);
        foreach (ProxyNode node in nodes)
        {
            ProxyNodeDisplay row = _displayMapper.Map(node);
            row.LatencyDisplay = ProxyNodeDisplay.FormatLatency(node, _localization.GetString);
            rows.Add(row);
        }

        ProxyNodes = rows;
    }

    private IReadOnlyList<MihomoProxyGroupDisplay> MapProxyGroups(
        IReadOnlyList<MihomoProxyGroup> groups)
    {
        List<MihomoProxyGroupDisplay> rows = new(groups.Count);
        foreach (MihomoProxyGroup group in groups)
        {
            MihomoProxyGroupDisplay row = _displayMapper.Map(group);
            row.TypeDisplay = FormatGroupType(group);
            rows.Add(row);
        }

        return rows;
    }

    private string FormatGroupType(MihomoProxyGroup group)
    {
        string? key = group.Type switch
        {
            "Selector" => "ProxyNodes.GroupType.Selector",
            "URLTest" => "ProxyNodes.GroupType.UrlTest",
            "Fallback" => "ProxyNodes.GroupType.Fallback",
            "LoadBalance" => "ProxyNodes.GroupType.LoadBalance",
            "Relay" => "ProxyNodes.GroupType.Relay",
            "Unknown" or "" => "ProxyNodes.GroupType.Unknown",
            _ => null,
        };
        return key is null ? _displayMapper.MapText(group.Type) : _localization.GetString(key);
    }

    private IReadOnlyList<MihomoProviderResourceDisplay> MapProviderResources(
        IReadOnlyList<MihomoProviderResource> providers)
    {
        List<MihomoProviderResourceDisplay> rows = new(providers.Count);
        foreach (MihomoProviderResource provider in providers)
        {
            MihomoProviderResourceDisplay row = _displayMapper.Map(provider);
            row.UpdateActionText = $"{_localization.GetString("Command.Update")} · {row.NameDisplay}";
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>Retains matching rows so a resource refresh preserves list position and keyboard focus.</summary>
    private void ApplyProviderResources(IReadOnlyList<MihomoProviderResourceDisplay> rows)
    {
        for (int index = 0; index < rows.Count; index++)
        {
            MihomoProviderResourceDisplay updated = rows[index];
            int existingIndex = index;
            while (existingIndex < _providerResources.Count
                && (_providerResources[existingIndex].Model.Kind != updated.Model.Kind
                    || !StringComparer.Ordinal.Equals(_providerResources[existingIndex].Model.Name, updated.Model.Name)))
            {
                existingIndex++;
            }

            if (existingIndex == _providerResources.Count)
            {
                _providerResources.Insert(index, updated);
                continue;
            }

            if (existingIndex != index)
            {
                _providerResources.Move(existingIndex, index);
            }

            _providerResources[index].UpdateFrom(updated);
        }

        while (_providerResources.Count > rows.Count)
        {
            _providerResources.RemoveAt(_providerResources.Count - 1);
        }
    }
}
