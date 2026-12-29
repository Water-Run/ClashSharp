using System;
using System.Collections.Generic;
using System.Globalization;
using ClashSharp.Model;
using YamlDotNet.RepresentationModel;

namespace ClashSharp.Service;

/// <summary>A committed snapshot's refresh times and original byte counts. Contains no URLs, headers or payloads.</summary>
internal sealed class TunProviderSchedule(
    string profileId,
    string configurationIdentity,
    string sourceHash,
    IReadOnlyDictionary<string, TunProviderTiming> entries)
{
    private static readonly TimeSpan MinimumFailureBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MaximumFailureBackoff = TimeSpan.FromHours(6);
    private static readonly TimeSpan MaximumServerRetryDelay = TimeSpan.FromDays(1);
    private static readonly TimeSpan ClockCorrectionAllowance = TimeSpan.FromHours(1);

    internal string ProfileId { get; } = profileId;
    internal string ConfigurationIdentity { get; } = configurationIdentity;
    internal string SourceHash { get; } = sourceHash;
    internal IReadOnlyDictionary<string, TunProviderTiming> Entries { get; } = entries;

    internal static bool IsEntryDue(TunProviderTiming entry, DateTimeOffset now)
    {
        if (entry.NextUpdate is not { } due)
        {
            return false;
        }
        if (due <= now)
        {
            return true;
        }

        // Guard against clock rollbacks (e.g., RTC/NTP correction after a fast clock).
        TimeSpan interval = entry.IntervalSeconds > 0
            ? TimeSpan.FromSeconds(entry.IntervalSeconds)
            : TimeSpan.Zero;
        TimeSpan retryBound = entry.ConsecutiveFailures > 0
            ? MaximumServerRetryDelay
            : TimeSpan.Zero;
        TimeSpan longestLegitimateWait = (interval > retryBound ? interval : retryBound) + ClockCorrectionAllowance;
        return due - now > longestLegitimateWait;
    }

    internal static TunProviderTiming ComputeDeferredTiming(
        TunProviderTiming timing,
        DateTimeOffset attemptedAt,
        TimeSpan? serverRetryDelay = null)
    {
        int failures = Math.Clamp(timing.ConsecutiveFailures, 0, 30) + 1;
        int exponent = Math.Min(failures - 1, 10);
        double retryMinutes = MinimumFailureBackoff.TotalMinutes * Math.Pow(2, exponent);
        TimeSpan delay = TimeSpan.FromMinutes(Math.Min(retryMinutes, MaximumFailureBackoff.TotalMinutes));
        if (serverRetryDelay is { } requested && requested > delay)
        {
            delay = requested > MaximumServerRetryDelay ? MaximumServerRetryDelay : requested;
        }
        DateTimeOffset retryAt = attemptedAt + delay;
        if (timing.NextUpdate is { } existing && existing > retryAt && existing - attemptedAt <= MaximumServerRetryDelay)
        {
            retryAt = existing;
        }
        return timing with { NextUpdate = retryAt, ConsecutiveFailures = failures };
    }

    internal TunProviderRefresh? GetDue(DateTimeOffset now)
    {
        foreach (var (name, entry) in Entries)
        {
            if (IsEntryDue(entry, now))
            {
                return new TunProviderRefresh(name, ConfigurationIdentity)
                {
                    ScheduledFrom = this,
                    ScheduledAt = now,
                };
            }
        }
        return null;
    }

    internal TunProviderSchedule Defer(string name, DateTimeOffset retryAt)
    {
        Dictionary<string, TunProviderTiming> deferred = new(Entries, StringComparer.Ordinal);
        if (deferred.TryGetValue(name, out var timing)
            && (timing.NextUpdate is null || timing.NextUpdate < retryAt))
        {
            deferred[name] = timing with
            {
                NextUpdate = retryAt,
                ConsecutiveFailures = Math.Clamp(timing.ConsecutiveFailures, 0, 30) + 1,
            };
        }
        return new(ProfileId, ConfigurationIdentity, SourceHash, deferred);
    }

    internal TunProviderSchedule DeferFailure(string name, DateTimeOffset attemptedAt, TimeSpan? serverRetryDelay = null)
    {
        Dictionary<string, TunProviderTiming> deferred = new(Entries, StringComparer.Ordinal);
        if (deferred.TryGetValue(name, out var timing) && (timing.NextUpdate is not null || timing.IntervalSeconds > 0))
        {
            deferred[name] = ComputeDeferredTiming(timing, attemptedAt, serverRetryDelay);
        }
        return new(ProfileId, ConfigurationIdentity, SourceHash, deferred);
    }

    internal static bool TryGetInstalledPayload(
        YamlMappingNode installed,
        string providerName,
        out YamlSequenceNode? payload)
    {
        if (installed.Children.TryGetValue("proxy-providers", out var previous) && previous is YamlMappingNode snapshots
            && snapshots.Children.TryGetValue(providerName, out var candidate) && candidate is YamlMappingNode snapshot
            && snapshot.Children.TryGetValue("type", out var type) && type is YamlScalarNode { Value: "inline" }
            && snapshot.Children.TryGetValue("payload", out var payloadNode)
            && payloadNode is YamlSequenceNode { Children.Count: > 0 } items)
        {
            payload = items;
            return true;
        }
        payload = null;
        return false;
    }

    // Called under the configuration gate after the selected generation, source hash and
    // installed YAML have all been verified. A missing payload never causes an early fetch.
    internal int ReuseUnselected(YamlMappingNode profile, YamlMappingNode installed, TunProviderRefresh request,
        Dictionary<string, TunProviderTiming> next)
    {
        if (!profile.Children.TryGetValue("proxy-providers", out var source) || source is not YamlMappingNode providers)
        {
            throw MissingSource();
        }
        int bytes = 0;
        foreach (var (name, entry) in Entries)
        {
            bool fetch = request.ScheduledFrom is null
                ? name == request.ProviderName
                : IsEntryDue(entry, request.ScheduledAt);
            if (fetch) { continue; }
            if (!providers.Children.TryGetValue(name, out var sourceProvider) || sourceProvider is not YamlMappingNode target
                || !TryGetInstalledPayload(installed, name, out YamlSequenceNode? items))
            {
                throw MissingSource();
            }

            TunProxyProviderSnapshot.UseInlinePayload(target, items!);
            bytes = checked(bytes + entry.SourceBytes);
            next.Add(name, entry);
        }
        return bytes;
    }

    private static StableRuntimeDiagnosticException MissingSource() =>
        new(RuntimeFailureDiagnostics.ProviderUpdateFailed, "The committed provider snapshot is unavailable.");
}

/// <summary>Missing or zero intervals have the core's one-shot behavior.</summary>
internal readonly record struct TunProviderTiming(
    int SourceBytes,
    DateTimeOffset? NextUpdate,
    int IntervalSeconds = 0,
    int ConsecutiveFailures = 0)
{
    internal static TunProviderTiming From(YamlMappingNode provider, int bytes, DateTimeOffset fetchedAt)
    {
        DateTimeOffset? next = null;
        int intervalSeconds = 0;
        if (provider.Children.TryGetValue("interval", out var interval) && interval is YamlScalarNode value
            && int.TryParse(value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds > 0)
        {
            intervalSeconds = seconds;
            next = fetchedAt.AddSeconds(seconds);
        }
        return new(bytes, next, intervalSeconds, ConsecutiveFailures: 0);
    }
}
