using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.Service;

public sealed partial class ProxyLatencyService
{
    /// <summary>Shared singleton instance created once at type initialization.</summary>
    /// <value>A non-null <see cref="ProxyLatencyService"/> instance.</value>
    public static ProxyLatencyService Instance { get; } = ProxyLatencyServiceFactory.CreateDefault();
}

/// <summary>Creates proxy latency services with production dependencies.</summary>
internal static class ProxyLatencyServiceFactory
{
    /// <summary>Creates the default proxy latency service used by the proxy page.</summary>
    public static ProxyLatencyService CreateDefault()
    {
        return new ProxyLatencyService(
            new ProxyLatencyStorageAdapter(RuntimeDataServices.Logs),
            new TcpProxyLatencyProbe(), MihomoControllerClient.Instance,
            observeRuntime: RuntimeDataServices.Configuration.ObserveRuntimeConfigurationIntegrity);
    }
}

internal sealed class ProxyLatencyStorageAdapter(ILogStorage logStorage) : IProxyLatencyStorage
{
    public void StoreNodeHealth(string profileId, IReadOnlyList<ProxyNode> nodes, CancellationToken cancellationToken) =>
        logStorage.StoreNodeHealth(profileId, nodes, cancellationToken);
}

internal sealed class TcpProxyLatencyProbe : IProxyLatencyProbe
{
    public async Task<int?> ProbeAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using TcpClient client = new();
        using CancellationTokenSource timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        Stopwatch stopwatch = Stopwatch.StartNew();
        try
        {
            await client.ConnectAsync(host, port, timeoutSource.Token).ConfigureAwait(false);
            stopwatch.Stop();
            return (int)Math.Min(stopwatch.ElapsedMilliseconds, int.MaxValue);
        }
        catch (Exception exception) when (exception is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }
}
