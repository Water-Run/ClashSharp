using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Presentation.Composition;
using ClashSharp.Presentation.Dialogs;
using ClashSharp.Presentation.Lifecycle;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.View;

/// <summary>Page for managing subscription links used to update configuration profiles.</summary>
/// <remarks>
/// Invariants: The page has a non-null <see cref="LinksViewModel"/> after construction.
/// Thread safety: Must be accessed from the UI thread only.
/// Side effects: Creates input dialogs and delegates accepted input to the view model.
/// </remarks>
public sealed partial class Links : Page
{
    /// <summary>Bindable view model for this page.</summary>
    private readonly LinksViewModel _viewModel;

    private readonly PageLoadSession _loadSession;

    private readonly PageOperationSession _operations;
    private readonly PageDataChangeSession _dataChanges;

    private bool _isLoaded;

    private int _visit;

    private readonly Func<string, string> _getString;

    /// <summary>Initializes the page from an explicit composition contract.</summary>
    internal Links(LinksPageComposition.Dependencies dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        _viewModel = dependencies.ViewModel;
        _loadSession = new PageLoadSession(dependencies.ErrorSink, "links-page-load");
        _getString = dependencies.GetString;
        _operations = new PageOperationSession(dependencies.ErrorSink, "links-page-action");
        _dataChanges = new(dependencies.SubscribeToDataChanges, action => DispatcherQueue.TryEnqueue(() => action()),
            [_loadSession.Cancel, _operations.Cancel], ReloadChangedDataAsync, dependencies.ErrorSink, "links-data-change");
        InitializeComponent();
        DataContext = _viewModel;
    }

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (_isLoaded) { return; }
        int visit = ++_visit;
        _isLoaded = true;
        _dataChanges.Start();
        await _operations.DrainAsync();
        await _dataChanges.DrainAsync();
        if (!_isLoaded || visit != _visit)
        {
            return;
        }

