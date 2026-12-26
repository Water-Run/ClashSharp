using System;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.ApplicationModel.Mutations;
using ClashSharp.ApplicationModel.Network;
using ClashSharp.ApplicationModel.Startup;
using ClashSharp.Hosting.Compatibility;
using ClashSharp.Service;

namespace ClashSharp.Hosting.Startup;

/// <summary>Runs the login restore helper without constructing the normal application shell.</summary>
internal sealed class StartupRestoreFallbackStep(
    NetworkMaintenanceCoordinator network,
    LegacyNetworkIntentSource intents,
    ILogStorage logStorage,
    LocalizationService localization) : IStartupStep
{
    public string Name => "startup-restore-fallback";

    public int Order => 200;

    public async Task<StartupStepResult> ExecuteAsync(AppLaunchRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!request.Arguments.Contains(StartupRestoreFallbackService.HelperArgument, StringComparison.OrdinalIgnoreCase))
        {
            return StartupStepResult.Succeeded();
        }

        try
        {
            var result = await network
                .ApplyAsync(intents.CreateStartupRecovery, cancellationToken)
                .ConfigureAwait(false);
            if (result.Outcome != MutationOutcome.Succeeded)
            {
                logStorage.AppendLog(
                    "Warning",
                    "StartupRestoreFallback",
                    localization.GetString("ProxyRecovery.StartupFailed"),
                    result.ErrorCode);
            }
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception)
            && !ExceptionGraphClassifier.IsCallerCancellation(exception, cancellationToken))
        {
            logStorage.AppendLog(
                "Warning",
                "StartupRestoreFallback",
                localization.GetString("ProxyRecovery.StartupFailed"),
                exception.GetType().Name);
        }

        return StartupStepResult.ExitRequested();
    }
}
