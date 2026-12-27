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
    internal string ProfileId { get; } = profileId;
    internal string ConfigurationIdentity { get; } = configurationIdentity;
    internal string SourceHash { get; } = sourceHash;
    internal IReadOnlyDictionary<string, TunProviderTiming> Entries { get; } = entries;

    internal TunProviderRefresh? GetDue(DateTimeOffset now)
    {
        foreach (var (name, entry) in Entries)
        {
            if (entry.NextUpdate is { } due && due <= now)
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
        if (deferred.TryGetValue(name, out var timing) && timing.NextUpdate < retryAt)
        {
            deferred[name] = timing with { NextUpdate = retryAt };
        }
        return new(ProfileId, ConfigurationIdentity, SourceHash, deferred);
    }

    // Called under the configuration gate after the selected generation, source hash and
    // installed YAML have all been verified. A missing payload never causes an early fetch.
    internal int ReuseUnselected(YamlMappingNode profile, YamlMappingNode installed, TunProviderRefresh request,
        Dictionary<string, TunProviderTiming> next)
    {
        if (!installed.Children.TryGetValue("proxy-providers", out var previous) || previous is not YamlMappingNode snapshots
            || !profile.Children.TryGetValue("proxy-providers", out var source) || source is not YamlMappingNode providers)
        {
            throw MissingSource();
        }
        int bytes = 0;
        foreach (var (name, entry) in Entries)
        {
            bool fetch = request.ScheduledFrom is null
                ? name == request.ProviderName
                : entry.NextUpdate is { } due && due <= request.ScheduledAt;
            if (fetch) { continue; }
            if (!providers.Children.TryGetValue(name, out var sourceProvider) || sourceProvider is not YamlMappingNode target
                || !snapshots.Children.TryGetValue(name, out var candidate) || candidate is not YamlMappingNode snapshot
                || !snapshot.Children.TryGetValue("type", out var type) || type is not YamlScalarNode { Value: "inline" }
                || !snapshot.Children.TryGetValue("payload", out var payload) || payload is not YamlSequenceNode { Children.Count: > 0 } items)
            {
                throw MissingSource();
            }

            TunProxyProviderSnapshot.UseInlinePayload(target, items);
            bytes = checked(bytes + entry.SourceBytes);
            next.Add(name, entry);
        }
        return bytes;
    }

    private static StableRuntimeDiagnosticException MissingSource() =>
        new(RuntimeFailureDiagnostics.ProviderUpdateFailed, "The committed provider snapshot is unavailable.");
}

/// <summary>Missing or zero intervals have the core's one-shot behavior.</summary>
internal readonly record struct TunProviderTiming(int SourceBytes, DateTimeOffset? NextUpdate)
{
    internal static TunProviderTiming From(YamlMappingNode provider, int bytes, DateTimeOffset fetchedAt)
    {
        DateTimeOffset? next = null;
        if (provider.Children.TryGetValue("interval", out var interval) && interval is YamlScalarNode value
            && int.TryParse(value.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) && seconds > 0)
        {
            next = fetchedAt.AddSeconds(seconds);
        }
        return new(bytes, next);
    }
}
