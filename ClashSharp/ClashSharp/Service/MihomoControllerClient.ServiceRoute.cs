using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Service;

public sealed partial class MihomoControllerClient
{
    /// <summary>Reports a confirmed active owner or confirmed idle state without contacting a controller.</summary>
    /// <remarks>Unknown ownership, failed service observation and conflicting owners remain failures.</remarks>
    internal async Task<bool> IsRuntimeActiveAsync(CancellationToken cancellationToken) =>
        (await GetProbeRouteAsync(cancellationToken).ConfigureAwait(false)).Active;

    /// <summary>Observes ownership once so the batch can respect the service's single command pipe.</summary>
    internal async Task<(bool Active, bool ViaService)> GetProbeRouteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ControllerRoute route = await ResolveRouteAsync(cancellationToken, allowInactive: true).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return (!route.IsInactive, route.ServiceBinding is not null);
    }

    /// <summary>Resolves exactly one controller owner and fails closed on ambiguity.</summary>
    private async Task<ControllerRoute> ResolveRouteAsync(CancellationToken cancellationToken, bool allowInactive = false)
    {
        if (_serviceBroker is null || _isAppCoreRunning is null)
        {
            // Explicit public constructors are direct-controller test/integration seams.
            return ControllerRoute.Direct;
        }

        bool appOwnedBeforeObservation = _isAppCoreRunning();
        MihomoServiceStatus serviceStatus = _serviceBroker.GetLatestStatus();
        // SCM queries publish the host state before the authenticated IPC observation completes.
        // A running host alone cannot establish either controller ownership or confirmed idleness.
        if (!serviceStatus.IsKnown
            || (serviceStatus.IsScmRunning
                && serviceStatus.ProtocolVersion is null
                && serviceStatus.IpcFailureCode is null))
        {
            serviceStatus = await _serviceBroker
                .GetStatusAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        bool appOwnedAfterObservation = _isAppCoreRunning();
        if (appOwnedBeforeObservation != appOwnedAfterObservation)
        {
            throw new InvalidOperationException("controller.owner_changed_during_observation");
        }

        bool serviceOwned = serviceStatus.IsKnown
            && serviceStatus.IsScmRunning
            && serviceStatus.HasRunningChild
            && serviceStatus.ProtocolVersion == MihomoServiceIpcProtocol.CurrentVersion
            && serviceStatus.ChildState == MihomoServiceChildState.Running
            && serviceStatus.ServiceSessionId is { } serviceSessionId
            && serviceSessionId != Guid.Empty
            && serviceStatus.ActiveGeneration is >= 1
            && serviceStatus.ActiveDataGenerationId != Guid.Empty
            && MihomoServiceIpcProtocol.IsCanonicalSha256(
                serviceStatus.ActiveConfigurationHash);

        if (appOwnedAfterObservation)
        {
            if (!serviceStatus.HasReleasedChildOwnership || serviceOwned)
            {
                throw new InvalidOperationException("controller.owner_ambiguous");
            }

            return ControllerRoute.Direct;
        }

        if (!serviceOwned)
        {
            if (allowInactive && serviceStatus.HasReleasedChildOwnership)
            {
                return new ControllerRoute(null) { IsInactive = true };
            }
            throw new InvalidOperationException("controller.owner_unavailable");
        }

        return new ControllerRoute(new MihomoServiceIpcControllerBinding
        {
            ServiceSessionId = serviceStatus.ServiceSessionId!.Value,
            Generation = serviceStatus.ActiveGeneration!.Value,
            DataGenerationId = serviceStatus.ActiveDataGenerationId,
            ConfigurationHash = serviceStatus.ActiveConfigurationHash!,
        });
    }

    /// <summary>Sends one typed capability; no arbitrary HTTP shape crosses this boundary.</summary>
    private Task<MihomoServiceIpcResponse> SendServiceCommandAsync(
        MihomoServiceIpcControllerBinding expectedRuntime,
        MihomoServiceIpcCommand command,
        string? connectionId = null,
        MihomoServiceIpcProxySelection? proxySelection = null,
        MihomoServiceIpcRuntimeLogQuery? runtimeLogQuery = null,
        CancellationToken cancellationToken = default)
    {
        return (_serviceBroker
                ?? throw new InvalidOperationException("controller.service_broker_unavailable"))
            .SendAsync(
                command,
                expectedRuntime,
                connectionId,
                proxySelection,
                runtimeLogQuery,
                cancellationToken);
    }

    private static MihomoServiceIpcResponse RequireSuccessful(MihomoServiceIpcResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        string? validationError = response.Validate();
        if (validationError is not null)
        {
            throw new InvalidDataException(
                $"The service controller broker returned invalid data ({validationError}).");
        }

        if (!response.Succeeded)
        {
            throw new InvalidOperationException(
                response.ErrorCode ?? "service.controller.command_failed");
        }

        return response;
    }

    private async Task<MihomoServiceIpcProxyRuntimeSnapshot> GetServiceProxyRuntimeAsync(
        MihomoServiceIpcControllerBinding expectedRuntime,
        CancellationToken cancellationToken)
    {
        MihomoServiceIpcResponse response = await SendServiceCommandAsync(
            expectedRuntime,
            MihomoServiceIpcCommand.GetProxyRuntimeSnapshot,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return RequireSuccessful(response).ProxyRuntimeSnapshot!;
    }

    private static IReadOnlyList<ActiveConnection> MapConnections(
        MihomoServiceIpcConnectionSnapshot snapshot, bool requireComplete = true)
    {
        if (requireComplete && !snapshot.ConnectionsComplete)
        {
            throw new IncompleteConnectionSnapshotException(snapshot.TotalConnectionCount!.Value);
        }
        List<ActiveConnection> connections = new(snapshot.Connections.Count);
        foreach (MihomoServiceIpcConnection connection in snapshot.Connections)
        {
            connections.Add(new ActiveConnection(
                connection.Id,
                connection.ProcessName,
                connection.Host,
                connection.RuleName,
                connection.RulePayload,
                connection.ProxyName,
                connection.UploadBytes,
                connection.DownloadBytes,
                connection.StartedAt));
        }

        return connections;
    }

    private static IReadOnlyList<MihomoProxyGroup> MapProxyGroups(
        IReadOnlyList<MihomoServiceIpcProxyGroup> groups)
    {
        List<MihomoProxyGroup> result = new(groups.Count);
        foreach (MihomoServiceIpcProxyGroup group in groups)
        {
            result.Add(new MihomoProxyGroup(
                group.Name,
                group.Type,
                group.CurrentSelection,
                group.Candidates)
            { FixedSelection = group.FixedSelection });
        }

        return result;
    }

    private static IReadOnlyList<MihomoProviderResource> MapProviders(
        IReadOnlyList<MihomoServiceIpcProvider> providers,
        MihomoServiceIpcProviderKind? kind)
    {
        List<MihomoProviderResource> result = [];
        foreach (MihomoServiceIpcProvider provider in providers)
        {
            if (kind is not null && provider.Kind != kind)
            {
                continue;
            }

            result.Add(new MihomoProviderResource(
                provider.Name,
                provider.Kind == MihomoServiceIpcProviderKind.Proxy
                    ? MihomoProviderKind.Proxy
                    : MihomoProviderKind.Rule,
                provider.VehicleType,
                provider.Behavior,
                provider.ItemCount,
                provider.UpdatedAt)
            { Members = provider.Members });
        }

        return result;
    }

    private static MihomoServiceIpcRoutingMode MapRoutingMode(ClashSharpMode mode)
    {
        return mode switch
        {
            ClashSharpMode.Disabled or ClashSharpMode.Standby =>
                MihomoServiceIpcRoutingMode.Direct,
            ClashSharpMode.RuleTakeover => MihomoServiceIpcRoutingMode.Rule,
            ClashSharpMode.FullTakeover => MihomoServiceIpcRoutingMode.Global,
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }

    private static string MapLogLevel(MihomoServiceIpcRuntimeLogLevel level)
    {
        return level switch
        {
            MihomoServiceIpcRuntimeLogLevel.Debug => "Debug",
            MihomoServiceIpcRuntimeLogLevel.Warning => "Warning",
            MihomoServiceIpcRuntimeLogLevel.Error => "Error",
            _ => "Info",
        };
    }

    private readonly record struct ControllerRoute(
        MihomoServiceIpcControllerBinding? ServiceBinding)
    {
        internal static ControllerRoute Direct => new(null);
        internal bool IsInactive { get; init; }
    }
}
