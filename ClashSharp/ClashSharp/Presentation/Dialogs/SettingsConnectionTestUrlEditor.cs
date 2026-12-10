using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Validates a local draft of the three connection-test URLs before allowing the dialog to close with Save.</summary>
internal sealed class SettingsConnectionTestUrlEditor
{
    private readonly XamlRoot _root;
    private readonly TextBox _proxy1;
    private readonly TextBox _proxy2;
    private readonly TextBox _direct;
    private readonly InfoBar _validation;
    private readonly ScrollViewer _scroller;
    internal ThemedContentDialog Dialog { get; }

    internal SettingsConnectionTestUrlEditor(XamlRoot root, Func<string, string> getString,
        string proxyUrl1, string proxyUrl2, string directUrl)
    {
        _root = root;
        Dialog = new() { OwnerXamlRoot = root, DefaultButton = ContentDialogButton.Primary };
        StackPanel panel = new() { Spacing = 10 };
        _proxy1 = AddRow(panel, Dialog, () => getString("Settings.ConnectionTestUrl.Proxy1"), proxyUrl1);
        _proxy2 = AddRow(panel, Dialog, () => getString("Settings.ConnectionTestUrl.Proxy2"), proxyUrl2);
        _direct = AddRow(panel, Dialog, () => getString("Settings.ConnectionTestUrl.Direct"), directUrl);
        _validation = new() { Severity = InfoBarSeverity.Error, IsClosable = false };
        panel.Children.Add(_validation);

        HyperlinkButton restore = new() { Name = "RestoreConnectionTestUrlsButton", HorizontalAlignment = HorizontalAlignment.Right };
        restore.Click += (_, _) =>
        {
            _proxy1.Text = SettingsViewModel.DefaultConnectionTestProxyUrl1;
            _proxy2.Text = SettingsViewModel.DefaultConnectionTestProxyUrl2;
            _direct.Text = SettingsViewModel.DefaultConnectionTestDirectUrl;
            _validation.IsOpen = false;
        };
        panel.Children.Add(restore);
        _scroller = new()
        {
            Content = panel,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Dialog.Content = _scroller;
        Dialog.Localize(() =>
        {
            Dialog.Title = getString("Settings.ConnectionTestUrl.Title");
            Dialog.PrimaryButtonText = getString("Command.Save");
            Dialog.CloseButtonText = getString("Command.Cancel");
            restore.Content = getString("Command.Reset");
            _validation.Message = getString("Settings.ConnectionTestUrl.Invalid");
        });
    }

    internal async Task ShowAsync(Func<string, string, string, CancellationToken, Task> saveAsync, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        UpdateBounds();
        _root.Changed += OnViewportChanged;
        Dialog.PrimaryButtonClick += OnSave;
        ContentDialogResult result;
        try { result = await Dialog.ShowManagedAsync(cancellationToken); }
        finally
        {
            Dialog.PrimaryButtonClick -= OnSave;
            _root.Changed -= OnViewportChanged;
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (result == ContentDialogResult.Primary)
        {
            await saveAsync(_proxy1.Text, _proxy2.Text, _direct.Text, cancellationToken);
        }
    }

    private void OnSave(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        int invalid = SettingsViewModel.GetInvalidConnectionTestUrlIndex(_proxy1.Text, _proxy2.Text, _direct.Text);
        args.Cancel = invalid >= 0;
        _validation.IsOpen = args.Cancel;
        if (args.Cancel)
        {
            TextBox field = invalid switch { 0 => _proxy1, 1 => _proxy2, _ => _direct };
            field.Focus(FocusState.Programmatic);
        }
    }

    private void OnViewportChanged(XamlRoot sender, XamlRootChangedEventArgs args) => UpdateBounds();

    private void UpdateBounds()
    {
        var available = DialogViewport.GetAvailableSize(_root);
        _scroller.Width = Math.Min(420, Math.Max(1, available.Width - 80));
        _scroller.MaxHeight = Math.Max(1, available.Height - 220);
    }

    private static TextBox AddRow(StackPanel panel, ThemedContentDialog dialog, Func<string> getLabel, string initial)
    {
        TextBox field = new() { Text = initial };
        TextBlock label = new()
        {
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.WrapWholeWords,
        };
        dialog.Localize(() =>
        {
            label.Text = getLabel();
            AutomationProperties.SetName(field, label.Text);
        });
        panel.Children.Add(label);
        panel.Children.Add(field);
        return field;
    }
}
