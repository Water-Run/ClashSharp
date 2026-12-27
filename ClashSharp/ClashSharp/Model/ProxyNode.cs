using System;
using System.Collections.Generic;
using System.Linq;

namespace ClashSharp.Model;

/// <summary>Represents one proxy node prepared for the proxy node list.</summary>
/// <param name="Name">Node display name; never null.</param>
/// <param name="Protocol">Proxy protocol display text; never null.</param>
/// <param name="Region">Resolved region display metadata.</param>
/// <param name="LatencyMilliseconds">Measured latency in milliseconds; null when not tested.</param>
/// <param name="ServerHost">Proxy server host used for latency probing; empty when unavailable.</param>
/// <param name="ServerPort">Proxy server port used for latency probing; null when unavailable.</param>
/// <param name="WasLatencyTested">Whether this endpoint has a completed measurement in this application session.</param>
/// <remarks>
/// Invariants: String values are never null.
/// Thread safety: Immutable value type and inherently thread-safe after construction.
/// Side effects: None.
/// </remarks>
public readonly record struct ProxyNode(
    string Name,
    string Protocol,
    RegionMetadata Region,
    int? LatencyMilliseconds,
    string ServerHost = "",
    int? ServerPort = null,
    bool WasLatencyTested = false)
{
    /// <summary>Whether the measurement used the node to request an HTTPS target through Mihomo.</summary>
    public bool IsRouteLatency { get; init; }

    /// <summary>Returns the controller provider identity for a provider-scoped node.</summary>
    public string? ProviderName { get; init; }

    // A later profile or provider may reuse all displayed names and endpoint metadata.
    internal string? ConfigurationIdentity { get; init; }
    internal DateTimeOffset? ProviderUpdatedAt { get; init; }

    /// <summary>Resolves a catalog provider into the same provider-scoped node identities on every page.</summary>
    internal static IReadOnlyList<ProxyNode> ExpandProviderMembers(
        IReadOnlyList<ProxyNode> nodes, IReadOnlyList<MihomoProviderResource> providers)
    {
        List<ProxyNode> expanded = [];
        foreach (ProxyNode node in nodes)
        {
            if (node.Protocol.StartsWith("PROVIDER/", StringComparison.Ordinal)
                && providers.FirstOrDefault(p => p.Kind == MihomoProviderKind.Proxy && p.Name == node.Name)
                    is { Members: { Count: > 0 } members } provider)
            {
                foreach (var member in members)
                {
                    expanded.Add(new ProxyNode(member.Name, member.Type.ToUpperInvariant(), node.Region, null)
                    {
                        ProviderName = node.Name,
                        ProviderUpdatedAt = provider.UpdatedAt,
                        ConfigurationIdentity = node.ConfigurationIdentity,
                    });
                }
            }
            else { expanded.Add(node); }
        }
        return expanded;
    }
}
