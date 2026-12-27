extern alias Product;

using System.Runtime.InteropServices.WindowsRuntime;
using System.Xml.Linq;
using ClashSharp.ApplicationModel.Presentation;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.Graphics.Imaging;
using Windows.Storage;
using M = Product::ClashSharp.Model;
using V = Product::ClashSharp.ViewModel;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    private static readonly int[] ImportLayoutWidths = [520, 720, 1000];
    /// <summary>Renders production page markup and ViewModels with isolated data; it does not install or activate the application.</summary>
    private async Task CheckImportPagesAsync(string output)
    {
        XDocument app = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "ImportUi", "App.xaml"));
        XNamespace ui = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XElement dictionary = new(app.Root!.Element(ui + "Application.Resources")!.Elements().Single());
        dictionary.SetAttributeValue(XNamespace.Xmlns + "x", "http://schemas.microsoft.com/winfx/2006/xaml");
        Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(dictionary.ToString()));
        Resources["BooleanToVisibilityConverter"] = new Converters.BooleanToVisibilityConverter();
        Resources["PageStatusSeverityConverter"] = new Product::ClashSharp.Converters.PageStatusSeverityConverter();
        IReadOnlyDictionary<string, string> strings = Product::ClashSharp.Strings.LocalizationResources.Translations[ClashSharp.Model.AppLanguage.SimplifiedChinese];
        string Text(string key) => strings.GetValueOrDefault(key, key);
        ImportCatalog catalog = new();
        ProbeSink sink = new();
        V.ModelDisplayMapper mapper = new(static text => text,
            subscriptionStatusLocalizer: Product::ClashSharp.Service.SubscriptionStatusText.Localize);
        V.ProfilesViewModel profiles = new(Text, catalog, catalog, () => "builtin-direct", sink, mapper, catalog);
        await profiles.LoadAsync(CancellationToken.None);
        Require(!string.IsNullOrWhiteSpace(profiles.ActiveProfileText), "initial-profile-snapshot-not-loaded");
        Page page = ReadPage("Profiles", profiles);
        Window window = new() { Content = page, Title = "Clash# isolated import UI validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => page.XamlRoot is not null && page.ActualWidth > 0);
            double scale = page.XamlRoot.RasterizationScale;
            window.AppWindow.ResizeClient(new SizeInt32((int)(720 * scale), (int)(800 * scale)));
            var url = (TextBox)page.FindName("SubscriptionImportUrl");
            var name = (TextBox)page.FindName("SubscriptionImportName");
            url.Text = "clash://install-config?name=" + Uri.EscapeDataString("示例订阅")
                + "&url=" + Uri.EscapeDataString("https://example.invalid/subscription");
            await WaitAsync(() => profiles.SubscriptionUri.StartsWith("clash://", StringComparison.Ordinal));
            await profiles.ImportSubscriptionAsync(default);
            await WaitAsync(() => url.Text == "https://example.invalid/subscription" && name.Text == "示例订阅");
            Require(catalog.GetSubscriptionLinks().Count == 0 && !profiles.IsImporting
                && Descendants<InfoBar>(page).Any(bar => bar.IsOpen && bar.Message.Contains("example.invalid", StringComparison.Ordinal)
                    && !bar.Message.Contains("/subscription", StringComparison.Ordinal)), "install-link-skipped-review");
            await CapturePageAsync(page, output, "profiles-link-review");
            Task importing = profiles.ImportSubscriptionAsync(CancellationToken.None);
            await WaitAsync(() => profiles.IsImporting);
            await CapturePageAsync(page, output, "profiles-progress");
            Require(Descendants<ProgressBar>(page).Any(control => control.IsIndeterminate && control.ActualHeight > 0), "import-progress-not-visible");
            catalog.Pending.SetException(new M.SubscriptionProxyUnavailableException(new HttpRequestException("fixture"), new HttpRequestException("fixture")));
            await importing;
            await CapturePageAsync(page, output, "profiles-error");
            Require(profiles.CanRetrySubscriptionImport && profiles.SubscriptionUri.Length > 0, "profile-failure-lost-input-or-retry");
            Require(Descendants<InfoBar>(page).Any(bar => bar.IsOpen && bar.Severity == InfoBarSeverity.Error && bar.Message == Text("Subscription.Error.LocalProxy")), "profile-error-feedback-not-bound");
            Require(Descendants<Button>(page).Any(button => Equals(button.Content, Text("Subscription.Import.Retry")) && button.ActualWidth > 0), "profile-retry-not-visible");
            foreach (int width in ImportLayoutWidths)
            {
                window.AppWindow.ResizeClient(new SizeInt32((int)(width * scale), (int)(800 * scale)));
                await CapturePageAsync(page, output, $"profiles-error-{width}");
                TextBox input = (TextBox)page.FindName("SubscriptionImportUrl");
                Require(input.ActualWidth > 200 && input.TransformToVisual(page).TransformPoint(default).X + input.ActualWidth <= page.ActualWidth + 1, "profile-input-outside-viewport");
                Border? badge = Descendants<Border>(page).FirstOrDefault(border => border.Child is TextBlock label && label.Text == Text("Profiles.Current.Badge"));
                Require(badge is not null && badge.ActualWidth >= 40 && badge.ActualHeight <= 36, "current-profile-badge-clipped-or-stretched");
            }
            catalog.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task retry = profiles.RetrySubscriptionImportAsync(CancellationToken.None);
            catalog.Pending.SetResult(new("subscription-fixture", "示例订阅", "fixture.yaml", 109, 150, "Imported"));
            await retry;
            await CapturePageAsync(page, output, "profiles-success");
            Require(profiles.StatusSeverity == PageStatusSeverity.Success && profiles.StatusText.Contains("109", StringComparison.Ordinal)
                && profiles.CanUseImportedProfile && !profiles.CanRetrySubscriptionImport, "profile-success-actions-or-counts-missing");
            Require(Descendants<InfoBar>(page).Any(bar => bar.IsOpen && bar.Severity == InfoBarSeverity.Success && bar.Message.Contains("109", StringComparison.Ordinal)), "profile-success-feedback-not-visible");
            Require(Descendants<Button>(page).Any(button => Equals(button.Content, profiles.SetActiveProfileText) && button.ActualWidth > 0), "profile-activation-action-not-visible");

            window.AppWindow.ResizeClient(new SizeInt32((int)(520 * scale), (int)(800 * scale)));
            page.RequestedTheme = ElementTheme.Dark;
            await profiles.ImportLocalProfileAsync("fixture.yaml", CancellationToken.None);
            await CapturePageAsync(page, output, "profiles-choose-files");
            InfoBar prompt = Descendants<InfoBar>(page).Single(bar => bar.IsOpen);
            Button chooseMore = (Button)page.FindName("AddProfileFilesButton");
            Require(prompt.IsClosable && chooseMore.IsEnabled && chooseMore.ActualWidth > 0
                && chooseMore.TransformToVisual(page).TransformPoint(default).X + chooseMore.ActualWidth <= page.ActualWidth + 1,
                "profile-picker-not-reachable");
            Require(!profiles.CanUseImportedProfile && !profiles.CanRetrySubscriptionImport,
                "stale-import-action-on-picker");
            profiles.CancelPendingLocalImport();
            await WaitAsync(() => !prompt.IsOpen && !profiles.CanAddProfileFiles);
            V.LinksViewModel links = new(Text, catalog, catalog, sink, mapper);
            page = ReadPage("Links", links);
            window.Content = page;
            await WaitAsync(() => page.XamlRoot is not null && page.ActualWidth > 0);
            catalog.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            Task add = links.AddSubscriptionLinkAsync("示例订阅", "https://example.invalid/subscription", CancellationToken.None);
            await CapturePageAsync(page, output, "links-progress");
            Require(links.IsImporting && Descendants<ProgressBar>(page).Any(control => control.IsIndeterminate && control.ActualHeight > 0), "links-progress-not-visible");
            Button emptyAdd = (Button)page.FindName("EmptyAddLinkButton");
            AppBarButton toolbarAdd = (AppBarButton)page.FindName("AddLinkButton");
            Require(!emptyAdd.IsEnabled && !toolbarAdd.IsEnabled, "links-add-enabled-during-import");
            catalog.Pending.SetException(new M.SubscriptionProxyUnavailableException(new HttpRequestException("fixture"), new HttpRequestException("fixture")));
            await add;
            await CapturePageAsync(page, output, "links-error");
            Require(emptyAdd.IsEnabled && toolbarAdd.IsEnabled, "links-add-unavailable-after-failure");
            Require(links.CanRetryImport && links.SubscriptionLinks.Count == 1 && links.SelectedLink is not null, "links-error-lost-saved-row-or-retry");
            Require(Descendants<InfoBar>(page).Any(bar => bar.IsOpen && bar.Severity == InfoBarSeverity.Error && bar.Message == Text("Subscription.Error.LocalProxy")), "links-error-feedback-not-visible");
            Require(Descendants<Button>(page).Any(button => Equals(button.Content, links.RetryImportText) && button.ActualWidth > 0), "links-retry-not-visible");
            page.RequestedTheme = ElementTheme.Dark;
            await CapturePageAsync(page, output, "links-error-dark");
            var link = links.SubscriptionLinks.Single();
            Require(link.HasNextAttempt && !string.IsNullOrWhiteSpace(link.NextAttemptDisplay)
                && Descendants<TextBlock>(page).Any(label => label.Text == link.NextAttemptDisplay && label.ActualWidth > 0),
                "links-retry-time-not-visible");
            string originalNextAttempt = link.NextAttemptDisplay;
            strings = Product::ClashSharp.Strings.LocalizationResources.Translations[ClashSharp.Model.AppLanguage.German];
            links.RefreshLocalization();
            await CapturePageAsync(page, output, "links-error-german");
            Require(link.NextAttemptDisplay != originalNextAttempt && link.StatusDisplay == Text("ProfileCatalog.Subscription.UpdateFailed")
                && Descendants<TextBlock>(page).Any(label => label.Text == link.NextAttemptDisplay && !label.IsTextTrimmed),
                "links-retry-time-not-localized");
            Require(sink.Errors.Count == 0, "unexpected-presentation-error");
            _results.Add(new
            {
                name = "subscription-import-ui",
                passed = true,
                widths = ImportLayoutWidths,
                captures = 12,
                productionMarkup = true,
                productionViewModels = true,
                isolatedCatalog = true,
                installedApplication = false,
                nativeInputInjected = false
            });
        }
        finally { window.Close(); }
    }

    private static Page ReadPage(string name, object viewModel)
    {
        XDocument source = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "ImportUi", name + ".xaml"));
        HashSet<string> events = ["Loaded", "Unloaded", "Click", "DragOver", "Drop", "DoubleTapped", "KeyDown", "Toggled",
            "GotFocus", "SelectionChanged", "CloseButtonClick"];
        source.Root!.Attributes().Where(attribute => attribute.Name.LocalName == "Class").Remove();
        // The product shell supplies an opaque theme surface. Include it when rendering a page alone,
        // otherwise translucent cards are exported against an undefined transparent background.
        source.Root.SetAttributeValue("Background", "{ThemeResource ApplicationPageBackgroundThemeBrush}");
        source.Root.SetAttributeValue("RequestedTheme", "Light");
        source.Descendants().Attributes().Where(attribute => events.Contains(attribute.Name.LocalName)).Remove();
        source.Root.Attributes().Where(attribute => events.Contains(attribute.Name.LocalName)).Remove();
        source.Root.Elements().Where(element => element.Name.LocalName == "Page.Resources").Remove();
        Page page = (Page)XamlReader.Load(source.ToString());
        page.DataContext = viewModel;
        return page;
    }

    private static async Task CapturePageAsync(Page page, string output, string name)
    {
        await Task.Delay(180);
        page.UpdateLayout();
        RenderTargetBitmap bitmap = new();
        await bitmap.RenderAsync(page.XamlRoot.Content);
        byte[] pixels = (await bitmap.GetPixelsAsync()).ToArray();
        StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(output);
        StorageFile file = await folder.CreateFileAsync(name + ".png", CreationCollisionOption.ReplaceExisting);
        using var stream = await file.OpenAsync(FileAccessMode.ReadWrite);
        BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96, 96, pixels);
        await encoder.FlushAsync();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, index);
            if (child is T match) { yield return match; }
            foreach (T descendant in Descendants<T>(child)) { yield return descendant; }
        }
    }

    private sealed class ProbeSink : IApplicationErrorSink
    {
        public List<ApplicationError> Errors { get; } = [];
        public Task ReportAsync(ApplicationError error, CancellationToken token) { Errors.Add(error); return Task.CompletedTask; }
    }

    private sealed class ImportCatalog : V.IProfileManagementCatalog, V.ISubscriptionLinkCatalog, V.IPageLog
    {
        private readonly List<M.ProfileSubscriptionLink> _links = [];
        private readonly List<M.ConfigurationProfile> _profiles = [new("builtin-direct", "内置直连", "Clash#", "可用", DateTimeOffset.Now, 0, 1, true)];

        public ImportCatalog(int additionalProfiles = 0)
        {
            for (int index = 1; index <= additionalProfiles; index++)
            {
                _profiles.Add(new($"fixture-{index:D3}", $"示例配置 {index:D3}", "订阅", "可用", DateTimeOffset.Now, index, index * 3, false));
            }
        }
        public TaskCompletionSource<M.ProfileImportResult> Pending { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IReadOnlyList<M.ConfigurationProfile> GetProfiles() => _profiles;
        public IReadOnlyList<M.ProfileSubscriptionLink> GetSubscriptionLinks() => _links;
        public Task<M.ProfileSubscriptionLink> AddSubscriptionLinkAsync(string name, string uri, CancellationToken token)
        {
            M.ProfileSubscriptionLink link = new("fixture", name, uri, true, 24, DateTimeOffset.MinValue, "更新失败")
            { NextAttemptAt = DateTimeOffset.Now.AddHours(1) };
            _links.Add(link);
            return Task.FromResult(link);
        }
        public async Task<M.ProfileImportResult> ImportSubscriptionLinkAsync(M.ProfileSubscriptionLink link, CancellationToken token)
        {
            M.ProfileImportResult result = await Pending.Task.WaitAsync(token);
            if (!_profiles.Any(profile => profile.Id == result.ProfileId))
            { _profiles.Add(new(result.ProfileId, result.ProfileName, "订阅", "可用", DateTimeOffset.Now, result.NodeCount, result.RuleCount, false)); }
            return result;
        }
        public void Append(string level, string category, string message, string? detail) { }
        public Task<IReadOnlyList<M.ProfileHistoryPreview>> GetProfileHistoryPreviewsAsync(string id, CancellationToken token) => Task.FromResult<IReadOnlyList<M.ProfileHistoryPreview>>([]);
        public Task<M.ProfileImportResult> ImportLocalProfileAsync(string path, CancellationToken token) => throw new M.ProfileDependencyException(canAddFiles: true);
        public Task<M.ProfileImportResult> ValidateProfileAsync(M.ConfigurationProfile profile, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> TrySetActiveProfileAsync(string id, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> TryRenameProfileAsync(string id, string name, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> TryDeleteProfileAsync(string id, CancellationToken token) => throw new NotSupportedException();
        public Task<M.ProfileImportResult> RollbackProfileAsync(M.ProfileHistoryEntry entry, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> TryUpdateSubscriptionLinkAsync(V.SubscriptionLinkEditRequest request, CancellationToken token) => throw new NotSupportedException();
        public Task<bool> TryDeleteSubscriptionLinkAsync(string id, CancellationToken token) => throw new NotSupportedException();
        public Task<string> CheckSubscriptionLinkAsync(M.ProfileSubscriptionLink link, CancellationToken token) => throw new NotSupportedException();
    }
}
