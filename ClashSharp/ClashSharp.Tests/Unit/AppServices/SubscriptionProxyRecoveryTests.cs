using System.Net;
using System.Net.Sockets;
using System.Text;
using ClashSharp.Model;
using ClashSharp.Service;

namespace ClashSharp.Tests.Unit.AppServices;

public sealed class SubscriptionProxyRecoveryTests
{
    [Theory]
    [InlineData("http://127.0.0.1:7890", SocketError.ConnectionRefused, false, true)]
    [InlineData("http://proxy.example:7890", SocketError.ConnectionRefused, false, false)]
    [InlineData("http://127.0.0.1:7890", SocketError.TimedOut, false, false)]
    [InlineData("http://127.0.0.1:7890", SocketError.ConnectionRefused, true, false)]
    public async Task RecoveryRequiresARefusedLocalProxyThatWasActuallySelected(string endpoint, SocketError error, bool bypassed, bool recovers)
    {
        WebProxy proxy = new(endpoint) { BypassList = bypassed ? [".*"] : [] };
        HttpRequestException failure = new("private request details", new SocketException((int)error));
        using Handler primary = new((_, _) => Task.FromException<HttpResponseMessage>(failure));
        using Handler direct = new((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using SubscriptionHttpTransport transport = new(primary, direct, proxy);

        if (recovers) { using HttpResponseMessage response = await transport.SendAsync(HttpMethod.Get, new("https://example.com/sub"), CancellationToken.None); }
        else { Assert.Same(failure, await Assert.ThrowsAsync<HttpRequestException>(() => transport.SendAsync(HttpMethod.Get, new("https://example.com/sub"), CancellationToken.None))); }
        Assert.Equal(recovers ? 1 : 0, direct.Calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ProxyAuthenticationRequired)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task HttpFailuresNeverTriggerAnotherNetworkRoute(HttpStatusCode status)
    {
        using Handler primary = new((_, _) => Task.FromResult(new HttpResponseMessage(status)));
        using Handler direct = new((_, _) => throw new InvalidOperationException("Unexpected direct request."));
        using SubscriptionHttpTransport transport = new(primary, direct, new WebProxy("http://127.0.0.1:7890"));
        using HttpResponseMessage response = await transport.SendAsync(HttpMethod.Get, new("https://example.com/sub"), CancellationToken.None);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(0, direct.Calls);
    }

    [Fact]
    public async Task TlsFailureNeverTriggersAnUnprotectedSecondRequest()
    {
        HttpRequestException failure = new(HttpRequestError.SecureConnectionError, "certificate rejected");
        using Handler primary = new((_, _) => Task.FromException<HttpResponseMessage>(failure));
        using Handler direct = new((_, _) => throw new InvalidOperationException("Unexpected direct request."));
        using SubscriptionHttpTransport transport = new(primary, direct, new WebProxy("http://127.0.0.1:7890"));
        Assert.Same(failure, await Assert.ThrowsAsync<HttpRequestException>(() => transport.SendAsync(HttpMethod.Get, new("https://example.com/sub"), CancellationToken.None)));
        Assert.Equal(0, direct.Calls);
    }

    [Fact]
    public async Task CallerCancellationAfterProxyFailureDoesNotStartADirectRequest()
    {
        using CancellationTokenSource cancellation = new();
        using Handler primary = new((_, _) =>
        {
            cancellation.Cancel();
            return Task.FromException<HttpResponseMessage>(new HttpRequestException("refused", new SocketException((int)SocketError.ConnectionRefused)));
        });
        using Handler direct = new((_, _) => throw new InvalidOperationException("Unexpected direct request."));
        using SubscriptionHttpTransport transport = new(primary, direct, new WebProxy("http://127.0.0.1:7890"));
        await Assert.ThrowsAnyAsync<Exception>(() => transport.SendAsync(HttpMethod.Get, new("https://example.com/sub"), cancellation.Token));
        Assert.Equal(0, direct.Calls);
    }

    [Fact]
    public async Task BothRoutesFailWithAnIdentifiableProxyDiagnostic()
    {
        HttpRequestException proxyFailure = new("refused", new SocketException((int)SocketError.ConnectionRefused));
        HttpRequestException directFailure = new("unreachable");
        using Handler primary = new((_, _) => Task.FromException<HttpResponseMessage>(proxyFailure));
        using Handler direct = new((_, _) => Task.FromException<HttpResponseMessage>(directFailure));
        using SubscriptionHttpTransport transport = new(primary, direct, new WebProxy("http://127.0.0.1:7890"));
        SubscriptionProxyUnavailableException failure = await Assert.ThrowsAsync<SubscriptionProxyUnavailableException>(
            () => transport.SendAsync(HttpMethod.Get, new("https://example.com/sub"), CancellationToken.None));
        Assert.Equal(new[] { proxyFailure, directFailure }, Assert.IsType<AggregateException>(failure.InnerException).InnerExceptions);
        Assert.Equal(1, direct.Calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RecoveredDownloadsStillEnforceTheBodyLimitAndTheOriginalDeadline(bool oversized)
    {
        using Handler primary = new((_, _) => Task.FromException<HttpResponseMessage>(
            new HttpRequestException("refused", new SocketException((int)SocketError.ConnectionRefused))));
        using SubscriptionHttpTransport transport = new(primary, new HttpClientHandler { UseProxy = false }, new WebProxy("http://127.0.0.1:7890"));
        await using CatalogHarness harness = new(downloadTimeout: TimeSpan.FromSeconds(2), transport: transport);
        await using LoopbackHttpServer server = new(async (context, token) =>
        {
            context.Response.ContentLength64 = oversized ? 4 * 1024 * 1024 + 1 : 1024;
            await context.Response.OutputStream.WriteAsync("rules:"u8.ToArray(), token);
            await context.Response.OutputStream.FlushAsync(token);
            await Task.Delay(Timeout.Infinite, token);
        });
        using CancellationTokenSource caller = new(TimeSpan.FromSeconds(10));
        ProfileSubscriptionLink link = await harness.Service.AddSubscriptionLinkAsync("Bounds", server.Url(), caller.Token);
        Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => harness.Service.ImportSubscriptionLinkAsync(link, caller.Token));
        if (oversized) { Assert.IsType<InvalidOperationException>(failure); }
        else { Assert.IsAssignableFrom<OperationCanceledException>(failure); }
        Assert.False(caller.IsCancellationRequested);
        Assert.Equal(0, harness.Core.ImportCalls);
        Assert.Empty(harness.HistoryFiles());
        Assert.DoesNotContain(harness.Service.GetProfiles(), profile => profile.Id == "subscription-" + link.Id);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    public async Task RefusedLoopbackProxyRetriesDirectAndRetainsTheRequestMethod(string method)
    {
        using TcpListener closed = new(IPAddress.Loopback, 0);
        closed.Start();
        int port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();
        using HttpListener server = new();
        using TcpListener reservation = new(IPAddress.Loopback, 0);
        reservation.Start();
        int serverPort = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();
        Uri destination = new($"http://127.0.0.1:{serverPort}/subscription?token=private");
        server.Prefixes.Add($"http://127.0.0.1:{serverPort}/");
        server.Start();
        WebProxy proxy = new($"http://127.0.0.1:{port}", false);
        using SubscriptionHttpTransport transport = new(
            new HttpClientHandler { Proxy = proxy }, new HttpClientHandler { UseProxy = false }, proxy);
        using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(10));
        Task<string> served = ServeAsync();

        using HttpResponseMessage response = await transport.SendAsync(new(method), destination, deadline.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(method, await served.WaitAsync(deadline.Token));
        if (method == "GET") { Assert.Equal("rules: ['MATCH,DIRECT']\n", await response.Content.ReadAsStringAsync(deadline.Token)); }

        async Task<string> ServeAsync()
        {
            HttpListenerContext context = await server.GetContextAsync().WaitAsync(deadline.Token);
            byte[] content = Encoding.UTF8.GetBytes("rules: ['MATCH,DIRECT']\n");
            context.Response.ContentLength64 = content.Length;
            if (context.Request.HttpMethod != "HEAD") { await context.Response.OutputStream.WriteAsync(content, deadline.Token); }
            context.Response.Close();
            return context.Request.HttpMethod;
        }
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ++Calls;
            return send(request, cancellationToken);
        }
    }
}
