using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Presentation.Adapters;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Displays private MCP client configuration for the lifetime of its owning dialog.</summary>
internal sealed class McpConfigurationPresenter(McpSettingsViewModel settings, Func<string, string> getString)
{
    internal async Task ShowAsync(XamlRoot root, string configuration, CancellationToken cancellationToken)
    {
        // AcceptsReturn must be set before Text: a single-line TextBox truncates assigned text at its first line break.
        TextBox configurationText = new()
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            IsReadOnly = true,
            Text = configuration,
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            MinHeight = 160,
            MaxHeight = 320,
            MinWidth = 400,
            IsSpellCheckEnabled = false,
        };
        ScrollViewer.SetVerticalScrollBarVisibility(configurationText, ScrollBarVisibility.Auto);
        TextBlock warning = new()
        {
            Text = settings.ManualCopyDescriptionText,
            TextWrapping = TextWrapping.Wrap,
            Style = (Style)Microsoft.UI.Xaml.Application.Current.Resources["ClashSecondaryCaptionTextBlockStyle"],
        };
        InfoBar copyFailure = new()
        {
            Severity = InfoBarSeverity.Error,
            IsClosable = false,
            IsOpen = false,
            Message = settings.ManualCopyFailedText,
        };
        StackPanel content = new() { Spacing = 12, MaxWidth = 560 };
        content.Children.Add(warning);
        content.Children.Add(configurationText);
        content.Children.Add(copyFailure);
        ThemedContentDialog dialog = new()
        {
            Title = settings.ManualCopyTitleText,
            Content = content,
            PrimaryButtonText = settings.ManualCopyButtonText,
            CloseButtonText = getString("Command.Close"),
            DefaultButton = ContentDialogButton.Primary,
            OwnerXamlRoot = root,
        };
        dialog.Localize(() =>
        {
            dialog.Title = settings.ManualCopyTitleText;
            AutomationProperties.SetName(configurationText, settings.ManualCopyTitleText);
            dialog.PrimaryButtonText = settings.ManualCopyButtonText;
            dialog.CloseButtonText = getString("Command.Close");
            warning.Text = settings.ManualCopyDescriptionText;
            copyFailure.Message = settings.ManualCopyFailedText;
        });
        void SelectConfiguration(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            configurationText.Focus(FocusState.Programmatic);
            configurationText.SelectAll();
        }
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Task selectionCopy = Task.CompletedTask;
        async Task CopySelectionAsync(string selected)
        {
            try
            {
                bool copied = await McpClientClipboard.TryCopyAsync(selected, configurationText.DispatcherQueue, lifetime.Token);
                if (!lifetime.IsCancellationRequested) { copyFailure.IsOpen = !copied; }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
            {
                copyFailure.IsOpen = true;
            }
        }
        void CopySelection(TextBox sender, TextControlCopyingToClipboardEventArgs args)
        {
            // Suppress the native copy before yielding, including keyboard and context menu copies.
            args.Handled = true;
            if (selectionCopy.IsCompleted && !string.IsNullOrWhiteSpace(sender.SelectedText))
            {
                selectionCopy = CopySelectionAsync(sender.SelectedText);
            }
        }
        async void CopyConfiguration(ContentDialog sender, ContentDialogButtonClickEventArgs e)
        {
            ContentDialogButtonClickDeferral deferral = e.GetDeferral();
            try
            {
                await selectionCopy;
                if (!await McpClientClipboard.TryCopyAsync(configuration, configurationText.DispatcherQueue, lifetime.Token))
                {
                    // Keep the dialog open so the selected text can still be copied with Ctrl+C.
                    e.Cancel = true;
                    copyFailure.IsOpen = true;
                    configurationText.Focus(FocusState.Programmatic);
                    configurationText.SelectAll();
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                e.Cancel = false;
            }
            catch (Exception failure) when (!ExceptionGraphClassifier.IsProcessFatal(failure))
            {
                e.Cancel = true;
                copyFailure.IsOpen = true;
            }
            finally
            {
                deferral.Complete();
            }
        }

        configurationText.CopyingToClipboard += CopySelection;
        dialog.Opened += SelectConfiguration;
        dialog.PrimaryButtonClick += CopyConfiguration;
        try
        {
            await dialog.ShowManagedAsync(cancellationToken);
        }
        finally
        {
            dialog.Opened -= SelectConfiguration;
            dialog.PrimaryButtonClick -= CopyConfiguration;
            configurationText.CopyingToClipboard -= CopySelection;
            configurationText.Text = string.Empty;
            lifetime.Cancel();
            await selectionCopy;
        }
    }
}
