extern alias Product;
using System.Xml.Linq;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using ClashSharp.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Adapters = Product::ClashSharp.Presentation.Adapters;
using Composition = Product::ClashSharp.Presentation.Composition.MainWindowComposition;
using Confirmations = Product::ClashSharp.Presentation.Dialogs.SettingsConfirmationDialog;
using Services = Product::ClashSharp.Service;
using V = Product::ClashSharp.ViewModel;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    /// <summary>Runs the real shell and page bindings with in-memory settings and no native language override.</summary>
    private async Task CheckShellSettingsLanguageAsync()
    {
        Dictionary<string, object> values = new() { [nameof(V.SettingsViewModel.DisplayLanguage)] = (int)AppLanguage.English };
        Services.AppSettingsService settings = new(values);
        Services.LocalizationService language = new() { CurrentLanguage = AppLanguage.English };
        Composition composition = Composition.CreateStartupShell(settings, language,
            static () => throw new InvalidOperationException("unexpected-proxy-restore"));
        using V.MainWindowViewModel shell = new(new Adapters.ShellLocalizationAdapter(language));
        V.SettingsViewModel page = new(new Adapters.AppSettingsStore(settings),
            _ => throw new InvalidOperationException("unexpected-language-write"),
            _ => throw new InvalidOperationException("unexpected-theme-write"), language.GetString,
            () => new("fixture.yaml", false, string.Empty), new ProbeSink(), () => { }, () => { },
            _ => Task.FromResult(false), _ => Task.CompletedTask, _ => Task.CompletedTask, (_, _) => throw new InvalidOperationException(),
            (_, _) => throw new InvalidOperationException(), (_, _, _) => throw new InvalidOperationException(),
            (_, _, _) => throw new InvalidOperationException(), _ => throw new InvalidOperationException(),
            new UnusedGroupReset(), Services.LocalizationService.GetSupportedLanguages().ToArray(),
            isDisplayLanguageRestartPending: value => value != language.CurrentLanguage);
        page.Load();
        XDocument windowMarkup = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "ImportUi", "MainWindow.xaml"));
        XDocument pageMarkup = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "ImportUi", "Settings.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var navigation = ReadControl<NavigationViewItem>(windowMarkup, node => (string?)node.Attribute(x + "Name") == "NavSettingsItem");
        var title = ReadControl<TextBlock>(pageMarkup, node => (string?)node.Attribute(x + "Name") == "PageTitleText");
        var selector = ReadControl<ComboBox>(pageMarkup, node => (string?)node.Attribute(x + "Name") == "LanguageBox");
        var warning = ReadControl<InfoBar>(pageMarkup, node => (string?)node.Attribute("Message") == "{Binding DataReplacementWarningText}");
        StackPanel panel = new() { DataContext = page, Children = { title, selector, warning } };
        StackPanel root = new() { DataContext = shell, Children = { navigation, panel } };
        using IDisposable layout = composition.BindLayoutDirection(root);
        using IDisposable binding = composition.BindCurrentPageLocalization(() => panel.DataContext as V.SettingsViewModel);
        Window window = new() { Content = root, Title = "Clash# isolated shell language validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => root.XamlRoot is not null && title.ActualWidth > 0 && selector.SelectedIndex == (int)AppLanguage.English + 1);
            page.ReloadAfterDataImport(new(false, ["fixture.warning"]));
            await WaitAsync(() => warning.IsOpen && warning.ActualHeight > 0);
            var dialog = Confirmations.ForResetAll(root.XamlRoot, language.GetString);
            TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
            dialog.Opened += (_, _) => opened.TrySetResult();
            using CancellationTokenSource lifetime = new();
            Task<ContentDialogResult> showing = dialog.ShowManagedAsync(lifetime.Token);
            try
            {
                await WaitOpenedAsync(opened.Task, showing);
                CheckLanguage("en-US", FlowDirection.LeftToRight);
                foreach (var (next, tag, direction) in new[]
                {
                    (AppLanguage.Persian, "fa-IR", FlowDirection.RightToLeft),
                    (AppLanguage.SimplifiedChinese, "zh-CN", FlowDirection.LeftToRight),
                })
                {
                    language.CurrentLanguage = next;
                    // Rendering behind the open dialog must not depend on a later post-commit page load.
                    await WaitAsync(() => dialog.FlowDirection == direction && Equals(dialog.Title, language.GetString("Settings.ResetAllSettings.Title")));
                    CheckLanguage(tag, direction);
                    values[nameof(V.SettingsViewModel.DisplayLanguage)] = (int)next;
                    page.ReloadAfterDataImport(new(false, ["fixture.warning"]));
                    await WaitAsync(() => selector.SelectedIndex == (int)next + 1);
                    CheckLanguage(tag, direction);
                }
                dialog.Hide();
                Require(await showing.WaitAsync(TimeSpan.FromSeconds(10)) == ContentDialogResult.None, "language-confirmation-accepted");
            }
            finally
            {
                lifetime.Cancel();
                try { await showing; } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            }
            page.ReloadAfterDataImport(new(false, []));
            await WaitAsync(() => !warning.IsOpen && warning.Visibility == Visibility.Collapsed);
            _results.Add(new { name = "shell-settings-live-language", passed = true, transitions = 2, nativeInputInjected = false });

            void CheckLanguage(string tag, FlowDirection direction)
            {
                string caption = language.GetString("Nav.Settings");
                Require(Equals(navigation.Content, caption) && title.Text == caption, "shell-page-language-mismatch");
                Require(root.Language == tag && root.FlowDirection == direction && dialog.FlowDirection == direction, "shell-language-direction");
                Require(dialog.CloseButtonText == language.GetString("Command.Cancel") && dialog.DefaultButton == ContentDialogButton.Close,
                    "shell-language-dialog");
                Require(warning.IsOpen && warning.Message == language.GetString("Settings.DataReplacement.Warning.Description"), "shell-language-warning");
                Require(Equals(selector.Items[0], language.GetString("Settings.Language.AutoDetect")), "shell-language-auto-choice");
            }
        }
        finally { window.Close(); }

        T ReadControl<T>(XDocument markup, Func<XElement, bool> match) where T : FrameworkElement
        {
            XElement control = new(markup.Descendants().Single(match));
            control.SetAttributeValue(XNamespace.Xmlns + "x", x.NamespaceName);
            control.Attribute("SelectionChanged")?.Remove();
            return (T)XamlReader.Load(control.ToString());
        }
    }

    private sealed class UnusedGroupReset : ISettingsRuntimeGroupReset
    {
        public Task<SettingsRuntimeGroupResetResult> ResetRuntimeGroupAsync(SettingsResetScope scope, bool canUseTransparentProxy,
            CancellationToken cancellationToken) => throw new InvalidOperationException("unexpected-reset");

        public Task<SettingsRuntimeGroupResetResult> RetryRuntimeGroupAsync(SettingsRuntimeGroupResetResult previous,
            CancellationToken cancellationToken) => throw new InvalidOperationException("unexpected-retry");
    }
}
