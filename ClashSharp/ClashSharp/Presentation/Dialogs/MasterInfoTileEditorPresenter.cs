using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Components;
using ClashSharp.Presentation.Layout;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.Settings;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Edits a tile layout draft. Named template mutations are saved independently of the dialog result.</summary>
internal sealed class MasterInfoTileEditorPresenter(
    MasterControlViewModel viewModel, Func<string, string> getString, IApplicationErrorSink errorSink)
{
    private readonly MasterControlViewModel _viewModel = viewModel;
    private readonly Func<string, string> _getString = getString;
    private readonly IApplicationErrorSink _errorSink = errorSink;

    private const double InfoTileEditorMinListHeight = MasterControlTileSizingPolicy.EditorMinimumListHeight;

    /// <summary>ContentDialog padding and border on both sides; the editor width excludes this frame.</summary>
    private const double InfoTileEditorDialogFrame = 50;

    /// <summary>Right gutter the option list keeps for its scroll bar; rows above and below align to it.</summary>
    private const double InfoTileEditorScrollGutter = 14;

    /// <summary>Opens the tile editor: visible tiles, layout templates and the saved template list.</summary>
    /// <remarks>
    /// Tile visibility is a draft committed only by Save. Template list changes (save as, delete, restore defaults)
    /// are explicit actions that persist immediately, so they survive Cancel.
    /// </remarks>
    internal async Task ShowAsync(XamlRoot dialogRoot, CancellationToken cancellationToken)
    {
        double editorWidth = CalculateInfoTilesEditorWidth(dialogRoot);
        SearchableOptionList optionList = new()
        {
            SearchPlaceholder = _viewModel.SearchInfoTilesPlaceholderText,
            EmptyText = _getString("Common.NoMatchingOptions"),
            AllowMultiple = true,
            MaxListHeight = InfoTileEditorMinListHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        optionList.SetOptions(_viewModel.InfoTiles.Select(tile => new SearchableOptionItem(
            tile.Id,
            tile.Title,
            tile.TypeText,
            tile.Description,
            tile.Glyph,
            tile,
            tile.IsVisible)));

        IReadOnlyList<MasterInfoTilePresetEntry> templateEntries = _viewModel.InfoTilePresetEntries;
        IReadOnlyList<MasterInfoTilePreset> presets = [];
        MasterInfoTileEditorSession session = new(_viewModel,
            () => optionList.SelectedOptions.Select(static option => option.Id));
        bool applyingTemplate = false;
        HyperlinkButton restoreTemplates = new() { Padding = new Thickness(0) };
        MasterInfoTilePresetControls templates = new(_getString, InfoTileEditorScrollGutter);

        StackPanel panel = new()
        {
            Spacing = 10,
            Width = editorWidth,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        TextBlock editorDescription = new()
        {
            Text = _viewModel.InfoTileSelectionDescriptionText,
            Opacity = 0.72,
            TextWrapping = TextWrapping.WrapWholeWords,
        };
        panel.Children.Add(editorDescription);
        panel.Children.Add(templates.Header);
        panel.Children.Add(templates.Row);
        panel.Children.Add(optionList);

        TextBlock selectionCount = new()
        {
            FlowDirection = FlowDirection.LeftToRight,
            TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        void RefreshSelectionCount()
        {
            string description = string.Format(
                CultureInfo.CurrentCulture,
                _getString("Master.Tile.SelectedCount.Format"),
                optionList.SelectedOptions.Count,
                optionList.Options.Count);
            selectionCount.Text = string.Format(
                CultureInfo.CurrentCulture,
                "{0} / {1}",
                optionList.SelectedOptions.Count,
                optionList.Options.Count);
            AutomationProperties.SetName(selectionCount, description);
            ToolTipService.SetToolTip(selectionCount, description);
        }

        void SelectTemplate(MasterInfoTilePreset? preset)
        {
            templates.Picker.SelectedItem = preset is null
                ? null
                : templates.Picker.Items.OfType<ComboBoxItem>().FirstOrDefault(item => item.Tag is MasterInfoTilePreset candidate && candidate.Id == preset.Id);
            ToolTipService.SetToolTip(templates.Picker, (templates.Picker.SelectedItem as ComboBoxItem)?.Tag is MasterInfoTilePreset chosen ? chosen.Description : null);
            templates.Delete.IsEnabled = templates.Picker.IsEnabled && templates.Picker.SelectedItem is not null;
        }

        void RebuildTemplates(string? selectId)
        {
            bool previousApplying = applyingTemplate;
            applyingTemplate = true;
            try
            {
                presets = MasterInfoTilePresetCatalog.Create(
                    _getString,
                    _viewModel.RecommendedInfoTileIds,
                    _viewModel.InfoTiles.Select(static tile => tile.Id).ToArray(),
                    templateEntries);
                templates.Picker.Items.Clear();
                foreach (MasterInfoTilePreset preset in presets)
                {
                    TextBlock label = new() { Text = preset.Title, TextTrimming = TextTrimming.CharacterEllipsis };
                    ComboBoxItem item = new() { Content = label, Tag = preset };
                    AutomationProperties.SetName(item, preset.Title);
                    ToolTipService.SetToolTip(item, preset.Description);
                    templates.Picker.Items.Add(item);
                }

                List<string> selected = session.GetOrder();
                SelectTemplate(MasterInfoTilePresetCatalog.MatchSelection(presets, selected, selectId));
            }
            finally { applyingTemplate = previousApplying; }
        }

        void SetAllChecked(bool isChecked)
        {
            // Bulk visibility includes options hidden by the search; only Save commits the draft.
            foreach (SearchableOptionItem option in optionList.Options)
            {
                option.IsChecked = isChecked;
            }
            SelectTemplate(null);
            RefreshSelectionCount();
        }
        optionList.SelectionChanged += (_, _) =>
        {
            if (applyingTemplate) { return; }
            SelectTemplate(null);
            RefreshSelectionCount();
        };
        void ApplyTemplate(IReadOnlyList<string> order, string? selectedId = null)
        {
            applyingTemplate = true;
            try
            {
                session.PreferOrder(order);
                HashSet<string> selected = order.ToHashSet(StringComparer.Ordinal);
                foreach (SearchableOptionItem option in optionList.Options) { option.IsChecked = selected.Contains(option.Id); }
                SelectTemplate(MasterInfoTilePresetCatalog.MatchSelection(presets, order, selectedId));
                RefreshSelectionCount();
            }
            finally { applyingTemplate = false; }
        }
        templates.Picker.SelectionChanged += (_, _) =>
        {
            if (!applyingTemplate && templates.Picker.SelectedItem is ComboBoxItem { Tag: MasterInfoTilePreset chosen })
            {
                ApplyTemplate(chosen.TileIds, chosen.Id);
            }
        };

        // Template list changes persist immediately and report failures without discarding the tile draft.
        void SetTemplateControlsEnabled(bool enabled)
        {
            templates.Picker.IsEnabled = enabled;
            templates.Save.IsEnabled = enabled;
            templates.ConfirmSave.IsEnabled = enabled;
            templates.ConfirmRestore.IsEnabled = enabled;
            templates.NameBox.IsEnabled = enabled;
            restoreTemplates.IsEnabled = enabled;
            templates.Delete.IsEnabled = enabled && templates.Picker.SelectedItem is not null;
        }

        Task<bool> PersistTemplatesAsync(Func<Task<IReadOnlyList<MasterInfoTilePresetEntry>>> change, string? selectId) =>
            session.TryChangePresetAsync(async () =>
            {
                SetTemplateControlsEnabled(false);
                try
                {
                    templateEntries = await change();
                    RebuildTemplates(selectId);
                    return true;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }
                catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
                {
                    if (templates.SaveFlyout.IsOpen) { templates.ShowError("Application.UnexpectedError"); }
                    await _errorSink.ReportAsync(new ApplicationError("master-tile-templates", exception), CancellationToken.None);
                    return false;
                }
                finally
                {
                    SetTemplateControlsEnabled(true);
                }
            });

        templates.SaveFlyout.Opening += (_, _) =>
        {
            templates.NameBox.Text = (templates.Picker.SelectedItem as ComboBoxItem)?.Tag is MasterInfoTilePreset { IsBuiltIn: false } custom
                ? custom.Title
                : string.Empty;
            templates.ClearError();
        };
        templates.SaveFlyout.Opened += (_, _) => templates.NameBox.Focus(FocusState.Programmatic);
        async Task SaveTemplateAsync()
        {
            if (!MasterInfoTilePresetList.TryNormalizeName(templates.NameBox.Text, out string name))
            {
                templates.ShowError("Master.Preset.NameInvalid");
                return;
            }

            List<string> selected = session.GetOrder();
            if (selected.Count == 0)
            {
                templates.ShowError("Master.Preset.EmptySelection");
                return;
            }

            MasterInfoTilePresetEntry template = MasterInfoTilePresetEntry.Custom(name, selected);
            List<MasterInfoTilePresetEntry> next = templateEntries.ToList();
            int existing = next.FindIndex(entry => !entry.IsBuiltIn && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                next[existing] = template;
            }
            else if (next.Count >= MasterInfoTilePresetList.MaximumEntries)
            {
                templates.ShowError("Master.Preset.TooMany.Format", MasterInfoTilePresetList.MaximumEntries);
                return;
            }
            else
            {
                next.Add(template);
            }

            if (await PersistTemplatesAsync(() =>
            {
                session.PreferOrder(selected);
                return _viewModel.SaveInfoTilePresetsAsync(next, cancellationToken);
            }, "custom:" + name))
            {
                templates.SaveFlyout.Hide();
            }
        }
        templates.ConfirmSave.Click += async (_, _) => await SaveTemplateAsync();
        templates.NameBox.KeyDown += async (_, args) =>
        {
            if (args.Key != Windows.System.VirtualKey.Enter) { return; }
            args.Handled = true;
            await SaveTemplateAsync();
        };
        templates.Delete.Click += async (_, _) =>
        {
            if ((templates.Picker.SelectedItem as ComboBoxItem)?.Tag is not MasterInfoTilePreset { Entry: { } removed })
            {
                return;
            }

            List<MasterInfoTilePresetEntry> next = templateEntries.Where(entry => !ReferenceEquals(entry, removed)).ToList();
            await PersistTemplatesAsync(() => _viewModel.SaveInfoTilePresetsAsync(next, cancellationToken), null);
        };

        Button showAll = new() { Content = _getString("Master.Tile.ShowAll") };
        Button hideAll = new() { Content = _getString("Master.Tile.HideAll") };
        AutomationProperties.SetAutomationId(showAll, "ShowAllTilesButton");
        AutomationProperties.SetAutomationId(hideAll, "HideAllTilesButton");
        showAll.Click += (_, _) => SetAllChecked(true);
        hideAll.Click += (_, _) => SetAllChecked(false);
        TextBlock restoreLabel = new() { Text = _getString("Master.Tile.RestoreRecommended"), TextWrapping = TextWrapping.Wrap };
        HyperlinkButton restoreLayout = new() { Content = restoreLabel, Padding = new Thickness(0) };
        AutomationProperties.SetAutomationId(restoreLayout, "RestoreRecommendedTilesButton");
        restoreLayout.Click += (_, _) => ApplyTemplate(_viewModel.RecommendedInfoTileIds);
        TextBlock restoreTemplatesLabel = new() { Text = _getString("Master.Preset.RestoreDefaults"), TextWrapping = TextWrapping.Wrap };
        restoreTemplates.Content = restoreTemplatesLabel;
        AutomationProperties.SetAutomationId(restoreTemplates, "RestoreDefaultInfoTilePresetsButton");
        Task<bool> RestoreDefaultsAsync() =>
            PersistTemplatesAsync(() => _viewModel.RestoreDefaultInfoTilePresetsAsync(cancellationToken), null);
        restoreTemplates.Click += async (_, _) =>
        {
            if (templateEntries.Any(entry => !entry.IsBuiltIn))
            {
                templates.RestoreFlyout.ShowAt(restoreTemplates);
                return;
            }
            await RestoreDefaultsAsync();
        };
        templates.ConfirmRestore.Click += async (_, _) =>
        {
            templates.RestoreFlyout.Hide();
            await RestoreDefaultsAsync();
        };
        Grid selectionActions = BuildSelectionActions(showAll, hideAll, selectionCount, restoreLayout, restoreTemplates);
        panel.Children.Add(selectionActions);
        RebuildTemplates(null);
        RefreshSelectionCount();

        // The owned ContentDialog does not expose a scrolling viewport when its
        // stack is measured unconstrained. Keep the action bar outside the body.
        ScrollViewer body = new()
        {
            Name = "TileEditorBody",
            Content = panel,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        ThemedContentDialog dialog = new()
        {
            Title = _viewModel.EditInfoTilesText,
            Content = body,
            PrimaryButtonText = _getString("Command.Save"),
            CloseButtonText = _getString("Command.Cancel"),
            DefaultButton = ContentDialogButton.Primary,
            OwnerXamlRoot = dialogRoot,
        };
        dialog.Resources["ContentDialogMaxWidth"] = editorWidth + InfoTileEditorDialogFrame;

        void UpdateEditorBounds()
        {
            // Virtualized rows and filtered results must not move the dialog or its controls.
            double width = CalculateInfoTilesEditorWidth(dialogRoot);
            if (panel.Width != width)
            {
                panel.Width = width;
                dialog.Resources["ContentDialogMaxWidth"] = width + InfoTileEditorDialogFrame;
            }
            body.MaxHeight = MasterControlTileSizingPolicy.ResolveEditorBodyHeight(DialogViewport.GetAvailableSize(dialogRoot).Height);
            optionList.MaxListHeight = CalculateInfoTilesEditorListHeight(dialogRoot, panel, optionList);
        }
        void ResizeEditor(XamlRoot sender, XamlRootChangedEventArgs args) => UpdateEditorBounds();
        void EditorLoaded(object sender, RoutedEventArgs args) => UpdateEditorBounds();
        void ActionsSizeChanged(object sender, SizeChangedEventArgs args) => UpdateEditorBounds();

        dialog.Localize(() =>
        {
            // Refresh display metadata only; the selected template and its ordered draft remain captured.
            _viewModel.RefreshLocalization();
            dialog.Title = _viewModel.EditInfoTilesText;
            dialog.PrimaryButtonText = _getString("Command.Save");
            dialog.CloseButtonText = _getString("Command.Cancel");
            editorDescription.Text = _viewModel.InfoTileSelectionDescriptionText;
            optionList.SearchPlaceholder = _viewModel.SearchInfoTilesPlaceholderText;
            optionList.EmptyText = _getString("Common.NoMatchingOptions");
            templates.RefreshLocalization(_getString);
            showAll.Content = _getString("Master.Tile.ShowAll");
            hideAll.Content = _getString("Master.Tile.HideAll");
            restoreLabel.Text = _getString("Master.Tile.RestoreRecommended");
            AutomationProperties.SetName(restoreLayout, restoreLabel.Text);
            restoreTemplatesLabel.Text = _getString("Master.Preset.RestoreDefaults");
            AutomationProperties.SetName(restoreTemplates, restoreTemplatesLabel.Text);
            bool previousApplying = applyingTemplate;
            applyingTemplate = true;
            try
            {
                foreach (SearchableOptionItem option in optionList.Options)
                {
                    if (option.Payload is MasterControlInfoTileViewModel tile)
                    {
                        option.UpdateDisplay(tile.Title, tile.TypeText, tile.Description);
                    }
                }
                RebuildTemplates((templates.Picker.SelectedItem as ComboBoxItem)?.Tag is MasterInfoTilePreset selected ? selected.Id : null);
                optionList.RefreshFilter();
            }
            finally { applyingTemplate = previousApplying; }
            RefreshSelectionCount();
            UpdateEditorBounds();
        });

        ContentDialogResult result = ContentDialogResult.None;
        UpdateEditorBounds();
        dialog.Loaded += EditorLoaded;
        selectionActions.SizeChanged += ActionsSizeChanged;
        templates.Row.SizeChanged += ActionsSizeChanged;
        dialogRoot.Changed += ResizeEditor;
        try
        {
            result = await dialog.ShowManagedAsync(cancellationToken);
        }
        finally
        {
            dialog.Loaded -= EditorLoaded;
            selectionActions.SizeChanged -= ActionsSizeChanged;
            templates.Row.SizeChanged -= ActionsSizeChanged;
            templates.RestoreFlyout.Hide();
            templates.SaveFlyout.Hide();
            dialogRoot.Changed -= ResizeEditor;
            await session.CompleteAsync(result == ContentDialogResult.Primary, cancellationToken);
        }
    }

    private static Grid BuildSelectionActions(Button showAll, Button hideAll, TextBlock selectionCount, HyperlinkButton restoreLayout, HyperlinkButton restoreTemplates)
    {
        // A horizontal stack measures each link with infinite width. Give each label
        // a bounded column so both remain readable with enlarged translations.
        Grid restoreLinks = new() { ColumnSpacing = 16 };
        restoreLinks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        restoreLinks.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        restoreLayout.HorizontalContentAlignment = HorizontalAlignment.Left;
        restoreTemplates.HorizontalContentAlignment = HorizontalAlignment.Left;
        restoreLayout.HorizontalAlignment = HorizontalAlignment.Left;
        restoreTemplates.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(restoreTemplates, 1);
        restoreLinks.Children.Add(restoreLayout);
        restoreLinks.Children.Add(restoreTemplates);

        // Right edges line up with the list rows, which keep a gutter for the vertical scroll bar.
        Grid selectionActions = new() { ColumnSpacing = 8, RowSpacing = 8, Margin = new Thickness(0, 0, InfoTileEditorScrollGutter, 0) };
        selectionActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        selectionActions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        selectionActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        selectionActions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        selectionActions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(hideAll, 1);
        Grid.SetColumn(selectionCount, 2);
        selectionCount.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow(restoreLinks, 1);
        Grid.SetColumnSpan(restoreLinks, 3);
        selectionActions.Children.Add(showAll);
        selectionActions.Children.Add(hideAll);
        selectionActions.Children.Add(selectionCount);
        selectionActions.Children.Add(restoreLinks);
        return selectionActions;
    }

    private static double CalculateInfoTilesEditorWidth(XamlRoot dialogRoot)
    {
        return MasterControlTileSizingPolicy.ResolveInfoTilesEditorWidth(DialogViewport.GetAvailableSize(dialogRoot).Width);
    }

    private static double CalculateInfoTilesEditorListHeight(
        XamlRoot dialogRoot,
        FrameworkElement content,
        SearchableOptionList optionList)
    {
        // Measure localized rows at their actual width. The body scrolls when
        // these rows and the minimum list viewport cannot all fit on the screen.
        content.Measure(new Size(content.Width, double.PositiveInfinity));
        double contentChrome = Math.Max(0, content.DesiredSize.Height - optionList.MaxListHeight);
        return MasterControlTileSizingPolicy.ResolveInfoTilesEditorListHeight(DialogViewport.GetAvailableSize(dialogRoot).Height, contentChrome);
    }
}
