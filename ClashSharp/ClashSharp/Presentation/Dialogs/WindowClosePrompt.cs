using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Owns one window's exit confirmation on its UI thread. Only the original request can approve exit.</summary>
internal sealed class WindowClosePrompt
{
    internal ThemedContentDialog? ActiveDialog { get; private set; }

    internal async Task<bool> ConfirmAsync(XamlRoot owner, Func<bool> isProxyTakeoverActive,
        Func<string, string> getString, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ActiveDialog is not null) { return false; }

        ThemedContentDialog dialog = new() { OwnerXamlRoot = owner, DefaultButton = ContentDialogButton.Close };
        ActiveDialog = dialog;
        try
        {
            // A language change must preserve the warning the user was asked to confirm.
            bool takeover = isProxyTakeoverActive();
            dialog.Localize(() =>
            {
                dialog.Title = getString(takeover ? "Close.ProxyActive.Title" : "Close.Confirm.Title");
                dialog.Content = getString(takeover ? "Close.ProxyActive.Message" : "Close.Confirm.Message");
                dialog.PrimaryButtonText = getString("Command.Close");
                dialog.CloseButtonText = getString("Command.Cancel");
            });
            ContentDialogResult result = await dialog.ShowManagedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return result == ContentDialogResult.Primary;
        }
        finally { ActiveDialog = null; }
    }
}
