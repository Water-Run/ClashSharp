using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ViewModel;

namespace ClashSharp.Presentation.Lifecycle;

/// <summary>Keeps the preferred order for one editor invocation. Checked IDs come from the unfiltered option list.</summary>
internal sealed class MasterInfoTileEditorDraft(MasterControlViewModel viewModel, Func<IEnumerable<string>> getSelectedIds)
{
    private string[]? _preferredOrder;

    internal void PreferOrder(IEnumerable<string> order) => _preferredOrder = order.ToArray();

    internal List<string> GetOrder()
    {
        string[] selected = getSelectedIds().ToArray();
        HashSet<string> remaining = new(selected, StringComparer.Ordinal);
        IEnumerable<string> preferred = _preferredOrder ?? viewModel.VisibleInfoTiles.Select(static tile => tile.Id);
        List<string> ordered = [];
        foreach (string id in preferred.Concat(selected))
        {
            if (remaining.Remove(id))
            {
                ordered.Add(id);
            }
        }
        return ordered;
    }

    internal Task CompleteAsync(bool save, CancellationToken cancellationToken)
    {
        if (!save)
        {
            return Task.CompletedTask;
        }
        cancellationToken.ThrowIfCancellationRequested();
        return viewModel.SetVisibleInfoTileIdsAsync(GetOrder(), cancellationToken);
    }
}
