using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;

namespace ClashSharp.ViewModel;

internal sealed partial class SettingsViewModel
{
    /// <summary>Stages a page choice and requests the application-owned startup transaction.</summary>
    /// <param name="isEnabled">Switch value.</param>
    public void SetLaunchAtStartupEnabled(bool isEnabled)
    {
        _pendingLaunchAtStartup = isEnabled;
        SetProperty(ref _launchAtStartupEnabled, isEnabled, nameof(LaunchAtStartupEnabled));
        Interlocked.Increment(ref _launchAtStartupRevision);
        if (ApplyLaunchAtStartupCommand.IsRunning
            && ApplyLaunchAtStartupCommand.ExecutionTask is Task activeExecution)
        {
            if (_launchAtStartupRequeueTask.IsCompleted)
            {
                _launchAtStartupRequeueTask = RequeueLaunchAtStartupAsync(activeExecution);
            }

            return;
        }

        ApplyLaunchAtStartupCommand.Execute(null);
    }

    /// <summary>Keeps a choice made between transaction completion and command completion observable.</summary>
    private async Task RequeueLaunchAtStartupAsync(Task activeExecution)
    {
        await activeExecution;
        if (Volatile.Read(ref _launchAtStartupRevision) != Volatile.Read(ref _appliedLaunchAtStartupRevision)
            && !ApplyLaunchAtStartupCommand.IsRunning)
        {
            ApplyLaunchAtStartupCommand.Execute(null);
        }
    }

    /// <summary>Applies the latest requested startup registration and coalesces changes made while an update is running.</summary>
    private async Task SynchronizeLaunchAtStartupAsync(CancellationToken cancellationToken)
    {
        OperationErrorText = string.Empty;
        while (true)
        {
            int requestedRevision = Volatile.Read(ref _launchAtStartupRevision);
            bool desiredState = _pendingLaunchAtStartup;
            try
            {
                await _applyLaunchAtStartupAsync(desiredState, cancellationToken);
            }
            catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                try
                {
                    ReloadCommittedLaunchAtStartup();
                }
                catch (Exception projectionFailure) when (!ExceptionGraphClassifier.IsProcessFatal(projectionFailure))
                {
                    OperationErrorText = _getString("Application.UnexpectedError");
                    throw new AggregateException(
                        "Startup application failed and its committed preference could not be displayed.",
                        exception,
                        projectionFailure);
                }

                if (!ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
                {
                    OperationErrorText = _getString("Application.UnexpectedError");
                }

                throw;
            }

            Volatile.Write(ref _appliedLaunchAtStartupRevision, requestedRevision);
            if (requestedRevision == Volatile.Read(ref _launchAtStartupRevision))
            {
                ReloadCommittedLaunchAtStartup();
                if (Volatile.Read(ref _appliedLaunchAtStartupRevision) == Volatile.Read(ref _launchAtStartupRevision))
                {
                    return;
                }
            }
        }
    }

    private void ReloadCommittedLaunchAtStartup()
    {
        bool committed = _settings.LaunchAtStartupEnabled;
        _pendingLaunchAtStartup = committed;
        Volatile.Write(ref _appliedLaunchAtStartupRevision, Volatile.Read(ref _launchAtStartupRevision));
        SetProperty(ref _launchAtStartupEnabled, committed, nameof(LaunchAtStartupEnabled));
    }
}
