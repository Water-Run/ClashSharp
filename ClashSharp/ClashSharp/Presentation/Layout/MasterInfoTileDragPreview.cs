using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.Foundation;

namespace ClashSharp.Presentation.Layout;

/// <summary>Owns the drag overlay and resolves any pending drop animation when the preview is cleared.</summary>
internal sealed class MasterInfoTileDragPreview(Canvas overlay, Border preview, ScaleTransform scale, ContentPresenter content)
{
    private Storyboard? _dropAnimation;
    private Storyboard? _pickUpAnimation;
    private TaskCompletionSource? _dropCompletion;

    internal Canvas Overlay { get; } = overlay;

    internal void Show(GridViewItem container, DataTemplate itemTemplate, object tile, Point anchor)
    {
        content.ContentTemplate = itemTemplate;
        content.Content = tile;
        preview.Width = container.ActualWidth;
        preview.Height = container.ActualHeight;
        scale.CenterX = anchor.X;
        scale.CenterY = anchor.Y;
        scale.ScaleX = scale.ScaleY = 1;
        preview.Opacity = 1;
        Overlay.Visibility = Visibility.Visible;
        Storyboard pickUp = new();
        AddMotion(pickUp, scale, nameof(ScaleTransform.ScaleX), MasterTileMotionPolicy.PickUpScale);
        AddMotion(pickUp, scale, nameof(ScaleTransform.ScaleY), MasterTileMotionPolicy.PickUpScale);
        _pickUpAnimation = pickUp;
        pickUp.Begin();
    }

    internal void SetMoving() => preview.Opacity = MasterTileMotionPolicy.DragOpacity;

    internal void MoveTo(Point pointer, Point anchor)
    {
        Canvas.SetLeft(preview, pointer.X - anchor.X);
        Canvas.SetTop(preview, pointer.Y - anchor.Y);
    }

    internal async Task SettleAsync(GridViewItem container, CancellationToken lifetime)
    {
        double scaleX = scale.ScaleX;
        double scaleY = scale.ScaleY;
        _pickUpAnimation?.Stop();
        _pickUpAnimation = null;
        scale.ScaleX = scaleX;
        scale.ScaleY = scaleY;
        Rect target = container.TransformToVisual(Overlay)
            .TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
        Storyboard animation = new();
        AddMotion(animation, preview, "(Canvas.Left)", target.X);
        AddMotion(animation, preview, "(Canvas.Top)", target.Y);
        AddMotion(animation, preview, nameof(UIElement.Opacity), 1);
        double finalScale = 1;
        AddMotion(animation, scale, nameof(ScaleTransform.ScaleX), finalScale);
        AddMotion(animation, scale, nameof(ScaleTransform.ScaleY), finalScale);
        AddMotion(animation, scale, nameof(ScaleTransform.CenterX), container.ActualWidth / 2);
        AddMotion(animation, scale, nameof(ScaleTransform.CenterY), container.ActualHeight / 2);
        TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _dropCompletion = completion;
        _dropAnimation = animation;
        animation.Completed += (_, _) => completion.TrySetResult();
        animation.Begin();
        try
        {
            await completion.Task.WaitAsync(TimeSpan.FromSeconds(1), lifetime);
        }
        catch (TimeoutException)
        {
            // Occlusion or a disconnected presentation surface must not strand a drop.
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            // The page lifetime ended while rendering the drop.
        }
    }

    internal void Clear()
    {
        _dropAnimation?.Stop();
        _pickUpAnimation?.Stop();
        _pickUpAnimation = null;
        _dropCompletion?.TrySetResult();
        _dropAnimation = null;
        _dropCompletion = null;
        Overlay.Visibility = Visibility.Collapsed;
        content.Content = null;
    }

    private static void AddMotion(Storyboard owner, DependencyObject target, string property, double value)
    {
        DoubleAnimation animation = new()
        {
            To = value,
            Duration = TimeSpan.FromMilliseconds(MasterTileMotionPolicy.ReleaseMilliseconds),
            EnableDependentAnimation = true,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        owner.Children.Add(animation);
    }
}
