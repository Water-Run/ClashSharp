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

    /// <summary>Only an explicit button press can pin the current winner or release a pin.</summary>
    public async Task TogglePinAsync(MihomoProxyGroupDisplay row)
    {
        if (!row.Model.SupportsPinning || !viewModel.ProxyGroups.Contains(row) || _pending.ContainsKey(row)) { return; }
        Choice choice = new(row.CurrentSelection);
        _pending[row] = choice;
        try
        {
            await operations.RunAsync(token =>
            {
                if (!viewModel.ProxyGroups.Contains(row)) { return Task.CompletedTask; }
                return row.IsPinned ? viewModel.ClearFixedProxyAsync(row.Model, token)
                    : viewModel.SelectProxyAsync(row.Model, row.CurrentSelection, token);
            });
        }
        finally
        {
            if (ReferenceEquals(_pending.GetValueOrDefault(row), choice)) { _pending.Remove(row); }
        }
    }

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
