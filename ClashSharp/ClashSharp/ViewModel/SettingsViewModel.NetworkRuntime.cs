using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    /// <summary>Persists a mixed proxy port from number-box input.</summary>
    /// <param name="value">Number-box value.</param>
    /// <returns>True when the value was valid and persisted; otherwise false.</returns>
    public bool SetMixedPort(double value)
    {
        if (double.IsNaN(value))
        {
            return false;
        }

        int port = (int)Math.Round(value);
        if (port is < 1 or > 65535)
        {
            return false;
        }

        if (port != MixedPort)
        {
            MixedPort = port;
            RefreshProxyInformation();
            RequestNetworkSettingsApply();
        }

        return true;
    }

    /// <summary>Refreshes proxy information card text from the current settings and runtime paths.</summary>
    public void RefreshProxyInformation()
    {
        SettingsProxyInformation information = _getProxyInformation();
        string coreBinaryText = information.IsCoreBinaryAvailable
            ? information.CoreBinaryPath
            : _getString("Settings.ProxyInformation.CoreBinary.Missing");

        ProxyLocalEntryText = string.Format(
            CultureInfo.CurrentCulture,
            _getString("Settings.ProxyInformation.LocalEntry.Format"),
            MixedPort);
        ProxyCoreConfigurationText = string.Format(
            CultureInfo.CurrentCulture,
            _getString("Settings.ProxyInformation.CoreConfig.Format"),
            information.ConfigPath);
        ProxyCoreBinaryText = string.Format(
            CultureInfo.CurrentCulture,
            _getString("Settings.ProxyInformation.CoreBinary.Format"),
            coreBinaryText);
    }

    /// <summary>Stages a sampling choice for the application-owned transaction.</summary>
    /// <param name="isEnabled">Switch value.</param>
    public void SetConnectionSamplingEnabled(bool isEnabled)
    {
        _pendingConnectionSampling = new ConnectionSamplingSettings(isEnabled, _pendingConnectionSampling.IntervalSeconds);
        SetProperty(ref _connectionSamplingEnabled, isEnabled, nameof(ConnectionSamplingEnabled));
        RequestConnectionSamplingRestart();
    }

    /// <summary>Validates and stages a background sampling interval from number-box input.</summary>
    /// <param name="value">Number-box value.</param>
    /// <returns>True when the value was valid and queued for application; otherwise false.</returns>
    public bool SetConnectionSamplingIntervalSeconds(double value)
    {
        if (double.IsNaN(value))
        {
            return false;
        }

        int intervalSeconds = (int)Math.Round(value);
        if (intervalSeconds is < MinConnectionSamplingIntervalSeconds or > MaxConnectionSamplingIntervalSeconds)
        {
            return false;
        }

        _pendingConnectionSampling = new ConnectionSamplingSettings(_pendingConnectionSampling.Enabled, intervalSeconds);
        ConnectionSamplingIntervalSeconds = intervalSeconds;
        RequestConnectionSamplingRestart();
        return true;
    }

    /// <summary>Queues one coalesced runtime transaction for the latest requested TUN and port values.</summary>
    private void RequestNetworkSettingsApply()
    {
        Interlocked.Increment(ref _networkSettingsRevision);
        if (ApplyNetworkSettingsCommand.IsRunning
            && ApplyNetworkSettingsCommand.ExecutionTask is Task activeExecution)
        {
            if (_networkSettingsRequeueTask.IsCompleted)
            {
                _networkSettingsRequeueTask = RequeueNetworkSettingsApplyAsync(activeExecution);
            }

            return;
        }

        ApplyNetworkSettingsCommand.Execute(null);
    }

    /// <summary>Re-enters through the caller's UI context after the busy command releases itself.</summary>
    private async Task RequeueNetworkSettingsApplyAsync(Task activeExecution)
    {
        await activeExecution;
        if (Volatile.Read(ref _networkSettingsRevision)
                != Volatile.Read(ref _appliedNetworkSettingsRevision)
            && !ApplyNetworkSettingsCommand.IsRunning)
        {
            ApplyNetworkSettingsCommand.Execute(null);
        }
    }

    /// <summary>Applies the latest network preferences and restores the last verified request on failure.</summary>
    private async Task SynchronizeNetworkSettingsAsync(CancellationToken cancellationToken)
    {
        await _networkSettingsGate.WaitAsync(cancellationToken);
        try
        {
            OperationErrorText = string.Empty;
            while (true)
            {
                int requestedRevision = Volatile.Read(ref _networkSettingsRevision);
                bool desiredTransparentProxyEnabled = _transparentProxyEnabled;
                int desiredMixedPort = MixedPort;
                try
                {
                    await _applyNetworkSettingsAsync(
                            desiredTransparentProxyEnabled,
                            desiredMixedPort,
                            cancellationToken);
                    if (_settings.TransparentProxyEnabled != desiredTransparentProxyEnabled
                        || _settings.MixedPort != desiredMixedPort)
                    {
                        throw new InvalidOperationException(
                            "The verified network runtime did not commit its requested settings.");
                    }
                }
                catch (OperationCanceledException)
                {
                    ReloadCommittedNetworkSettings();
                    Volatile.Write(
                        ref _appliedNetworkSettingsRevision,
                        Volatile.Read(ref _networkSettingsRevision));
                    throw;
                }
                catch (Exception exception)
                {
                    ReloadCommittedNetworkSettings();
                    Volatile.Write(
                        ref _appliedNetworkSettingsRevision,
                        Volatile.Read(ref _networkSettingsRevision));
                    string fallbackMessage = _getString("Application.UnexpectedError");
                    OperationErrorText = RuntimeFailureDiagnostics.TryExtractCode(
                        exception,
                        out string? diagnosticCode)
                        ? RuntimeFailureDiagnostics.Format(
                            diagnosticCode,
                            _getString,
                            fallbackMessage)
                        : fallbackMessage;
                    throw;
                }

                _appliedTransparentProxyEnabled = desiredTransparentProxyEnabled;
                _appliedMixedPort = desiredMixedPort;
                Volatile.Write(ref _appliedNetworkSettingsRevision, requestedRevision);
                if (requestedRevision == Volatile.Read(ref _networkSettingsRevision))
                {
                    return;
                }
            }
        }
        finally
        {
            _networkSettingsGate.Release();
        }
    }

    /// <summary>
    /// Reloads the durable state chosen by the mutation coordinator. It deliberately does not
    /// overwrite the store: a recovery-required outcome may have committed either side of the
    /// transition, and the ViewModel must not invent a successful compensation.
    /// </summary>
    private void ReloadCommittedNetworkSettings()
    {
        _appliedTransparentProxyEnabled = _settings.TransparentProxyEnabled;
        _appliedMixedPort = _settings.MixedPort;
        SetProperty(
            ref _transparentProxyEnabled,
            _appliedTransparentProxyEnabled,
            nameof(TransparentProxyEnabled));
        MixedPort = _appliedMixedPort;
        RefreshProxyInformation();
    }

    /// <summary>Queues a complete sampling preference pair without saving a page-local baseline.</summary>
    private void RequestConnectionSamplingRestart()
    {
        Interlocked.Increment(ref _connectionSamplingRevision);
        if (RestartConnectionSamplingCommand.IsRunning
            && RestartConnectionSamplingCommand.ExecutionTask is Task activeExecution)
        {
            if (_connectionSamplingRequeueTask.IsCompleted)
            {
                _connectionSamplingRequeueTask = RequeueConnectionSamplingAsync(activeExecution);
            }

            return;
        }

        RestartConnectionSamplingCommand.Execute(null);
    }

    private async Task RequeueConnectionSamplingAsync(Task activeExecution)
    {
        await activeExecution;
        if (Volatile.Read(ref _connectionSamplingRevision) != Volatile.Read(ref _appliedConnectionSamplingRevision)
            && !RestartConnectionSamplingCommand.IsRunning)
        {
            RestartConnectionSamplingCommand.Execute(null);
        }
    }

    /// <summary>Awaits the shared transaction and projects its authoritative result without page compensation writes.</summary>
    private async Task SynchronizeConnectionSamplingAsync(CancellationToken cancellationToken)
    {
        OperationErrorText = string.Empty;
        while (true)
        {
            int requestedRevision = Volatile.Read(ref _connectionSamplingRevision);
            ConnectionSamplingSettings desired = _pendingConnectionSampling;
            try
            {
                await _applyConnectionSamplingAsync(desired.Enabled, desired.IntervalSeconds, cancellationToken);
            }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                try
                {
                    ReloadCommittedConnectionSampling();
                }
                catch (Exception projectionFailure) when (!ExceptionGraphClassifier.IsProcessFatal(projectionFailure))
                {
                    OperationErrorText = _getString("Application.UnexpectedError");
                    throw new AggregateException(
                        "Sampling application failed and its committed preferences could not be displayed.",
                        exception,
                        projectionFailure);
                }

                if (!ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
                {
                    OperationErrorText = _getString("Application.UnexpectedError");
                }

                throw;
            }

            Volatile.Write(ref _appliedConnectionSamplingRevision, requestedRevision);
            if (requestedRevision == Volatile.Read(ref _connectionSamplingRevision))
            {
                ReloadCommittedConnectionSampling();
                if (Volatile.Read(ref _appliedConnectionSamplingRevision) == Volatile.Read(ref _connectionSamplingRevision))
                {
                    return;
                }
            }
        }
    }

    private void ReloadCommittedConnectionSampling()
    {
        ConnectionSamplingSettings committed = _settings.ReadConnectionSamplingSettings();
        bool enabledChanged = _connectionSamplingEnabled != committed.Enabled;
        bool intervalChanged = _connectionSamplingIntervalSeconds != committed.IntervalSeconds;
        _pendingConnectionSampling = committed;
        Volatile.Write(ref _appliedConnectionSamplingRevision, Volatile.Read(ref _connectionSamplingRevision));
        _connectionSamplingEnabled = committed.Enabled;
        _connectionSamplingIntervalSeconds = committed.IntervalSeconds;
        if (enabledChanged)
        {
            OnPropertyChanged(nameof(ConnectionSamplingEnabled));
        }

        if (intervalChanged)
        {
            OnPropertyChanged(nameof(ConnectionSamplingIntervalSeconds));
            OnPropertyChanged(nameof(ConnectionSamplingIntervalSecondsValue));
        }
    }
}
