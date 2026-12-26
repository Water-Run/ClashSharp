extern alias Product;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using EditorControls = Product::ClashSharp.Presentation.Dialogs.MasterInfoTilePresetControls;
using TilePreview = Product::ClashSharp.Presentation.Layout.MasterInfoTileDragPreview;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    private async Task CheckTileLayoutControlsAsync()
    {
        EditorControls presets = new(key => "first/" + key, 14);
        GridViewItem target = new() { Width = 120, Height = 60, Content = "Tile" };
        StackPanel layout = new();
        layout.Children.Add(presets.Header);
        layout.Children.Add(presets.Row);
        layout.Children.Add(target);
        Canvas overlay = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        ContentPresenter content = new();
        ScaleTransform scale = new();
        Border border = new() { Child = content, RenderTransform = scale };
        overlay.Children.Add(border);
        TilePreview preview = new(overlay, border, scale, content);
        Grid root = new();
        root.Children.Add(layout);
        root.Children.Add(overlay);
        Window window = new() { Content = root, Title = "Clash# isolated tile layout validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => target.ActualWidth > 0 && presets.Picker.ActualWidth > 0);
            presets.Picker.Items.Add("layout");
            presets.Picker.SelectedIndex = 0;
            presets.NameBox.Text = "My tiles";
            presets.RefreshLocalization(key => "second/" + key);
            Require(presets.Picker.SelectedIndex == 0 && presets.NameBox.Text == "My tiles", "preset-localization-lost-draft");
            Require(AutomationProperties.GetName(presets.Picker) == presets.Header.Text
                && AutomationProperties.GetName(presets.Delete) == "second/Master.Preset.Delete", "preset-accessibility-labels");
            Require(ReferenceEquals(presets.Save.Flyout, presets.SaveFlyout), "preset-save-flyout-disconnected");

            layout.Width = 340;
            presets.RefreshLocalization(key => key == "Master.Preset.SaveAs"
                ? "Als benutzerdefinierte Vorlage speichern" : "third/" + key);
            await WaitAsync(() => presets.Row.ActualWidth > 0 && presets.Row.ActualWidth <= 340);
            foreach (FlowDirection flow in new[] { FlowDirection.LeftToRight, FlowDirection.RightToLeft })
            {
                layout.FlowDirection = flow;
                layout.UpdateLayout();
                foreach (Control control in new Control[] { presets.Save, presets.Picker, presets.Delete })
                {
                    double left = control.TransformToVisual(layout).TransformPoint(default).X;
                    Require(control.ActualWidth > 0 && left >= -1 && left + control.ActualWidth <= layout.ActualWidth + 1,
                        "preset-action-out-of-bounds");
                }
            }
            layout.FlowDirection = FlowDirection.LeftToRight;
            presets.RestoreFlyout.ShowAt(presets.Picker);
            await WaitAsync(() => presets.ConfirmRestore.ActualWidth > 0);
            presets.RefreshLocalization(key => "fourth/" + key);
            Require(AutomationProperties.GetName(presets.ConfirmRestore) == "fourth/Master.Preset.RestoreDefaults"
                && presets.NameBox.Text == "My tiles", "restore-confirmation-lost-language-or-draft");
            presets.RestoreFlyout.Hide();
            await WaitAsync(() => !presets.RestoreFlyout.IsOpen);
            layout.Width = double.NaN;
            layout.UpdateLayout();
            DataTemplate template = (DataTemplate)XamlReader.Load(
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><TextBlock Text=\"{Binding}\" /></DataTemplate>");
            Point anchor = new(12, 8);
            preview.Show(target, template, "Tile", anchor);
            preview.MoveTo(new Point(90, 75), anchor);
            preview.SetMoving();
            Require(overlay.Visibility == Visibility.Visible && Equals(content.Content, "Tile")
                && border.Width == target.ActualWidth && border.Height == target.ActualHeight
                && Canvas.GetLeft(border) == 78 && Canvas.GetTop(border) == 67, "tile-preview-anchor");
            Task settling = preview.SettleAsync(target, CancellationToken.None);
            preview.Clear();
            await settling.WaitAsync(TimeSpan.FromSeconds(2));
            Require(overlay.Visibility == Visibility.Collapsed && content.Content is null, "tile-preview-not-cleared");
            preview.Show(target, template, "Next", anchor);
            Require(overlay.Visibility == Visibility.Visible && Equals(content.Content, "Next"), "tile-preview-cannot-reopen");
            _results.Add(new { name = "tile-layout-controls", passed = true, narrowWidth = 340, mirrored = true, restoreConfirmation = true, nativeInputInjected = false });
        }
        finally
        {
            preview.Clear();
            window.Close();
        }
    }
}
