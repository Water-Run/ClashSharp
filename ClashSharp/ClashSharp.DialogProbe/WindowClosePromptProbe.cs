extern alias Product;
using ClashSharp.Model;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using ClosePrompt = Product::ClashSharp.Presentation.Dialogs.WindowClosePrompt;
using Localization = Product::ClashSharp.Service.LocalizationService;

namespace ClashSharp.DialogProbe;

public sealed partial class ProbeApplication
{
    /// <summary>Exercises the production confirmation without requesting real application shutdown.</summary>
    private async Task CheckRepeatedCloseAsync()
    {
        Localization localization = new() { CurrentLanguage = AppLanguage.English };
        Button focus = new() { Content = "Owner" };
        Grid root = new() { Language = "en-US", Children = { focus } };
        Window owner = new() { Content = root, Title = "Clash# isolated close confirmation" };
        ClosePrompt prompt = new();
        owner.Activate();
        try
        {
            await WaitAsync(() => root.XamlRoot is not null && focus.ActualWidth > 0);
            Require(focus.Focus(FocusState.Programmatic), "close-owner-focus");
            // An exception while constructing the warning must not prevent the next attempt.
            InvalidOperationException failure = new("close-label-unavailable");
            try
            {
                await prompt.ConfirmAsync(root.XamlRoot, () => false, _ => throw failure, CancellationToken.None);
                throw new InvalidOperationException("close-error-lost");
            }
            catch (InvalidOperationException exception) when (ReferenceEquals(exception, failure)) { }
            Require(prompt.ActiveDialog is null, "close-initialization-leaked");

            int reads = 0;
            int approvals = 0;
            foreach (string action in new[] { "dismiss", "cancel", "confirm" })
            {
                using CancellationTokenSource lifetime = new();
                bool takeover = action == "dismiss";
                Task<bool> request = prompt.ConfirmAsync(root.XamlRoot, () => { reads++; return takeover; },
                    localization.GetString, lifetime.Token);
                try
                {
                    var dialog = prompt.ActiveDialog ?? throw new InvalidOperationException("close-not-admitted");
                    await WaitAsync(() => dialog.XamlRoot is not null && Descendants<Button>(dialog)
                        .Any(button => button.Name == "PrimaryButton" && button.ActualWidth > 0));
                    for (int index = 0; index < 3; index++)
                    {
                        Task<bool> duplicate = prompt.ConfirmAsync(root.XamlRoot, () => throw new InvalidOperationException("close-read-twice"),
                            localization.GetString, lifetime.Token);
                        Require(duplicate.IsCompletedSuccessfully && !await duplicate && ReferenceEquals(dialog, prompt.ActiveDialog)
                            && !request.IsCompleted, "close-reentered");
                    }
                    if (takeover)
                    {
                        localization.CurrentLanguage = AppLanguage.Persian;
                        root.Language = "fa-IR";
                        root.FlowDirection = FlowDirection.RightToLeft;
                    }
                    string prefix = takeover ? "Close.ProxyActive." : "Close.Confirm.";
                    Require(Equals(dialog.Title, localization.GetString(prefix + "Title"))
                        && Equals(dialog.Content, localization.GetString(prefix + "Message"))
                        && dialog.PrimaryButtonText == localization.GetString("Command.Close")
                        && dialog.CloseButtonText == localization.GetString("Command.Cancel")
                        && dialog.DefaultButton == ContentDialogButton.Close, "close-warning-or-default");
                    if (action == "confirm")
                    {
                        InvokeDialogButton(Descendants<Button>(dialog).Single(button => button.Name == "PrimaryButton"));
                    }
                    else if (action == "cancel") { lifetime.Cancel(); }
                    else { dialog.Hide(); }
                    try
                    {
                        bool approved = await request.WaitAsync(TimeSpan.FromSeconds(10));
                        Require(action != "cancel" && approved == (action == "confirm"), "close-unexpected-decision");
                        if (approved) { approvals++; }
                    }
                    catch (OperationCanceledException) when (action == "cancel" && lifetime.IsCancellationRequested) { }
                    Require(prompt.ActiveDialog is null, "close-prompt-retained");
                    await WaitAsync(() => ReferenceEquals(FocusManager.GetFocusedElement(root.XamlRoot), focus));
                }
                finally
                {
                    lifetime.Cancel();
                    try { await request; } catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
                }
            }
            Require(reads == 3 && approvals == 1, "close-confirmation-count");
            _results.Add(new { name = "repeated-window-close", passed = true, duplicates = 9, approvals, nativeInputInjected = false });
        }
        finally { owner.Close(); }
    }
}
