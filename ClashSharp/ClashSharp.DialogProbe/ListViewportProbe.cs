extern alias Product;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using V = Product::ClashSharp.ViewModel;
using Appearance = Product::ClashSharp.Service.AppThemeService;
using TrafficTheme = Product::ClashSharp.Presentation.Adapters.ConnectionTrafficTheme;
using ClashSharp.Model;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    /// <summary>Content area of an 800×600 window after the 48 DIP title bar; the navigation pane is not modeled.</summary>
    private static readonly Size SmallContentArea = new(800, 552);

    private const int ViewportProfileCount = 200;

    /// <summary>Rows the idle list must show; measured at 4.0, with margin for runner font and scale differences.</summary>
    private const double MinimumIdleRows = 3.5;

    /// <summary>Rows the list must show while an import displays progress; measured at 3.6.</summary>
    private const double MinimumImportingRows = 3.0;

    /// <summary>Rows the Connections list must show; measured at 3.46 with two-line rows.</summary>
    private const double MinimumConnectionRows = 3.0;

    /// <summary>
    /// Measures the production Profiles page with 200 profiles in a small window, idle and while an import
    /// shows progress, and verifies the last profile can be brought fully into view inside the page.
    /// </summary>
    /// <param name="output">Directory receiving the captures.</param>
    /// <remarks>Runs after <see cref="CheckImportPagesAsync"/>, which merges the production resources.</remarks>
    private async Task CheckProfilesViewportAsync(string output)
    {
        IReadOnlyDictionary<string, string> strings = Product::ClashSharp.Strings.LocalizationResources.Translations[ClashSharp.Model.AppLanguage.SimplifiedChinese];
        string Text(string key) => strings.GetValueOrDefault(key, key);
        ImportCatalog catalog = new(ViewportProfileCount - 1);
        ProbeSink sink = new();
        V.ProfilesViewModel profiles = new(Text, catalog, catalog, () => "builtin-direct", sink, new V.ModelDisplayMapper(static text => text), catalog);
        await profiles.LoadAsync(CancellationToken.None);
        Require(profiles.Profiles.Count == ViewportProfileCount, "viewport-fixture-profiles-not-loaded");
        Page page = ReadPage("Profiles", profiles);
        Window window = new() { Content = page, Title = "Clash# isolated list viewport validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => page.XamlRoot is not null && page.ActualWidth > 0);
            double scale = page.XamlRoot.RasterizationScale;
            window.AppWindow.ResizeClient(new SizeInt32((int)(SmallContentArea.Width * scale), (int)(SmallContentArea.Height * scale)));
            await WaitAsync(() => Math.Abs(page.ActualHeight - SmallContentArea.Height) < 2);
            ListView list = (ListView)page.FindName("ProfilesList");

            ViewportMeasurement idle = await MeasureLastItemAsync(page, list, profiles.Profiles[^1], output, "profiles-viewport-idle");
            ImportLayout wideCompact = ReadImportLayout(page);
            Require(!wideCompact.DescriptionVisible && wideCompact.Joined, "compact-wide-layout-not-applied");
            foreach (string name in new[] { "SubscriptionImportUrl", "SubscriptionImportName", "ImportSubscriptionButton" })
            {
                FrameworkElement control = (FrameworkElement)page.FindName(name);
                Rect bounds = control.TransformToVisual(page).TransformBounds(new Rect(0, 0, control.ActualWidth, control.ActualHeight));
                Require(control.ActualWidth >= 90 && bounds.Left >= 0 && bounds.Right <= page.ActualWidth + 1, $"compact-import-control-clipped:{name}");
            }

            profiles.SubscriptionUri = "https://example.invalid/subscription";
            profiles.SubscriptionName = "示例订阅";
            Task importing = profiles.ImportSubscriptionAsync(CancellationToken.None);
            await WaitAsync(() => profiles.IsImporting);
            ViewportMeasurement busy = await MeasureLastItemAsync(page, list, profiles.Profiles[^1], output, "profiles-viewport-importing");
            catalog.Pending.SetResult(new("subscription-fixture", "示例订阅", "fixture.yaml", 1, 1, "Imported"));
            await importing;

            // A short window that is also narrow keeps the address row to itself.
            window.AppWindow.ResizeClient(new SizeInt32((int)(520 * scale), (int)(SmallContentArea.Height * scale)));
            await WaitAsync(() => Math.Abs(page.ActualWidth - 520) < 2);
            await CapturePageAsync(page, output, "profiles-viewport-narrow");
            ImportLayout narrowCompact = ReadImportLayout(page);
            Require(!narrowCompact.DescriptionVisible && !narrowCompact.Joined && narrowCompact.AddressWidth > 200, "compact-narrow-layout-not-applied");

            // A tall window keeps the regular layout; small CI work areas cannot host it and record that.
            window.AppWindow.ResizeClient(new SizeInt32((int)(1000 * scale), (int)(800 * scale)));
            await Task.Delay(400);
            page.UpdateLayout();
            bool regularChecked = page.ActualHeight >= 790;
            if (regularChecked)
            {
                ImportLayout regular = ReadImportLayout(page);
                Require(regular.DescriptionVisible && !regular.Joined, "regular-layout-not-restored");
            }

            Require(sink.Errors.Count == 0, "unexpected-presentation-error");
            _results.Add(new
            {
                name = "profiles-list-viewport",
                passed = idle.LastItemVisible && busy.LastItemVisible && idle.RowsVisible >= MinimumIdleRows && busy.RowsVisible >= MinimumImportingRows,
                contentWidth = SmallContentArea.Width,
                contentHeight = SmallContentArea.Height,
                profiles = ViewportProfileCount,
                idle,
                importing = busy,
                narrowCompactAddressWidth = narrowCompact.AddressWidth,
                regularLayoutChecked = regularChecked,
                productionMarkup = true,
                productionViewModels = true,
                navigationPaneModeled = false,
                nativeInputInjected = false,
            });
            Require(idle.LastItemVisible, "profiles-last-item-unreachable-idle");
            Require(busy.LastItemVisible, "profiles-last-item-unreachable-importing");
            // The compact-height layout raised these from 2.5 and 2.1 rows; dropping back fails the probe.
            Require(idle.RowsVisible >= MinimumIdleRows, "profiles-list-too-short-idle");
            Require(busy.RowsVisible >= MinimumImportingRows, "profiles-list-too-short-importing");
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// Measures the production Connections page with 200 connections in the minimum-window content area and
    /// verifies the last connection can be brought fully into view (audit item P2-UI-09).
    /// </summary>
    /// <param name="output">Directory receiving the capture.</param>
    private async Task CheckConnectionsViewportAsync(string output)
    {
        IReadOnlyDictionary<string, string> strings = Product::ClashSharp.Strings.LocalizationResources.Translations[ClashSharp.Model.AppLanguage.SimplifiedChinese];
        FixtureConnections client = new(ViewportProfileCount);
        ProbeSink sink = new();
        V.ConnectionsViewModel connections = new(new FixtureConnectionsLocalization(strings), client, new FixtureConnectionLog(), sink);
        IReadOnlyList<ClashSharp.Model.ActiveConnection> rows = await connections.RefreshConnectionsAsync(CancellationToken.None);
        Require(rows.Count == ViewportProfileCount && connections.Connections.Count == ViewportProfileCount, "viewport-fixture-connections-not-loaded");
        Page page = ReadPage("Connections", connections);
        Window window = new() { Content = page, Title = "Clash# isolated connections viewport validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => page.XamlRoot is not null && page.ActualWidth > 0);
            double scale = page.XamlRoot.RasterizationScale;
            window.AppWindow.ResizeClient(new SizeInt32((int)(SmallContentArea.Width * scale), (int)(SmallContentArea.Height * scale)));
            await WaitAsync(() => Math.Abs(page.ActualHeight - SmallContentArea.Height) < 2);
            ListView list = (ListView)page.FindName("ConnectionsList");
            ViewportMeasurement measured = await MeasureLastItemAsync(page, list, connections.Connections[^1], output, "connections-viewport");
            var retained = connections.Connections;
            var last = retained[^1];
            var container = list.ContainerFromIndex(retained.Count - 1);
            long original = last.Connection.DownloadBytes;
            for (int refresh = 0; refresh < 25; refresh++)
            {
                client.AdvanceCounters();
                await connections.RefreshConnectionsAsync(default);
            }
            list.UpdateLayout();
            Require(ReferenceEquals(retained, connections.Connections) && container is ListViewItem
                && ReferenceEquals(container, list.ContainerFromIndex(retained.Count - 1))
                && last.Connection.DownloadBytes == original + 25 * 1024L, "connection-stream-replaced-the-viewport");
            Require(Descendants<Button>(container).Any(button => button.ActualHeight >= 32
                && Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(button).Contains(last.HostDisplay, StringComparison.Ordinal)),
                "connection-close-action-not-identifiable");
            (string Upload, string Download) DirectionColors()
            {
                DependencyObject realized = list.ContainerFromIndex(retained.Count - 1);
                string Color(string glyph, string value, string label)
                {
                    FontIcon icon = Descendants<FontIcon>(realized).Single(item => item.Glyph == glyph);
                    TextBlock text = Descendants<TextBlock>(realized).Single(item => item.Text == value);
                    Require(Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(text) == label, "connection-amount-missing-label");
                    var tint = ((SolidColorBrush)icon.Foreground).Color;
                    Require(tint.Equals(((SolidColorBrush)text.Foreground).Color), "connection-label-icon-mismatch");
                    return $"#{tint.R:X2}{tint.G:X2}{tint.B:X2}";
                }
                return (Color("\uE898", last.UploadDisplay, last.UploadAccessibleText),
                    Color("\uE896", last.DownloadDisplay, last.DownloadAccessibleText));
            }
            var light = DirectionColors();
            page.RequestedTheme = ElementTheme.Dark;
            await CapturePageAsync(page, output, "connections-viewport-dark");
            var dark = DirectionColors();
            bool highContrast = new Windows.UI.ViewManagement.AccessibilitySettings().HighContrast;
            if (!highContrast)
            {
                Require(light.Upload != light.Download && dark.Upload != dark.Download
                    && light.Upload != dark.Upload && light.Download != dark.Download, "traffic-colors-not-theme-aware");
            }
            var applicationPalette = Resources.MergedDictionaries.Last(dictionary =>
                dictionary.ThemeDictionaries.TryGetValue("Light", out object? theme)
                && theme is ResourceDictionary normal && normal.ContainsKey("ClashUploadForeground"));
            var custom = new List<string>();
            try
            {
                foreach (var sample in new[] { ("purple", "#FF7C3AED", ElementTheme.Dark), ("teal", "#FF008979", ElementTheme.Light),
                    ("orange", "#FFFF7700", ElementTheme.Light) })
                {
                    page.RequestedTheme = sample.Item3;
                    Appearance.ApplyAccentColor(AppAccentColorMode.Custom, sample.Item2);
                    Appearance.RefreshAccentBindings(page);
                    await CapturePageAsync(page, output, "connections-" + sample.Item1);
                    var colors = DirectionColors();
                    if (!highContrast)
                    {
                        Require(colors.Upload != colors.Download && colors != (sample.Item3 == ElementTheme.Dark ? dark : light),
                            "custom-traffic-accent-not-applied-" + sample.Item1);
                    }
                    else { Require(colors == light, "high-contrast-traffic-overridden"); }
                    custom.Add(colors.Upload + "/" + colors.Download);
                }
                for (int change = 0; change < 12; change++)
                {
                    string color = change % 2 == 0 ? "#FF7C3AED" : "#FFFF7700";
                    Appearance.ApplyAccentColor(AppAccentColorMode.Custom, color);
                    Appearance.RefreshAccentBindings(page);
                    Require(Appearance.ReadAccentConfiguration().ColorValue == color, "accent-switch-readback");
                }
                TrafficTheme.ApplySystemColors(applicationPalette, Windows.UI.Color.FromArgb(255, 35, 127, 185));
                var lastCustom = DirectionColors();
                Require(custom[^1] == lastCustom.Upload + "/" + lastCustom.Download, "system-overwrote-custom-traffic");
                Appearance.ApplyAccentColor(AppAccentColorMode.FollowSystem, "#FF0078D4");
                Appearance.RefreshAccentBindings(page);
                await Task.Delay(100);
                var system = DirectionColors();
                TrafficTheme.ApplySystemColors(applicationPalette, Windows.UI.Color.FromArgb(255, 60, 180, 95));
                await Task.Delay(100);
                if (!highContrast)
                {
                    Require(custom.Distinct().Count() == 3 && system != lastCustom && DirectionColors() != system,
                        "system-traffic-change-not-applied");
                }
            }
            finally
            {
                Appearance.ApplyAccentColor(AppAccentColorMode.FollowSystem, "#FF0078D4");
                TrafficTheme.ApplySystemColors(applicationPalette, Windows.UI.Color.FromArgb(255, 110, 110, 110));
                Appearance.RefreshAccentBindings(page);
            }
            Require(sink.Errors.Count == 0, "unexpected-presentation-error");
            _results.Add(new
            {
                name = "connections-list-viewport",
                lightUpload = light.Upload,
                lightDownload = light.Download,
                darkUpload = dark.Upload,
                darkDownload = dark.Download,
                customTraffic = custom,
                highContrast,
                trafficRefreshes = 25,
                passed = measured.LastItemVisible && measured.RowsVisible >= MinimumConnectionRows,
                contentWidth = SmallContentArea.Width,
                contentHeight = SmallContentArea.Height,
                connections = ViewportProfileCount,
                measured,
                textScaleModeled = false,
                navigationPaneModeled = false,
                nativeInputInjected = false,
            });
            Require(measured.LastItemVisible, "connections-last-item-unreachable");
            Require(measured.RowsVisible >= MinimumConnectionRows, "connections-list-too-short");
        }
        finally { window.Close(); }
    }

    /// <summary>
    /// Measures the production Triggers page with many triggers in the minimum-window content area and
    /// verifies the last trigger can be brought fully into view (audit item P2-UI-01).
    /// </summary>
    /// <param name="output">Directory receiving the capture.</param>
    private async Task CheckTriggersViewportAsync(string output)
    {
        IReadOnlyDictionary<string, string> strings = Product::ClashSharp.Strings.LocalizationResources.Translations[ClashSharp.Model.AppLanguage.SimplifiedChinese];
        ProbeSink sink = new();
        V.TriggersViewModel triggers = new(key => strings.GetValueOrDefault(key, key), new FixtureTriggerStore(TriggerViewportCount), new FixtureTriggerSettings(), sink);
        Require(await triggers.LoadAsync(CancellationToken.None) && triggers.TriggerTasks.Count == TriggerViewportCount, "viewport-fixture-triggers-not-loaded");
        Page page = ReadPage("Triggers", triggers);
        Window window = new() { Content = page, Title = "Clash# isolated triggers viewport validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => page.XamlRoot is not null && page.ActualWidth > 0);
            double scale = page.XamlRoot.RasterizationScale;
            window.AppWindow.ResizeClient(new SizeInt32((int)(SmallContentArea.Width * scale), (int)(SmallContentArea.Height * scale)));
            await WaitAsync(() => Math.Abs(page.ActualHeight - SmallContentArea.Height) < 2);
            ListView list = Descendants<ListView>(page).First(candidate => ReferenceEquals(candidate.ItemsSource, triggers.TriggerTasks));
            ViewportMeasurement measured = await MeasureLastItemAsync(page, list, triggers.TriggerTasks[^1], output, "triggers-viewport");
            int realized = Enumerable.Range(0, triggers.TriggerTasks.Count).Count(index => list.ContainerFromIndex(index) is not null);
            Require(sink.Errors.Count == 0, "unexpected-presentation-error");
            _results.Add(new
            {
                name = "triggers-list-viewport",
                passed = measured.LastItemVisible && realized < TriggerViewportCount,
                contentWidth = SmallContentArea.Width,
                contentHeight = SmallContentArea.Height,
                triggers = TriggerViewportCount,
                measured,
                realizedContainers = realized,
                navigationPaneModeled = false,
                nativeInputInjected = false,
            });
            Require(measured.LastItemVisible, "triggers-last-item-unreachable");
            // Before the list owned scrolling every trigger card was realized and scroll-into-view did nothing.
            Require(realized < TriggerViewportCount, "triggers-list-not-virtualized");
        }
        finally { window.Close(); }
    }

    private const int TriggerViewportCount = 60;

    private sealed class FixtureTriggerStore : ClashSharp.ApplicationModel.Triggers.ITriggerDefinitionStore
    {
        internal FixtureTriggerStore(int count)
        {
            Current = new ClashSharp.ApplicationModel.Triggers.TriggerDefinitionCatalog(1, Enumerable.Range(1, count).Select(index =>
                new ClashSharp.ApplicationModel.Triggers.TriggerDefinitionCatalogItem(new ClashSharp.Model.Triggers.TriggerTaskDefinition(
                    $"trigger-{index:D3}", index, $"示例触发器 {index:D3}", index % 3 != 0,
                    [new ClashSharp.Model.Triggers.TriggerCondition("event", ClashSharp.Model.Triggers.TriggerConditionKind.Event,
                        new ClashSharp.Model.Triggers.EventConditionParameters(ClashSharp.Model.Triggers.TriggerEventKind.AppEntered))],
                    [new ClashSharp.Model.Triggers.TriggerAction(ClashSharp.Model.Triggers.TriggerActionKind.SendNotification,
                        new ClashSharp.Model.Triggers.NotificationActionParameters("示例通知"))]), null)), []);
        }

        public ClashSharp.ApplicationModel.Triggers.TriggerDefinitionCatalog Current { get; }

        public Task<ClashSharp.ApplicationModel.Triggers.TriggerPersistenceResult<ClashSharp.ApplicationModel.Triggers.TriggerDefinitionCatalog>> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult(ClashSharp.ApplicationModel.Triggers.TriggerPersistenceResult.Succeeded(Current));

        public Task<ClashSharp.ApplicationModel.Triggers.TriggerPersistenceResult<ClashSharp.ApplicationModel.Triggers.TriggerDefinitionCatalog>> ReplaceAsync(
            ClashSharp.ApplicationModel.Triggers.TriggerCatalogVersion expectedVersion,
            IReadOnlyList<ClashSharp.Model.Triggers.TriggerTaskDefinition> definitions,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FixtureTriggerSettings : V.ITriggerPresentationSettings
    {
        public bool IsEnabled => true;
    }

    private sealed class FixtureConnections(int count) : V.IActiveConnectionClient
    {
        private readonly ClashSharp.Model.ActiveConnection[] _rows = [.. Enumerable.Range(1, count).Select(index => new ClashSharp.Model.ActiveConnection(
            $"connection-{index:D3}", $"process{index % 12}.exe", $"host{index:D3}.example.invalid", "DOMAIN-SUFFIX", "example.invalid",
            "示例节点", index * 1024L, index * 4096L, DateTimeOffset.Now.AddMinutes(-index)))];

        internal void AdvanceCounters()
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                _rows[i] = _rows[i] with { DownloadBytes = _rows[i].DownloadBytes + 1024 };
            }
        }

        public Task<IReadOnlyList<ClashSharp.Model.ActiveConnection>> GetActiveConnectionsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClashSharp.Model.ActiveConnection>>(_rows);

        public async IAsyncEnumerable<IReadOnlyList<ClashSharp.Model.ActiveConnection>> StreamActiveConnectionsAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.CompletedTask;
            yield return _rows;
        }

        public Task CloseConnectionAsync(string connectionId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CloseAllConnectionsAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixtureConnectionsLocalization(IReadOnlyDictionary<string, string> strings) : V.IConnectionsLocalization
    {
        public string GetString(string key) => strings.GetValueOrDefault(key, key);
    }

    private sealed class FixtureConnectionLog : V.IConnectionLog
    {
        public void Append(string level, string category, string message, string? detail) { }
    }

    private static async Task<ViewportMeasurement> MeasureLastItemAsync(Page page, ListView list, object last, string output, string capture)
    {
        list.ScrollIntoView(last, ScrollIntoViewAlignment.Leading);
        await Task.Delay(250);
        page.UpdateLayout();
        list.ScrollIntoView(last, ScrollIntoViewAlignment.Leading);
        await Task.Delay(250);
        page.UpdateLayout();
        await CapturePageAsync(page, output, capture);

        Rect listBounds = list.TransformToVisual(page).TransformBounds(new Rect(0, 0, list.ActualWidth, list.ActualHeight));
        ListViewItem? container = list.ContainerFromItem(last) as ListViewItem;
        double rowHeight = container?.ActualHeight ?? 0;
        bool visible = false;
        if (container is not null)
        {
            Rect item = container.TransformToVisual(page).TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));
            double viewportBottom = Math.Min(listBounds.Bottom, page.ActualHeight);
            visible = item.Height > 0 && item.Top >= listBounds.Top - 1 && item.Bottom <= viewportBottom + 1;
        }

        double visibleListHeight = Math.Max(0, Math.Min(listBounds.Bottom, page.ActualHeight) - Math.Max(listBounds.Top, 0));
        return new ViewportMeasurement(Math.Round(visibleListHeight, 1), Math.Round(rowHeight, 1),
            rowHeight > 0 ? Math.Round(visibleListHeight / rowHeight, 2) : 0, visible);
    }

    private static ImportLayout ReadImportLayout(Page page)
    {
        page.UpdateLayout();
        FrameworkElement description = (FrameworkElement)page.FindName("DescriptionText");
        FrameworkElement address = (FrameworkElement)page.FindName("SubscriptionImportUrl");
        FrameworkElement name = (FrameworkElement)page.FindName("SubscriptionImportName");
        double addressTop = address.TransformToVisual(page).TransformPoint(default).Y;
        double nameTop = name.TransformToVisual(page).TransformPoint(default).Y;
        return new ImportLayout(description.Visibility == Visibility.Visible && description.ActualHeight > 0,
            Math.Abs(addressTop - nameTop) < 2, Math.Round(address.ActualWidth, 1));
    }

    /// <summary>The subscription import card's adaptive arrangement.</summary>
    /// <param name="DescriptionVisible">Whether the page subtitle is shown.</param>
    /// <param name="Joined">Whether the name and import action share the address row.</param>
    /// <param name="AddressWidth">Rendered width of the address box, in DIP.</param>
    private sealed record ImportLayout(bool DescriptionVisible, bool Joined, double AddressWidth);

    /// <summary>One measurement of the list's on-page viewport.</summary>
    /// <param name="VisibleListHeight">List height inside the page, in DIP.</param>
    /// <param name="RowHeight">Realized height of the last row, in DIP.</param>
    /// <param name="RowsVisible">Visible list height divided by the row height.</param>
    /// <param name="LastItemVisible">Whether the last row lies entirely inside the visible list after scrolling to it.</param>
    private sealed record ViewportMeasurement(double VisibleListHeight, double RowHeight, double RowsVisible, bool LastItemVisible);
}
