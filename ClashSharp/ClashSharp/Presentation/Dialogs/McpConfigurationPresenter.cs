using System;
using System.Threading;
using System.Threading.Tasks;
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
        async void CopyConfiguration(ContentDialog sender, ContentDialogButtonClickEventArgs e)
        {
            ContentDialogButtonClickDeferral deferral = e.GetDeferral();
            try
            {
                if (!await McpClientClipboard.TryCopyAsync(configuration, configurationText.DispatcherQueue, cancellationToken))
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
            finally
            {
                deferral.Complete();
            }
        }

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
            configurationText.Text = string.Empty;
        }
    }
}
