using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Presentation.Layout;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Windows.Foundation;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Maintains the status-slot selectors and their committed bindings during a dashboard dialog.</summary>
internal sealed class MasterHeroStatusEditorPresenter(
    MasterControlViewModel viewModel, Func<string, string> getString,
    MasterControlTileActionSession tileActions, IApplicationErrorSink errorSink)
{
    private readonly MasterControlViewModel _viewModel = viewModel;
    private readonly Func<string, string> _getString = getString;
    private readonly MasterControlTileActionSession _tileActions = tileActions;
    private readonly IApplicationErrorSink _errorSink = errorSink;
    private readonly MasterHeroStatusSelectionGate _heroStatusSelection = new();

    internal async Task ShowAsync(XamlRoot visualRoot, DataTemplate optionTemplate, CancellationToken lifetime)
    {
        StackPanel content = BuildHeroStatusEditorContent(visualRoot, optionTemplate, lifetime, out ScrollViewer slotScroller);
        ScrollViewer body = new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        ThemedContentDialog dialog = new() { OwnerXamlRoot = visualRoot, Content = body };
        dialog.Resources["ContentDialogMinWidth"] = 0d;
        dialog.Resources["ContentDialogMaxWidth"] = 688d;
        void MeasureBounds()
        {
            var available = DialogViewport.GetAvailableSize(visualRoot);
            body.MaxHeight = MasterControlTileSizingPolicy.ResolveEditorBodyHeight(available.Height);
            content.Width = Math.Min(560, Math.Max(1, available.Width - 96));
            content.Measure(new Size(content.Width, double.PositiveInfinity));
            double chrome = Math.Max(0, content.DesiredSize.Height - slotScroller.DesiredSize.Height);
            slotScroller.MaxHeight = Math.Clamp(available.Height - 240 - chrome,
                MasterControlTileSizingPolicy.EditorMinimumListHeight, MasterControlTileSizingPolicy.HeroStatusEditorMaxListHeight);
        }
        void UpdateBounds(XamlRoot root, XamlRootChangedEventArgs args) => MeasureBounds();
        dialog.Localize(() =>
        {
            dialog.Title = _getString("Master.Hero.SetDisplay");
            dialog.CloseButtonText = _getString("Command.Close");
            MeasureBounds();
        });
        visualRoot.Changed += UpdateBounds;
        try { await dialog.ShowManagedAsync(lifetime); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            await _errorSink.ReportAsync(new ApplicationError("master-hero-layout", exception), CancellationToken.None);
        }
        finally { visualRoot.Changed -= UpdateBounds; }
    }
    private async Task ApplyHeroStatusSelectionAsync(object sender, CancellationToken lifetime)
    {
        if (sender is not ComboBox { Tag: int slotIndex, SelectedItem: MasterHeroStatusOptionViewModel option } comboBox)
        {
            return;
        }

        bool applied = await _heroStatusSelection.TryApplySelectionAsync(
            slotIndex,
            option.Kind,
            (index, kind) => _tileActions.RunAsync(token => _viewModel.SetHeroStatusSlotAsync(index, kind, token), lifetime));
        if (applied && slotIndex < _viewModel.HeroStatusSlots.Count)
        {
            // Native selection can move before a write succeeds; restore the committed one-way binding.
            _heroStatusSelection.RunProgrammaticUpdate(() => BindHeroStatusSelection(comboBox, _viewModel.HeroStatusSlots[slotIndex]));
        }
    }

    private static void BindHeroStatusSelection(ComboBox comboBox, MasterHeroStatusSlotViewModel slot)
    {
        comboBox.ClearValue(Selector.SelectedIndexProperty);
        comboBox.SetBinding(Selector.SelectedIndexProperty, new Binding
        {
            Source = slot,
            Path = new PropertyPath(nameof(MasterHeroStatusSlotViewModel.SelectedOptionIndex)),
            Mode = BindingMode.OneWay,
        });
    }

    private static void BindHeroStatusRow(TextBlock title, ComboBox comboBox, MasterHeroStatusSlotViewModel slot)
    {
        title.SetBinding(TextBlock.TextProperty, new Binding { Source = slot, Path = new PropertyPath(nameof(MasterHeroStatusSlotViewModel.Title)) });
        comboBox.SetBinding(AutomationProperties.NameProperty, new Binding { Source = slot, Path = new PropertyPath(nameof(MasterHeroStatusSlotViewModel.Title)) });
        if (!ReferenceEquals(comboBox.ItemsSource, slot.Options)) { comboBox.ItemsSource = slot.Options; }
        comboBox.Tag = slot.Index;
        BindHeroStatusSelection(comboBox, slot);
    }

    private void BindLayoutEditing(Control control)
    {
        control.SetBinding(Control.IsEnabledProperty, new Binding
        {
            Source = _viewModel,
            Path = new PropertyPath(nameof(MasterControlViewModel.CanEditTileLayout)),
            Mode = BindingMode.OneWay,
        });
    }

    private StackPanel BuildHeroStatusEditorContent(XamlRoot owner, DataTemplate optionTemplate, CancellationToken lifetime, out ScrollViewer slotScroller)
    {
        StackPanel root = new()
        {
            Spacing = 10,
        };
        AutomationProperties.SetAutomationId(root, "HeroStatusLayoutEditor");

        StackPanel slotHost = new()
        {
            Spacing = 8,
        };
        List<(TextBlock Title, ComboBox Selector)> editors = [];
        foreach (MasterHeroStatusSlotViewModel slot in _viewModel.HeroStatusSlots)
        {
            Grid row = new()
            {
                ColumnSpacing = 12,
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });

            TextBlock title = new()
            {
                Style = (Style)Application.Current.Resources["BodyTextBlockStyle"],
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
            };
            row.Children.Add(title);

            ComboBox comboBox = new()
            {
                MinWidth = 0,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemTemplate = optionTemplate,
            };
            AutomationProperties.SetAutomationId(comboBox, "HeroStatusSlot" + slot.Index.ToString(CultureInfo.InvariantCulture));
            BindLayoutEditing(comboBox);
            BindHeroStatusRow(title, comboBox, slot);
            comboBox.SelectionChanged += async (sender, _) => await ApplyHeroStatusSelectionAsync(sender, lifetime);
            Grid.SetColumn(comboBox, 1);
            row.Children.Add(comboBox);
            editors.Add((title, comboBox));

            slotHost.Children.Add(row);
        }

        slotScroller = new()
        {
            Content = slotHost,
            MaxHeight = CalculateHeroStatusEditorListHeight(owner),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };
        root.Children.Add(slotScroller);
        HyperlinkButton restoreDefaultLink = new()
        {
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
        };
        TextBlock restoreText = new() { TextWrapping = TextWrapping.Wrap };
        restoreText.SetBinding(TextBlock.TextProperty, new Binding { Source = _viewModel, Path = new PropertyPath(nameof(MasterControlViewModel.RestoreDefaultHeroStatusLayoutText)) });
        restoreDefaultLink.Content = restoreText;
        restoreDefaultLink.SetBinding(AutomationProperties.NameProperty, new Binding { Source = _viewModel, Path = new PropertyPath(nameof(MasterControlViewModel.RestoreDefaultHeroStatusLayoutText)) });
        AutomationProperties.SetAutomationId(restoreDefaultLink, "RestoreHeroStatusLayoutButton");
        BindLayoutEditing(restoreDefaultLink);
        restoreDefaultLink.Click += async (_, _) =>
        {
            await _heroStatusSelection.RunProgrammaticUpdateAsync(async () =>
            {
                await _tileActions.RunAsync(_viewModel.ResetHeroStatusLayoutAsync, lifetime);
                if (!lifetime.IsCancellationRequested && root.IsLoaded && root.XamlRoot is XamlRoot visualRoot)
                {
                    WindowDialogCoordinator.TryRefreshDialogPresentation(visualRoot, () =>
                    {
                        for (int index = 0; index < editors.Count && index < _viewModel.HeroStatusSlots.Count; index++)
                        {
                            // Native selection can replace its one-way binding; restore it without recreating controls.
                            BindHeroStatusRow(editors[index].Title, editors[index].Selector, _viewModel.HeroStatusSlots[index]);
                        }
                    });
                }
            });
        };
        root.Children.Add(restoreDefaultLink);

        return root;
    }

    private static double CalculateHeroStatusEditorListHeight(XamlRoot dialogRoot)
    {
        return MasterControlTileSizingPolicy.ResolveHeroStatusEditorListHeight(DialogViewport.GetAvailableSize(dialogRoot).Height);
    }
}
