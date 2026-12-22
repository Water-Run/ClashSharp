using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClashSharp.ViewModel;

namespace ClashSharp.Presentation.Lifecycle;

/// <summary>Tracks the most recent user choice for each visible selector on the page's UI thread.</summary>
internal sealed class ProxyGroupSelectionSession(ProxiesViewModel viewModel, PageOperationSession operations)
{
    private readonly Dictionary<MihomoProxyGroupDisplay, Choice> _pending = [];

    public async Task SelectAsync(MihomoProxyGroupDisplay row, string proxyName)
    {
        // A refreshed row gets its own initial binding, even if requests from the old row are still queued.
        if (!row.CanSelect || !viewModel.ProxyGroups.Contains(row) || !row.Candidates.Contains(proxyName, StringComparer.Ordinal))
        {
            return;
        }

        // While B is in flight the observed value can still be A. A deliberate return to A must be queued.
        string previous = _pending.GetValueOrDefault(row)?.Name ?? row.CurrentSelection;
        if (StringComparer.Ordinal.Equals(previous, proxyName)) { return; }

        Choice choice = new(proxyName);
        _pending[row] = choice;
        try
        {
            await operations.RunAsync(token => viewModel.SelectProxyAsync(row.Model, proxyName, token));
        }
        finally
        {
            // An older completion cannot clear a later request, including one with the same name.
            if (ReferenceEquals(_pending.GetValueOrDefault(row), choice)) { _pending.Remove(row); }
        }
    }

    private sealed record Choice(string Name);
}
