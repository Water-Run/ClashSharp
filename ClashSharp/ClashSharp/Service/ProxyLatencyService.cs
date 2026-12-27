using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Persists measured proxy node health.</summary>
internal interface IProxyLatencyStorage
{
    /// <summary>Commits a completed batch to the profile that was measured.</summary>
    void StoreNodeHealth(string profileId, IReadOnlyList<ProxyNode> nodes, CancellationToken cancellationToken);
}

/// <summary>Measures one TCP endpoint latency.</summary>
internal interface IProxyLatencyProbe
{
    /// <summary>Measures a TCP endpoint latency in milliseconds.</summary>
    Task<int?> ProbeAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>Probes actual routes when a controller is active and unique TCP endpoints when it is idle.</summary>
/// <remarks>
/// Invariants: Probes never mutate proxy configuration or Windows proxy settings.
/// Thread safety: Completed batches are published atomically for concurrent readers.
/// Side effects: Opens short-lived TCP connections and writes node health rows to SQLite.
/// </remarks>
public sealed partial class ProxyLatencyService
{
    /// <summary>Per-node TCP connect timeout.</summary>
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(3);

    private readonly IProxyLatencyStorage _storage;

    private readonly IProxyLatencyProbe _probe;
    private readonly MihomoControllerClient? _controller;
    private readonly Func<string> _getProfileId;
    private readonly Func<RuntimeConfigurationIntegrityObservation>? _observeRuntime;

    private IReadOnlyDictionary<MeasurementKey, ProxyNode> _latestMeasurements = new Dictionary<MeasurementKey, ProxyNode>();

    private readonly record struct MeasurementKey(string Scope, string? Provider, DateTimeOffset? ProviderUpdatedAt,
        string Name, string Protocol, string Host, int? Port)
    {
        internal static MeasurementKey For(string profile, ProxyNode node) =>
            new(node.ConfigurationIdentity ?? profile, node.ProviderName, node.ProviderUpdatedAt, node.Name, node.Protocol, node.ServerHost, node.ServerPort);
    }

    /// <summary>Applies the last completed batch only when the node name and endpoint still match.</summary>
    public ProxyNode ApplyLastMeasurement(ProxyNode node)
    {
        return Volatile.Read(ref _latestMeasurements).TryGetValue(
            MeasurementKey.For(_getProfileId(), node), out ProxyNode measured)
            ? node with { LatencyMilliseconds = measured.LatencyMilliseconds, WasLatencyTested = true, IsRouteLatency = measured.IsRouteLatency }
            : node;
    }

    /// <summary>Initializes the latency service.</summary>
    internal ProxyLatencyService(IProxyLatencyStorage storage, IProxyLatencyProbe probe,
        MihomoControllerClient? controller = null, Func<string>? getProfileId = null,
        Func<RuntimeConfigurationIntegrityObservation>? observeRuntime = null)
    {
        _storage = storage ?? throw new ArgumentNullException(nameof(storage));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _controller = controller;
        _getProfileId = getProfileId ?? (static () => string.Empty);
        _observeRuntime = observeRuntime;
    }

    /// <summary>Tests all provided nodes and records health rows for each node.</summary>
    /// <param name="nodes">Nodes to test. Must not be null.</param>
    /// <param name="cancellationToken">Cancels remaining latency tests.</param>
    /// <returns>Node rows with updated latency values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="nodes"/> is null.</exception>
    public Task<IReadOnlyList<ProxyNode>> TestNodesAsync(IReadOnlyList<ProxyNode> nodes, CancellationToken cancellationToken) =>
        TestNodesAsync(nodes, null, cancellationToken);

    internal async Task<IReadOnlyList<ProxyNode>> TestNodesAsync(IReadOnlyList<ProxyNode> nodes,
        ProxyLatencyProgress? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        cancellationToken.ThrowIfCancellationRequested();
        // Read the manifest and configuration off the UI thread, twice per batch and never per row.
        RuntimeConfigurationIntegrityObservation? baseline = _observeRuntime is null ? null
            : await Task.Run(_observeRuntime, cancellationToken).ConfigureAwait(false);
        if (baseline is { } observed)
        {
            string identity = observed.StatisticsIdentity;
            if (!observed.IsKnown || nodes.Any(node => node.ConfigurationIdentity != identity
                && (node.ConfigurationIdentity is not null || !node.Protocol.Equals("DIRECT", StringComparison.OrdinalIgnoreCase))))
            {
                throw new InvalidOperationException("The visible nodes do not belong to the applied configuration.");
            }
        }
        string profile = baseline is null ? _getProfileId() : baseline.Value.AppliedPlan?.ProfileId ?? ProfileCatalogIds.BuiltInDirect;
        (bool route, bool viaService) = _controller is null
            ? (false, false)
            : await _controller.GetProbeRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route && nodes.Any(node => node.Protocol.StartsWith("PROVIDER/", StringComparison.Ordinal)))
        {
            // The dashboard may start with just the catalog. Do not probe a provider's
            // subscription endpoint or count it as a measured node if the core has members.
            try
            {
                var providers = await _controller!.GetProxyProvidersAsync(cancellationToken).ConfigureAwait(false);
                nodes = ProxyNode.ExpandProviderMembers(nodes, providers);
            }
            catch (Exception failure) when (IsProbeFailure(failure, cancellationToken))
            {
                // A failed provider read leaves those entries unavailable. Other nodes still run.
            }
        }

