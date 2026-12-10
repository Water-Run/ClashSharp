using ClashSharp.ServiceProtocol;

namespace ClashSharp.MihomoService;

internal sealed partial class MihomoChildSupervisor
{
    private async Task<MihomoChildOperationResult> StopActiveProcessAsync()
    {
        IMihomoChildProcess? process = _activeProcess;
        if (process is null)
        {
            return Success();
        }

        SetState(
            MihomoServiceChildState.Stopping,
            GetOwnedProcessId(process),
            _activeGeneration,
            _activeConfigurationHash,
            null, _activeDataGenerationId);
        try
        {
            await process.StopTreeAsync(_stopTimeout, CancellationToken.None).ConfigureAwait(false);
            process.Dispose();
            _activeProcess = null;
            return Success();
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            int? processId = TryGetLiveProcessId(process);
            SetState(
                MihomoServiceChildState.Faulted,
                processId,
                _activeGeneration,
                _activeConfigurationHash,
                "service.child.stop_failed", _activeDataGenerationId);
            _logs.Append("child", $"mihomo Job shutdown failed ({exception.GetType().Name}).");
            return Failure("service.child.stop_failed");
        }
    }

    private async Task StopAndDisposeProcessAsync(IMihomoChildProcess process)
    {
        await process.StopTreeAsync(_stopTimeout, CancellationToken.None).ConfigureAwait(false);
        process.Dispose();
    }

    private async Task<bool> TryConfirmStopAndDisposeProcessAsync(IMihomoChildProcess process)
    {
        try
        {
            await process.StopTreeAsync(_stopTimeout, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            _logs.Append(
                "child",
                $"Failed launch Job cleanup was not confirmed ({exception.GetType().Name}); ownership retained.");
            return false;
        }

        try
        {
            process.Dispose();
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            // The Job was already confirmed empty, so a managed-wrapper disposal failure cannot
            // permit generation overlap. Log it without downgrading the confirmed handoff.
            _logs.Append("child", $"Empty Job owner disposal failed ({exception.GetType().Name}).");
        }

        return true;
    }

    private async Task ForceCloseProcessForShutdownAsync(IMihomoChildProcess process)
    {
        if (await TryConfirmStopAndDisposeProcessAsync(process).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            process.Dispose();
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            _logs.Append("child", $"Terminal Job close failed ({exception.GetType().Name}).");
        }
    }

    private MihomoChildOperationResult RetainFailedLaunchOwnership(
        IMihomoChildProcess process,
        MihomoStagedGeneration staged,
        string faultCode)
    {
        _activeProcess = process;
        SetState(
            MihomoServiceChildState.Faulted,
            TryGetLiveProcessId(process),
            staged.Generation,
            staged.ConfigurationHash,
            faultCode, staged.DataGenerationId);
        return Failure(faultCode);
    }

    private MihomoChildOperationResult DeleteDesiredEffectiveAfterJobEmpty()
    {
        MihomoEffectiveGeneration? effective = _desiredGeneration;
        if (effective is null)
        {
            _desiredRuntimePlan = null;
            return Success();
        }

        try
        {
            _effectiveConfigurationMaterializer.DeleteAfterJobEmpty(effective);
            _desiredGeneration = null;
            _desiredRuntimePlan = null;
            return Success();
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            SetState(
                MihomoServiceChildState.Faulted,
                null,
                effective.Source.Generation,
                effective.Source.ConfigurationHash,
                "service.child.effective_cleanup_failed", effective.Source.DataGenerationId);
            _logs.Append(
                "service",
                $"Effective configuration cleanup failed ({exception.GetType().Name}).");
            return Failure("service.child.effective_cleanup_failed");
        }
    }

    private MihomoChildOperationResult? CleanupFailedLaunchEffective(
        MihomoEffectiveGeneration effective,
        bool retainEffectiveOnFailure)
    {
        if (retainEffectiveOnFailure)
        {
            return null;
        }

        if (ReferenceEquals(_desiredGeneration, effective))
        {
            MihomoChildOperationResult cleanup = DeleteDesiredEffectiveAfterJobEmpty();
            return cleanup.Succeeded ? null : cleanup;
        }

        DeleteUnusedEffective(effective);
        return null;
    }

    private void DeleteUnusedEffective(MihomoEffectiveGeneration effective)
    {
        try
        {
            // This candidate has never been launched, so its Job is vacuously empty.
            _effectiveConfigurationMaterializer.DeleteAfterJobEmpty(effective);
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            _logs.Append(
                "service",
                $"Unused effective configuration cleanup failed ({exception.GetType().Name}).");
        }
    }
}
