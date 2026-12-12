extern alias Product;
using System.Net.Http;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Adapters = Product::ClashSharp.Presentation.Adapters;
using Lifecycle = Product::ClashSharp.Presentation.Lifecycle;
using M = Product::ClashSharp.Model;
using V = Product::ClashSharp.ViewModel;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    private async Task CheckProxyGroupSelectionAsync()
    {
        SelectorRuntime runtime = new();
        ProbeSink errors = new();
        V.ProxiesViewModel model = new(new Adapters.ProxiesLocalizationAdapter(new()), runtime, runtime,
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

    private sealed class SelectorRuntime : V.IProxyRuntimeController, V.IProxyNodeCatalog, V.IProxyLatencyTester, V.IProxiesLog
    {
        private string _current = "A";
        public List<string> Writes { get; } = [];
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Reject { get; set; }
        public int Warnings { get; private set; }
        public Task<bool> IsRuntimeActiveAsync(CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<IReadOnlyList<M.MihomoProxyGroup>> GetProxyGroupsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<M.MihomoProxyGroup>>([new("Fixture", "Selector", _current, ["A", "B"])]);
        public Task<IReadOnlyList<M.MihomoProviderResource>> GetProviderResourcesAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<M.MihomoProviderResource>>([]);
        public async Task SelectProxyAsync(string groupName, string proxyName, CancellationToken cancellationToken)
        {
            Writes.Add(proxyName);
            await Release.Task.WaitAsync(cancellationToken);
            if (Reject) { throw new HttpRequestException("fixture-rejected"); }
            _current = proxyName;
        }

        public void Append(string level, string category, string message, string? detail)
        {
            if (level == "Warning") { Warnings++; }
        }
        public Task UpdateProviderAsync(M.MihomoProviderResource provider, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("unexpected-provider-update");
        public IReadOnlyList<M.ProxyNode> GetNodes() => [];
        public Task<IReadOnlyList<M.ProxyNode>> TestNodesAsync(IReadOnlyList<M.ProxyNode> nodes, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("unexpected-network-test");
    }
}
