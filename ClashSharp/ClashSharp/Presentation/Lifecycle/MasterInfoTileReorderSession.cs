using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ClashSharp.Presentation.Lifecycle;

/// <summary>Binds a tile drag to the page lifetime and data generation that supplied its original order.</summary>
internal sealed class MasterInfoTileReorderSession(IEnumerable<string> initialOrder, Guid? generation, CancellationToken lifetime)
{
    private readonly string[] _initialOrder = initialOrder.ToArray();

    internal async Task CompleteAsync(
        bool accepted, CancellationToken? currentLifetime, Func<Guid?> getGeneration, IEnumerable<string> visibleOrder,
        Func<IReadOnlyList<string>, Task> persistAsync, Action restoreCommittedOrder)
    {
        if (!accepted || lifetime.IsCancellationRequested || currentLifetime != lifetime || getGeneration() != generation)
        {
            restoreCommittedOrder();
            return;
        }

        // Capture the requested order before the page action queue can yield.
        string[] requested = visibleOrder.ToArray();
        if (_initialOrder.SequenceEqual(requested, StringComparer.Ordinal))
        {
            return;
        }
        try
        {
            await persistAsync(requested);
        }
        finally
        {
            // The queue can decline or cancel a write. Re-read the current committed layout in every case.
            restoreCommittedOrder();
        }
    }
}
