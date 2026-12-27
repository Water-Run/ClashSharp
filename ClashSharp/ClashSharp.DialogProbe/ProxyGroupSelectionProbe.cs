extern alias Product;
using System.Net.Http;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using Adapters = Product::ClashSharp.Presentation.Adapters;
using Lifecycle = Product::ClashSharp.Presentation.Lifecycle;
using M = Product::ClashSharp.Model;
using V = Product::ClashSharp.ViewModel;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    private async Task CheckProxyGroupSelectionAsync(string output)
    {
        SelectorRuntime runtime = new();
        ProbeSink errors = new();
        Product::ClashSharp.Service.LocalizationService localization = new() { CurrentLanguage = ClashSharp.Model.AppLanguage.SimplifiedChinese };
        V.ProxiesViewModel model = new(new Adapters.ProxiesLocalizationAdapter(localization), runtime, runtime,
            runtime, runtime, errors, new V.ModelDisplayMapper(static text => text));
        await model.RefreshRuntimeAsync(CancellationToken.None);
        Lifecycle.PageOperationSession queue = new(errors, "proxy-selector");
        Lifecycle.ProxyGroupSelectionSession selections = new(model, queue);
        Page page = ReadPage("Proxies", model);
        Window window = new() { Content = page, Title = "Clash# isolated proxy selector" };
        List<Task> requests = [];
        window.Activate();
        try
        {
            ListView list = (ListView)page.FindName("ProxyGroupsList");
            await WaitAsync(() => CurrentSelector() is { ActualWidth: > 0, SelectedItem: "A" });
            ComboBox initial = CurrentSelector()!;
            initial.SelectionChanged += OnChoice;
            initial.SelectedItem = "B";
            await WaitAsync(() => runtime.Writes.Count == 1);
            initial.SelectedItem = "A";
            runtime.Release.TrySetResult();
            await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(10));
            Require(runtime.Writes.SequenceEqual(["B", "A"]), "selector-return-choice-lost");
            await WaitAsync(() => CurrentSelector()?.SelectedItem is "A");
            initial.SelectionChanged -= OnChoice;

            ComboBox refreshed = CurrentSelector()!;
            object previousRow = refreshed.DataContext;
            refreshed.SelectionChanged += OnChoice;
            runtime.Reject = true;
            refreshed.SelectedItem = "B";
            await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(10));
            await WaitAsync(() => CurrentSelector() is { SelectedItem: "A" } restored
                && !ReferenceEquals(restored.DataContext, previousRow));
            refreshed.SelectionChanged -= OnChoice;
            Require(runtime.Writes.SequenceEqual(["B", "A", "B"]) && runtime.Warnings == 1 && errors.Errors.Count == 0,
                "selector-rejection-duplicated");
            _results.Add(new { name = "proxy-group-selection", passed = true, writes = runtime.Writes, restored = true, simulatedController = true });

            Task batch = model.TestLatencyCommand.ExecuteAsync(null);
            Button cancel = (Button)page.FindName("CancelLatencyButton");
            try
            {
                await WaitAsync(() => cancel.IsEnabled && cancel.ActualWidth > 0
                    && model.PageStatusText.Contains("2 / 50", StringComparison.Ordinal));
                cancel.Command.Execute(null);
                await batch.WaitAsync(TimeSpan.FromSeconds(10));
                await WaitAsync(() => cancel.Visibility == Visibility.Collapsed);
                Require(errors.Errors.Count == 0 && runtime.Warnings == 1, "latency-cancel-reported-as-error");
            }
            finally
            {
                await model.CancelLatencyCommand.ExecuteAsync(null);
                await batch;
            }
            runtime.Reject = false;
            runtime.Automatic = true;
            await model.RefreshRuntimeAsync(default);
            double scale = page.XamlRoot.RasterizationScale;
            window.AppWindow.ResizeClient(new SizeInt32((int)(520 * scale), (int)(620 * scale)));
            Button? PinButton() => Descendants<Button>(list).FirstOrDefault(button =>
                ReferenceEquals(button.DataContext, model.ProxyGroups.Single()) && button.Visibility == Visibility.Visible
                && button.ActualWidth > 0 && AutomationProperties.GetName(button) == model.ProxyGroups.Single().PinActionText);
            await WaitAsync(() => PinButton() is not null && CurrentSelector()?.ActualWidth > 60);
            V.MihomoProxyGroupDisplay automatic = model.ProxyGroups.Single();
            Require(automatic.CanPin && !string.IsNullOrWhiteSpace(automatic.PinActionText), "automatic-pin-label");
            await selections.TogglePinAsync(automatic);
            await WaitAsync(() => PinButton() is not null && model.ProxyGroups.Single().IsPinned);
            var pinned = model.ProxyGroups.Single();
            Require(pinned.PinActionText != automatic.PinActionText && pinned.PinStatusText.Contains('A', StringComparison.Ordinal),
                "automatic-release-label");
            runtime.FailLatency = true;
            string observed = model.RuntimeStatusText;
            await model.TestLatencyCommand.ExecuteAsync(null);
            await WaitAsync(() => Descendants<InfoBar>(page).Any(bar => bar.IsOpen && bar.Message == model.LatencyFailureText));
            Require(model.PageStatusText == observed && model.HasLatencyFailure, "latency-failure-lost-runtime-status");
            await CapturePageAsync(page, output, "proxy-pinned-light");
            page.RequestedTheme = ElementTheme.Dark;
            page.FlowDirection = FlowDirection.RightToLeft;
            localization.CurrentLanguage = ClashSharp.Model.AppLanguage.Persian;
            model.RefreshLocalization();
            await WaitAsync(() => PinButton() is not null && CurrentSelector()?.ActualWidth > 60);
            await CapturePageAsync(page, output, "proxy-pinned-dark-rtl");
            await selections.TogglePinAsync(pinned);
            await WaitAsync(() => PinButton() is not null && model.ProxyGroups.Single().CanPin);
            Require(runtime.Clears == 1 && errors.Errors.Count == 0, "pin-not-cleared");
            _results.Add(new
            {
                name = "automatic-group-and-latency-warning",
                passed = true,
                productionMarkup = true,
                simulatedController = true,
                pinned = true,
                released = true,
                rtl = true
            });
            await CheckProviderRefreshViewportAsync(page, output, model, runtime);
            await CheckLatencyResultsViewportAsync(window);

            ComboBox? CurrentSelector() => Descendants<ComboBox>(list)
                .FirstOrDefault(control => ReferenceEquals(control.DataContext, model.ProxyGroups.Single()));
        }
        finally
        {
            runtime.Release.TrySetResult();
            queue.Cancel();
            try { await Task.WhenAll(requests); }
            finally { window.Close(); }
        }

        void OnChoice(object sender, SelectionChangedEventArgs args)
        {
            if (sender is ComboBox { DataContext: V.MihomoProxyGroupDisplay row, SelectedItem: string proxy })
            {
                requests.Add(selections.SelectAsync(row, proxy));
            }
        }
    }

    private async Task CheckLatencyResultsViewportAsync(Window window)
    {
        ListView results = Product::ClashSharp.Presentation.Dialogs.MasterControlDiagnosticsPresenter
            .CreateLatencyResultsList("Latency results");
        V.ProxyNodeDisplay[] entries = [.. Enumerable.Range(0, 5000).Select(i =>
            new V.ProxyNodeDisplay(new M.ProxyNode($"Exit {i}", "HTTP", default, 42), $"Exit {i}")
            { LatencyDisplay = "HTTPS · 42 ms" })];
        results.ItemsSource = entries;
        results.Visibility = Visibility.Visible;
        Grid host = new() { Width = 340 };
        host.Children.Add(results);
        window.Content = host;
        await WaitAsync(() => results.ContainerFromIndex(0) is ListViewItem { ActualHeight: > 0 });
        int realized = Descendants<ListViewItem>(results).Count();
        Require(realized is > 0 and < 100 && results.ActualHeight <= 201, "latency-list-not-virtualized");
        host.FlowDirection = FlowDirection.RightToLeft;
        results.ScrollIntoView(entries[^1]);
        await WaitAsync(() => Descendants<TextBlock>(results).Any(t => t.Text == "Exit 4999" && t.ActualWidth > 0));
        Require(Descendants<TextBlock>(results).Any(t => t.Text == "HTTPS · 42 ms" && t.ActualWidth > 0),
            "latency-values-not-realized");
        _results.Add(new { name = "latency-results-viewport", passed = true, items = entries.Length, realized, rtlLastVisible = true });
    }

    private async Task CheckProviderRefreshViewportAsync(Page page, string output, V.ProxiesViewModel model, SelectorRuntime runtime)
    {
        runtime.ShowProviders = true;
        await model.RefreshNodesCommand.ExecuteAsync(null);
        var list = (ListView)page.FindName("ProviderResourcesList");
        var remote = model.ProviderResources.Single(item => item.Model.Name == "Office");
        var inline = model.ProviderResources.Single(item => item.Model.Name == "Local");
        Button? Refresh(V.MihomoProviderResourceDisplay row) => Descendants<Button>(list).FirstOrDefault(control =>
            ReferenceEquals(control.DataContext, row) && AutomationProperties.GetName(control) == row.UpdateActionText);
        await WaitAsync(() => Refresh(remote) is { IsEnabled: true, ActualWidth: > 24 }
            && Refresh(inline) is { IsEnabled: false, ActualWidth: > 24 });
        Button button = Refresh(remote)!;
        Require(button.Focus(FocusState.Keyboard), "provider-refresh-focus");
        button.StartBringIntoView();
        await WaitAsync(() => ReferenceEquals(FocusManager.GetFocusedElement(page.XamlRoot), button));
        await model.UpdateProviderCommand.ExecuteAsync(remote);
        await WaitAsync(() => remote.Model.TunSnapshotIdentity == "after" &&
            model.ProxyNodes.Any(node => node.Model.ConfigurationIdentity == "after"));
        Require(ReferenceEquals(Refresh(remote), button) && ReferenceEquals(FocusManager.GetFocusedElement(page.XamlRoot), button),
            "provider-focus-lost-on-refresh");
        Require(runtime.ProviderUpdates == 1 && !inline.CanUpdate, "unexpected-inline-update");
        await WaitAsync(() => Descendants<TextBlock>(list).Any(text => text.Text == remote.DetailDisplay
            && text.ActualWidth > 0 && !text.IsTextTrimmed));
        Require(Descendants<TextBlock>(list).Any(text => text.Text == remote.KindAndCountText && text.ActualHeight > 0),
            "provider-count-label-missing");
        await CapturePageAsync(page, output, "proxy-provider-dark-rtl");
        _results.Add(new
        {
            name = "proxy-provider-refresh-focus",
            passed = true,
            productionMarkup = true,
            simulatedController = true,
            retainedKeyboardFocus = true,
            inlineDisabled = true,
            rtl = true,
        });
    }

    private sealed class SelectorRuntime : V.IProxyRuntimeController, V.IProxyNodeCatalog, V.IProxyLatencyTester, V.IProxiesLog
    {
        private string _current = "A";
        public List<string> Writes { get; } = [];
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Reject { get; set; }
        public bool Automatic { get; set; }
        public bool FailLatency { get; set; }
        public bool ShowProviders { get; set; }
        public int ProviderUpdates { get; private set; }

        private IReadOnlyList<M.MihomoProviderResource> Providers => !ShowProviders ? [] :
        [
            new M.MihomoProviderResource("Office", M.MihomoProviderKind.Proxy, "Inline", string.Empty, 1, DateTimeOffset.UnixEpoch.AddDays(20700))
            {
                Members = [new(ProviderUpdates == 0 ? "Alpha" : "Beta", "http")],
            },
            new("Local", M.MihomoProviderKind.Proxy, "Inline", string.Empty, 4, null),
            new("Regional routes", M.MihomoProviderKind.Rule, "HTTP", "classical", 12345, DateTimeOffset.UnixEpoch),
        ];
        public int Clears { get; private set; }
        private string _pin = string.Empty;
        public int Warnings { get; private set; }
        public Task<bool> IsRuntimeActiveAsync(CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<(IReadOnlyList<M.MihomoProxyGroup> Groups, IReadOnlyList<M.MihomoProviderResource> Providers)>
            GetProxyRuntimeAsync(CancellationToken cancellationToken) =>
            Task.FromResult<(IReadOnlyList<M.MihomoProxyGroup>, IReadOnlyList<M.MihomoProviderResource>)>(
                ([new("Fixture", Automatic ? "URLTest" : "Selector", _current, ["A", "B"]) { FixedSelection = Automatic ? _pin : null }], Providers));
        public Task ClearFixedProxyAsync(string groupName, CancellationToken cancellationToken)
        {
            if (!Automatic) { throw new InvalidOperationException("unexpected-clear"); }
            _pin = string.Empty;
            Clears++;
            return Task.CompletedTask;
        }
        public async Task SelectProxyAsync(string groupName, string proxyName, CancellationToken cancellationToken)
        {
            Writes.Add(proxyName);
            await Release.Task.WaitAsync(cancellationToken);
            if (Reject) { throw new HttpRequestException("fixture-rejected"); }
            _current = proxyName;
            if (Automatic) { _pin = proxyName; }
        }

        public void Append(string level, string category, string message, string? detail)
        {
            if (level == "Warning") { Warnings++; }
        }
        public Task UpdateProviderAsync(M.MihomoProviderResource provider, CancellationToken cancellationToken)
        {
            if (!ShowProviders || provider.TunSnapshotIdentity != "before") { throw new InvalidOperationException("unexpected-provider-update"); }
            ProviderUpdates++;
            return Task.CompletedTask;
        }

        public IReadOnlyList<M.ProxyNode> GetNodes() => ShowProviders
            ? [new M.ProxyNode("Office", "PROVIDER/HTTP", new("HK", "HK", "hk"), null)
                { ConfigurationIdentity = ProviderUpdates == 0 ? "before" : "after" }]
            : [];
        public async Task<IReadOnlyList<M.ProxyNode>> TestNodesAsync(IReadOnlyList<M.ProxyNode> nodes,
            M.ProxyLatencyProgress? progress, CancellationToken cancellationToken)
        {
            if (FailLatency) { throw new TimeoutException(); }
            progress!.Begin(50);
            progress.CompleteRows(2);
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return nodes;
        }
        public Task<IReadOnlyList<M.ProxyNode>> TestNodesAsync(IReadOnlyList<M.ProxyNode> nodes, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("unexpected-network-test");
    }
}
