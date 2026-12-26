using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Data;
using ClashSharp.ApplicationModel.Startup;

namespace ClashSharp.Hosting.Startup;

/// <summary>Uses managed data for recovery when it exists, while leaving first migration after legacy journal recovery.</summary>
internal sealed class GenerationRecoveryDataStartupStep(IDataGenerationStore store, DataGenerationStartupStep data) : IStartupStep
{
    public string Name => "recovery-data-generation";
    public int Order => 142;

    public Task<StartupStepResult> ExecuteAsync(AppLaunchRequest request, CancellationToken cancellationToken) =>
        data.PrepareRecoveryDataAsync(store, cancellationToken);
}
