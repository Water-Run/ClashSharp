using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ClashSharp.Tests.Integration;

/// <summary>Terminates the two fixture requests locally. This listener never connects to a destination.</summary>
internal sealed class SandboxExit : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly string _healthTarget;
    private readonly string _reply;
    private Task _worker = Task.CompletedTask;

    private SandboxExit(string response, int healthPort)
    {
        _healthTarget = FormattableString.Invariant($"CONNECT 127.0.0.1:{healthPort} ");
        _reply = FormattableString.Invariant($"HTTP/1.1 200 OK\r\nContent-Length: {Encoding.ASCII.GetByteCount(response)}\r\nConnection: close\r\n\r\n{response}");
    }

    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    internal static SandboxExit Start(string response, int healthPort)
    {
        var exit = new SandboxExit(response, healthPort);
        exit._listener.Start();
        exit._worker = exit.ListenAsync(exit._stop.Token);
        return exit;
    }

    private async Task ListenAsync(CancellationToken token)
    {
        List<Task> active = [];
        try
        {
            while (true)
            {
                if (active.Count >= 8)
                {
                    Task finished = await Task.WhenAny(active);
                    active.Remove(finished);
                    await finished;
                }
                TcpClient peer = await _listener.AcceptTcpClientAsync(token);
                active.Add(RespondAsync(peer, token));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { await Task.WhenAll(active); }
    }

    private async Task RespondAsync(TcpClient peer, CancellationToken token)
    {
        using (peer)
        using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
        {
            deadline.CancelAfter(TimeSpan.FromSeconds(20));
            try
            {
                using var stream = peer.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true);
                string? connect = await ReadRequestAsync(reader, deadline.Token);
                if (connect is null) { return; }
                bool health = connect.StartsWith(_healthTarget, StringComparison.Ordinal);
                if (!health && !connect.StartsWith("CONNECT 192.0.2.60:80 ", StringComparison.Ordinal)) { return; }
                await stream.WriteAsync("HTTP/1.1 200 Connection established\r\n\r\n"u8.ToArray(), deadline.Token);
                string? request = await ReadRequestAsync(reader, deadline.Token);
                if (request is null) { return; }
                if (health)
                {
                    await stream.WriteAsync("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"u8.ToArray(), deadline.Token);
                }
                else if (request.StartsWith("GET /qa-exit ", StringComparison.Ordinal))
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(_reply), deadline.Token);
                }
            }
            catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
            catch (IOException) { /* A core restart can close a health check between its two requests. */ }
        }
    }

    private static async Task<string?> ReadRequestAsync(StreamReader reader, CancellationToken token)
    {
        string? first = await reader.ReadLineAsync(token);
        if (first is null) { return null; }
        for (int i = 0; i < 64; i++)
        {
            string? header = await reader.ReadLineAsync(token);
            if (header is null) { return null; }
            if (header.Length == 0) { return first; }
        }
        return null;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        try { await _worker; }
        finally
        {
            _listener.Stop();
            _stop.Dispose();
        }
    }
}
