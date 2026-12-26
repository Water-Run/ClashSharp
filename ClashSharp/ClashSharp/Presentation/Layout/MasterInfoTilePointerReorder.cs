using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Components;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.ViewModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace ClashSharp.Presentation.Layout;

/// <summary>Translates dashboard grid input into tile activation and page-scoped layout edits.</summary>
internal sealed class MasterInfoTilePointerReorder(
    GridView grid, ScrollViewer viewport, MasterInfoTileDragPreview preview,
    MasterControlViewModel viewModel, Func<CancellationToken?> getReadyLifetime,
    Func<Guid?> getGeneration, IApplicationErrorSink errorSink, Func<IReadOnlyList<string>, Task> persistOrderAsync)
{
    private MasterInfoTileReorderSession? _drag;
    private Pointer? _pointer;
    private string? _tileId;
    private Point _pressPoint;
    private Point _previewOffset;
    private Point _lastGridPoint;
    private Point _lastOverlayPoint;
    private DispatcherQueueTimer? _scrollTimer;
    private bool _transferringCapture;
    private bool _suppressClick;
    private bool _settling;
    private bool _previewMoving;

    internal bool SuppressesItemClick => _drag is not null || _pointer is not null || _suppressClick;

    private async Task CompleteInfoTileReorderAsync(bool acceptedMove)
    {
        MasterInfoTileReorderSession? drag = _drag;
        // Release owns this decision even if the preview is cleared while the write is pending.
        _drag = null;
        if (drag is null)
        {
            RestoreInfoTileOrderWithMotion();
        }
        else
        {
            await drag.CompleteAsync(acceptedMove, getReadyLifetime(), getGeneration,
                viewModel.VisibleInfoTiles.Select(static tile => tile.Id), persistOrderAsync, RestoreInfoTileOrderWithMotion);
        }
        grid.DispatcherQueue.TryEnqueue(RefreshInfoTileFocusAppearance);
    }

    internal void Cancel()
    {
        ResetInfoTilePointerReorder();
        if (_drag is not null)
        {
            _drag = null;
            RestoreInfoTileOrderWithMotion();
            grid.DispatcherQueue.TryEnqueue(RefreshInfoTileFocusAppearance);
        }
    }

    /// <summary>Registers input handlers once on the grid owned by this page instance.</summary>
    internal void Attach()
    {
        // Observe handled mouse events as the grid temporarily owns capture during a reorder.
        grid.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(InfoTileGrid_PointerPressed), true);
        grid.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(InfoTileGrid_PointerMoved), true);
        grid.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(InfoTileGrid_PointerReleased), true);
        grid.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler(InfoTileGrid_PointerCanceled), true);
        grid.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(InfoTileGrid_PointerCaptureLost), true);
        grid.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(InfoTileGrid_KeyDown), true);
        grid.GotFocus += InfoTileGrid_GotFocus;
    }

    private void InfoTileGrid_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // Touch and pen keep the native scroll, tap and press-and-hold context gestures.
        // A left mouse hold remains a click until actual movement starts a reorder.
        if (e.Pointer.PointerDeviceType != PointerDeviceType.Mouse) { return; }
        if (_settling || _pointer is not null || _drag is not null
            || getReadyLifetime() is null || !viewModel.CanEditTileLayout)
        {
            return;
        }

        PointerPoint point = e.GetCurrentPoint(grid);
        if (!point.Properties.IsLeftButtonPressed
            || FindInfoTileAt(point.Position) is not GridViewItem { Content: MasterControlInfoTileViewModel tile } container)
        {
            return;
        }

        _pointer = e.Pointer;
        _tileId = tile.Id;
        _pressPoint = _lastGridPoint = point.Position;
        _lastOverlayPoint = e.GetCurrentPoint(preview.Overlay).Position;
        Rect bounds = GetInfoTileBounds(container);
        _previewOffset = new Point(point.Position.X - bounds.X, point.Position.Y - bounds.Y);
        // The item is now the only child input owner. Release its capture before the grid
        // takes the pointer, so movement remains routed even after the source slot moves.
        _transferringCapture = true;
        bool captured;
        try
        {
            container.ReleasePointerCapture(e.Pointer);
            captured = grid.CapturePointer(e.Pointer);
        }
        finally { _transferringCapture = false; }
        if (!captured) { ResetInfoTilePointerReorder(); return; }
        container.UseSystemFocusVisuals = false;
        container.Focus(FocusState.Pointer);
        (container.ContentTemplateRoot as MasterInfoTile)?.BeginPressFeedback(
            new Point(point.Position.X - bounds.X, point.Position.Y - bounds.Y));
        e.Handled = true;
    }

    private void InfoTileGrid_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_pointer?.PointerId != e.Pointer.PointerId) { return; }
        if (!viewModel.CanEditTileLayout || getReadyLifetime() is null) { Cancel(); return; }
        PointerPoint point = e.GetCurrentPoint(grid);
        _lastGridPoint = point.Position;
        _lastOverlayPoint = e.GetCurrentPoint(preview.Overlay).Position;
        if (_drag is null)
        {
            double x = point.Position.X - _pressPoint.X;
            double y = point.Position.Y - _pressPoint.Y;
            if (!MasterTileMotionPolicy.ShouldStartMouseDrag(x, y))
            {
                if (FindInfoTileContainer(_tileId)?.ContentTemplateRoot is MasterInfoTile pressed)
                {
                    pressed.UpdatePressFeedback(e.GetCurrentPoint(pressed).Position);
                }
                return;
            }
            if (!point.Properties.IsLeftButtonPressed)
            {
                Cancel();
                return;
            }
            BeginInfoTilePointerReorder();
        }

        if (_drag is null) { return; }
        e.Handled = true;
        double moveX = point.Position.X - _pressPoint.X;
        double moveY = point.Position.Y - _pressPoint.Y;
        if (!_previewMoving && MasterTileMotionPolicy.ShouldStartMouseDrag(moveX, moveY))
        {
            _previewMoving = true;
            preview.SetMoving();
        }
        UpdateInfoTilePointerPreview();
        MoveInfoTilePointerTarget();
    }

    private void MoveInfoTilePointerTarget()
    {
        if (FindInfoTileAt(_lastGridPoint) is GridViewItem { Content: MasterControlInfoTileViewModel target }
            && _tileId is string sourceId && !StringComparer.Ordinal.Equals(sourceId, target.Id))
        {
            Dictionary<string, Point> positions = CaptureInfoTilePositions();
            if (viewModel.MoveVisibleInfoTile(sourceId, target.Id))
            {
                grid.UpdateLayout();
                AnimateInfoTileReflow(positions);
                UpdateInfoTileReorderAppearance();
            }
        }
    }

    private void BeginInfoTilePointerReorder()
    {
        if (_pointer is null || !viewModel.CanEditTileLayout || getReadyLifetime() is not CancellationToken lifetime
            || FindInfoTileContainer(_tileId) is not GridViewItem { Content: MasterControlInfoTileViewModel tile } container)
        {
            Cancel();
            return;
        }

        _drag = new MasterInfoTileReorderSession(viewModel.VisibleInfoTiles.Select(static tile => tile.Id), getGeneration(), lifetime);
        _suppressClick = true;
        _previewMoving = false;
        preview.Show(container, grid.ItemTemplate, tile, _previewOffset);
        (container.ContentTemplateRoot as MasterInfoTile)?.ResetPointerFeedback();
        UpdateInfoTilePointerPreview();
        UpdateInfoTileReorderAppearance();
        DispatcherQueueTimer scrollTimer = grid.DispatcherQueue.CreateTimer();
        scrollTimer.Interval = TimeSpan.FromMilliseconds(50);
        scrollTimer.Tick += (_, _) => ScrollInfoTilePointerIntoView();
        _scrollTimer = scrollTimer;
        scrollTimer.Start();
    }

    private void ScrollInfoTilePointerIntoView()
    {
        if (_drag is null) { return; }
        Point viewportPoint = preview.Overlay.TransformToVisual(viewport).TransformPoint(_lastOverlayPoint);
        if (viewportPoint.X < 0 || viewportPoint.X > viewport.ActualWidth) { return; }
        double delta = viewportPoint.Y < 40 ? -16 : viewportPoint.Y > viewport.ActualHeight - 40 ? 16 : 0;
        double offset = Math.Clamp(viewport.VerticalOffset + delta, 0, viewport.ScrollableHeight);
        if (delta == 0 || Math.Abs(offset - viewport.VerticalOffset) < 1) { return; }
        viewport.ChangeView(null, offset, null, disableAnimation: true);
        grid.DispatcherQueue.TryEnqueue(() =>
        {
            if (_drag is null) { return; }
            _lastGridPoint = preview.Overlay.TransformToVisual(grid).TransformPoint(_lastOverlayPoint);
            MoveInfoTilePointerTarget();
            UpdateInfoTileReorderAppearance();
        });
    }

    private async void InfoTileGrid_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_pointer?.PointerId != e.Pointer.PointerId) { return; }
        Point position = e.GetCurrentPoint(grid).Position;
        bool dragging = _drag is not null;
        GridViewItem? clicked = !dragging ? FindInfoTileAt(position) : null;
        bool inside = position.X >= 0 && position.Y >= 0
            && position.X <= grid.ActualWidth && position.Y <= grid.ActualHeight;
        Point viewportPoint = e.GetCurrentPoint(viewport).Position;
        inside &= viewportPoint.X >= 0 && viewportPoint.Y >= 0
            && viewportPoint.X <= viewport.ActualWidth && viewportPoint.Y <= viewport.ActualHeight;
        string? tileId = _tileId;
        _suppressClick = true;
        e.Handled = true;
        if (dragging)
        {
            // A drop is accepted at release. Its visual settles independently; a later
            // tap or rendering suspension must not turn that accepted move into a cancel.
            Pointer pointer = _pointer;
            _pointer = null;
            _scrollTimer?.Stop();
            grid.ReleasePointerCapture(pointer);
            _settling = true;
            try
            {
                Task settling = inside ? SettleInfoTilePreviewAsync() : Task.CompletedTask;
                Task commit = CompleteInfoTileReorderAsync(inside);
                await Task.WhenAll(settling, commit);
            }
            catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
            {
                try { await errorSink.ReportAsync(new ApplicationError("master-tile-drop", failure), CancellationToken.None); }
                catch (Exception reporting) when (!ExceptionGraphClassifier.IsProcessFatal(reporting))
                {
                    System.Diagnostics.Debug.WriteLine($"Clash# tile error reporting failed ({reporting.GetType().Name}).");
                }
            }
            finally
            {
                ResetInfoTilePointerReorder();
                _settling = false;
            }
        }
        else
        {
            ResetInfoTilePointerReorder();
            if (clicked is { Content: MasterControlInfoTileViewModel tile, ContentTemplateRoot: MasterInfoTile control }
                && StringComparer.Ordinal.Equals(tile.Id, tileId))
            {
                control.Activate();
            }
        }
    }

    private void InfoTileGrid_PointerCanceled(object sender, PointerRoutedEventArgs e)
    {
        if (!_transferringCapture && _pointer?.PointerId == e.Pointer.PointerId) { Cancel(); }
    }

    private void InfoTileGrid_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (_transferringCapture || _pointer?.PointerId != e.Pointer.PointerId) { return; }
        Pointer pointer = _pointer;
        grid.DispatcherQueue.TryEnqueue(() =>
        {
            if (ReferenceEquals(_pointer, pointer)
                && grid.PointerCaptures?.Any(candidate => candidate.PointerId == pointer.PointerId) != true)
            {
                Cancel();
            }
        });
    }

    private void InfoTileGrid_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != Windows.System.VirtualKey.Escape
            || _pointer is null && !_settling) { return; }
        _suppressClick = true;
        Cancel();
        e.Handled = true;
    }

    private GridViewItem? FindInfoTileContainer(string? tileId) => tileId is null ? null
        : viewModel.VisibleInfoTiles.Where(tile => StringComparer.Ordinal.Equals(tile.Id, tileId))
            .Select(tile => grid.ContainerFromItem(tile) as GridViewItem).FirstOrDefault();

    private Rect GetInfoTileBounds(GridViewItem container) =>
        container.TransformToVisual(grid).TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));

    private GridViewItem? FindInfoTileAt(Point position) => viewModel.VisibleInfoTiles
        .Select(tile => grid.ContainerFromItem(tile) as GridViewItem)
        .FirstOrDefault(container => container is not null && GetInfoTileBounds(container).Contains(position));

    private void UpdateInfoTilePointerPreview()
    {
        Point position = grid.TransformToVisual(preview.Overlay).TransformPoint(_lastGridPoint);
        preview.MoveTo(position, _previewOffset);
    }

    private void UpdateInfoTileReorderAppearance()
    {
        foreach (MasterControlInfoTileViewModel tile in viewModel.VisibleInfoTiles)
        {
            if (grid.ContainerFromItem(tile) is not GridViewItem container) { continue; }
            bool source = StringComparer.Ordinal.Equals(tile.Id, _tileId);
            container.Opacity = source ? 0 : 1;
            container.UseSystemFocusVisuals = false;

        }
    }

    private Task SettleInfoTilePreviewAsync()
    {
        if (FindInfoTileContainer(_tileId) is not GridViewItem container || getReadyLifetime() is not CancellationToken lifetime)
        {
            return Task.CompletedTask;
        }
        grid.UpdateLayout();
        return preview.SettleAsync(container, lifetime);
    }

    private void ResetInfoTilePointerReorder()
    {
        Pointer? pointer = _pointer;
        _pointer = null;
        _tileId = null;
        _scrollTimer?.Stop();
        _scrollTimer = null;
        if (pointer is not null) { grid.ReleasePointerCapture(pointer); }
        preview.Clear();
        foreach (MasterControlInfoTileViewModel tile in viewModel.VisibleInfoTiles)
        {
            if (grid.ContainerFromItem(tile) is GridViewItem container)
            {
                container.Opacity = 1;
                container.UseSystemFocusVisuals = container.FocusState == FocusState.Keyboard;
                if (container.ContentTemplateRoot is MasterInfoTile control)
                {
                    control.ResetPointerFeedback();
                }
            }
        }
        if (!grid.DispatcherQueue.TryEnqueue(() => _suppressClick = false)) { _suppressClick = false; }
    }

    private Dictionary<string, Point> CaptureInfoTilePositions()
    {
        Dictionary<string, Point> positions = new(StringComparer.Ordinal);
        foreach (MasterControlInfoTileViewModel tile in viewModel.VisibleInfoTiles)
        {
            if (grid.ContainerFromItem(tile) is not GridViewItem { ContentTemplateRoot: MasterInfoTile control } container) { continue; }
            Rect bounds = GetInfoTileBounds(container);
            Point offset = control.ReflowOffset;
            positions[tile.Id] = new Point(bounds.X + offset.X, bounds.Y + offset.Y);
        }
        return positions;
    }

    private void AnimateInfoTileReflow(IReadOnlyDictionary<string, Point> previous)
    {
        // Layout slots remain stable for hit testing. Only the content moves, retargeted
        // from its current rendered position when the pointer crosses another slot.
        foreach (MasterControlInfoTileViewModel tile in viewModel.VisibleInfoTiles)
        {
            if (StringComparer.Ordinal.Equals(tile.Id, _tileId)
                || !previous.TryGetValue(tile.Id, out Point old)
                || grid.ContainerFromItem(tile) is not GridViewItem { ContentTemplateRoot: MasterInfoTile control } container) { continue; }
            Rect bounds = GetInfoTileBounds(container);
            control.ReflowFrom(old.X - bounds.X, old.Y - bounds.Y);
        }
    }

    private void RestoreInfoTileOrderWithMotion()
    {
        if (getReadyLifetime() is null)
        {
            viewModel.RestoreCommittedInfoTileOrder();
            return;
        }
        string[] before = viewModel.VisibleInfoTiles.Select(static tile => tile.Id).ToArray();
        Dictionary<string, Point> positions = CaptureInfoTilePositions();
        viewModel.RestoreCommittedInfoTileOrder();
        if (before.SequenceEqual(viewModel.VisibleInfoTiles.Select(static tile => tile.Id), StringComparer.Ordinal)) { return; }
        grid.UpdateLayout();
        AnimateInfoTileReflow(positions);
    }

    private void RefreshInfoTileFocusAppearance()
    {
        foreach (MasterControlInfoTileViewModel tile in viewModel.VisibleInfoTiles)
        {
            if (grid.ContainerFromItem(tile) is GridViewItem container)
            {
                container.UseSystemFocusVisuals = container.FocusState == FocusState.Keyboard;
            }
        }
    }

    private void InfoTileGrid_GotFocus(object sender, RoutedEventArgs e)
    {
        for (DependencyObject? node = e.OriginalSource as DependencyObject;
            node is not null && !ReferenceEquals(node, grid); node = VisualTreeHelper.GetParent(node))
        {
            if (node is not GridViewItem container) { continue; }
            bool keyboard = container.FocusState == FocusState.Keyboard;
            container.UseSystemFocusVisuals = keyboard;
            return;
        }
    }

}
