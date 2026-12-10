using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.Model;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Service;

/// <summary>Wraps the local mihomo external-controller API used by Clash# runtime pages.</summary>
/// <remarks>
/// Invariants: Requests target the configured local external-controller base URI.
/// Thread safety: Stateless aside from the wrapped HTTP client and safe for concurrent requests.
/// Side effects: Performs local HTTP requests against mihomo.
/// </remarks>
public sealed partial class MihomoControllerClient
{
    private const int MaximumStreamMessageBytes = 4 * 1024 * 1024;

    private static readonly TimeSpan ServicePollInterval = TimeSpan.FromSeconds(1);

    /// <summary>Binds every App-owned controller socket to the exact Job root generation.</summary>
    private static readonly MihomoAppControllerTransport SharedAppControllerTransport = new(
        new MihomoCoreAppProcessIdentitySource(MihomoCoreService.Instance),
        WindowsTcpOwnerVerifier.Instance);

    /// <summary>Shared HTTP client for singleton usage.</summary>
    private static readonly HttpClient SharedHttpClient = CreateLocalHttpClient();

    /// <summary>Verified transport used by production WebSocket handshakes.</summary>
    private static readonly HttpMessageInvoker SharedWebSocketInvoker = new(
        CreateLocalHttpMessageHandler());

    /// <summary>Shared singleton instance.</summary>
    /// <value>A non-null controller client.</value>
    public static MihomoControllerClient Instance { get; } = new(
        SharedHttpClient,
        MihomoControllerEndpoint.BaseUri,
        static () => MihomoControllerCredentials.Instance.GetSecret(),
        static () => SharedAppControllerTransport.Capture() is not null,
        new MihomoControllerServiceBroker(MihomoServiceManager.Instance),
        SharedAppControllerTransport,
        SharedWebSocketInvoker);

    /// <summary>Wrapped HTTP client.</summary>
    private readonly HttpClient _httpClient;

    /// <summary>Controller base URI ending with a slash.</summary>
    private readonly Uri _baseUri;

    /// <summary>Returns the bearer secret matching the currently generated runtime configuration.</summary>
    private readonly Func<string> _getControllerSecret;

    /// <summary>Reports whether this App process currently owns the direct controller.</summary>
    private readonly Func<bool>? _isAppCoreRunning;

    /// <summary>Typed broker used only when the Windows service owns mihomo.</summary>
    private readonly IMihomoControllerServiceBroker? _serviceBroker;

    /// <summary>Authenticates the App-owned controller and mixed listener against its Job root.</summary>
    private readonly MihomoAppControllerTransport? _appControllerTransport;

    /// <summary>Routes production WebSocket handshakes through the same PID-bound connector.</summary>
    private readonly HttpMessageInvoker? _webSocketInvoker;

    /// <summary>Stable epoch for explicitly injected integration transports without process ownership.</summary>
    private readonly Guid _integrationTrafficEpoch = Guid.NewGuid();

    /// <summary>Initializes a controller client using the default local endpoint.</summary>
    public MihomoControllerClient()
        : this(
            SharedHttpClient,
            MihomoControllerEndpoint.BaseUri,
            static () => MihomoControllerCredentials.Instance.GetSecret(),
            static () => SharedAppControllerTransport.Capture() is not null,
            new MihomoControllerServiceBroker(MihomoServiceManager.Instance),
            SharedAppControllerTransport,
            SharedWebSocketInvoker)
    {
    }

    /// <summary>Initializes a controller client.</summary>
    /// <param name="httpClient">HTTP client used for requests. Must not be null.</param>
    /// <param name="baseUri">External-controller base URI. Must not be null.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public MihomoControllerClient(HttpClient httpClient, Uri baseUri)
        : this(httpClient, baseUri, static () => string.Empty)
    {
    }

