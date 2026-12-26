using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Requires a distinct confirmation before moving data, even if the first button is double-clicked.</summary>
internal sealed class StartupRecoveryPrompt
{
    internal ThemedContentDialog? ActiveDialog { get; private set; }

    internal async Task<bool> ConfirmAsync(XamlRoot owner, Func<string, string, string> resolve, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (ActiveDialog is not null) { return false; }
        ThemedContentDialog dialog = new() { OwnerXamlRoot = owner, DefaultButton = ContentDialogButton.Close };
        ActiveDialog = dialog;
        try
        {
            dialog.Localize(() =>
            {
                dialog.Title = resolve("Startup.Recovery.SetAside", "Keep the data aside and start again");
                dialog.Content = resolve("Startup.Recovery.ConfirmDescription",
                    "Clash# will restart and move the current data to a dated folder next to it. Profiles, subscriptions, triggers and logs will not appear until you copy them back from that folder.");
                dialog.PrimaryButtonText = resolve("Startup.Recovery.Confirm", "Move the data aside and restart");
                dialog.CloseButtonText = resolve("Command.Cancel", "Cancel");
            });
            ContentDialogResult result = await dialog.ShowManagedAsync(token);
            token.ThrowIfCancellationRequested();
            return result == ContentDialogResult.Primary;
        }
        finally { ActiveDialog = null; }
    }
}