        ProxyNode[] results = [.. nodes];
        progress?.Begin(results.Length);
        // For a LAN gateway each username can select a different upstream. Only a TCP
        // reachability check can share a result across distinct names on the same endpoint.
        var batches = Enumerable.Range(0, results.Length).GroupBy(i =>
        {
            ProxyNode node = results[i];
            return (Name: route || node.ServerPort is null ? node.Name : string.Empty, Provider: route ? node.ProviderName : null, node.ServerHost, node.ServerPort,
                Placeholder: node.Protocol.StartsWith("PROVIDER/", StringComparison.Ordinal),
                Direct: string.Equals(node.Protocol, "DIRECT", StringComparison.OrdinalIgnoreCase));
        });
        ParallelOptions options = new() { MaxDegreeOfParallelism = viaService ? 1 : 6, CancellationToken = cancellationToken };
        await Parallel.ForEachAsync(batches, options, async (batch, token) =>
        {
            ProxyNode first = results[batch.First()];
            bool viaNode = route && !batch.Key.Direct && !batch.Key.Placeholder;
            int? latency = batch.Key.Placeholder ? null : viaNode
                ? await TestRouteAsync(first, token).ConfigureAwait(false)
                : await TestNodeAsync(first, token).ConfigureAwait(false);
            foreach (int index in batch)
            {
                results[index] = results[index] with
                {
                    LatencyMilliseconds = latency,
                    WasLatencyTested = true,
                    IsRouteLatency = viaNode,
                };
            }
            progress?.CompleteRows(batch.Count());
        }).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        Dictionary<MeasurementKey, ProxyNode> measurements = new();
        foreach (ProxyNode node in results)
        {
            cancellationToken.ThrowIfCancellationRequested();
            measurements[MeasurementKey.For(profile, node)] = node;
        }

        if (_observeRuntime is not null ? baseline != _observeRuntime() : profile != _getProfileId())
        {
            throw new InvalidOperationException("Profile changed during measurement.");
        }
        _storage.StoreNodeHealth(profile, results, cancellationToken);
        Volatile.Write(ref _latestMeasurements, measurements);
        return results;
    }

    private async Task<int?> TestRouteAsync(ProxyNode node, CancellationToken token)
    {
        try { return await _controller!.ProbeDelayAsync(node.Name, node.ProviderName, token).ConfigureAwait(false); }
        catch (Exception failure) when (IsProbeFailure(failure, token))
        {
            return null;
        }
    }

    private static bool IsProbeFailure(Exception failure, CancellationToken token) =>
        !token.IsCancellationRequested && !ExceptionGraphClassifier.IsProcessFatal(failure)
        && failure is HttpRequestException or TimeoutException or IOException or InvalidDataException
            or InvalidOperationException or JsonException or OperationCanceledException or ArgumentException;

    /// <summary>Tests one proxy node TCP endpoint.</summary>
    /// <param name="node">Node to test.</param>
    /// <param name="cancellationToken">Cancels the latency test.</param>
    /// <returns>Measured latency in milliseconds; null when no endpoint is available or the probe fails.</returns>
    private Task<int?> TestNodeAsync(ProxyNode node, CancellationToken cancellationToken)
    {
        if (StringComparer.OrdinalIgnoreCase.Equals(node.Protocol, "DIRECT"))
        {
            return Task.FromResult<int?>(0);
        }

        if (string.IsNullOrWhiteSpace(node.ServerHost) || node.ServerPort is null)
        {
            return Task.FromResult<int?>(null);
        }

        return _probe.ProbeAsync(node.ServerHost, node.ServerPort.Value, ProbeTimeout, cancellationToken);
    }
}
