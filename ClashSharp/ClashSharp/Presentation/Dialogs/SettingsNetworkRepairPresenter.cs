using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Owns the diagnostic commands accepted by one Windows network repair dialog until they drain.</summary>
internal sealed class SettingsNetworkRepairPresenter(SettingsViewModel viewModel, Func<string, string> getString, IApplicationErrorSink errorSink)
{
    internal async Task ShowAsync(XamlRoot root, CancellationToken cancellationToken)
    {
        using CancellationTokenSource dialogLifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        PageOperationSession diagnostics = new(errorSink, "settings-diagnostic-dialog");
        List<Action> refreshText = [];
        try
        {
            await CenteredDialogOverlay.ShowAsync(
                root, viewModel.WindowsNativeTitleText,
                BuildNetworkRepairPanel(root, diagnostics, refreshText, dialogLifetime.Token),
                getString("Command.Close"), 688, cancellationToken,
                dialog => dialog.Localize(() =>
                {
                    dialog.Title = viewModel.WindowsNativeTitleText;
                    dialog.CloseButtonText = getString("Command.Close");
                    foreach (Action refresh in refreshText) { refresh(); }
                    viewModel.RefreshDiagnosticStatusPresentation();
                }));
        }
        finally
        {
            try { await dialogLifetime.CancelAsync(); }
            finally { await diagnostics.DrainAsync(); }
        }
    }

    /// <summary>Builds the network repair dialog content.</summary>
    /// <returns>Dialog content panel.</returns>
    private ScrollViewer BuildNetworkRepairPanel(XamlRoot root, PageOperationSession diagnostics, List<Action> refreshText, CancellationToken cancellationToken)
    {
        StackPanel panel = new()
        {
            Spacing = 8,
            MinWidth = Math.Max(1, Math.Min(360, DialogViewport.GetAvailableSize(root).Width - 100)),
            MaxWidth = 640,
        };

        AddDiagnosticRow(panel, () => viewModel.WslDiagnosticTitleText, nameof(SettingsViewModel.WslDiagnosticStatusText), "Wsl", diagnostics, refreshText, cancellationToken);
        AddDiagnosticRow(panel, () => viewModel.TerminalDiagnosticTitleText, nameof(SettingsViewModel.TerminalDiagnosticStatusText), "Terminal", diagnostics, refreshText, cancellationToken);
        AddDiagnosticRow(panel, () => viewModel.StoreDiagnosticTitleText, nameof(SettingsViewModel.StoreDiagnosticStatusText), "MicrosoftStore", diagnostics, refreshText, cancellationToken);

        return new ScrollViewer
        {
            Content = panel,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = Math.Max(1, DialogViewport.GetAvailableSize(root).Height - 220),
            Padding = new Thickness(0, 0, 12, 0),
        };
    }

    /// <summary>Adds one diagnostic target row to the dialog panel.</summary>
    /// <param name="panel">Target panel. Must not be null.</param>
    /// <param name="getTitle">Resolves the captured target's display title.</param>
    /// <param name="statusPropertyName">Bindable status property name. Must not be null.</param>
    /// <param name="targetTag">Diagnostic target tag. Must not be null.</param>
    /// <param name="diagnostics">Owns the diagnostic operations accepted by this dialog.</param>
    /// <param name="refreshText">Retains display-only updates for the dialog lifetime.</param>
    /// <param name="cancellationToken">Cancels work when the page leaves the visual tree.</param>
    private void AddDiagnosticRow(
        StackPanel panel,
        Func<string> getTitle,
        string statusPropertyName,
        string targetTag,
        PageOperationSession diagnostics,
        List<Action> refreshText,
        CancellationToken cancellationToken)
    {
        Grid row = new()
        {
            Style = (Style)Application.Current.Resources["ClashSectionRowStyle"],
            Padding = new Thickness(0, 12, 0, 12),
            MinHeight = 68,
            RowSpacing = 8,
        };
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        StackPanel textPanel = new()
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 2,
        };
        TextBlock title = new()
        {
            Text = getTitle(),
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
            TextWrapping = TextWrapping.WrapWholeWords,
        };
        refreshText.Add(() => title.Text = getTitle());
        textPanel.Children.Add(title);

        TextBlock statusText = new()
        {
            Style = (Style)Application.Current.Resources["ClashSecondaryCaptionTextBlockStyle"],
            TextWrapping = TextWrapping.WrapWholeWords,
        };
        statusText.SetBinding(TextBlock.TextProperty, new Binding { Source = viewModel, Path = new PropertyPath(statusPropertyName) });
        textPanel.Children.Add(statusText);
        row.Children.Add(textPanel);

        Grid buttonPanel = new()
        {
            ColumnSpacing = 8,
        };
        bool canRepair = !Distribution.AppDistribution.IsStore;
        for (int index = 0; index < (canRepair ? 3 : 1); index++) { buttonPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
        Grid.SetRow(buttonPanel, 1);
        AddDiagnosticButton(buttonPanel, 0, "\uE9D9", () => viewModel.DiagnoseText, $"{targetTag}:Diagnose", diagnostics, refreshText, cancellationToken);
        if (canRepair)
        {
            AddDiagnosticButton(buttonPanel, 1, "\uE73E", () => viewModel.ApplyText, $"{targetTag}:Apply", diagnostics, refreshText, cancellationToken);
            AddDiagnosticButton(buttonPanel, 2, "\uE72C", () => viewModel.ResetText, $"{targetTag}:Reset", diagnostics, refreshText, cancellationToken);
        }
        row.Children.Add(buttonPanel);

        panel.Children.Add(row);
    }

    /// <summary>Adds one command button to a diagnostic row.</summary>
    private void AddDiagnosticButton(
        Grid panel,
        int column,
        string glyph,
        Func<string> getText,
        string commandParameter,
        PageOperationSession diagnostics,
        List<Action> refreshText,
        CancellationToken cancellationToken)
    {
        Button button = new()
        {
            Name = "WindowsDiagnostic" + commandParameter.Replace(":", string.Empty, StringComparison.Ordinal) + "Button",
            Tag = commandParameter,
            Command = new AsyncRelayCommand(
                _ => diagnostics.RunAsync(
                    token => viewModel.WindowsDiagnosticCommand.ExecuteAsync(commandParameter, token),
                    cancellationToken),
                errorSink,
                operationName: "settings-diagnostic-command"),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };

        Grid content = new()
        {
            ColumnSpacing = 6,
        };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(new FontIcon { Glyph = glyph, FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
        TextBlock label = new() { TextWrapping = TextWrapping.WrapWholeWords, TextAlignment = TextAlignment.Center };
        Grid.SetColumn(label, 1);
        content.Children.Add(label);
        button.Content = content;
        Action refresh = () =>
        {
            label.Text = getText();
            AutomationProperties.SetName(button, label.Text);
            ToolTipService.SetToolTip(button, label.Text);
        };
        refresh();
        refreshText.Add(refresh);
        Grid.SetColumn(button, column);
        panel.Children.Add(button);
    }
}
