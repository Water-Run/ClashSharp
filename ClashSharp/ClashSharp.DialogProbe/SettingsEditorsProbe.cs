extern alias Product;
using ClashSharp.Model;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Confirmations = Product::ClashSharp.Presentation.Dialogs.SettingsConfirmationDialog;
using Strings = Product::ClashSharp.Strings.LocalizationResources;
using UrlEditor = Product::ClashSharp.Presentation.Dialogs.SettingsConnectionTestUrlEditor;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    private async Task CheckSettingsEditorsAsync()
    {
        Grid root = new();
        Window window = new() { Content = root, Title = "Clash# isolated settings dialog validation" };
        window.Activate();
        try
        {
            await WaitAsync(() => root.XamlRoot is not null);
            await CheckDestructiveSettingsConfirmationAsync(root, clearData: false);
            await CheckDestructiveSettingsConfirmationAsync(root, clearData: true);
            await CheckSettingsUrlDraftAsync(root, save: false);
            await CheckSettingsUrlDraftAsync(root, save: true);
            _results.Add(new
            {
                name = "settings-modal-language-and-drafts",
                passed = true,
                confirmations = 2,
                urlDrafts = 2,
                networkRequests = 0,
                nativeInputInjected = false,
            });
        }
        finally { window.Close(); }
    }

    private static async Task CheckDestructiveSettingsConfirmationAsync(Grid root, bool clearData)
    {
        AppLanguage language = AppLanguage.English;
        string Text(string key) => Strings.Translations[language][key];
        root.Language = "en-US";
        var dialog = clearData ? Confirmations.ForClearData(root.XamlRoot, Text) : Confirmations.ForResetAll(root.XamlRoot, Text);
        TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        dialog.Opened += (_, _) => opened.TrySetResult();
        using CancellationTokenSource lifetime = new();
        Task<ContentDialogResult> presentation = dialog.ShowManagedAsync(lifetime.Token);
        try
        {
            await WaitOpenedAsync(opened.Task, presentation);
            language = AppLanguage.Persian;
            root.Language = "fa-IR";
            root.FlowDirection = FlowDirection.RightToLeft;
            string prefix = clearData ? "Settings.ClearAllData." : "Settings.ResetAllSettings.";
            await WaitAsync(() => Equals(dialog.Title, Text(prefix + "Title")) && dialog.FlowDirection == FlowDirection.RightToLeft);
            Require(Equals(dialog.Content, Text(prefix + "Confirm"))
                && dialog.PrimaryButtonText == Text(clearData ? "Settings.ClearAllData.Action" : "Command.Reset")
                && dialog.CloseButtonText == Text("Command.Cancel") && dialog.DefaultButton == ContentDialogButton.Close,
                "settings-confirmation-localization");
            dialog.Hide();
            Require(await presentation.WaitAsync(TimeSpan.FromSeconds(10)) == ContentDialogResult.None, "dismissed-confirmation-accepted");
        }
        finally
        {
            lifetime.Cancel();
            try { await presentation; } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            root.FlowDirection = FlowDirection.LeftToRight;
        }
    }

    private static async Task CheckSettingsUrlDraftAsync(Grid root, bool save)
    {
        AppLanguage language = AppLanguage.English;
        string Text(string key) => Strings.Translations[language][key];
        root.Language = "en-US";
        UrlEditor editor = new(root.XamlRoot, Text, "https://one.example/", "https://two.example/", "https://direct.example/");
        TaskCompletionSource opened = new(TaskCreationOptions.RunContinuationsAsynchronously);
        editor.Dialog.Opened += (_, _) => opened.TrySetResult();
        List<string[]> writes = [];
        using CancellationTokenSource lifetime = new();
        Task showing = editor.ShowAsync((first, second, direct, token) =>
        {
            token.ThrowIfCancellationRequested();
            writes.Add([first, second, direct]);
            return Task.CompletedTask;
        }, lifetime.Token);
        try
        {
            await WaitOpenedAsync(opened.Task, showing);
            ScrollViewer scroll = (ScrollViewer)editor.Dialog.Content;
            TextBox[] fields = Descendants<TextBox>(scroll).ToArray();
            Require(fields.Length == 3 && scroll.ActualWidth > 0 && double.IsFinite(scroll.MaxHeight), "settings-url-viewport");
            fields[0].Text = "https://draft.example/";
            fields[2].Text = "ftp://invalid.example/";
            language = AppLanguage.SimplifiedChinese;
            root.Language = "zh-Hans";
            await WaitAsync(() => Equals(editor.Dialog.Title, Text("Settings.ConnectionTestUrl.Title")));
            Require(AutomationProperties.GetName(fields[0]) == Text("Settings.ConnectionTestUrl.Proxy1")
                && fields[0].Text == "https://draft.example/" && fields[2].Text == "ftp://invalid.example/", "settings-url-draft-lost");
            Button primary = Descendants<Button>(editor.Dialog).Single(button => button.Name == "PrimaryButton");
            InvokeSettingsButton(primary);
            await WaitAsync(() => Descendants<InfoBar>(scroll).Any(bar => bar.IsOpen));
            Require(!showing.IsCompleted && writes.Count == 0, "settings-invalid-url-accepted");
            InvokeSettingsButton(Descendants<HyperlinkButton>(scroll).Single());
            await WaitAsync(() => fields[2].Text == Product::ClashSharp.ViewModel.SettingsViewModel.DefaultConnectionTestDirectUrl);
            Require(writes.Count == 0, "settings-restore-persisted-before-save");
            fields[0].Text = "https://accepted.example/";
            if (save) { InvokeSettingsButton(primary); }
            else { lifetime.Cancel(); }
            try { await showing.WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (OperationCanceledException) when (!save && lifetime.IsCancellationRequested) { }
            Require(save ? writes.Count == 1 && writes[0].SequenceEqual(fields.Select(field => field.Text))
                : writes.Count == 0, "settings-url-write-count-or-values");
        }
        finally
        {
            lifetime.Cancel();
            try { await showing; } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        }
    }

    private static void InvokeSettingsButton(FrameworkElement button)
    {
        AutomationPeer peer = FrameworkElementAutomationPeer.CreatePeerForElement(button);
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke();
    }
}
