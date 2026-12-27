using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Service;

public sealed partial class CoreConfigurationService
{
    // This object is local to one candidate. Never advance timers for an uncommitted update.
    private sealed record PreparedProviders(string SourceHash, Dictionary<string, TunProviderTiming> Timings);

    private async Task<PreparedProviders> PrepareProvidersAsync(
        YamlMappingNode profile, string sourceHash, TunProviderRefresh? requested,
        RuntimeConfigurationGenerationState baseline, CancellationToken cancellationToken)
    {
        if (requested is { } target && !TunProxyProviderSnapshot.IsHttpSource(profile, target.ProviderName))
        {
            throw new InvalidOperationException("The selected provider has no refreshable HTTP source.");
        }

        Dictionary<string, TunProviderTiming> timings = new(StringComparer.Ordinal);
        int retainedBytes = 0;
        Action<string, DateTimeOffset>? defer = null;
        if (requested is { } request)
        {
            // An identical manual refresh can reset the schedule without changing the
            // runtime generation. Bind this tick to the schedule object as well.
            var schedule = Volatile.Read(ref _tunProviderSchedule);
            if (schedule is null || sourceHash != schedule.SourceHash || request.ConfigurationIdentity != schedule.ConfigurationIdentity
                || !schedule.Entries.ContainsKey(request.ProviderName)
                || request.ScheduledFrom is not null && (!ReferenceEquals(schedule, request.ScheduledFrom)
                    || schedule.GetDue(request.ScheduledAt) != request))
            {
                throw new InvalidOperationException("The provider schedule changed during refresh.");
            }

            string installed = File.ReadAllText(_configurationFilePath);
            if (ComputeContentHash(installed) != baseline.AppliedContentHash)
            {
                throw new InvalidOperationException("The installed snapshots could not be verified.");
            }
            var previous = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(installed, nameof(installed));
            retainedBytes = schedule.ReuseUnselected(profile, previous, request, timings);
            defer = (name, retryAt) => Volatile.Write(ref _tunProviderSchedule, schedule.Defer(name, retryAt));
        }

        await TunProxyProviderSnapshot.PrepareAsync(profile, _providerTransport ?? SubscriptionHttpTransport.Shared,
            cancellationToken, timings, retainedBytes, defer, requested?.ScheduledAt).ConfigureAwait(false);
        return new(sourceHash, timings);
    }

    private void PublishProviderSchedule(PreparedProviders? prepared, RuntimeConfigurationGenerationState applied)
    {
        TunProviderSchedule? next = null;
        if (prepared is { Timings.Count: > 0 } && applied.AppliedPlan is { TunEnabled: true } plan)
        {
            var observed = new RuntimeConfigurationIntegrityObservation(true, plan, applied.AppliedGeneration,
                applied.AppliedContentHash)
            { DataGenerationId = _dataGenerationId };
            next = new TunProviderSchedule(plan.ProfileId, observed.StatisticsIdentity, prepared.SourceHash, prepared.Timings);
        }
        Volatile.Write(ref _tunProviderSchedule, next);
    }
}
