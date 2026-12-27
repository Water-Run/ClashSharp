using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.ViewModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ClashSharp.Presentation.Dialogs;

/// <summary>Presents dashboard diagnostic results and drains each dialog's canceled operation before returning.</summary>
internal sealed class MasterControlDiagnosticsPresenter(
    MasterControlViewModel viewModel, Func<string, string> getString, IApplicationErrorSink errorSink,
    Func<IReadOnlyList<ProxyNode>> getProxyNodes,
    Func<IReadOnlyList<ProxyNode>, ProxyLatencyProgress, CancellationToken, Task<IReadOnlyList<ProxyNode>>> testProxyLatencyAsync,
    Func<string, string> filterDisplayText)
{
    internal async Task ShowNetworkCheckAsync(XamlRoot root, MasterControlTileAction action, CancellationToken cancellationToken)
    {
        bool update = action == MasterControlTileAction.CheckUpdates;
        bool publicIp = action == MasterControlTileAction.RefreshPublicIp;
        using CancellationTokenSource lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        TextBlock result = new()
        {
            Text = getString("Master.Diagnostics.Testing"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            MaxWidth = 460,
        };
        ProgressRing progress = new() { IsActive = true, Width = 24, Height = 24 };
        StackPanel content = new() { Spacing = 12 };
        content.Children.Add(progress);
        content.Children.Add(new TextBlock
        {
            Text = getString(update ? AboutViewModel.UpdateDescriptionKey : publicIp ? "Master.Tile.Description.PublicIp" : "Master.Diagnostics.CurrentRoute"),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460,
        });
        content.Children.Add(result);
        ThemedContentDialog dialog = new()
        {
            Title = getString(update ? "About.Update.Title" : publicIp ? "Master.Tile.PublicIp" : "Master.Tile.ConnectionTest"),
            Content = new ScrollViewer { Content = content, MaxHeight = Math.Max(1, DialogViewport.GetAvailableSize(root).Height - 240) },
            CloseButtonText = getString("Command.Cancel"),
            OwnerXamlRoot = root,
        };
        Task operation = Task.CompletedTask;
        dialog.Opened += OnOpened;
        try { await dialog.ShowManagedAsync(cancellationToken); }
        finally
        {
            dialog.Opened -= OnOpened;
            try { await lifetime.CancelAsync(); }
            finally { await operation; }
        }

        void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args) => operation = RunAsync();
        async Task RunAsync()
        {
            try
            {
                if (update) { await viewModel.CheckUpdatesAsync(lifetime.Token); }
                else if (publicIp) { await viewModel.RefreshPublicIpAsync(lifetime.Token); }
                else { await viewModel.CheckWebsitesAsync(lifetime.Token); }
                lifetime.Token.ThrowIfCancellationRequested();
                result.Text = update ? viewModel.UpdateDetails : publicIp ? viewModel.PublicIpDetails : viewModel.WebsiteDetails;
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                result.Text = getString("Master.Diagnostics.Failed");
                await errorSink.ReportAsync(new ApplicationError("master-network-check", exception), CancellationToken.None);
            }
            finally
            {
                progress.IsActive = false;
                progress.Visibility = Visibility.Collapsed;
                dialog.CloseButtonText = getString("Command.Close");
            }
        }
    }

    /// <summary>Opens the latency-test dialog and owns its measurement batch.</summary>
    internal async Task ShowLatencyDialogAsync(
        XamlRoot root, Func<CancellationToken, Task> refreshAsync, CancellationToken cancellationToken)
    {
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ProgressBar progressBar = new()
        {
            Minimum = 0,
            Maximum = 100,
            Value = 0,
        };
        TextBlock progressText = new()
        {
            Text = getString("Master.LatencyDialog.Running"),
            TextWrapping = TextWrapping.Wrap,
        };
        ProgressRing progressRing = new() { IsActive = true, Width = 20, Height = 20 };
        StackPanel content = BuildLatencyDialogContent(progressText, progressBar, progressRing);
        ListView results = CreateLatencyResultsList(getString("Master.LatencyDialog.Title"));
        content.Children.Add(new TextBlock
        {
            Text = getString("Master.LatencyDialog.Description"),
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(results);

        ThemedContentDialog dialog = new()
        {
            Title = getString("Master.LatencyDialog.Title"),
            Content = content,
            CloseButtonText = getString("Command.Cancel"),
            OwnerXamlRoot = root,
        };

        Task latencyTask = Task.CompletedTask;
        dialog.Opened += OnDialogOpened;
        try
        {
            await dialog.ShowManagedAsync(cancellationToken);
        }
        finally
        {
            dialog.Opened -= OnDialogOpened;
            try
            {
                await cancellation.CancelAsync();
            }
            finally
            {
                await latencyTask;
            }
        }

        void OnDialogOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
        {
            latencyTask = RunLatencyTestWithProgressAsync(dialog, progressText, progressBar, progressRing, results, refreshAsync, cancellation.Token);
        }
    }

    /// <summary>Use a bounded ListView so large subscriptions only create visible row controls.</summary>
    internal static ListView CreateLatencyResultsList(string title)
    {
        ResourceDictionary resources = Microsoft.UI.Xaml.Application.Current.Resources;
        ListView list = new()
        {
            Style = (Style)resources["ClashDataListStyle"],
            ItemTemplate = (DataTemplate)resources["ClashLatencyResultTemplate"],
            SelectionMode = ListViewSelectionMode.None,
            MaxHeight = 200,
            Visibility = Visibility.Collapsed,
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(list, title);
        return list;
    }

    /// <summary>Builds the progress row and completed-node progress bar.</summary>
    private static StackPanel BuildLatencyDialogContent(TextBlock progressText, ProgressBar progressBar, ProgressRing progressRing)
    {
        StackPanel content = new()
        {
            Spacing = 14,
            MinWidth = 360,
        };

        Grid progressRow = new()
        {
            ColumnSpacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
        };
        progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        progressRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(progressText, 1);
        progressRow.Children.Add(progressRing);
        progressRow.Children.Add(progressText);
        content.Children.Add(progressRow);
        content.Children.Add(progressBar);
        return content;
    }

    /// <summary>Samples completed rows, including shared endpoints and timeouts.</summary>
    private async Task RunLatencyTestWithProgressAsync(
        ThemedContentDialog dialog,
        TextBlock progressText,
        ProgressBar progressBar,
        ProgressRing progressRing,
        ListView results,
        Func<CancellationToken, Task> refreshAsync,
        CancellationToken cancellationToken)
    {
        ProxyLatencyProgress progress = new();
        int displayed = -1;
        progressBar.IsIndeterminate = true;
        DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            int total = progress.Total;
            int completed = progress.Completed;
            if (total <= 0 || displayed == completed || cancellationToken.IsCancellationRequested) { return; }
            displayed = completed;
            progressBar.IsIndeterminate = false;
            progressBar.Value = 100d * completed / total;
            progressText.Text = string.Create(CultureInfo.CurrentCulture,
                $"{getString("Master.LatencyDialog.Running")} {completed:N0} / {total:N0}");
        };
        timer.Start();

        try
        {
            IReadOnlyList<ProxyNode> testedNodes = await testProxyLatencyAsync(getProxyNodes(), progress, cancellationToken);
            timer.Stop();
            progressBar.IsIndeterminate = false;
            cancellationToken.ThrowIfCancellationRequested();
            progressText.Text = string.Format(
                CultureInfo.CurrentCulture,
                getString("Master.LatencyDialog.Completed.Format"),
                testedNodes.Count);
            var rows = new ProxyNodeDisplay[testedNodes.Count];
            for (int i = 0; i < rows.Length; i++)
            {
                ProxyNode node = testedNodes[i];
                string displayName = node.ProviderName is { Length: > 0 } provider ? $"{provider} / {node.Name}" : node.Name;
                rows[i] = new ProxyNodeDisplay(node, filterDisplayText(displayName))
                {
                    LatencyDisplay = ProxyNodeDisplay.FormatLatency(node, getString),
                };
            }
            results.ItemsSource = rows;
            results.Visibility = rows.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            progressBar.Value = 100;
            await refreshAsync(cancellationToken);
        }
        catch (Exception exception) when (ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            timer.Stop();
            progressText.Text = viewModel.LatencyTestFailedText;
            await errorSink.ReportAsync(new ApplicationError("master-latency-test", exception), CancellationToken.None);
        }
        finally
        {
            timer.Stop();
            progressBar.IsIndeterminate = false;
            progressRing.IsActive = false;
            dialog.CloseButtonText = getString("Command.Close");
        }
    }
}
