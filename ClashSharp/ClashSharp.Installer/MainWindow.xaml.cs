using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ClashSharp.Installer.Presentation;

namespace ClashSharp.Installer;

/// <summary>Hosts the accessible installer shell; behavior remains in the view model.</summary>
public partial class MainWindow : Window
{
    private readonly InstallerShellViewModel _viewModel;
    private bool _initialized;
    private bool _closeRequested;
    private bool _allowClose;
    private bool _viewModelDisposed;

    /// <summary>Initializes the window from its explicit presentation model.</summary>
    public MainWindow(InstallerShellViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        await _viewModel.InitializeAsync();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose || !_viewModel.IsBusy)
        {
            _viewModel.RequestShutdown();
            DisposeViewModel();
            return;
        }

        e.Cancel = true;
        if (_closeRequested)
        {
            return;
        }

        _closeRequested = true;
        _viewModel.RequestShutdown();
    }

    private void OnViewModelPropertyChanged(
        object? sender,
        PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InstallerShellViewModel.IsBusy) && IsLoaded)
        {
            MainContent.ScrollToTop();
        }

        if (!_closeRequested
            || e.PropertyName != nameof(InstallerShellViewModel.IsBusy)
            || _viewModel.IsBusy)
        {
            return;
        }

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!_closeRequested || _viewModel.IsBusy)
            {
                return;
            }

            _allowClose = true;
            Close();
        });
    }

    private void OnClosed(object? sender, EventArgs e) => DisposeViewModel();

    private void OnCloseClicked(object sender, RoutedEventArgs e) => Close();

    private async void OnRefreshClicked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded && !_viewModelDisposed)
        {
            // Keep the link focused while the command owns its single-flight gate.
            await _viewModel.RefreshCommand.ExecuteAsync();
        }
    }

    private void OnOwnerTransferConfirmationVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement confirmation && IsLoaded)
        {
            QueueConfirmationFocus(confirmation, DeclineOwnerTransferButton);
        }
    }

    private void OnStandaloneRemovalVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement confirmation && IsLoaded)
        {
            QueueConfirmationFocus(confirmation, DeclineStandaloneRemovalButton);
        }
    }

    private void OnRetiredUninstallConfirmationVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is FrameworkElement confirmation && IsLoaded)
        {
            QueueConfirmationFocus(confirmation, DeclineRetiredUninstallButton);
        }
    }

    private void QueueConfirmationFocus(FrameworkElement confirmation, Button declineButton)
    {
        // IsVisibleChanged precedes layout and descendant visibility propagation. Focusing
        // immediately can fail, leaving a newly displayed confirmation without a safe default.
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_viewModelDisposed || _closeRequested || !IsLoaded
                || !confirmation.IsVisible || !declineButton.IsVisible)
            {
                return;
            }

            confirmation.BringIntoView();
            _ = declineButton.Focus();
        });
    }

    private void DisposeViewModel()
    {
        if (_viewModelDisposed)
        {
            return;
        }

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.Dispose();
        _viewModelDisposed = true;
    }
}
