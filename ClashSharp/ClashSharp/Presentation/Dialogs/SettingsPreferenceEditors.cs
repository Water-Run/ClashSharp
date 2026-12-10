using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Components;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.UI;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Edits accent and tray preferences using dialog-local drafts.</summary>
internal sealed class SettingsPreferenceEditors(SettingsViewModel viewModel, Func<string, string> getString,
    Func<string, Color> parseAccentColor, Func<Color, string> formatAccentColor, IApplicationErrorSink errorSink)
{
    internal async Task EditAccentAsync(XamlRoot xamlRoot, CancellationToken cancellationToken)
    {
        ColorPicker picker = new()
        {
            Color = parseAccentColor(viewModel.AppAccentColorValue),
            IsAlphaEnabled = false,
            IsMoreButtonVisible = false,
            Width = 320,
            MaxWidth = 320,
        };
        using ColorPickerLocalization pickerLabels = new(picker, getString, errorSink);

        Grid pickerPanel = new()
        {
            Width = 340,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        pickerPanel.Children.Add(picker);

        ScrollViewer pickerScroll = new()
        {
            Content = pickerPanel,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Enabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxHeight = Math.Max(1, DialogViewport.GetAvailableSize(xamlRoot).Height - 200),
        };
        AutomationProperties.SetAutomationId(pickerScroll, "AccentColorScrollViewer");
        // Keep room for the native title and action row. An unconstrained child measure
        // lets the picker expose all channels instead of clipping its final input rows.
        void UpdatePickerViewport(XamlRoot sender, XamlRootChangedEventArgs args) =>
            pickerScroll.MaxHeight = Math.Max(1, DialogViewport.GetAvailableSize(sender).Height - 200);

        ThemedContentDialog dialog = new()
        {
            Title = viewModel.AppAccentColorTitleText,
            Content = pickerScroll,
            PrimaryButtonText = viewModel.AppAccentColorPickText,
            CloseButtonText = getString("Command.Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            OwnerXamlRoot = xamlRoot,
        };
        dialog.Resources["ContentDialogMaxWidth"] = 420d;
        dialog.Localize(() =>
        {
            dialog.Title = viewModel.AppAccentColorTitleText;
            dialog.PrimaryButtonText = viewModel.AppAccentColorPickText;
            dialog.CloseButtonText = getString("Command.Cancel");
            pickerLabels.RefreshLocalization();
        });

        ContentDialogResult result;
        xamlRoot.Changed += UpdatePickerViewport;
        try { result = await dialog.ShowManagedAsync(cancellationToken); }
        finally { xamlRoot.Changed -= UpdatePickerViewport; }
        if (result is not ContentDialogResult.Primary)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        await viewModel.ApplyCustomAccentColorAsync(formatAccentColor(picker.Color), cancellationToken);
    }

    internal async Task EditTrayAsync(XamlRoot xamlRoot, CancellationToken cancellationToken)
    {
        HashSet<string> selectedIds = new(
            viewModel.TrayVisibleFeatureIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            StringComparer.OrdinalIgnoreCase);
        SearchableOptionList optionList = new()
        {
            SearchHeader = getString("Settings.Tray.VisibleFeatures.SelectionRequired"),
            SearchPlaceholder = viewModel.TrayVisibleFeatureSearchPlaceholderText,
            EmptyText = getString("Common.NoMatchingOptions"),
            AllowMultiple = true,
            AllowReorder = true,
            MoveUpText = getString("Command.MoveUp"),
            MoveDownText = getString("Command.MoveDown"),
            ReorderHint = getString("Settings.Tray.VisibleFeatures.ReorderHint"),
            MaxListHeight = 360,
        };
        IEnumerable<SettingsTrayFeatureDefinition> orderedFeatures = viewModel.GetTrayVisibleFeatureDefinitions()
            .Concat(SettingsViewModel.TrayFeatureDefinitions)
            .DistinctBy(static feature => feature.Id, StringComparer.OrdinalIgnoreCase);
        optionList.SetOptions(orderedFeatures.Select(feature => new SearchableOptionItem(
            feature.Id,
            getString(feature.TitleKey),
            string.Empty,
            getString(feature.DescriptionKey),
            feature.Glyph,
            feature.Id,
            selectedIds.Contains(feature.Id))));

        ThemedContentDialog dialog = new()
        {
            Title = viewModel.TrayVisibleFeaturesTitleText,
            Content = optionList,
            IsPrimaryButtonEnabled = optionList.SelectedOptions.Count > 0,
            PrimaryButtonText = getString("Command.Save"),
            CloseButtonText = getString("Command.Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            OwnerXamlRoot = xamlRoot,
        };

        optionList.SelectionChanged += (_, _) => dialog.IsPrimaryButtonEnabled = optionList.SelectedOptions.Count > 0;
        using SearchableOptionDialogLayout layout = new(dialog, optionList);
        dialog.Localize(() =>
        {
            dialog.Title = viewModel.TrayVisibleFeaturesTitleText;
            dialog.PrimaryButtonText = getString("Command.Save");
            dialog.CloseButtonText = getString("Command.Cancel");
            optionList.SearchHeader = getString("Settings.Tray.VisibleFeatures.SelectionRequired");
            optionList.SearchPlaceholder = viewModel.TrayVisibleFeatureSearchPlaceholderText;
            optionList.EmptyText = getString("Common.NoMatchingOptions");
            optionList.MoveUpText = getString("Command.MoveUp");
            optionList.MoveDownText = getString("Command.MoveDown");
            optionList.ReorderHint = getString("Settings.Tray.VisibleFeatures.ReorderHint");
            foreach (SearchableOptionItem option in optionList.Options)
            {
                SettingsTrayFeatureDefinition feature = SettingsViewModel.TrayFeatureDefinitions.First(item => item.Id == option.Id);
                option.UpdateDisplay(getString(feature.TitleKey), string.Empty, getString(feature.DescriptionKey));
            }
            optionList.RefreshFilter();
            layout.RefreshLayout();
        });
        if (await dialog.ShowManagedAsync(cancellationToken) is ContentDialogResult.Primary)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await viewModel.ApplyTrayVisibleFeatureIdsAsync(optionList.SelectedOptions.Select(static option => option.Id), cancellationToken);
        }
    }
}
