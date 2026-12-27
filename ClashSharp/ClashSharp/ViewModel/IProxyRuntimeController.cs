using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Runtime proxy controller contract required by <see cref="ProxiesViewModel"/>.</summary>
internal interface IProxyRuntimeController
{
    /// <summary>Returns false only when both runtime owners are confirmed inactive.</summary>
    Task<bool> IsRuntimeActiveAsync(CancellationToken cancellationToken);

    Task<(IReadOnlyList<MihomoProxyGroup> Groups, IReadOnlyList<MihomoProviderResource> Providers)>
        GetProxyRuntimeAsync(CancellationToken cancellationToken);

    Task SelectProxyAsync(
        string groupName,
        string proxyName,
        CancellationToken cancellationToken);

    Task ClearFixedProxyAsync(string groupName, CancellationToken cancellationToken);

    Task UpdateProviderAsync(
        MihomoProviderResource provider,
        CancellationToken cancellationToken);
}
