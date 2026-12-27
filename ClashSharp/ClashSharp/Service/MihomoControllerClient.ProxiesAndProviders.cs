using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Service;

public sealed partial class MihomoControllerClient
{
    // The dashboard and node page can start separate batches. Queue before the IPC
    // client's deadline begins, even if ownership changes while the batch is in flight.
    private static readonly SemaphoreSlim ServiceDelayGate = new(1, 1);

    /// <summary>Tests a node, never a group. The group's delay endpoint can clear manually pinned selections.</summary>
    internal async Task<int?> ProbeDelayAsync(string name, string? provider, CancellationToken cancellationToken)
    {
        string path = MihomoServiceIpcProtocol.ProxyDelayPath(name, provider);
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            await ServiceDelayGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                MihomoServiceIpcResponse response = await _serviceBroker!
                    .ProbeDelayAsync(route.ServiceBinding, name, provider, cancellationToken).ConfigureAwait(false);
                return RequireSuccessful(response).ProxyDelayMilliseconds;
            }
            finally { ServiceDelayGate.Release(); }
        }
        using JsonDocument document = await GetJsonAsync(path, cancellationToken).ConfigureAwait(false);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("delay", out JsonElement delay)
            && delay.ValueKind == JsonValueKind.Number && delay.TryGetInt32(out int ms) && ms is > 0 and <= 65535
            ? ms : null;
    }

    /// <summary>Reads selectable runtime proxy groups from mihomo.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>Selectable proxy groups.</returns>
    /// <exception cref="HttpRequestException">The mihomo API request fails.</exception>
    /// <exception cref="JsonException">The mihomo API returns invalid JSON.</exception>
    public async Task<IReadOnlyList<MihomoProxyGroup>> GetProxyGroupsAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcProxyRuntimeSnapshot snapshot = await GetServiceProxyRuntimeAsync(
                route.ServiceBinding,
                cancellationToken).ConfigureAwait(false);
            return MapProxyGroups(snapshot.Groups);
        }
        return await GetDirectProxyGroupsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Shares the TUN snapshot. Direct mode reads provider metadata only for a measured provider member.</summary>
    internal async Task<TrayProxyData> GetTrayProxyDataAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            var snapshot = await GetServiceProxyRuntimeAsync(route.ServiceBinding, cancellationToken).ConfigureAwait(false);
            return new TrayProxyData(MapProxyGroups(snapshot.Groups),
                _ => Task.FromResult(MapProviders(snapshot.Providers, MihomoServiceIpcProviderKind.Proxy)));
        }

        return new TrayProxyData(await GetDirectProxyGroupsAsync(cancellationToken).ConfigureAwait(false), GetProxyProvidersAsync);
    }

    /// <summary>Projects both halves of a single service reply, avoiding mixed generations and a second full IPC frame.</summary>
    internal async Task<(IReadOnlyList<MihomoProxyGroup> Groups, IReadOnlyList<MihomoProviderResource> Providers)>
        GetProxyRuntimeAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            var snapshot = await GetServiceProxyRuntimeAsync(route.ServiceBinding, cancellationToken).ConfigureAwait(false);
            return (MapProxyGroups(snapshot.Groups), MapProviders(snapshot.Providers, kind: null));
        }

        var groups = await GetDirectProxyGroupsAsync(cancellationToken).ConfigureAwait(false);
        var providers = await GetDirectProviderResourcesAsync(cancellationToken).ConfigureAwait(false);
        return (groups, providers);
    }

    private async Task<IReadOnlyList<MihomoProxyGroup>> GetDirectProxyGroupsAsync(CancellationToken cancellationToken)
    {
        using JsonDocument document = await GetJsonAsync("proxies", cancellationToken).ConfigureAwait(false);
        if (!document.RootElement.TryGetProperty("proxies", out JsonElement proxiesElement)
            || proxiesElement.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        List<MihomoProxyGroup> groups = [];
        foreach (JsonProperty proxyProperty in proxiesElement.EnumerateObject())
        {
            JsonElement proxyElement = proxyProperty.Value;
            if (proxyElement.ValueKind != JsonValueKind.Object
                || !proxyElement.TryGetProperty("all", out JsonElement candidatesElement)
                || candidatesElement.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            List<string> candidates = [];
            foreach (JsonElement candidateElement in candidatesElement.EnumerateArray())
            {
                if (candidateElement.ValueKind == JsonValueKind.String
                    && candidateElement.GetString() is { Length: > 0 } candidate)
                {
                    candidates.Add(candidate);
                }
            }

            if (candidates.Count == 0)
            {
                continue;
            }

            string name = FirstNonEmpty(GetString(proxyElement, "name"), proxyProperty.Name);
            string type = GetString(proxyElement, "type");
            groups.Add(new MihomoProxyGroup(name, type, FirstNonEmpty(GetString(proxyElement, "now"), candidates[0]), candidates)
            {
                FixedSelection = type is "URLTest" or "Fallback" && proxyElement.TryGetProperty("fixed", out var pin)
                    && pin.ValueKind == JsonValueKind.String ? pin.GetString() : null,
            });
        }

        return groups;
    }

    /// <summary>Selects one proxy inside a runtime proxy group.</summary>
    /// <param name="groupName">Proxy group name. Must not be null or empty.</param>
    /// <param name="proxyName">Proxy name. Must not be null or empty.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes after mihomo acknowledges the request.</returns>
    /// <exception cref="ArgumentException">A required name is empty.</exception>
    /// <exception cref="HttpRequestException">The mihomo API request fails.</exception>
    public async Task SelectProxyAsync(string groupName, string proxyName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(proxyName))
        {
            throw new ArgumentException("Proxy name must not be empty.", nameof(proxyName));
        }

        await ChangeSelectionAsync(groupName, proxyName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Clears the fixed member of a verified automatic group, leaving health checks and live connections intact.</summary>
    internal Task ClearFixedProxyAsync(string groupName, CancellationToken cancellationToken) =>
        ChangeSelectionAsync(groupName, null, cancellationToken);

    private async Task ChangeSelectionAsync(string groupName, string? proxyName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(groupName) || groupName is "." or "..")
        {
            throw new ArgumentException("Invalid proxy group name.", nameof(groupName));
        }
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcResponse response = await SendServiceCommandAsync(
                route.ServiceBinding,
                MihomoServiceIpcCommand.SelectProxy,
                proxySelection: new MihomoServiceIpcProxySelection
                {
                    GroupName = groupName,
                    ProxyName = proxyName ?? string.Empty,
                    ClearFixed = proxyName is null,
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);
            _ = RequireSuccessful(response);
            return;
        }

        string path = $"proxies/{Uri.EscapeDataString(groupName)}";
        if (proxyName is null)
        {
            await SendWithoutBodyAsync(HttpMethod.Delete, path, cancellationToken).ConfigureAwait(false);
            return;
        }
        using HttpRequestMessage request = CreateRequest(HttpMethod.Put, path);
        request.Content = JsonContent.Create(new Dictionary<string, string> { ["name"] = proxyName });
        using HttpResponseMessage httpResponse = await _httpClient
            .SendAsync(request, cancellationToken)
            .ConfigureAwait(false);
        httpResponse.EnsureSuccessStatusCode();
    }

    /// <summary>Reads proxy-provider resources from mihomo.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>Proxy provider resources.</returns>
    public async Task<IReadOnlyList<MihomoProviderResource>> GetProxyProvidersAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcProxyRuntimeSnapshot snapshot = await GetServiceProxyRuntimeAsync(
                route.ServiceBinding,
                cancellationToken).ConfigureAwait(false);
            return MapProviders(snapshot.Providers, MihomoServiceIpcProviderKind.Proxy);
        }

        using JsonDocument document = await GetJsonAsync("providers/proxies", cancellationToken).ConfigureAwait(false);
        return ParseProviders(document.RootElement, MihomoProviderKind.Proxy);
    }

    /// <summary>Reads rule-provider resources from mihomo.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>Rule provider resources.</returns>
    public async Task<IReadOnlyList<MihomoProviderResource>> GetRuleProvidersAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcProxyRuntimeSnapshot snapshot = await GetServiceProxyRuntimeAsync(
                route.ServiceBinding,
                cancellationToken).ConfigureAwait(false);
            return MapProviders(snapshot.Providers, MihomoServiceIpcProviderKind.Rule);
        }

        using JsonDocument document = await GetJsonAsync("providers/rules", cancellationToken).ConfigureAwait(false);
        return ParseProviders(document.RootElement, MihomoProviderKind.Rule);
    }

    /// <summary>Reads both proxy-provider and rule-provider resources.</summary>
    /// <param name="cancellationToken">Cancels the requests.</param>
    /// <returns>Combined provider resources.</returns>
    public async Task<IReadOnlyList<MihomoProviderResource>> GetProviderResourcesAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcProxyRuntimeSnapshot snapshot = await GetServiceProxyRuntimeAsync(
                route.ServiceBinding,
                cancellationToken).ConfigureAwait(false);
            return MapProviders(snapshot.Providers, kind: null);
        }

        return await GetDirectProviderResourcesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<MihomoProviderResource>> GetDirectProviderResourcesAsync(
        CancellationToken cancellationToken)
    {
        using JsonDocument proxyDocument = await GetJsonAsync(
            "providers/proxies",
            cancellationToken).ConfigureAwait(false);
        using JsonDocument ruleDocument = await GetJsonAsync(
            "providers/rules",
            cancellationToken).ConfigureAwait(false);
        IReadOnlyList<MihomoProviderResource> proxyProviders = ParseProviders(
            proxyDocument.RootElement,
            MihomoProviderKind.Proxy);
        IReadOnlyList<MihomoProviderResource> ruleProviders = ParseProviders(
            ruleDocument.RootElement,
            MihomoProviderKind.Rule);

        List<MihomoProviderResource> resources = new(proxyProviders.Count + ruleProviders.Count);
        resources.AddRange(proxyProviders);
        resources.AddRange(ruleProviders);
        return resources;
    }

    /// <summary>Updates one provider resource through the correct mihomo namespace.</summary>
    /// <param name="provider">Provider to update.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes after mihomo acknowledges the request.</returns>
    /// <exception cref="ArgumentException">Provider name is empty.</exception>
    public async Task UpdateProviderAsync(MihomoProviderResource provider, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(provider.Name))
        {
            throw new ArgumentException("Provider name must not be empty.", nameof(provider));
        }

        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcResponse response = await (_serviceBroker
                    ?? throw new InvalidOperationException("controller.service_broker_unavailable"))
                .UpdateProviderAsync(
                    route.ServiceBinding,
                    new MihomoServiceIpcProviderUpdate
                    {
                        Kind = provider.Kind == MihomoProviderKind.Proxy
                            ? MihomoServiceIpcProviderKind.Proxy
                            : MihomoServiceIpcProviderKind.Rule,
                        Name = provider.Name,
                    },
                    cancellationToken)
                .ConfigureAwait(false);
            _ = RequireSuccessful(response);
            return;
        }

        string namespacePath = provider.Kind == MihomoProviderKind.Proxy ? "providers/proxies" : "providers/rules";
        await SendWithoutBodyAsync(
            HttpMethod.Put,
            $"{namespacePath}/{Uri.EscapeDataString(provider.Name)}",
            cancellationToken).ConfigureAwait(false);
    }
}
