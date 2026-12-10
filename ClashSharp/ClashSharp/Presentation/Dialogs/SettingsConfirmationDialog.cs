using System;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Keeps an open settings confirmation in the current language and leaves cancellation as the default.</summary>
internal static class SettingsConfirmationDialog
{
    internal static ThemedContentDialog ForResetAll(XamlRoot root, Func<string, string> getString) =>
        Create(root, () => getString("Settings.ResetAllSettings.Title"), () => getString("Settings.ResetAllSettings.Confirm"),
            () => getString("Command.Reset"), () => getString("Command.Cancel"));

    internal static ThemedContentDialog ForClearData(XamlRoot root, Func<string, string> getString) =>
        Create(root, () => getString("Settings.ClearAllData.Title"), () => getString("Settings.ClearAllData.Confirm"),
            () => getString("Settings.ClearAllData.Action"), () => getString("Command.Cancel"));

    internal static ThemedContentDialog ForGroup(XamlRoot root, SettingsViewModel settings, Func<string, string> getString, bool includeServiceNote) =>
        Create(root, () => settings.ResetGroupConfirmTitleText,
            () => includeServiceNote
                ? $"{settings.ResetGroupConfirmMessageText}{Environment.NewLine}{Environment.NewLine}{settings.ResetGroupServiceDeploymentNoteText}"
                : settings.ResetGroupConfirmMessageText,
            () => settings.ResetGroupToDefaultsText, () => getString("Command.Cancel"));

    private static ThemedContentDialog Create(XamlRoot root, Func<string> title, Func<string> message, Func<string> action, Func<string> cancel)
    {
        ThemedContentDialog dialog = new() { OwnerXamlRoot = root, DefaultButton = ContentDialogButton.Close };
        dialog.Localize(() =>
        {
            dialog.Title = title();
            dialog.Content = message();
            dialog.PrimaryButtonText = action();
            dialog.CloseButtonText = cancel();
        });
        return dialog;
    }
}
