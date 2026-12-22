using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class MasterControlViewModel
{
    /// <summary>Refreshes visible proxy and transparent-proxy status from current service state.</summary>
    private void RefreshProxyStatus()
    {
        try
        {
            WindowsProxyState proxyState = _windowsProxy.GetCurrentState();
            _systemProxyAddress = proxyState.IsEnabled ? proxyState.ProxyServer : string.Empty;
            SetLocalizedMessage(nameof(SystemProxyStatusText), proxyState.IsEnabled ? "Master.Status.On" : "Master.Status.Off");
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or UnauthorizedAccessException
            && !ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            SetLocalizedMessage(nameof(SystemProxyStatusText), "Master.Status.Unavailable");
            _systemProxyAddress = string.Empty;
        }
    }

    private async Task RefreshTrayStatusAsync(CancellationToken cancellationToken)
    {
        int revision = _statusRevision;
        TrayStatusSnapshot snapshot = await _trayStatus.GetSnapshotAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (revision != _statusRevision)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(snapshot.CurrentNodeName))
        { SetLocalizedMessage(nameof(CurrentNodeText), "Master.Status.CurrentNodeUnavailable"); }
        else if (snapshot.IsRuleFallback)
        {
            SetLocalizedMessage(nameof(CurrentNodeText), "Route.Fallback.Format", snapshot.CurrentNodeName);
        }
        else
        {
            _localizedMessages.Remove(nameof(CurrentNodeText));
            CurrentNodeText = snapshot.CurrentNodeName;
        }
        if (snapshot.LatencyMilliseconds is int latency)
        { SetLocalizedMessage(nameof(LatencySummaryText), "Master.Status.Latency.Format", latency); }
        else
        { SetLocalizedMessage(nameof(LatencySummaryText), snapshot.HasCurrentNode ? "Master.Status.LatencyUnavailable" : "Master.Status.Unavailable"); }
    }

    private async Task RefreshRuntimeSnapshotAsync(CancellationToken cancellationToken)
    {
        int revision = _statusRevision;
        try
        {
            MasterControlRuntimeSnapshot snapshot =
                await _runtime.GetSnapshotAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _statusRevision)
            {
                return;
            }

            _runtimeSnapshot = snapshot.IsAvailable ? snapshot : MasterControlRuntimeSnapshot.Unavailable;
            NetworkStateSnapshot? network = snapshot.NetworkState;
            _isNetworkStateKnown = network is { IsKnown: true };
            _isCoreRunning = _isNetworkStateKnown && network!.CoreRunning;
            SelectedMode = _isNetworkStateKnown ? network!.Mode : ClashSharpMode.Faulted;
            if (_isNetworkStateKnown) { SetTransparentProxyStatus(network!.TransparentProxyEnabled, snapshot.TunRequested); }
            else { SetLocalizedMessage(nameof(TransparentProxyStatusText), "Master.Status.Unavailable"); }
        }
        catch (Exception exception) when (
            exception is MasterControlRuntimeUnavailableException
                or InvalidOperationException
                or IOException
                or UnauthorizedAccessException
                or TimeoutException
                or OperationCanceledException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (revision != _statusRevision)
            {
                return;
            }

            _runtimeSnapshot = MasterControlRuntimeSnapshot.Unavailable;
            _isCoreRunning = false;
            _isNetworkStateKnown = false;
            SelectedMode = ClashSharpMode.Faulted;
            SetLocalizedMessage(nameof(TransparentProxyStatusText), "Master.Status.Unavailable");
        }
    }

    private async Task RefreshRuntimeTrafficAsync(CancellationToken cancellationToken)
    {
        if (_getRuntimeTrafficAsync is null)
        {
            return;
        }

        int revision = _statusRevision;
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(800));
        RuntimeTrafficRateSnapshot snapshot;
        try
        {
            snapshot = await _getRuntimeTrafficAsync(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or OperationCanceledException or InvalidOperationException
            && !ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            // Clear live process data while preserving completed traffic in this application session.
            snapshot = new RuntimeTrafficRateSnapshot(0, 0, 0,
                RuntimeTraffic.SessionUploadBytes, RuntimeTraffic.SessionDownloadBytes);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (revision == _statusRevision)
        {
            _liveTraffic = snapshot;
        }
    }
}
