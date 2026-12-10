using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;
using ClashSharp.Settings;

namespace ClashSharp.ViewModel;

internal sealed partial class MasterControlViewModel
{
    public Task SetHeroStatusSlotAsync(int slotIndex, MasterHeroStatusItemKind kind, CancellationToken cancellationToken)
    {
        return SaveTileLayoutAsync(async () =>
        {
            if (slotIndex < 0 || slotIndex >= _heroStatusItems.Count) { return; }
            MasterHeroStatusItemKind[] layout = _heroStatusItems.Select(static item => item.Kind).ToArray();
            int existingIndex = Array.IndexOf(layout, kind);
            if (existingIndex >= 0 && existingIndex != slotIndex) { layout[existingIndex] = layout[slotIndex]; }
            layout[slotIndex] = kind;
            ApplyHeroStatusLayout(await _heroStatusLayout.SaveLayoutAsync(layout, cancellationToken));
        }, () => ApplyHeroStatusLayout(_heroStatusLayout.GetLayout()), cancellationToken);
    }

    public Task ResetHeroStatusLayoutAsync(CancellationToken cancellationToken)
    {
        return SaveTileLayoutAsync(async () =>
            ApplyHeroStatusLayout(await _heroStatusLayout.ResetLayoutAsync(cancellationToken)),
            () => ApplyHeroStatusLayout(_heroStatusLayout.GetLayout()), cancellationToken);
    }

    /// <summary>Awaits persistence before publishing the selected tile layout.</summary>
    /// <summary>Gets the saved layout template list in display order.</summary>
    public IReadOnlyList<MasterInfoTilePresetEntry> InfoTilePresetEntries => _infoTileLayout.GetPresets();

    /// <summary>Persists the layout template list; independent of the visible tile layout.</summary>
    /// <param name="entries">Templates in display order.</param>
    /// <param name="cancellationToken">Editor operation lifetime.</param>
    public Task<IReadOnlyList<MasterInfoTilePresetEntry>> SaveInfoTilePresetsAsync(
        IEnumerable<MasterInfoTilePresetEntry> entries,
        CancellationToken cancellationToken) => _infoTileLayout.SavePresetsAsync(entries, cancellationToken);

    /// <summary>Restores the built-in layout template list, removing saved custom templates.</summary>
    /// <param name="cancellationToken">Editor operation lifetime.</param>
    public Task<IReadOnlyList<MasterInfoTilePresetEntry>> RestoreDefaultInfoTilePresetsAsync(CancellationToken cancellationToken) =>
        _infoTileLayout.RestoreDefaultPresetsAsync(cancellationToken);

    public Task SetVisibleInfoTileIdsAsync(IEnumerable<string> tileIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tileIds);
        string[] requested = tileIds.ToArray();
        string[] available = _infoTiles.Select(static tile => tile.Id).ToArray();
        return SaveTileLayoutAsync(async () =>
            ApplyInfoTileLayout(await _infoTileLayout.SaveLayoutAsync(requested, available, cancellationToken)),
            () => ApplyInfoTileLayout(_infoTileLayout.GetLayout(available)), cancellationToken);
    }

    /// <summary>Restores only uncommitted native drag order after an accepted page action finishes or is cancelled.</summary>
    public void RestoreCommittedInfoTileOrder()
    {
        ApplyInfoTileLayout(_committedInfoTileIds);
    }

    /// <summary>Moves one visible tile onto another tile's position without persisting the new order.</summary>
    /// <param name="tileId">Identifier of the tile the user is dragging.</param>
    /// <param name="targetTileId">Identifier of the tile whose position the dragged tile takes.</param>
    /// <returns>True when the published order changed.</returns>
    /// <remarks>
    /// Long-press reordering moves tiles while the pointer stays down and commits once on release,
    /// so this method only republishes the local order; persistence stays with
    /// <see cref="SetVisibleInfoTileIdsAsync"/>.
    /// </remarks>
    internal bool MoveVisibleInfoTile(string tileId, string targetTileId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tileId);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetTileId);
        int sourceIndex = -1;
        int targetIndex = -1;
        for (int index = 0; index < _visibleInfoTiles.Count; index++)
        {
            string candidate = _visibleInfoTiles[index].Id;
            if (StringComparer.Ordinal.Equals(candidate, tileId))
            {
                sourceIndex = index;
            }
            else if (StringComparer.Ordinal.Equals(candidate, targetTileId))
            {
                targetIndex = index;
            }
        }

        if (sourceIndex < 0 || targetIndex < 0 || sourceIndex == targetIndex)
        {
            return false;
        }

        _visibleInfoTiles.Move(sourceIndex, targetIndex);
        return true;
    }

    private async Task SaveTileLayoutAsync(Func<Task> save, Action reconcile, CancellationToken cancellationToken)
    {
        await _layoutSaveGate.WaitAsync(cancellationToken);
        try
        {
            IsSavingTileLayout = true;
            SetLocalizedMessage(nameof(OperationErrorText), null);
            try
            {
                await save();
            }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                if (!ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
                {
                    SetLocalizedOperationError("Application.UnexpectedError");
                }
                try
                {
                    // A notification may fail after persistence. Re-read; never blindly restore old settings.
                    reconcile();
                }
                catch (Exception readFailure) when (!ExceptionGraphClassifier.IsProcessFatal(readFailure))
                {
                    SetLocalizedOperationError("Application.UnexpectedError");
                    throw new AggregateException(exception, readFailure);
                }
                throw;
            }
        }
        finally
        {
            try { IsSavingTileLayout = false; }
            finally { _layoutSaveGate.Release(); }
        }
    }
}
