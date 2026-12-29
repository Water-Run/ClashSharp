using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;

namespace ClashSharp.Service;

/// <summary>Owns subscription HTTP clients without changing the Windows proxy configuration.</summary>
internal sealed class SubscriptionHttpTransport : IDisposable
{
    private const int MaxRedirects = 50;
    private static readonly TimeSpan PooledConnectionLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30);
    internal static SubscriptionHttpTransport Shared { get; } = CreateDefault();

    private readonly HttpClient _systemClient;
    private readonly HttpClient _directClient;
    private readonly IWebProxy _systemProxy;
    private readonly HttpClient? _redirectSystemClient;
    private readonly HttpClient? _redirectDirectClient;

    internal SubscriptionHttpTransport(HttpMessageHandler systemHandler, HttpMessageHandler directHandler, IWebProxy systemProxy)
    {
        _systemClient = CreateSingleHopClient(systemHandler);
        _directClient = CreateSingleHopClient(directHandler);
        _systemProxy = systemProxy ?? throw new ArgumentNullException(nameof(systemProxy));
    }

    private SubscriptionHttpTransport(IWebProxy proxy)
        : this(CreateStandardHandler(proxy), CreateStandardHandler(null), proxy)
    {
        // Do not reuse a connection established for an explicitly supplied private URL on a redirect.
        _redirectSystemClient = CreateRedirectClient(proxy);
        _redirectDirectClient = CreateRedirectClient(null);
    }

    private static SubscriptionHttpTransport CreateDefault() => new(HttpClient.DefaultProxy);

    private static SocketsHttpHandler CreateStandardHandler(IWebProxy? proxy) => new()
    {
        UseProxy = proxy is not null,
        Proxy = proxy,
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        PooledConnectionLifetime = PooledConnectionLifetime,
        PooledConnectionIdleTimeout = PooledConnectionIdleTimeout,
    };

    private static HttpClient CreateRedirectClient(IWebProxy? proxy) => CreateSingleHopClient(new SocketsHttpHandler
    {
        UseProxy = proxy is not null,
        Proxy = proxy,
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        PooledConnectionLifetime = PooledConnectionLifetime,
        PooledConnectionIdleTimeout = PooledConnectionIdleTimeout,
        ConnectCallback = ConnectRedirectAsync,
    });

    private static async ValueTask<Stream> ConnectRedirectAsync(SocketsHttpConnectionContext context, CancellationToken token)
    {
        DnsEndPoint endpoint = context.DnsEndPoint;
        HttpRequestMessage request = context.InitialRequestMessage;
        Socket socket = new(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            // A system proxy is an explicitly trusted hop. Leave destination resolution to it.
            if (request.Method == HttpMethod.Connect || !endpoint.Host.Equals(request.RequestUri!.IdnHost, StringComparison.OrdinalIgnoreCase)
                || endpoint.Port != request.RequestUri.Port)
            {
                await socket.ConnectAsync(endpoint, token).ConfigureAwait(false);
            }
            else
            {
                // Resolve only once and connect to the checked addresses, even on direct recovery.
                IPAddress[] addresses = await Dns.GetHostAddressesAsync(endpoint.Host, token).ConfigureAwait(false);
                if (addresses.Length == 0 || addresses.Any(IsRestricted))
                {
                    throw new HttpRequestException("Subscription redirect destination is unavailable.");
                }
                await socket.ConnectAsync(addresses, endpoint.Port, token).ConfigureAwait(false);
            }
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    internal static bool IsRestricted(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) { address = address.MapToIPv4(); }
        if (IPAddress.IsLoopback(address)) { return true; }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.Equals(IPAddress.IPv6Any) || address.IsIPv6UniqueLocal || address.IsIPv6LinkLocal
                || address.IsIPv6Multicast || address.IsIPv6SiteLocal;
        }
        return address.GetAddressBytes() is [0 or 10 or 127 or >= 224, ..] or [100, >= 64 and <= 127, ..]
            or [169, 254, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..];
    }

    private static bool IsRemoteTarget(Uri target)
    {
        string host = target.IdnHost.TrimEnd('.');
        if (IPAddress.TryParse(host, out IPAddress? address)) { return !IsRestricted(address); }
        return host.Contains('.') && !host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith(".home.arpa", StringComparison.OrdinalIgnoreCase);
    }

    private static HttpClient CreateSingleHopClient(HttpMessageHandler handler)
    {
        if (handler is HttpClientHandler http)
        {
            http.AllowAutoRedirect = false;
            http.UseCookies = false;
            // The catalog counts decoded bytes while streaming, including responses without Content-Length.
            http.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli;
        }
        else if (handler is SocketsHttpHandler sockets)
        {
            sockets.AllowAutoRedirect = false;
            sockets.UseCookies = false;
            sockets.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli;
            if (sockets.PooledConnectionLifetime == Timeout.InfiniteTimeSpan)
            {
                sockets.PooledConnectionLifetime = PooledConnectionLifetime;
            }
            if (sockets.PooledConnectionIdleTimeout > PooledConnectionIdleTimeout)
            {
                sockets.PooledConnectionIdleTimeout = PooledConnectionIdleTimeout;
            }
        }
        HttpClient client = new(handler) { Timeout = TimeSpan.FromSeconds(30) };
        // Subscription servers negotiate the returned document format using the client family.
        client.DefaultRequestHeaders.UserAgent.Add(new("ClashSharp", ApplicationVersion.Current));
        return client;
    }

    /// <summary>A prefix of a YAML document can itself be valid YAML. Neither caller ever requests a range.</summary>
    internal static void RequireCompleteDocument(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == HttpStatusCode.PartialContent || response.Content.Headers.Contains("Content-Range"))
        {
            throw new InvalidDataException("A partial response cannot replace the complete configuration.");
        }
        if (response.Content.Headers.ContentEncoding.Any(static value => !value.Equals("identity", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("Unsupported configuration content encoding.");
        }
    }

    /// <summary>Routes each GET or HEAD redirect through system policy before considering recovery for that hop.</summary>
    internal Task<HttpResponseMessage> SendAsync(HttpMethod method, Uri uri, CancellationToken cancellationToken) =>
        SendAsync(method, uri, null, cancellationToken);

    /// <summary>Provider URLs are profile data, not an explicit user choice of a LAN source.</summary>
    internal Task<HttpResponseMessage> SendProviderAsync(Uri uri, IReadOnlyDictionary<string, string[]> headers, CancellationToken cancellationToken)
    {
        if (uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 || !IsRemoteTarget(uri))
        {
            throw new HttpRequestException("The proxy provider address is not supported.");
        }
        return SendAsync(HttpMethod.Get, uri, headers, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, Uri uri,
        IReadOnlyDictionary<string, string[]>? providerHeaders, CancellationToken cancellationToken)
    {
        string origin = uri.GetLeftPart(UriPartial.Authority);
        for (int followed = 0; ; followed++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HttpResponseMessage response = await SendSingleHopAsync(method, uri,
                providerHeaders is not null || uri.GetLeftPart(UriPartial.Authority) != origin,
                uri.GetLeftPart(UriPartial.Authority) == origin ? providerHeaders : null, cancellationToken).ConfigureAwait(false);
            if (followed == MaxRedirects || response.StatusCode is not (HttpStatusCode.MultipleChoices
                or HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                || response.Headers.Location is not { } location || !Uri.TryCreate(uri, location, out Uri? next)
                || next.Scheme is not ("http" or "https") || (uri.Scheme == "https" && next.Scheme != "https")
                || next.UserInfo.Length != 0 || (next.GetLeftPart(UriPartial.Authority) != origin && !IsRemoteTarget(next)))
            {
                return response;
            }
            response.Dispose();
            uri = next;
        }
    }

    private async Task<HttpResponseMessage> SendSingleHopAsync(HttpMethod method, Uri uri, bool guarded,
        IReadOnlyDictionary<string, string[]>? headers, CancellationToken cancellationToken)
    {
        HttpClient system = guarded ? _redirectSystemClient ?? _systemClient : _systemClient;
        HttpClient direct = guarded ? _redirectDirectClient ?? _directClient : _directClient;
        using HttpRequestMessage request = CreateRequest(method, uri, headers);
        try
        {
            return await system.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException proxyFailure) when (!cancellationToken.IsCancellationRequested
            && !ExceptionGraphClassifier.IsProcessFatal(proxyFailure)
            && proxyFailure.GetBaseException() is SocketException { SocketErrorCode: SocketError.ConnectionRefused }
            && !_systemProxy.IsBypassed(uri) && _systemProxy.GetProxy(uri) is { IsLoopback: true } endpoint && endpoint != uri)
        {
            // Only recover from a refused loopback proxy. HTTP errors, TLS failures, remote proxies and
            // cancellation keep their original behavior. The caller's deadline spans both attempts and body reads.
            cancellationToken.ThrowIfCancellationRequested();
            using HttpRequestMessage directRequest = CreateRequest(method, uri, headers);
            try
            {
                return await direct.SendAsync(directRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException directFailure) when (!cancellationToken.IsCancellationRequested
                && !ExceptionGraphClassifier.IsProcessFatal(directFailure))
            {
                throw new SubscriptionProxyUnavailableException(proxyFailure, directFailure);
            }
        }
    }

    private static HttpRequestMessage CreateRequest(HttpMethod method, Uri uri, IReadOnlyDictionary<string, string[]>? headers)
    {
        HttpRequestMessage request = new(method, uri);
        try
        {
            if (headers is not null)
            {
                foreach ((string name, string[] values) in headers) { request.Headers.Add(name, values); }
            }
            return request;
        }
        catch
        {
            request.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _systemClient.Dispose();
        _directClient.Dispose();
        _redirectSystemClient?.Dispose();
        _redirectDirectClient?.Dispose();
    }
}
