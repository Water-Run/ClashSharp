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
    Func<IReadOnlyList<ProxyNode>, CancellationToken, Task<IReadOnlyList<ProxyNode>>> testProxyLatencyAsync,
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
            Text = getString(update ? "About.Update.Description" : publicIp ? "Master.Tile.Description.PublicIp" : "Master.Diagnostics.CurrentRoute"),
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

    /// <summary>Opens the latency-test dialog and runs a timed progress workflow.</summary>
    internal async Task ShowLatencyDialogAsync(
        XamlRoot root, Func<FlowDirection> getFlowDirection, Func<CancellationToken, Task> refreshAsync, CancellationToken cancellationToken)
    {
        using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        ProgressBar timeoutBar = new()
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
        StackPanel content = BuildLatencyDialogContent(progressText, timeoutBar, progressRing);
        StackPanel results = new() { Spacing = 10 };
        content.Children.Add(new TextBlock
        {
            Text = getString("Master.LatencyDialog.Description"),
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(new ScrollViewer
        {
            Content = results,
            MaxHeight = 180,
            IsTabStop = true,
            UseSystemFocusVisuals = true,
            Padding = new Thickness(0, 0, 12, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        });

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
            latencyTask = RunLatencyTestWithProgressAsync(dialog, progressText, timeoutBar, progressRing, results, getFlowDirection, refreshAsync, cancellation.Token);
        }
    }

    /// <summary>Builds latency-test dialog content using the RunOnce-style progress row and timeout bar.</summary>
    private static StackPanel BuildLatencyDialogContent(TextBlock progressText, ProgressBar timeoutBar, ProgressRing progressRing)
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
        content.Children.Add(timeoutBar);
        return content;
    }

    /// <summary>Runs proxy latency tests while updating a timed progress bar.</summary>
    private async Task RunLatencyTestWithProgressAsync(
        ThemedContentDialog dialog,
        TextBlock progressText,
        ProgressBar timeoutBar,
        ProgressRing progressRing,
        StackPanel results,
        Func<FlowDirection> getFlowDirection,
        Func<CancellationToken, Task> refreshAsync,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ProxyNode> nodes = getProxyNodes();
        TimeSpan estimatedDuration = TimeSpan.FromSeconds(Math.Clamp(nodes.Count * 3, 4, 60));
        DateTime startedAt = DateTime.UtcNow;
        DispatcherTimer timer = new()
        {
            Interval = TimeSpan.FromMilliseconds(100),
        };
        timer.Tick += (_, _) =>
        {
            double progress = Math.Min(95, (DateTime.UtcNow - startedAt).TotalMilliseconds / estimatedDuration.TotalMilliseconds * 100);
            timeoutBar.Value = progress;
        };
        timer.Start();

        try
        {
            IReadOnlyList<ProxyNode> testedNodes = await testProxyLatencyAsync(nodes, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            progressText.Text = string.Format(
                CultureInfo.CurrentCulture,
                getString("Master.LatencyDialog.Completed.Format"),
                testedNodes.Count);
            foreach (ProxyNode node in testedNodes)
            {
                Grid row = new() { ColumnSpacing = 12 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                TextBlock name = new() { Text = filterDisplayText(node.Name), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
                TextBlock latency = new()
                {
                    Text = ProxyNodeDisplay.FormatLatency(node, getString),
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = getFlowDirection() == FlowDirection.RightToLeft ? TextAlignment.Left : TextAlignment.Right,
                };
                Grid.SetColumn(latency, 1);
                row.Children.Add(name);
                row.Children.Add(latency);
                results.Children.Add(row);
            }
            timeoutBar.Value = 100;
            await refreshAsync(cancellationToken);
        }
        catch (Exception exception) when (ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            progressText.Text = viewModel.LatencyTestFailedText;
            await errorSink.ReportAsync(new ApplicationError("master-latency-test", exception), CancellationToken.None);
        }
        finally
        {
            timer.Stop();
            progressRing.IsActive = false;
            dialog.CloseButtonText = getString("Command.Close");
        }
    }
}
