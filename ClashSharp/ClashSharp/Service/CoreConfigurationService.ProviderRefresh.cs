using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.MihomoService;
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
        Action<string, DateTimeOffset, TimeSpan?>? deferFailure = null;
        YamlMappingNode? fallbackInstalled = null;
        TunProviderSchedule? scheduledSource = null;
        if (requested is { } request)
        {
            string installed = File.ReadAllText(_configurationFilePath);
            if (ComputeContentHash(installed) != baseline.AppliedContentHash)
            {
                throw new InvalidOperationException("The installed snapshots could not be verified.");
            }
            var previous = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(installed, nameof(installed));

            // An identical manual refresh can reset the schedule without changing the
            // runtime generation. Bind this tick to the schedule object as well, and
            // lazily hydrate after an app restart when the TUN service is already running.
            var schedule = Volatile.Read(ref _tunProviderSchedule);
            if (schedule is null && request.ScheduledFrom is null && baseline.AppliedPlan is { TunEnabled: true } plan)
            {
                var observed = new RuntimeConfigurationIntegrityObservation(true, plan, baseline.AppliedGeneration,
                    baseline.AppliedContentHash)
                { DataGenerationId = _dataGenerationId };
                schedule = TryHydrateProviderScheduleUnderGate(observed, previous, profile, sourceHash);
            }

            if (schedule is null || sourceHash != schedule.SourceHash || request.ConfigurationIdentity != schedule.ConfigurationIdentity
                || !schedule.Entries.ContainsKey(request.ProviderName)
                || request.ScheduledFrom is not null && (!ReferenceEquals(schedule, request.ScheduledFrom)
                    || schedule.GetDue(request.ScheduledAt) != request))
            {
                throw new InvalidOperationException("The provider schedule changed during refresh.");
            }

            retainedBytes = schedule.ReuseUnselected(profile, previous, request, timings);
            if (request.ScheduledFrom is not null)
            {
                fallbackInstalled = previous;
                scheduledSource = schedule;
            }
            deferFailure = (name, attemptedAt, serverRetryDelay) =>
            {
                TunProviderSchedule? current = Volatile.Read(ref _tunProviderSchedule);
                if (current is not null
                    && current.ConfigurationIdentity == schedule.ConfigurationIdentity
                    && current.SourceHash == schedule.SourceHash)
                {
                    Volatile.Write(ref _tunProviderSchedule, current.DeferFailure(name, attemptedAt, serverRetryDelay));
                }
            };
        }

        await TunProxyProviderSnapshot.PrepareAsync(profile, _providerTransport ?? SubscriptionHttpTransport.Shared,
            cancellationToken, timings, retainedBytes, scheduledAt: requested?.ScheduledAt,
            fallbackInstalled: fallbackInstalled, scheduledSource: scheduledSource,
            deferFailure: deferFailure).ConfigureAwait(false);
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
        Volatile.Write(ref _tunProviderHydratedHash, applied.AppliedContentHash);
    }

    /// <summary>Reconstructs the in-memory provider schedule after an app restart over a running TUN generation.</summary>
    private TunProviderSchedule? TryHydrateProviderSchedule()
    {
        if (!_runtimeConfigurationGate.Wait(0))
        {
            return null;
        }
        try
        {
            if (Volatile.Read(ref _tunProviderSchedule) is { } existing)
            {
                return existing;
            }

            var observed = ObserveRuntimeIntegrityUnderGate() with { DataGenerationId = _dataGenerationId };
            if (!observed.IsKnown || observed.AppliedPlan is not { TunEnabled: true } plan
                || observed.AppliedContentHash is not { } appliedHash
                || plan.ProfileId == ProfileCatalogIds.BuiltInDirect
                || StringComparer.Ordinal.Equals(Volatile.Read(ref _tunProviderHydratedHash), appliedHash))
            {
                return null;
            }

            string installedText = File.ReadAllText(_configurationFilePath);
            if (ComputeContentHash(installedText) != appliedHash)
            {
                return null;
            }

            YamlMappingNode installed = MihomoYamlSemanticValidator.LoadUniqueRootMappingNode(installedText, nameof(installedText));
            YamlMappingNode profile = ReadExpandedProfile(plan.ProfileId, out string profileSource);
            return TryHydrateProviderScheduleUnderGate(observed, installed, profile, ComputeContentHash(profileSource));
        }
        catch (Exception exception) when (!ExceptionGraphClassifier.IsProcessFatal(exception))
        {
            return null;
        }
        finally
        {
            _runtimeConfigurationGate.Release();
        }
    }

    private TunProviderSchedule? TryHydrateProviderScheduleUnderGate(
        RuntimeConfigurationIntegrityObservation observed,
        YamlMappingNode installed,
        YamlMappingNode profile,
        string sourceHash)
    {
        if (observed.AppliedPlan is not { TunEnabled: true } plan || observed.AppliedContentHash is not { } appliedHash)
        {
            return null;
        }

        if (!profile.Children.TryGetValue("proxy-providers", out YamlNode? node) || node is not YamlMappingNode providers)
        {
            Volatile.Write(ref _tunProviderHydratedHash, appliedHash);
            return null;
        }

        DateTime lastWriteUtc = File.GetLastWriteTimeUtc(_configurationFilePath);
        DateTimeOffset fetchedAt = lastWriteUtc > DateTime.UnixEpoch
            ? new DateTimeOffset(DateTime.SpecifyKind(lastWriteUtc, DateTimeKind.Utc))
            : DateTimeOffset.UtcNow;

        Dictionary<string, TunProviderTiming> timings = new(StringComparer.Ordinal);
        int totalBytes = 0;
        foreach ((YamlNode keyNode, YamlNode value) in providers.Children)
        {
            if (value is not YamlMappingNode provider || keyNode is not YamlScalarNode { Value: { } name })
            {
                continue;
            }
            if (!provider.Children.TryGetValue("type", out YamlNode? type) || type is not YamlScalarNode { Value: "http" })
            {
                continue;
            }
            if (!TunProviderSchedule.TryGetInstalledPayload(installed, name, out YamlSequenceNode? payload))
            {
                return null;
            }

            int payloadBytes = EstimateInlinePayloadBytes(payload!, TunProxyProviderSnapshot.MaximumDownloadBytes - totalBytes);
            if (payloadBytes <= 0)
            {
                return null;
            }
            totalBytes += payloadBytes;
            timings.Add(name, TunProviderTiming.From(provider, payloadBytes, fetchedAt));
        }

        Volatile.Write(ref _tunProviderHydratedHash, appliedHash);
        if (timings.Count == 0)
        {
            return null;
        }

        TunProviderSchedule hydrated = new(plan.ProfileId, observed.StatisticsIdentity, sourceHash, timings);
        return Interlocked.CompareExchange(ref _tunProviderSchedule, hydrated, null) ?? hydrated;
    }

    private static int EstimateInlinePayloadBytes(YamlSequenceNode payload, int remainingBudget)
    {
        if (remainingBudget <= 0)
        {
            return 0;
        }
        try
        {
            YamlMappingNode wrapper = new()
            {
                { new YamlScalarNode("proxies"), payload },
            };
            string serialized = MihomoServiceConfigurationTrustValidator.SerializeBounded(wrapper, remainingBudget);
            int bytes = Encoding.UTF8.GetByteCount(serialized);
            return bytes > 0 && bytes <= remainingBudget ? bytes : 0;
        }
        catch (MihomoServiceConfigurationTrustException)
        {
            return 0;
        }
    }
}
