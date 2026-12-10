using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ViewModel;

namespace ClashSharp.Presentation.Lifecycle;

/// <summary>Owns one dialog's tile draft and any immediately persisted template edit.</summary>
/// <remarks>All calls run on the editor's UI thread. Closing waits for an already accepted template edit.</remarks>
internal sealed class MasterInfoTileEditorSession(MasterControlViewModel viewModel, Func<IEnumerable<string>> getSelectedIds)
{
    private string[]? _preferredOrder;
    private TaskCompletionSource? _pendingPresetChange;
    private bool _closed;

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

    internal async Task<bool> TryChangePresetAsync(Func<Task<bool>> change)
    {
        if (_closed || _pendingPresetChange is not null)
        {
            return false;
        }

        // Reserve before invoking the callback, including when a control event re-enters synchronously.
        TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingPresetChange = finished;
        try
        {
            return await change();
        }
        finally
        {
            _pendingPresetChange = null;
            finished.SetResult();
        }
    }

    internal async Task CompleteAsync(bool save, CancellationToken cancellationToken)
    {
        _closed = true;
        if (_pendingPresetChange is { } pending)
        {
            await pending.Task;
        }
        if (!save)
        {
            return;
        }
        cancellationToken.ThrowIfCancellationRequested();
        await viewModel.SetVisibleInfoTileIdsAsync(GetOrder(), cancellationToken);
    }
}
