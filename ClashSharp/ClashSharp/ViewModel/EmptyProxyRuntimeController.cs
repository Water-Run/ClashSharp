using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;

namespace ClashSharp.ViewModel;

/// <summary>Fallback runtime controller used by legacy constructors.</summary>
internal sealed class EmptyProxyRuntimeController : IProxyRuntimeController
{
    public static EmptyProxyRuntimeController Instance { get; } = new();

    private EmptyProxyRuntimeController()
    {
    }

    public Task<bool> IsRuntimeActiveAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(false);
    }

    public Task<(IReadOnlyList<MihomoProxyGroup> Groups, IReadOnlyList<MihomoProviderResource> Providers)>
        GetProxyRuntimeAsync(CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<MihomoProxyGroup>, IReadOnlyList<MihomoProviderResource>)>(([], []));

    public Task ClearFixedProxyAsync(string groupName, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SelectProxyAsync(string groupName, string proxyName, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }

    public Task UpdateProviderAsync(MihomoProviderResource provider, CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
