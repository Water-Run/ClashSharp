using System;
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
    internal static SubscriptionHttpTransport Shared { get; } = CreateDefault();

    private readonly HttpClient _systemClient;
    private readonly HttpClient _directClient;
    private readonly IWebProxy _systemProxy;

    internal SubscriptionHttpTransport(HttpMessageHandler systemHandler, HttpMessageHandler directHandler, IWebProxy systemProxy)
    {
        _systemClient = CreateSingleHopClient(systemHandler);
        _directClient = CreateSingleHopClient(directHandler);
        _systemProxy = systemProxy ?? throw new ArgumentNullException(nameof(systemProxy));
    }

    private static SubscriptionHttpTransport CreateDefault()
    {
        IWebProxy proxy = HttpClient.DefaultProxy;
        return new(new HttpClientHandler { Proxy = proxy }, new HttpClientHandler { UseProxy = false }, proxy);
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
        HttpClient client = new(handler) { Timeout = TimeSpan.FromSeconds(30) };
        // Subscription servers negotiate the returned document format using the client family.
        client.DefaultRequestHeaders.UserAgent.Add(new("ClashSharp", ApplicationVersion.Current));
        return client;
    }

    /// <summary>Routes each GET or HEAD redirect through system policy before considering recovery for that hop.</summary>
    internal async Task<HttpResponseMessage> SendAsync(HttpMethod method, Uri uri, CancellationToken cancellationToken)
    {
        for (int followed = 0; ; followed++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            HttpResponseMessage response = await SendSingleHopAsync(method, uri, cancellationToken).ConfigureAwait(false);
            if (followed == MaxRedirects || response.StatusCode is not (HttpStatusCode.MultipleChoices
                or HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                || response.Headers.Location is not { } location || !Uri.TryCreate(uri, location, out Uri? next)
                || next.Scheme is not ("http" or "https") || (uri.Scheme == "https" && next.Scheme != "https"))
            {
                return response;
            }
            response.Dispose();
            uri = next;
        }
    }

    private async Task<HttpResponseMessage> SendSingleHopAsync(HttpMethod method, Uri uri, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(method, uri);
        if (LanSubscription.IsTemporary(uri))
        {
            // This portal rejects private destinations on its own proxy. Do not forward a LAN token there.
            return await _directClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        try
        {
            return await _systemClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException proxyFailure) when (!cancellationToken.IsCancellationRequested
            && !ExceptionGraphClassifier.IsProcessFatal(proxyFailure)
            && proxyFailure.GetBaseException() is SocketException { SocketErrorCode: SocketError.ConnectionRefused }
            && !_systemProxy.IsBypassed(uri) && _systemProxy.GetProxy(uri) is { IsLoopback: true } endpoint && endpoint != uri)
        {
            // Only recover from a refused loopback proxy. HTTP errors, TLS failures, remote proxies and
            // cancellation keep their original behavior. The caller's deadline spans both attempts and body reads.
            cancellationToken.ThrowIfCancellationRequested();
            using HttpRequestMessage directRequest = new(method, uri);
            try
            {
                return await _directClient.SendAsync(directRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException directFailure) when (!cancellationToken.IsCancellationRequested
                && !ExceptionGraphClassifier.IsProcessFatal(directFailure))
            {
                throw new SubscriptionProxyUnavailableException(proxyFailure, directFailure);
            }
        }
    }

    public void Dispose()
    {
        _systemClient.Dispose();
        _directClient.Dispose();
    }
}
