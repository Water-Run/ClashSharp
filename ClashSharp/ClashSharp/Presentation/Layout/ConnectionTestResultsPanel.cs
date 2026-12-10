using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Shapes;

namespace ClashSharp.Presentation.Layout;

/// <summary>Renders the completed snapshot inline and keeps its localized headers and rows bound.</summary>
internal static class ConnectionTestResultsPanel
{
    internal static StackPanel Build(ConnectionTestDisplay report, SettingsViewModel settings)
    {
        StackPanel panel = new()
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        Grid table = new()
        {
            RowSpacing = 8,
            ColumnSpacing = 12,
        };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        AddConnectionTestHeader(table, settings);

        foreach (ConnectionTestTargetDisplay result in report.Rows)
        {
            AddConnectionTestResultRow(table, result);
        }

        panel.Children.Add(table);
        TextBlock summary = new()
        {
            Style = GetConnectionTestSummaryStyle(report.SummaryState),
            TextWrapping = TextWrapping.WrapWholeWords,
        };
        summary.SetBinding(TextBlock.TextProperty, new Binding { Source = report, Path = new PropertyPath(nameof(ConnectionTestDisplay.SummaryText)) });
        panel.Children.Add(summary);
        return panel;
    }

    private static void AddConnectionTestHeader(Grid table, SettingsViewModel settings)
    {
        int rowIndex = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TextBlock url = AddConnectionTestText(table, rowIndex, 0, "URL", "ClashSecondaryCaptionTextBlockStyle");
        url.FlowDirection = FlowDirection.LeftToRight;
        url.TextAlignment = TextAlignment.Left;
        TextBlock status = AddConnectionTestText(table, rowIndex, 1, settings.ConnectionTestStatusColumnText, "ClashSecondaryCaptionTextBlockStyle");
        TextBlock latency = AddConnectionTestText(table, rowIndex, 2, settings.ConnectionTestLatencyColumnText, "ClashSecondaryCaptionTextBlockStyle");
        status.TextWrapping = TextWrapping.WrapWholeWords;
        status.SetBinding(TextBlock.TextProperty, new Binding
        {
            Source = settings,
            Path = new PropertyPath(nameof(SettingsViewModel.ConnectionTestStatusColumnText)),
        });
        latency.SetBinding(TextBlock.TextProperty, new Binding
        {
            Source = settings,
            Path = new PropertyPath(nameof(SettingsViewModel.ConnectionTestLatencyColumnText)),
        });
    }

    private static void AddConnectionTestResultRow(Grid table, ConnectionTestTargetDisplay result)
    {
        int rowIndex = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        TextBlock url = AddConnectionTestText(table, rowIndex, 0, result.Url, "BodyTextBlockStyle");
        url.FlowDirection = FlowDirection.LeftToRight;
        url.TextAlignment = TextAlignment.Left;
        ToolTipService.SetToolTip(url, result.Url);

        Grid statusPanel = new()
        {
            ColumnSpacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
        };
        statusPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        statusPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statusPanel.Children.Add(new Ellipse
        {
            Width = 10,
            Height = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Style = (Style)Application.Current.Resources[result.Succeeded
                ? "ClashSuccessIndicatorStyle"
                : "ClashCriticalIndicatorStyle"],
        });
        TextBlock status = new()
        {
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.WrapWholeWords,
        };
        status.SetBinding(TextBlock.TextProperty, new Binding { Source = result, Path = new PropertyPath(nameof(ConnectionTestTargetDisplay.StatusText)) });
        status.SetBinding(ToolTipService.ToolTipProperty, new Binding { Source = result, Path = new PropertyPath(nameof(ConnectionTestTargetDisplay.StatusText)) });
        Grid.SetColumn(status, 1);
        statusPanel.Children.Add(status);
        Grid.SetRow(statusPanel, rowIndex);
        Grid.SetColumn(statusPanel, 1);
        table.Children.Add(statusPanel);

        TextBlock latency = AddConnectionTestText(table, rowIndex, 2, result.LatencyText, "BodyTextBlockStyle");
        latency.FlowDirection = FlowDirection.LeftToRight;
        latency.TextAlignment = TextAlignment.Right;
        latency.SetBinding(TextBlock.TextProperty, new Binding { Source = result, Path = new PropertyPath(nameof(ConnectionTestTargetDisplay.LatencyText)) });
    }

    /// <summary>Uses theme resources for the completed report's inline summary.</summary>
    private static Style GetConnectionTestSummaryStyle(ConnectionTestSummaryState summaryState)
    {
        string styleKey = summaryState switch
        {
            ConnectionTestSummaryState.AllPassed => "ClashSuccessTextBlockStyle",
            ConnectionTestSummaryState.PartialFailed => "ClashCautionTextBlockStyle",
            ConnectionTestSummaryState.AllFailed => "ClashCriticalTextBlockStyle",
            _ => "BodyStrongTextBlockStyle",
        };
        return (Style)Application.Current.Resources[styleKey];
    }

    private static TextBlock AddConnectionTestText(Grid table, int rowIndex, int columnIndex, string text, string styleKey)
    {
        TextBlock textBlock = new()
        {
            Text = text,
            Style = (Style)Application.Current.Resources[styleKey],
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetRow(textBlock, rowIndex);
        Grid.SetColumn(textBlock, columnIndex);
        table.Children.Add(textBlock);
        return textBlock;
    }
}
