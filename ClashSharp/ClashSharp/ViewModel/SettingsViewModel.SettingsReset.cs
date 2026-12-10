using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Settings;
using ClashSharp.Model;
using ClashSharp.Settings;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    /// <summary>Restores the complete startup group and system registration through a retained transaction.</summary>
    /// <param name="cancellationToken">Cancels before the durable reset; activation and rollback then run to completion.</param>
    public Task ResetStartupSettingsToDefaultsAsync(CancellationToken cancellationToken)
    {
        return ResetSettingsAsync(SettingsResetScope.Startup, cancellationToken);
    }

    /// <summary>Restores the supported transparent proxy default through a retained network transaction.</summary>
    /// <param name="cancellationToken">Cancels before durable reset; activation and rollback then run to completion.</param>
    public Task ResetTransparentProxySettingsToDefaultsAsync(CancellationToken cancellationToken)
    {
        return ResetSettingsAsync(SettingsResetScope.TransparentProxy, cancellationToken);
    }

    /// <summary>Restores proxy and sampling settings as one retained transaction.</summary>
    /// <param name="cancellationToken">Cancels before durable reset; activation and rollback then run to completion.</param>
    public Task ResetProxySettingsToDefaultsAsync(CancellationToken cancellationToken)
    {
        return ResetSettingsAsync(SettingsResetScope.Proxy, cancellationToken);
    }

    /// <summary>
    /// Resets durable settings, then converges every external settings participant to the committed defaults.
    /// </summary>
    /// <remarks>
    /// Cancellation is honored only before the durable reset starts. Once the reset callback has been invoked,
    /// all activation and compensation work uses a non-cancelable token so caller lifetime cannot strand a
    /// partially applied reset.
    /// </remarks>
    public Task ResetAllSettingsAsync(CancellationToken cancellationToken)
    {
        return ResetSettingsAsync(SettingsResetScope.All, cancellationToken);
    }

    private async Task ResetSettingsCoreAsync(SettingsResetScope scope, CancellationToken cancellationToken)
    {
        await _resetSettingsGate.WaitAsync(cancellationToken);
        try
        {
            await WaitForOutstandingRuntimeSettingsAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (scope == SettingsResetScope.All)
            {
                await ResetThroughDataReplacementAsync(cancellationToken);
                return;
            }

            SettingsRuntimeGroupResetResult result = await _runtimeGroupReset.ResetRuntimeGroupAsync(
                scope, CanToggleTransparentProxy, cancellationToken);
            PublishRuntimeGroupReset(result);
        }
        finally
        {
            _resetSettingsGate.Release();
        }
    }

    private async Task WaitForOutstandingRuntimeSettingsAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            List<Task> activeTasks = new[]
            {
                ApplyLaunchAtStartupCommand,
                RestartConnectionSamplingCommand,
                ApplyNetworkSettingsCommand,
            }
                .Where(static command => command.IsRunning && command.ExecutionTask is not null)
                .Select(static command => command.ExecutionTask!)
                .ToList();
            Task networkRequeueTask = _networkSettingsRequeueTask;
            if (!networkRequeueTask.IsCompleted)
            {
                activeTasks.Add(networkRequeueTask);
            }

            Task startupRequeueTask = _launchAtStartupRequeueTask;
            if (!startupRequeueTask.IsCompleted)
            {
                activeTasks.Add(startupRequeueTask);
            }

            Task samplingRequeueTask = _connectionSamplingRequeueTask;
            if (!samplingRequeueTask.IsCompleted)
            {
                activeTasks.Add(samplingRequeueTask);
            }

            if (activeTasks.Count == 0)
            {
                return;
            }

            await Task.WhenAll(activeTasks).WaitAsync(cancellationToken);
        }
    }

    private void MarkExternalSettingsApplied(SettingsRuntimeSnapshot snapshot, SettingsResetScope scope)
    {
        if (scope is SettingsResetScope.All or SettingsResetScope.Startup)
        {
            _pendingLaunchAtStartup = snapshot.LaunchAtStartupEnabled;
            Volatile.Write(ref _appliedLaunchAtStartupRevision, Volatile.Read(ref _launchAtStartupRevision));
        }

        if (scope == SettingsResetScope.Startup)
        {
            return;
        }

        if (scope is SettingsResetScope.All or SettingsResetScope.Proxy)
        {
            _pendingConnectionSampling = new ConnectionSamplingSettings(
                snapshot.ConnectionSamplingEnabled, snapshot.ConnectionSamplingIntervalSeconds);
            Volatile.Write(ref _appliedConnectionSamplingRevision, Volatile.Read(ref _connectionSamplingRevision));
        }

        _appliedTransparentProxyEnabled = snapshot.TransparentProxyEnabled;
        _appliedMixedPort = snapshot.MixedPort;
        int networkRevision = Interlocked.Increment(ref _networkSettingsRevision);
        Volatile.Write(ref _appliedNetworkSettingsRevision, networkRevision);
    }

    private RestartRequiredSettingsBaseline CaptureRestartRequiredSettingsBaseline()
    {
        return new RestartRequiredSettingsBaseline(
            _loadedMainlandChinaFeatureMode,
            _loadedMainlandChinaUrlBlockingEnabled);
    }

    private void ReloadAfterSettingsReset(RestartRequiredSettingsBaseline baseline)
    {
        Load();
        _loadedMainlandChinaFeatureMode = baseline.MainlandChinaFeatureMode;
        _loadedMainlandChinaUrlBlockingEnabled = baseline.MainlandChinaUrlBlockingEnabled;
        RaiseMainlandChinaRestartStateChanged();
        RaiseLocalizedTextChanges();
        RaiseSelectorBindingsChanged();
        ResetDiagnosticStatusText();
    }

    /// <summary>Publishes the complete startup group without rebasing other groups' pending restart notices.</summary>
    private void ReloadStartupSettingsAfterReset(SettingsEnvelope? envelope = null)
    {
        _launchAtStartupEnabled = ReadResetValue(envelope, SettingsRegistry.Keys.LaunchAtStartupEnabled, () => _settings.LaunchAtStartupEnabled);
        _startupConflictCheckEnabled = ReadResetValue(envelope, SettingsRegistry.Keys.StartupConflictCheckEnabled, () => _settings.StartupConflictCheckEnabled);
        _showStartupGuideOnStartup = ReadResetValue(envelope, SettingsRegistry.Keys.ShowStartupGuideOnStartup, () => _settings.ShowStartupGuideOnStartup);
        _startupBehaviorMode = ReadResetValue(envelope, SettingsRegistry.Keys.StartupBehaviorMode, () => _settings.StartupBehaviorMode);
        OnPropertyChanged(nameof(LaunchAtStartupEnabled));
        OnPropertyChanged(nameof(StartupConflictCheckEnabled));
        OnPropertyChanged(nameof(ShowStartupGuideOnStartup));
        OnPropertyChanged(nameof(StartupBehaviorMode));
        RaiseSelectorBindingsChanged();
    }

    /// <summary>Publishes the selected network group without changing unrelated restart baselines.</summary>
    private void ReloadNetworkSettingsAfterReset(bool includeProxySettings, SettingsEnvelope? envelope = null)
    {
        _transparentProxyEnabled = ReadResetValue(envelope, SettingsRegistry.Keys.TransparentProxyEnabled, () => _settings.TransparentProxyEnabled);
        if (includeProxySettings)
        {
            _mixedPort = ReadResetValue(envelope, SettingsRegistry.Keys.MixedPort, () => _settings.MixedPort);
            _connectionSamplingEnabled = ReadResetValue(envelope, SettingsRegistry.Keys.ConnectionSamplingEnabled, () => _settings.ConnectionSamplingEnabled);
            _connectionSamplingIntervalSeconds = ReadResetValue(envelope, SettingsRegistry.Keys.ConnectionSamplingIntervalSeconds, () => _settings.ConnectionSamplingIntervalSeconds);
            _connectionTestProxyUrl1 = ReadResetValue(envelope, SettingsRegistry.Keys.ConnectionTestProxyUrl1, () => _settings.ConnectionTestProxyUrl1);
            _connectionTestUrl = _connectionTestProxyUrl1;
            _connectionTestProxyUrl2 = ReadResetValue(envelope, SettingsRegistry.Keys.ConnectionTestProxyUrl2, () => _settings.ConnectionTestProxyUrl2);
            _connectionTestDirectUrl = ReadResetValue(envelope, SettingsRegistry.Keys.ConnectionTestDirectUrl, () => _settings.ConnectionTestDirectUrl);
        }

        OnPropertyChanged(nameof(TransparentProxyEnabled));
        if (includeProxySettings)
        {
            OnPropertyChanged(nameof(MixedPort));
            OnPropertyChanged(nameof(MixedPortValue));
            OnPropertyChanged(nameof(ConnectionSamplingEnabled));
            OnPropertyChanged(nameof(ConnectionSamplingIntervalSeconds));
            OnPropertyChanged(nameof(ConnectionSamplingIntervalSecondsValue));
            OnPropertyChanged(nameof(ConnectionTestUrl));
            OnPropertyChanged(nameof(ConnectionTestProxyUrl1));
            OnPropertyChanged(nameof(ConnectionTestProxyUrl2));
            OnPropertyChanged(nameof(ConnectionTestDirectUrl));
            OnPropertyChanged(nameof(ConnectionTestUrlSummaryText));
        }

        RefreshProxyInformation();
    }

    private readonly record struct RestartRequiredSettingsBaseline(
        MainlandChinaFeatureMode MainlandChinaFeatureMode,
        bool MainlandChinaUrlBlockingEnabled);
}
