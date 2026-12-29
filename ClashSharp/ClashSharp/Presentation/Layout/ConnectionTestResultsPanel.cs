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
        AlignUrl(table, url);
        TextBlock status = AddConnectionTestText(table, rowIndex, 1, settings.ConnectionTestStatusColumnText, "ClashSecondaryCaptionTextBlockStyle");
        TextBlock latency = AddConnectionTestText(table, rowIndex, 2, settings.ConnectionTestLatencyColumnText, "ClashSecondaryCaptionTextBlockStyle");
        latency.TextAlignment = TextAlignment.Right;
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
        AlignUrl(table, url);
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
        AlignTrailingValue(table, latency);
        latency.SetBinding(TextBlock.TextProperty, new Binding { Source = result, Path = new PropertyPath(nameof(ConnectionTestTargetDisplay.LatencyText)) });
    }

    private static void AlignUrl(Grid table, TextBlock url)
    {
        // Keep the URL itself LTR. Its leading edge follows the containing table even
        // when the UI language changes while this report is already displayed.
        url.FlowDirection = FlowDirection.LeftToRight;
        void Refresh() => url.TextAlignment = table.FlowDirection == FlowDirection.RightToLeft
            ? TextAlignment.Right : TextAlignment.Left;
        Refresh();
        table.RegisterPropertyChangedCallback(FrameworkElement.FlowDirectionProperty, (_, _) => Refresh());
    }

    private static void AlignTrailingValue(Grid table, TextBlock value)
    {
        // Keep numeric latency text LTR while matching the trailing edge of the table's direction.
        value.FlowDirection = FlowDirection.LeftToRight;
        void Refresh() => value.TextAlignment = table.FlowDirection == FlowDirection.RightToLeft
            ? TextAlignment.Left : TextAlignment.Right;
        Refresh();
        table.RegisterPropertyChangedCallback(FrameworkElement.FlowDirectionProperty, (_, _) => Refresh());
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
