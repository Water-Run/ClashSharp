using System;
using System.Globalization;
using ClashSharp.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Owns the layout preset picker and its name-entry flyout for one tile editor.</summary>
internal sealed class MasterInfoTilePresetControls
{
    internal TextBlock Header { get; }
    internal ComboBox Picker { get; }
    private readonly TextBlock _saveLabel;
    internal Button Save { get; }
    internal Button Delete { get; }
    internal Grid Row { get; }
    private readonly TextBlock _saveTitle;
    internal TextBox NameBox { get; }
    private readonly TextBlock _error;
    internal Button ConfirmSave { get; }
    internal Flyout SaveFlyout { get; }
    internal Flyout RestoreFlyout { get; }
    internal Button ConfirmRestore { get; }
    private readonly Button _cancelRestore;
    private readonly TextBlock _restoreWarning;
    private readonly TextBlock _restoreLabel;
    private string? _errorKey;
    private object? _errorArgument;
    private Func<string, string> _getString;

    internal MasterInfoTilePresetControls(Func<string, string> getString, double scrollGutter)
    {
        _getString = getString;
        Header = new() { Text = getString("Master.Preset.Label"), TextWrapping = TextWrapping.Wrap };
        Picker = new()
        {
            PlaceholderText = getString("Master.Preset.Custom"),
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        AutomationProperties.SetAutomationId(Picker, "InfoTilePresetPicker");
        AutomationProperties.SetName(Picker, Header.Text);

        _saveLabel = new() { Text = getString("Master.Preset.SaveAs"), TextWrapping = TextWrapping.Wrap };
        Grid saveTemplateContent = new() { ColumnSpacing = 8 };
        saveTemplateContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        saveTemplateContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_saveLabel, 1);
        saveTemplateContent.Children.Add(new FontIcon { Glyph = "", FontSize = 14 });
        saveTemplateContent.Children.Add(_saveLabel);
        Save = new() { Content = saveTemplateContent, VerticalAlignment = VerticalAlignment.Stretch };
        AutomationProperties.SetAutomationId(Save, "SaveInfoTilePresetButton");
        AutomationProperties.SetName(Save, _saveLabel.Text);
        Delete = new()
        {
            Content = new FontIcon { Glyph = "", FontSize = 14 },
            Width = 36,
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Stretch,
            IsEnabled = false,
        };
        AutomationProperties.SetAutomationId(Delete, "DeleteInfoTilePresetButton");
        Row = BuildTemplateRow(Picker, Save, Delete, scrollGutter);

        // Save-as flyout: names a template from the current draft; an existing custom name is updated in place.
        _saveTitle = new() { Text = getString("Master.Preset.SaveAs"), MaxWidth = 260, TextWrapping = TextWrapping.Wrap, Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["BodyStrongTextBlockStyle"] };
        NameBox = new()
        {
            PlaceholderText = getString("Master.Preset.NamePlaceholder"),
            MaxLength = MasterInfoTilePresetList.MaximumNameLength,
            Width = 260,
        };
        AutomationProperties.SetAutomationId(NameBox, "InfoTilePresetNameBox");
        AutomationProperties.SetName(NameBox, getString("Master.Preset.NamePlaceholder"));
        _error = new()
        {
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 260,
            Visibility = Visibility.Collapsed,
            Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["SystemFillColorCriticalBrush"],
            Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["CaptionTextBlockStyle"],
        };
        AutomationProperties.SetLiveSetting(_error, Microsoft.UI.Xaml.Automation.Peers.AutomationLiveSetting.Assertive);
        ConfirmSave = new()
        {
            Content = getString("Command.Save"),
            Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["AccentButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Right,
            MinWidth = 96,
        };
        SaveFlyout = BuildSaveTemplateFlyout(_saveTitle, NameBox, _error, ConfirmSave);
        Save.Flyout = SaveFlyout;
        NameBox.TextChanged += (_, _) => ClearError();

        // Reset is persisted even if the surrounding layout editor is cancelled.
        _restoreWarning = new() { TextWrapping = TextWrapping.Wrap };
        _restoreLabel = new() { TextWrapping = TextWrapping.Wrap };
        ConfirmRestore = new() { Content = _restoreLabel, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetAutomationId(ConfirmRestore, "ConfirmRestoreInfoTilePresets");
        _cancelRestore = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        StackPanel confirmation = new() { Spacing = 10, MaxWidth = 280 };
        confirmation.Children.Add(_restoreWarning);
        confirmation.Children.Add(_cancelRestore);
        confirmation.Children.Add(ConfirmRestore);
        RestoreFlyout = new Flyout { Content = confirmation };
        RestoreFlyout.Opened += (_, _) => _cancelRestore.Focus(FocusState.Programmatic);
        _cancelRestore.Click += (_, _) => RestoreFlyout.Hide();
        RefreshLocalization(getString);
    }

    internal void ShowError(string key, object? argument = null)
    {
        _errorKey = key;
        _errorArgument = argument;
        _error.Text = argument is null ? _getString(key) : string.Format(CultureInfo.CurrentCulture, _getString(key), argument);
        _error.Visibility = Visibility.Visible;
    }

    internal void ClearError()
    {
        _errorKey = null;
        _errorArgument = null;
        _error.Visibility = Visibility.Collapsed;
    }

    internal void RefreshLocalization(Func<string, string> getString)
    {
        _getString = getString;
        Header.Text = getString("Master.Preset.Label");
        _restoreWarning.Text = getString("Master.Preset.RestoreWarning");
        _restoreLabel.Text = getString("Master.Preset.RestoreDefaults");
        _cancelRestore.Content = getString("Command.Cancel");
        AutomationProperties.SetName(ConfirmRestore, _restoreLabel.Text);
        if (_errorKey is not null) { ShowError(_errorKey, _errorArgument); }
        AutomationProperties.SetName(Picker, Header.Text);
        Picker.PlaceholderText = getString("Master.Preset.Custom");
        _saveLabel.Text = getString("Master.Preset.SaveAs");
        AutomationProperties.SetName(Save, _saveLabel.Text);
        _saveTitle.Text = _saveLabel.Text;
        NameBox.PlaceholderText = getString("Master.Preset.NamePlaceholder");
        AutomationProperties.SetName(NameBox, NameBox.PlaceholderText);
        ConfirmSave.Content = getString("Command.Save");
        LocalizeDeleteTemplate(getString);
    }

    private void LocalizeDeleteTemplate(Func<string, string> getString)
    {
        string label = getString("Master.Preset.Delete");
        AutomationProperties.SetName(Delete, label);
        ToolTipService.SetToolTip(Delete, label);
    }

    private static Grid BuildTemplateRow(ComboBox templatePicker, Button saveTemplate, Button deleteTemplate, double scrollGutter)
    {
        Grid templateRow = new() { ColumnSpacing = 8, Margin = new Thickness(0, 0, scrollGutter, 0) };
        templateRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.4, GridUnitType.Star) });
        templateRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        templateRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(saveTemplate, 1);
        Grid.SetColumn(deleteTemplate, 2);
        templateRow.Children.Add(templatePicker);
        templateRow.Children.Add(saveTemplate);
        templateRow.Children.Add(deleteTemplate);
        return templateRow;
    }

    private static Flyout BuildSaveTemplateFlyout(TextBlock saveTemplateTitle, TextBox templateName, TextBlock templateError, Button confirmSaveTemplate)
    {
        StackPanel saveTemplatePanel = new() { Spacing = 10 };
        saveTemplatePanel.Children.Add(saveTemplateTitle);
        saveTemplatePanel.Children.Add(templateName);
        saveTemplatePanel.Children.Add(templateError);
        saveTemplatePanel.Children.Add(confirmSaveTemplate);
        return new Flyout { Content = saveTemplatePanel, Placement = FlyoutPlacementMode.BottomEdgeAlignedRight };
    }
}
