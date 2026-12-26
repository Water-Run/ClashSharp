using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Proxy latency contract required by <see cref="ProxiesViewModel"/>.</summary>
internal interface IProxyLatencyTester
{
    ProxyNode ApplyLastMeasurement(ProxyNode node) => node;

    Task<IReadOnlyList<ProxyNode>> TestNodesAsync(
        IReadOnlyList<ProxyNode> nodes,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ProxyNode>> TestNodesAsync(
        IReadOnlyList<ProxyNode> nodes, ProxyLatencyProgress? progress, CancellationToken cancellationToken) =>
        TestNodesAsync(nodes, cancellationToken);
}