        await _loadSession.RunAsync(_viewModel.ReloadForDataChangeAsync);
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        ++_visit;
        _dataChanges.Stop();
        _loadSession.Cancel();
        _operations.Cancel();
    }

    private async Task ReloadChangedDataAsync(CancellationToken cancellationToken)
    {
        await Task.WhenAll(_operations.DrainAsync(), _loadSession.DrainAsync());
        cancellationToken.ThrowIfCancellationRequested();
        await _viewModel.ReloadForDataChangeAsync(cancellationToken);
    }

    /// <summary>Shows the add-link dialog and delegates accepted input to the view model.</summary>
    /// <param name="sender">Command source. Not null.</param>
    /// <param name="e">Routed event arguments. Not null.</param>
    private async void AddLinkButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(async cancellationToken =>
        {
            TextBox nameBox = new()
            {
                Header = _getString("Links.Dialog.Name"),
                Text = string.IsNullOrWhiteSpace(_viewModel.ImportNameDraft) ? _getString("Links.Dialog.DefaultName") : _viewModel.ImportNameDraft,
            };
            TextBox uriBox = new()
            {
                Header = _getString("Links.Dialog.Uri"),
                PlaceholderText = _getString("Profiles.Import.Placeholder"),
                Text = _viewModel.ImportUriDraft,
            };
            StackPanel content = new()
            {
                Spacing = 12,
            };
            content.Children.Add(nameBox);
            content.Children.Add(uriBox);

            ThemedContentDialog dialog = new()
            {
                Title = _getString("Links.Dialog.AddTitle"),
                Content = content,
                PrimaryButtonText = _getString("Command.Add"),
                CloseButtonText = _getString("Command.Cancel"),
                DefaultButton = ContentDialogButton.Primary,
                OwnerXamlRoot = XamlRoot,
            };
            ConfigureSubscriptionEditor(dialog, content);

            dialog.Localize(() =>
            {
                dialog.Title = _getString("Links.Dialog.AddTitle");
                dialog.PrimaryButtonText = _getString("Command.Add");
                dialog.CloseButtonText = _getString("Command.Cancel");
                nameBox.Header = _getString("Links.Dialog.Name");
                uriBox.Header = _getString("Links.Dialog.Uri");
                uriBox.PlaceholderText = _getString("Profiles.Import.Placeholder");
            });
            AttachInputValidation(dialog, content, nameBox, uriBox);
            ContentDialogResult result = await dialog.ShowManagedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result == ContentDialogResult.Primary)
            {
                await _viewModel.AddLinkCommand.ExecuteObservedAsync(
                    (nameBox.Text, uriBox.Text),
                    cancellationToken);
            }
        });
    }

    private async void CheckLinksButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(
            cancellationToken => _viewModel.CheckLinkCommand.ExecuteObservedAsync(
                null,
                cancellationToken));
    }

    private async void UpdateLinksButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(
            cancellationToken => _viewModel.UpdateLinkCommand.ExecuteObservedAsync(
                null,
                cancellationToken));
    }

    private async void RetryImportButton_Click(object sender, RoutedEventArgs e)
    {
        await RunPageOperationAsync(_viewModel.RetryImportAsync);
    }

    private async void EditLinkButton_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedLink is not ProfileSubscriptionLinkDisplay selectedLink || !_viewModel.IsCurrentLink(selectedLink))
        {
            return;
        }

        await RunPageOperationAsync(async cancellationToken =>
        {
            if (!_viewModel.IsCurrentLink(selectedLink)) { return; }
            TextBox nameBox = new()
            {
                Header = _getString("Links.Dialog.Name"),
                Text = selectedLink.Model.Name,
            };
            TextBox uriBox = new()
            {
                Header = _getString("Links.Dialog.Uri"),
                Text = selectedLink.Model.Uri,
            };
            NumberBox intervalBox = new()
            {
                Header = _getString("Links.Dialog.UpdateIntervalHours"),
                Minimum = 1,
                Maximum = 8760,
                SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
                Value = selectedLink.Model.UpdateIntervalHours,
            };
            ToggleSwitch enabledSwitch = new()
            {
                Header = _getString("Links.Dialog.AutomaticUpdates"),
                IsOn = selectedLink.Model.IsEnabled,
                OnContent = _getString("Master.Status.On"),
                OffContent = _getString("Master.Status.Off"),
            };
            StackPanel content = new() { Spacing = 12 };
            content.Children.Add(nameBox);
            content.Children.Add(uriBox);
            content.Children.Add(intervalBox);
            content.Children.Add(enabledSwitch);

            ThemedContentDialog dialog = new()
            {
                Title = _getString("Links.Dialog.EditTitle"),
                Content = content,
                PrimaryButtonText = _getString("Command.Save"),
                CloseButtonText = _getString("Command.Cancel"),
                DefaultButton = ContentDialogButton.Primary,
                OwnerXamlRoot = XamlRoot,
            };
            ConfigureSubscriptionEditor(dialog, content);
            dialog.Localize(() =>
            {
                dialog.Title = _getString("Links.Dialog.EditTitle");
                dialog.PrimaryButtonText = _getString("Command.Save");
                dialog.CloseButtonText = _getString("Command.Cancel");
                nameBox.Header = _getString("Links.Dialog.Name");
                uriBox.Header = _getString("Links.Dialog.Uri");
                intervalBox.Header = _getString("Links.Dialog.UpdateIntervalHours");
                enabledSwitch.Header = _getString("Links.Dialog.AutomaticUpdates");
                enabledSwitch.OnContent = _getString("Master.Status.On");
                enabledSwitch.OffContent = _getString("Master.Status.Off");
            });
            AttachInputValidation(dialog, content, nameBox, uriBox, intervalBox);
            ContentDialogResult result = await dialog.ShowManagedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result == ContentDialogResult.Primary && _viewModel.IsCurrentLink(selectedLink))
            {
                int updateIntervalHours = checked((int)intervalBox.Value);
                await _viewModel.EditLinkCommand.ExecuteObservedAsync(
                    new SubscriptionLinkEditRequest(
                        selectedLink.Model.Id,
                        nameBox.Text,
                        uriBox.Text,
                        enabledSwitch.IsOn,
                        updateIntervalHours),
                    cancellationToken);
            }
        });
    }

    private static void ConfigureSubscriptionEditor(ThemedContentDialog dialog, FrameworkElement content)
    {
        // Native ContentDialog resources control the surface; SizeToContent alone leaves the default narrow template.
        dialog.Resources["ContentDialogMinWidth"] = 0d;
        dialog.Resources["ContentDialogMaxWidth"] = 720d;
        content.Width = 620;
        content.MaxWidth = Math.Max(1, DialogViewport.GetAvailableSize(dialog.OwnerXamlRoot
            ?? throw new InvalidOperationException("A subscription editor requires an owning root.")).Width - 96);
        content.HorizontalAlignment = HorizontalAlignment.Stretch;
    }

    private async void DeleteLinkButton_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.SelectedLink is not ProfileSubscriptionLinkDisplay selectedLink || !_viewModel.IsCurrentLink(selectedLink))
        {
            return;
        }

        await RunPageOperationAsync(async cancellationToken =>
        {
            if (!_viewModel.IsCurrentLink(selectedLink)) { return; }
            ThemedContentDialog dialog = new()
            {
                Title = _getString("Links.Dialog.DeleteTitle"),
                Content = selectedLink.Model.Name,
                PrimaryButtonText = _getString("Command.Delete"),
                CloseButtonText = _getString("Command.Cancel"),
                DefaultButton = ContentDialogButton.Close,
                OwnerXamlRoot = XamlRoot,
            };
            dialog.Localize(() =>
            {
                dialog.Title = _getString("Links.Dialog.DeleteTitle");
                dialog.PrimaryButtonText = _getString("Command.Delete");
                dialog.CloseButtonText = _getString("Command.Cancel");
            });
            ContentDialogResult result = await dialog.ShowManagedAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (result == ContentDialogResult.Primary)
            {
                await _viewModel.DeleteLinkAsync(selectedLink, cancellationToken);
            }
        });
    }

    /// <summary>Queues durable page mutations without cancelling an older accepted operation.</summary>
    private Task RunPageOperationAsync(Func<CancellationToken, Task> operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        if (!_isLoaded || _dataChanges.IsInvalidated)
        {
            return Task.CompletedTask;
        }

        return _operations.RunAsync(async cancellationToken =>
        {
            if (!_isLoaded || _dataChanges.IsInvalidated) { return; }
            SetOperationBusy(isBusy: true);
            try
            {
                await operation(cancellationToken);
            }
            finally
            {
                SetOperationBusy(isBusy: false);
            }
        });
    }

    private void SetOperationBusy(bool isBusy)
    {
        // Disable the parent so per-button selection bindings survive every operation.
        LinkCommands.IsEnabled = !isBusy;
        SubscriptionLinksList.IsEnabled = !isBusy;
    }

    private void AttachInputValidation(
        ThemedContentDialog dialog,
        StackPanel content,
        TextBox nameBox,
        TextBox uriBox,
        NumberBox? intervalBox = null)
    {
        InfoBar error = new() { IsClosable = false, Severity = InfoBarSeverity.Error };
        content.Children.Add(error);
        Func<string>? message = null;
        uriBox.TextChanging += (_, _) =>
        {
            message = null;
            error.IsOpen = false;
        };
        dialog.Localize(() => error.Message = message?.Invoke() ?? string.Empty);
        dialog.PrimaryButtonClick += (_, args) =>
        {
            if (SubscriptionInstallLink.TryDecode(uriBox.Text, out var install))
            {
                args.Cancel = true;
                uriBox.Text = install.Address;
                uriBox.SelectionStart = 0;
                if (install.SuggestedName is { } name && (string.IsNullOrWhiteSpace(nameBox.Text)
                    || (intervalBox is null && nameBox.Text == _getString("Links.Dialog.DefaultName"))))
                {
                    nameBox.Text = name;
                }
                message = install.CreateReviewText(_getString);
                error.Severity = InfoBarSeverity.Informational;
                error.Message = message();
                error.IsOpen = true;
                return;
            }
            string? key = LinksViewModel.ValidateInput(nameBox.Text, uriBox.Text, intervalBox?.Value ?? 24);
            message = key is null ? null : () => _getString(key);
            args.Cancel = key is not null;
            error.Severity = InfoBarSeverity.Error;
            error.IsOpen = key is not null;
            error.Message = message?.Invoke() ?? string.Empty;
        };
    }
}
