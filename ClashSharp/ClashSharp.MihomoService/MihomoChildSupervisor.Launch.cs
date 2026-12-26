using ClashSharp.ServiceProtocol;

namespace ClashSharp.MihomoService;

internal sealed partial class MihomoChildSupervisor
{
    /// <summary>Removes provider files that no remaining effective configuration can use.</summary>
    /// <remarks>
    /// Called only after the previous child's Job is empty and its effective configuration is deleted,
    /// so the generation about to launch is the only one that can still run. A failure is logged and the
    /// launch continues: stale files cost space, not correctness, and the next start retries.
    /// </remarks>
    private void PruneProviderFilesForLaunch(MihomoEffectiveGeneration effective)
    {
        if (effective.RuntimeDirectory is not { } runtimeDirectory || effective.ProviderPaths is not { } providerPaths)
        {
            return;
        }

        try
        {
            int deleted = MihomoRuntimeAssetStager.PruneUnreferencedProviderFiles(runtimeDirectory, providerPaths);
            if (deleted > 0)
            {
                _logs.Append("service", $"Removed {deleted} provider file(s) the configuration no longer uses.");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logs.Append("service", $"Unused provider files were not removed ({exception.GetType().Name}); the next start retries.");
        }
    }

    private async Task<(
        MihomoEffectiveGeneration? Effective,
        MihomoRuntimeConfigurationPlan? Plan,
        string? ErrorCode)> TryPrepareGenerationAsync(
        long generation,
        string configurationHash,
        Guid? dataGenerationId,
        CancellationToken cancellationToken)
    {
        try
        {
            using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken,
                _shutdownCancellation.Token);
            MihomoStagedGeneration staged = await _generationStore
                .StageAsync(
                    generation,
                    configurationHash,
                    linked.Token,
                    _desiredGeneration?.Source.ConfigurationPath,
                    dataGenerationId)
                .ConfigureAwait(false);
            MihomoRuntimeConfigurationPlan plan = await MihomoRuntimeConfigurationPlan
                .ReadAsync(staged.ConfigurationPath, linked.Token)
                .ConfigureAwait(false);
            MihomoEffectiveGeneration effective = await _effectiveConfigurationMaterializer
                .MaterializeAsync(staged, _generationStore.PrepareRuntimeDirectory(), linked.Token)
                .ConfigureAwait(false);
            RegisterControllerAuthority(effective.Authority);
            return (effective, plan, null);
        }
        catch (MihomoConfigurationHashMismatchException)
        {
            return (null, null, "service.child.configuration_hash_mismatch");
        }
        catch (FileNotFoundException)
        {
            return (null, null, "service.child.configuration_missing");
        }
        catch (MihomoGenerationConflictException)
        {
            return (null, null, "service.child.generation_conflict");
        }
        catch (MihomoRuntimeAssetException exception)
        {
            _logs.Append("service", $"Runtime asset staging failed ({exception.ErrorCode}).");
            return (null, null, exception.ErrorCode);
        }
        catch (Exception failure) when (failure is MihomoServiceConfigurationTrustException or InvalidDataException)
        {
            // A rejected source handle is a configuration failure, not a malformed IPC
            // frame. Return a correlated refusal and keep the previous child running.
            return (null, null, "service.child.configuration_untrusted");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (_shutdownCancellation.IsCancellationRequested)
        {
            return (null, null, "service.child.service_stopping");
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            _logs.Append("service", $"Configuration staging failed ({exception.GetType().Name}).");
            return (null, null, "service.child.staging_failed");
        }
    }

    private void BeginExplicitGeneration(
        MihomoEffectiveGeneration effective,
        MihomoRuntimeConfigurationPlan plan)
    {
        IncrementEpochAndCancelRestart();
        _desiredGeneration = effective;
        _desiredRuntimePlan = plan;
        _unexpectedRestartCount = 0;
        CreateRestartCancellation();
    }

    private async Task<MihomoChildOperationResult> LaunchDesiredAsync(
        MihomoEffectiveGeneration effective,
        MihomoRuntimeConfigurationPlan plan,
        long epoch,
        bool retainEffectiveOnFailure)
    {
        MihomoStagedGeneration staged = effective.Source;
        SetState(
            MihomoServiceChildState.Starting,
            null,
            staged.Generation,
            staged.ConfigurationHash,
            null, staged.DataGenerationId);
        IMihomoChildProcess? process = null;
        try
        {
            if (!File.Exists(_options.MihomoPath))
            {
                throw new FileNotFoundException("The mihomo executable was not found.", _options.MihomoPath);
            }

            string runtimeDirectory = _generationStore.PrepareRuntimeDirectory();
            await MihomoGenerationStore.VerifyHashAsync(
                    staged.ConfigurationPath,
                    staged.ConfigurationHash,
                    _shutdownCancellation.Token)
                .ConfigureAwait(false);
            await MihomoServiceConfigurationTrustValidator.ValidateAsync(
                    staged.ConfigurationPath,
                    runtimeDirectory,
                    _shutdownCancellation.Token)
                .ConfigureAwait(false);
            await MihomoGenerationStore.VerifyHashAsync(
                    effective.ConfigurationPath,
                    effective.EffectiveHash,
                    _shutdownCancellation.Token)
                .ConfigureAwait(false);
            process = _processLauncher.Start(new MihomoChildStartRequest(
                _options.MihomoPath,
                runtimeDirectory,
                effective.ConfigurationPath));
            _trafficEpoch = Guid.NewGuid();
            _activeProcess = process;
            SetState(
                MihomoServiceChildState.Starting,
                process.Id,
                staged.Generation,
                staged.ConfigurationHash,
                null, staged.DataGenerationId);
            StartOutputPumps(process);
            if (_startupObservationDelay > TimeSpan.Zero)
            {
                await Task.Delay(_startupObservationDelay, _shutdownCancellation.Token)
                    .ConfigureAwait(false);
            }

            if (process.HasExited)
            {
                int exitCode = process.ExitCode ?? -1;
                if (!await TryConfirmStopAndDisposeProcessAsync(process).ConfigureAwait(false))
                {
                    return RetainFailedLaunchOwnership(
                        process,
                        staged,
                        "service.child.startup_cleanup_failed");
                }

                _activeProcess = null;
                MihomoChildOperationResult? effectiveCleanup =
                    CleanupFailedLaunchEffective(effective, retainEffectiveOnFailure);
                if (effectiveCleanup is not null)
                {
                    return effectiveCleanup;
                }

                SetState(
                    MihomoServiceChildState.Faulted,
                    null,
                    staged.Generation,
                    staged.ConfigurationHash,
                    "service.child.startup_exit", staged.DataGenerationId);
                _logs.Append("child", $"mihomo exited during startup with code {exitCode}.");
                return Failure("service.child.startup_exit");
            }

            MihomoServiceIpcEffectiveConfiguration ready = await _readinessProbe
                .WaitUntilReadyAsync(
                    effective.Authority,
                    process,
                    plan,
                    _readinessTimeout,
                    _shutdownCancellation.Token)
                .ConfigureAwait(false);
            if (process.HasExited
                || !ready.ControllerReady
                || ready.Validate() is not null
                || ready.MixedPort != plan.MixedPort
                || ready.Mode != plan.Mode
                || ready.TunEnabled != plan.TunEnabled)
            {
                throw new MihomoControllerNotReadyException(
                    "The child returned an invalid controller readiness projection.");
            }

            SetRunningState(process, effective, ready, epoch);
            _logs.Append(
                "child",
                $"mihomo started: pid={process.Id}, generation={staged.Generation}, hash={staged.ConfigurationHash}.");
            TrackBackgroundOperation(
                "exit-monitor",
                () => MonitorUnexpectedExitAsync(process, effective, plan, epoch));
            return Success();
        }
        catch (OperationCanceledException) when (_shutdownCancellation.IsCancellationRequested)
        {
            if (process is not null)
            {
                await ForceCloseProcessForShutdownAsync(process).ConfigureAwait(false);
                _activeProcess = null;
            }

            SetState(MihomoServiceChildState.Stopped, null, null, null, null);
            return Failure("service.child.service_stopping");
        }
        catch (MihomoConfigurationHashMismatchException)
        {
            if (process is not null)
            {
                if (!await TryConfirmStopAndDisposeProcessAsync(process).ConfigureAwait(false))
                {
                    return RetainFailedLaunchOwnership(
                        process,
                        staged,
                        "service.child.launch_cleanup_failed");
                }

                _activeProcess = null;
            }

            MihomoChildOperationResult? effectiveCleanup =
                CleanupFailedLaunchEffective(effective, retainEffectiveOnFailure);
            if (effectiveCleanup is not null)
            {
                return effectiveCleanup;
            }

            SetState(
                MihomoServiceChildState.Faulted,
                null,
                staged.Generation,
                staged.ConfigurationHash,
                "service.child.staging_hash_mismatch", staged.DataGenerationId);
            return Failure("service.child.staging_hash_mismatch");
        }
        catch (MihomoControllerNotReadyException exception)
        {
            if (process is not null)
            {
                if (!await TryConfirmStopAndDisposeProcessAsync(process).ConfigureAwait(false))
                {
                    _logs.Append("child", "Controller readiness failed and Job cleanup was not confirmed.");
                    return RetainFailedLaunchOwnership(
                        process,
                        staged,
                        "service.child.startup_cleanup_failed");
                }

                _activeProcess = null;
            }

            MihomoChildOperationResult? effectiveCleanup =
                CleanupFailedLaunchEffective(effective, retainEffectiveOnFailure);
            if (effectiveCleanup is not null)
            {
                return effectiveCleanup;
            }

            SetState(
                MihomoServiceChildState.Faulted,
                null,
                staged.Generation,
                staged.ConfigurationHash,
                "service.child.controller_not_ready", staged.DataGenerationId);
            _logs.Append(
                "child",
                $"mihomo controller readiness failed ({exception.GetType().Name}).");
            return Failure("service.child.controller_not_ready");
        }
        catch (MihomoRuntimeAssetException exception)
        {
            MihomoChildOperationResult? effectiveCleanup =
                CleanupFailedLaunchEffective(effective, retainEffectiveOnFailure);
            if (effectiveCleanup is not null)
            {
                return effectiveCleanup;
            }

            SetState(
                MihomoServiceChildState.Faulted,
                null,
                staged.Generation,
                staged.ConfigurationHash,
                exception.ErrorCode, staged.DataGenerationId);
            _logs.Append("service", $"Runtime asset validation failed ({exception.ErrorCode}).");
            return Failure(exception.ErrorCode);
        }
        catch (MihomoServiceConfigurationTrustException)
        {
            MihomoChildOperationResult? effectiveCleanup =
                CleanupFailedLaunchEffective(effective, retainEffectiveOnFailure);
            if (effectiveCleanup is not null)
            {
                return effectiveCleanup;
            }

            SetState(
                MihomoServiceChildState.Faulted,
                null,
                staged.Generation,
                staged.ConfigurationHash,
                "service.child.configuration_untrusted", staged.DataGenerationId);
            return Failure("service.child.configuration_untrusted");
        }
        catch (FileNotFoundException)
        {
            MihomoChildOperationResult? effectiveCleanup =
                CleanupFailedLaunchEffective(effective, retainEffectiveOnFailure);
            if (effectiveCleanup is not null)
            {
                return effectiveCleanup;
            }

            SetState(
                MihomoServiceChildState.Faulted,
                null,
                staged.Generation,
                staged.ConfigurationHash,
                "service.child.binary_missing", staged.DataGenerationId);
            return Failure("service.child.binary_missing");
        }
        catch (Exception exception) when (IsExpectedLifecycleException(exception))
        {
            if (process is not null)
            {
                if (!await TryConfirmStopAndDisposeProcessAsync(process).ConfigureAwait(false))
                {
                    _logs.Append("child", $"mihomo launch failed ({exception.GetType().Name}).");
                    return RetainFailedLaunchOwnership(
                        process,
                        staged,
                        "service.child.launch_cleanup_failed");
                }

                _activeProcess = null;
            }

            MihomoChildOperationResult? effectiveCleanup =
                CleanupFailedLaunchEffective(effective, retainEffectiveOnFailure);
            if (effectiveCleanup is not null)
            {
                return effectiveCleanup;
            }

            SetState(
                MihomoServiceChildState.Faulted,
                null,
                staged.Generation,
                staged.ConfigurationHash,
                "service.child.launch_failed", staged.DataGenerationId);
            _logs.Append("child", $"mihomo launch failed ({exception.GetType().Name}).");
            return Failure("service.child.launch_failed");
        }
    }
}
