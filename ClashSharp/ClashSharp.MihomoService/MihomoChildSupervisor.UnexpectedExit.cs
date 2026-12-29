using ClashSharp.ServiceProtocol;

namespace ClashSharp.MihomoService;

internal sealed partial class MihomoChildSupervisor
{
    private async Task MonitorUnexpectedExitAsync(
        IMihomoChildProcess process,
        MihomoEffectiveGeneration effective,
        MihomoRuntimeConfigurationPlan plan,
        long epoch)
    {
        bool exitObserved = false;
        try
        {
            await process.WaitForExitAsync(_shutdownCancellation.Token).ConfigureAwait(false);
            exitObserved = true;
        }
        catch (OperationCanceledException) when (_shutdownCancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            _logs.Append("child", $"mihomo exit observation failed ({exception.GetType().Name}).");
        }

        if (exitObserved && !TryInvalidateControllerAfterUnexpectedExit(process, epoch))
        {
            return;
        }

        await RestartAfterUnexpectedExitAsync(process, effective, plan, epoch).ConfigureAwait(false);
    }

    /// <summary>
    /// Revokes readiness as soon as the current root process exit is observed, without waiting for
    /// a potentially long controller operation to release the lifecycle command gate.
    /// </summary>
    internal bool TryInvalidateControllerAfterUnexpectedExit(
        IMihomoChildProcess exitedProcess,
        long epoch)
    {
        lock (_stateLock)
        {
            if (epoch != _lifecycleEpoch || !ReferenceEquals(_activeProcess, exitedProcess))
            {
                return false;
            }

            _controllerContext = null;
            _childState = MihomoServiceChildState.Faulted;
            _childProcessId = null;
            _faultCode = "service.child.unexpected_exit";
            return true;
        }
    }

    private async Task RestartAfterUnexpectedExitAsync(
        IMihomoChildProcess exitedProcess,
        MihomoEffectiveGeneration effective,
        MihomoRuntimeConfigurationPlan plan,
        long epoch)
    {
        MihomoStagedGeneration staged = effective.Source;
        DateTimeOffset? runningSince;
        await _commandGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (epoch != _lifecycleEpoch || !ReferenceEquals(_activeProcess, exitedProcess))
            {
                return;
            }

            lock (_stateLock)
            {
                runningSince = _runningSinceUtc;
                _runningSinceUtc = null;
            }

            int exitCode = exitedProcess.ExitCode ?? -1;
            _logs.Append(
                "child",
                $"mihomo exited unexpectedly with code {exitCode} on generation {staged.Generation}.");
            try
            {
                await StopAndDisposeProcessAsync(exitedProcess).ConfigureAwait(false);
            }
            catch (Exception exception) when (IsExpectedLifecycleException(exception))
            {
                _activeProcess = exitedProcess;
                SetState(
                    MihomoServiceChildState.Faulted,
                    null,
                    staged.Generation,
                    staged.ConfigurationHash,
                    "service.child.exit_cleanup_failed", staged.DataGenerationId);
                _logs.Append("child", $"Exited child Job cleanup failed ({exception.GetType().Name}).");
                return;
            }

            _activeProcess = null;
            if (runningSince is { } started
                && _unexpectedRestartCount > 0
                && _timeProvider.GetUtcNow() - started >= _sustainedHealthyUptime)
            {
                _unexpectedRestartCount = 0;
                _logs.Append("service", "Reset unexpected-exit restart budget after sustained healthy runtime.");
            }
        }
        finally
        {
            _commandGate.Release();
        }

        while (true)
        {
            CancellationToken restartToken;
            TimeSpan backoff;
            await _commandGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (epoch != _lifecycleEpoch
                    || IsShutdownRequested
                    || _desiredGeneration != effective)
                {
                    return;
                }

                if (_unexpectedRestartCount >= _restartBackoffs.Count)
                {
                    SetState(
                        MihomoServiceChildState.Faulted,
                        null,
                        staged.Generation,
                        staged.ConfigurationHash,
                        "service.child.restart_exhausted", staged.DataGenerationId);
                    _logs.Append("child", "Unexpected-exit restart budget exhausted.");
                    return;
                }

                backoff = _restartBackoffs[_unexpectedRestartCount++];
                restartToken = _restartCancellation?.Token ?? _shutdownCancellation.Token;
                SetState(
                    MihomoServiceChildState.Starting,
                    null,
                    staged.Generation,
                    staged.ConfigurationHash,
                    null, staged.DataGenerationId);
            }
            finally
            {
                _commandGate.Release();
            }

            try
            {
                await Task.Delay(backoff, restartToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (restartToken.IsCancellationRequested)
            {
                return;
            }

            await _commandGate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                if (epoch != _lifecycleEpoch
                    || IsShutdownRequested
                    || _desiredGeneration != effective)
                {
                    return;
                }

                MihomoChildOperationResult restart = await LaunchDesiredAsync(
                        effective,
                        plan,
                        epoch,
                        retainEffectiveOnFailure: true)
                    .ConfigureAwait(false);
                if (restart.Succeeded)
                {
                    _logs.Append("child", "mihomo restarted on the same immutable generation.");
                    return;
                }

                if (_activeProcess is not null)
                {
                    // A failed launch whose Job could not be confirmed empty retains ownership.
                    // Never overlap it with another restart attempt in this service session.
                    return;
                }
            }
            finally
            {
                _commandGate.Release();
            }
        }
    }
}
