using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.Model;
using ClashSharp.Service;
using ClashSharp.ViewModel;

namespace ClashSharp.Presentation.Adapters;

/// <summary>Adapts <see cref="MihomoControllerClient"/> to runtime proxy controls.</summary>
internal sealed class ProxyRuntimeControllerAdapter : IProxyRuntimeController
{
    private readonly OperationNotificationRunner _notifications;

    /// <summary>Wrapped controller client.</summary>
    private readonly MihomoControllerClient _controller;

    private readonly IProxySelectionService _selections;
    private readonly IProfileCatalog _profiles;

    /// <summary>Initializes a runtime controller adapter.</summary>
    /// <param name="controller">Controller client. Must not be null.</param>
    /// <param name="selections">Admitted durable proxy selection operations.</param>
    /// <param name="profiles">Admitted refresh of user-owned HTTP sources for TUN.</param>
    /// <param name="notifications">User-policy operation notifications.</param>
    /// <exception cref="ArgumentNullException"><paramref name="controller"/> is null.</exception>
    public ProxyRuntimeControllerAdapter(MihomoControllerClient controller, IProxySelectionService selections,
        IProfileCatalog profiles, IUserOperationNotifications? notifications = null)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _selections = selections ?? throw new ArgumentNullException(nameof(selections));
        _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
        _notifications = new(notifications);
    }

    /// <summary>Checks runtime ownership using the same trusted observation as controller requests.</summary>
    public Task<bool> IsRuntimeActiveAsync(CancellationToken cancellationToken)
    {
        return _controller.IsRuntimeActiveAsync(cancellationToken);
    }

    /// <summary>Reads groups and provider resources from the same controller route.</summary>
    public Task<(IReadOnlyList<MihomoProxyGroup> Groups, IReadOnlyList<MihomoProviderResource> Providers)>
        GetProxyRuntimeAsync(CancellationToken cancellationToken) => _controller.GetProxyRuntimeAsync(cancellationToken);

    public Task ClearFixedProxyAsync(string groupName, CancellationToken cancellationToken) =>
        _notifications.ExecuteAsync(() => _selections.ClearFixedAsync(groupName, cancellationToken),
            "Nav.ProxyNodes", "ProxyNodes.Status.Automatic", "Application.UnexpectedError", cancellationToken);

    /// <summary>Selects one proxy inside a runtime strategy group.</summary>
    /// <param name="groupName">Strategy group name. Must not be null.</param>
    /// <param name="proxyName">Proxy name. Must not be null.</param>
    /// <param name="cancellationToken">Cancels the local API request.</param>
    /// <returns>A task that completes after mihomo applies the selection.</returns>
    public Task SelectProxyAsync(string groupName, string proxyName, CancellationToken cancellationToken)
    {
        return _notifications.ExecuteAsync(() => _selections.SelectAsync(groupName, proxyName, cancellationToken),
            "Nav.ProxyNodes", "ProxyNodes.Status.SelectionApplied", "Application.UnexpectedError", cancellationToken);
    }

    /// <summary>Updates one runtime provider resource.</summary>
    /// <param name="provider">Provider resource to update.</param>
    /// <param name="cancellationToken">Cancels the local API request.</param>
    /// <returns>A task that completes after mihomo updates the provider.</returns>
    public Task UpdateProviderAsync(MihomoProviderResource provider, CancellationToken cancellationToken)
    {
        return _notifications.ExecuteAsync(async () =>
        {
            if (provider.TunSnapshotIdentity is { } identity)
            {
                if (!await _profiles.RefreshTunProvidersAsync(new(provider.Name, identity), cancellationToken).ConfigureAwait(false))
                {
                    throw new StableRuntimeDiagnosticException(RuntimeFailureDiagnostics.ProviderUpdateFailed,
                        "The selected TUN provider belongs to an inactive profile.");
                }
                return;
            }
            await _controller.UpdateProviderAsync(provider, cancellationToken).ConfigureAwait(false);
        }, "Nav.ProxyNodes", "ProxyNodes.Status.ProviderUpdated", "Application.UnexpectedError", cancellationToken);
    }
}