    /// <summary>Initializes a controller client with a fixed bearer secret.</summary>
    /// <param name="httpClient">HTTP client used for requests. Must not be null.</param>
    /// <param name="baseUri">External-controller base URI. Must not be null.</param>
    /// <param name="controllerSecret">Bearer secret sent with every request. Must not be null.</param>
    /// <exception cref="ArgumentNullException">A required dependency is null.</exception>
    public MihomoControllerClient(HttpClient httpClient, Uri baseUri, string controllerSecret)
        : this(httpClient, baseUri, () => controllerSecret ?? throw new ArgumentNullException(nameof(controllerSecret)))
    {
        ArgumentNullException.ThrowIfNull(controllerSecret);
    }

    /// <summary>Initializes a controller client with a dynamic bearer-secret source.</summary>
    private MihomoControllerClient(HttpClient httpClient, Uri baseUri, Func<string> getControllerSecret)
        : this(
            httpClient,
            baseUri,
            getControllerSecret,
            isAppCoreRunning: null,
            serviceBroker: null,
            appControllerTransport: null,
            webSocketInvoker: null,
            ownerAware: false)
    {
    }

    /// <summary>Initializes an owner-aware controller facade.</summary>
    internal MihomoControllerClient(
        HttpClient httpClient,
        Uri baseUri,
        Func<string> getControllerSecret,
        Func<bool> isAppCoreRunning,
        IMihomoControllerServiceBroker serviceBroker)
        : this(
            httpClient,
            baseUri,
            getControllerSecret,
            isAppCoreRunning ?? throw new ArgumentNullException(nameof(isAppCoreRunning)),
            serviceBroker ?? throw new ArgumentNullException(nameof(serviceBroker)),
            appControllerTransport: null,
            webSocketInvoker: null,
            ownerAware: true)
    {
    }

    /// <summary>Initializes an owner-aware facade with an injectable App listener identity boundary.</summary>
    internal MihomoControllerClient(
        HttpClient httpClient,
        Uri baseUri,
        Func<string> getControllerSecret,
        Func<bool> isAppCoreRunning,
        IMihomoControllerServiceBroker serviceBroker,
        MihomoAppControllerTransport appControllerTransport,
        HttpMessageInvoker? webSocketInvoker = null)
        : this(
            httpClient,
            baseUri,
            getControllerSecret,
            isAppCoreRunning ?? throw new ArgumentNullException(nameof(isAppCoreRunning)),
            serviceBroker ?? throw new ArgumentNullException(nameof(serviceBroker)),
            appControllerTransport ?? throw new ArgumentNullException(nameof(appControllerTransport)),
            webSocketInvoker,
            ownerAware: true)
    {
    }

    private MihomoControllerClient(
        HttpClient httpClient,
        Uri baseUri,
        Func<string> getControllerSecret,
        Func<bool>? isAppCoreRunning,
        IMihomoControllerServiceBroker? serviceBroker,
        MihomoAppControllerTransport? appControllerTransport,
        HttpMessageInvoker? webSocketInvoker,
        bool ownerAware)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        ArgumentNullException.ThrowIfNull(baseUri);
        _baseUri = EnsureTrailingSlash(baseUri);
        _getControllerSecret = getControllerSecret ?? throw new ArgumentNullException(nameof(getControllerSecret));
        if (ownerAware != (isAppCoreRunning is not null && serviceBroker is not null))
        {
            throw new ArgumentException(
                "The owner-state source and service broker must be supplied together.");
        }

        _isAppCoreRunning = isAppCoreRunning;
        _serviceBroker = serviceBroker;
        _appControllerTransport = appControllerTransport;
        _webSocketInvoker = webSocketInvoker;
    }

    /// <summary>Creates the production client without consulting machine or environment proxy settings.</summary>
    /// <remarks>Local controller credentials must never be forwarded to an HTTP proxy.</remarks>
    internal static HttpClient CreateLocalHttpClient()
    {
        return new HttpClient(CreateLocalHttpMessageHandler())
        {
            Timeout = TimeSpan.FromSeconds(5),
        };
    }

    /// <summary>Creates the transport used exclusively for the loopback controller.</summary>
    internal static SocketsHttpHandler CreateLocalHttpMessageHandler()
    {
        return CreateLocalHttpMessageHandler(SharedAppControllerTransport);
    }

    /// <summary>Creates an isolated HTTP/1.1 transport with an injectable identity boundary.</summary>
    internal static SocketsHttpHandler CreateLocalHttpMessageHandler(
        MihomoAppControllerTransport appControllerTransport)
    {
        ArgumentNullException.ThrowIfNull(appControllerTransport);
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.Zero,
            ConnectCallback = appControllerTransport.ConnectAsync,
        };
    }

    /// <summary>Reads active connections from the local mihomo external controller.</summary>
    /// <param name="cancellationToken">Cancels the HTTP request.</param>
    /// <returns>Active connection rows; empty when mihomo reports no active connections.</returns>
    /// <exception cref="HttpRequestException">The mihomo API request fails.</exception>
    /// <exception cref="JsonException">The mihomo API returns invalid JSON.</exception>
    public async Task<IReadOnlyList<ActiveConnection>> GetActiveConnectionsAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcResponse response = await SendServiceCommandAsync(
                route.ServiceBinding,
                MihomoServiceIpcCommand.GetConnections,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            return MapConnections(RequireSuccessful(response).ConnectionSnapshot!);
        }

        var projected = await ReadConnectionResponseAsync(cancellationToken).ConfigureAwait(false);
        return RequireConnectionDetails(projected);
    }

    /// <summary>Reads the total independently from omitted detail rows.</summary>
    internal async Task<int> GetActiveConnectionCountAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcResponse response = await SendServiceCommandAsync(route.ServiceBinding,
                MihomoServiceIpcCommand.GetConnections, cancellationToken: cancellationToken).ConfigureAwait(false);
            MihomoServiceIpcConnectionSnapshot snapshot = RequireSuccessful(response).ConnectionSnapshot!;
            return snapshot.TotalConnectionCount ?? snapshot.Connections.Count;
        }
        var projected = await ReadConnectionResponseAsync(cancellationToken).ConfigureAwait(false);
        return projected.OmittedCount ?? RequireConnectionDetails(projected).Count;
    }

    /// <summary>Reads cumulative counters bound to one authenticated core process.</summary>
    internal async Task<MihomoTrafficSnapshot> GetTrafficSnapshotAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        return await ReadTrafficSnapshotAsync(route, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns no sample when both authenticated runtime owners are conclusively inactive.</summary>
    internal async Task<MihomoTrafficSnapshot?> TryGetTrafficSnapshotAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ControllerRoute route = await ResolveRouteAsync(cancellationToken, allowInactive: true).ConfigureAwait(false);
        return route.IsInactive ? null
            : await ReadTrafficSnapshotAsync(route, cancellationToken).ConfigureAwait(false);
    }

    private async Task<MihomoTrafficSnapshot> ReadTrafficSnapshotAsync(
        ControllerRoute route, CancellationToken cancellationToken)
    {
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcResponse response = await SendServiceCommandAsync(
                route.ServiceBinding,
                MihomoServiceIpcCommand.GetConnections,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            MihomoServiceIpcConnectionSnapshot snapshot = RequireSuccessful(response).ConnectionSnapshot!;
            if (snapshot.TrafficEpoch is not Guid epoch
                || snapshot.UploadTotalBytes is not long upload
                || snapshot.DownloadTotalBytes is not long download)
            {
                throw new InvalidDataException("The service did not return cumulative traffic counters.");
            }

            return new MihomoTrafficSnapshot(epoch, upload, download, MapConnections(snapshot, requireComplete: false),
                snapshot.MemoryBytes, snapshot.CoreStartedAt, snapshot.ConnectionsComplete, snapshot.TotalConnectionCount);
        }

        MihomoAppProcessIdentity? identity = _appControllerTransport?.Capture();
        if (_appControllerTransport is not null && identity is null)
        {
            throw new MihomoAppControllerIdentityException("The traffic counter owner is unavailable.");
        }

        var projected = await ReadConnectionResponseAsync(cancellationToken).ConfigureAwait(false);
        using JsonDocument document = JsonDocument.Parse(projected.Content);
        if (identity is { } captured && !_appControllerTransport!.IsStillCurrent(captured))
        {
            throw new MihomoAppControllerIdentityException("The traffic counter owner changed during sampling.");
        }

        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("connections", out JsonElement connections)
            || connections.ValueKind is not (JsonValueKind.Array or JsonValueKind.Null))
        {
            throw new JsonException("The traffic snapshot has invalid connections.");
        }

        return new MihomoTrafficSnapshot(
            identity?.Epoch ?? _integrationTrafficEpoch,
            ReadTrafficTotal(root, "uploadTotal"),
            ReadTrafficTotal(root, "downloadTotal"),
            projected.OmittedCount is null ? ParseActiveConnections(root) : [],
            identity?.MemoryBytes,
            identity?.StartedAt,
            projected.OmittedCount is null,
            projected.OmittedCount);
    }

    private static long ReadTrafficTotal(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out JsonElement value)
            || value.ValueKind != JsonValueKind.Number
            || !value.TryGetInt64(out long total) || total < 0)
        {
            throw new JsonException("The traffic snapshot has an invalid cumulative counter.");
        }

        return total;
    }

    /// <summary>Checks whether the authenticated controller exposes the expected effective runtime plan.</summary>
    internal async Task<bool> MatchesRuntimeConfigurationAsync(
        RuntimeConfigurationActivationPlan plan,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            return await MatchesServiceRuntimeConfigurationAsync(
                plan,
                route.ServiceBinding,
                cancellationToken).ConfigureAwait(false);
        }

        MihomoAppProcessIdentity? appIdentity = _appControllerTransport?.Capture();
        if (_appControllerTransport is not null && appIdentity is null)
        {
            return false;
        }

        using JsonDocument document = await GetJsonAsync("configs", cancellationToken).ConfigureAwait(false);
        JsonElement root = document.RootElement;
        if (!root.TryGetProperty("mixed-port", out JsonElement mixedPort)
            || !mixedPort.TryGetInt32(out int actualMixedPort)
            || actualMixedPort != plan.MixedPort
            || !root.TryGetProperty("mode", out JsonElement mode)
            || mode.ValueKind != JsonValueKind.String
            || !string.Equals(
                mode.GetString(),
                MihomoRuntimeConfigurationBuilder.MapToMihomoMode(plan.Mode),
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        bool actualTunEnabled = root.TryGetProperty("tun", out JsonElement tun)
            && tun.ValueKind == JsonValueKind.Object
            && tun.TryGetProperty("enable", out JsonElement enable)
            && enable.ValueKind == JsonValueKind.True;
        if (actualTunEnabled != plan.TunEnabled)
        {
            return false;
        }

        return appIdentity is not { } identity
            || _appControllerTransport!.IsStillCurrent(identity)
                && _appControllerTransport.IsLoopbackListenerOwnedBy(plan.MixedPort, identity)
                && _appControllerTransport.IsStillCurrent(identity);
    }

    /// <summary>Checks readiness against an exact previously observed service runtime.</summary>
    internal async Task<bool> MatchesServiceRuntimeConfigurationAsync(
        RuntimeConfigurationActivationPlan plan,
        MihomoServiceIpcControllerBinding expectedRuntime,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(expectedRuntime);
        MihomoServiceIpcResponse response = await SendServiceCommandAsync(
            expectedRuntime,
            MihomoServiceIpcCommand.ProbeEffectiveConfiguration,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        MihomoServiceIpcEffectiveConfiguration effective =
            RequireSuccessful(response).EffectiveConfiguration!;
        return plan.TunEnabled
            && effective.ControllerReady
            && effective.MixedPort == 0
            && effective.TunEnabled == plan.TunEnabled
            && effective.Mode == MapRoutingMode(plan.Mode);
    }

    /// <summary>Closes one active connection through mihomo.</summary>
    /// <param name="connectionId">Connection id. Must not be null or empty.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes after mihomo acknowledges the request.</returns>
    /// <exception cref="ArgumentException"><paramref name="connectionId"/> is null, empty, or whitespace.</exception>
    /// <exception cref="HttpRequestException">The mihomo API request fails.</exception>
    public async Task CloseConnectionAsync(string connectionId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(connectionId))
        {
            throw new ArgumentException("Connection id must not be empty.", nameof(connectionId));
        }

        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcResponse response = await SendServiceCommandAsync(
                route.ServiceBinding,
                MihomoServiceIpcCommand.CloseConnection,
                connectionId: connectionId,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            _ = RequireSuccessful(response);
            return;
        }

        await SendWithoutBodyAsync(
            HttpMethod.Delete,
            $"connections/{Uri.EscapeDataString(connectionId)}",
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Closes all active connections through mihomo.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>A task that completes after mihomo acknowledges the request.</returns>
    /// <exception cref="HttpRequestException">The mihomo API request fails.</exception>
    public async Task CloseAllConnectionsAsync(CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            MihomoServiceIpcResponse response = await SendServiceCommandAsync(
                route.ServiceBinding,
                MihomoServiceIpcCommand.CloseAllConnections,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            _ = RequireSuccessful(response);
            return;
        }

        await SendWithoutBodyAsync(HttpMethod.Delete, "connections", cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Sends an HTTP request that does not require a request body.</summary>
    private async Task SendWithoutBodyAsync(HttpMethod method, string relativePath, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = CreateRequest(method, relativePath);
        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private CancellationTokenSource CreateReadDeadline(CancellationToken cancellationToken)
    {
        CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        TimeSpan timeout = _httpClient.Timeout;
        deadline.CancelAfter(timeout == Timeout.InfiniteTimeSpan || timeout > TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : timeout);
        return deadline;
    }

    private async Task<(byte[] Content, int? OmittedCount)> ReadConnectionResponseAsync(CancellationToken cancellationToken)
    {
        using CancellationTokenSource deadline = CreateReadDeadline(cancellationToken);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Get, "connections");
        using HttpResponseMessage response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using Stream stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        try { return await MihomoConnectionResponseReader.ReadAsync(stream, deadline.Token).ConfigureAwait(false); }
        catch (InvalidDataException failure) { throw new JsonException("The connection document is invalid or exceeds its safety budget.", failure); }
    }

    private static IReadOnlyList<ActiveConnection> RequireConnectionDetails((byte[] Content, int? OmittedCount) projected)
    {
        if (projected.OmittedCount is int count) { throw new IncompleteConnectionSnapshotException(count); }
        return ParseActiveConnectionsPayload(projected.Content);
    }

    /// <summary>Reads other controller documents under an explicit byte budget and one header/body deadline.</summary>
    private async Task<JsonDocument> GetJsonAsync(string relativePath, CancellationToken cancellationToken)
    {
        using CancellationTokenSource deadline = CreateReadDeadline(cancellationToken);
        using HttpRequestMessage request = CreateRequest(HttpMethod.Get, relativePath);
        using HttpResponseMessage response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(MaximumStreamMessageBytes, deadline.Token).ConfigureAwait(false);
        await using Stream stream = await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        return await JsonDocument.ParseAsync(stream, new JsonDocumentOptions { MaxDepth = 32 }, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Builds an absolute request URI.</summary>
    private Uri BuildUri(string relativePath)
    {
        return new Uri(_baseUri, relativePath);
    }

    /// <summary>Creates one authenticated request for the app-owned local controller.</summary>
    private HttpRequestMessage CreateRequest(HttpMethod method, string relativePath)
    {
        HttpRequestMessage request = new(method, BuildUri(relativePath));
        string controllerSecret = _getControllerSecret();
        if (!string.IsNullOrWhiteSpace(controllerSecret))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", controllerSecret);
        }

        return request;
    }

}
