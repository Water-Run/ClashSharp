using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClashSharp.ApplicationModel.Diagnostics;
using ClashSharp.Model;
using ClashSharp.ServiceProtocol;

namespace ClashSharp.Service;

public sealed partial class MihomoControllerClient
{
    /// <summary>Streams live connection snapshots through the authenticated controller WebSocket.</summary>
    /// <param name="cancellationToken">Cancels connection establishment and message reads.</param>
    /// <returns>Connection snapshots until the server closes the socket.</returns>
    /// <exception cref="WebSocketException">The controller WebSocket cannot be reached or closes abnormally.</exception>
    /// <exception cref="InvalidDataException">The controller sends a binary or oversized message.</exception>
    /// <exception cref="JsonException">The controller sends invalid JSON.</exception>
    public async IAsyncEnumerable<IReadOnlyList<ActiveConnection>> StreamActiveConnectionsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MihomoServiceIpcResponse response = await SendServiceCommandAsync(
                    route.ServiceBinding,
                    MihomoServiceIpcCommand.GetConnections,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                yield return MapConnections(RequireSuccessful(response).ConnectionSnapshot!);
                await Task.Delay(ServicePollInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        using ClientWebSocket socket = CreateLocalWebSocket();
        await ConnectLocalWebSocketAsync(
                socket,
                BuildWebSocketUri("connections"),
                cancellationToken)
            .ConfigureAwait(false);

        while (socket.State == WebSocketState.Open)
        {
            var projected = await ReceiveConnectionMessageAsync(socket, cancellationToken).ConfigureAwait(false);
            if (projected is null) { yield break; }
            yield return RequireConnectionDetails(projected.Value);
        }
    }

    /// <summary>Streams live mihomo log lines through the authenticated controller WebSocket.</summary>
    /// <param name="cancellationToken">Cancels connection establishment and message reads.</param>
    /// <returns>Normalized log level and message pairs until the server closes the socket.</returns>
    public async IAsyncEnumerable<(string Level, string Message)> StreamLogsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ControllerRoute route = await ResolveRouteAsync(cancellationToken).ConfigureAwait(false);
        if (route.ServiceBinding is not null)
        {
            long cursor = 0;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                MihomoServiceIpcResponse response = await SendServiceCommandAsync(
                    route.ServiceBinding,
                    MihomoServiceIpcCommand.GetRuntimeLogs,
                    runtimeLogQuery: new MihomoServiceIpcRuntimeLogQuery
                    {
                        AfterSequence = cursor,
                        MaximumEntries = MihomoServiceIpcProtocol.MaximumRuntimeLogEntries,
                    },
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                MihomoServiceIpcRuntimeLogSnapshot snapshot =
                    RequireSuccessful(response).RuntimeLogSnapshot!;
                foreach (MihomoServiceIpcRuntimeLogEntry entry in snapshot.Entries)
                {
                    cursor = entry.Sequence;
                    yield return (MapLogLevel(entry.Level), entry.Message);
                }

                if (snapshot.Entries.Count == 0 && snapshot.LatestSequence > cursor)
                {
                    // The bounded service ring can legitimately drop old entries.
                    cursor = snapshot.LatestSequence;
                }

                await Task.Delay(ServicePollInterval, cancellationToken).ConfigureAwait(false);
            }
        }

        using ClientWebSocket socket = CreateLocalWebSocket();
        await ConnectLocalWebSocketAsync(
                socket,
                BuildWebSocketUri("logs"),
                cancellationToken)
            .ConfigureAwait(false);

        while (socket.State == WebSocketState.Open)
        {
            byte[]? payload = await ReceiveTextMessageAsync(socket, cancellationToken).ConfigureAwait(false);
            if (payload is null)
            {
                yield break;
            }

            yield return ParseRuntimeLogPayload(payload);
        }
    }

    /// <summary>Parses one REST or WebSocket connection snapshot.</summary>
    internal static IReadOnlyList<ActiveConnection> ParseActiveConnectionsPayload(ReadOnlyMemory<byte> payload)
    {
        using JsonDocument document = JsonDocument.Parse(payload);
        return ParseActiveConnections(document.RootElement);
    }

    /// <summary>Parses one mihomo `/logs` WebSocket message.</summary>
    internal static (string Level, string Message) ParseRuntimeLogPayload(ReadOnlyMemory<byte> payload)
    {
        using JsonDocument document = JsonDocument.Parse(payload);
        JsonElement root = document.RootElement;
        string level = GetString(root, "type").Trim().ToLowerInvariant() switch
        {
            "debug" => "Debug",
            "warning" or "warn" => "Warning",
            "error" or "fatal" => "Error",
            _ => "Info",
        };
        string message = MihomoServiceIpcProtocol.NormalizeRuntimeLogMessage(
            GetString(root, "payload"));
        if (message.Length == 0)
        {
            throw new JsonException("Mihomo log message did not contain a payload.");
        }

        return (level, message);
    }

    private static IReadOnlyList<ActiveConnection> ParseActiveConnections(JsonElement rootElement)
    {
        if (!rootElement.TryGetProperty("connections", out JsonElement connectionsElement)
            || connectionsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        List<ActiveConnection> connections = [];
        foreach (JsonElement connectionElement in connectionsElement.EnumerateArray())
        {
            connections.Add(ParseConnection(connectionElement));
        }

        return connections;
    }

    private ClientWebSocket CreateLocalWebSocket()
    {
        ClientWebSocket socket = new();
        socket.Options.Proxy = null;
        socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(20);
        string controllerSecret = _getControllerSecret();
        if (!string.IsNullOrWhiteSpace(controllerSecret))
        {
            socket.Options.SetRequestHeader("Authorization", $"Bearer {controllerSecret}");
        }

        return socket;
    }

    private Task ConnectLocalWebSocketAsync(
        ClientWebSocket socket,
        Uri uri,
        CancellationToken cancellationToken)
    {
        return _webSocketInvoker is null
            ? socket.ConnectAsync(uri, cancellationToken)
            : socket.ConnectAsync(uri, _webSocketInvoker, cancellationToken);
    }

    private Uri BuildWebSocketUri(string relativePath)
    {
        Uri httpUri = BuildUri(relativePath);
        UriBuilder builder = new(httpUri)
        {
            Scheme = httpUri.Scheme switch
            {
                "http" => "ws",
                "https" => "wss",
                _ => throw new InvalidOperationException("Mihomo controller URI must use HTTP or HTTPS."),
            },
        };
        return builder.Uri;
    }

    internal static async Task<byte[]?> ReceiveTextMessageAsync(
        WebSocket socket,
        CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[16 * 1024];
        using MemoryStream message = new();
        while (true)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await socket
                    .ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException exception) when (
                cancellationToken.IsCancellationRequested
                && !ExceptionGraphClassifier.IsProcessFatal(exception))
            {
                // ManagedWebSocket may wrap the socket-abort IOException in caller cancellation.
                // Normalize only this owned transport operation; preserve unrelated/fatal failures.
                throw new OperationCanceledException(cancellationToken);
            }
            if (result.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            if (result.MessageType != WebSocketMessageType.Text)
            {
                throw new InvalidDataException("Mihomo controller sent a non-text WebSocket message.");
            }

            if (message.Length + result.Count > MaximumStreamMessageBytes)
            {
                throw new InvalidDataException("Mihomo controller WebSocket message exceeded the size limit.");
            }

            await message.WriteAsync(buffer.AsMemory(0, result.Count), cancellationToken).ConfigureAwait(false);
            if (result.EndOfMessage)
            {
                return message.ToArray();
            }
        }
    }

    /// <summary>Projects one connection frame with the same budgets used by REST and the privileged broker.</summary>
    internal static async Task<(byte[] Content, int? OmittedCount)?> ReceiveConnectionMessageAsync(WebSocket socket, CancellationToken cancellationToken)
    {
        using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        await using ConnectionMessageStream stream = new(socket);
        try { return await MihomoConnectionResponseReader.ReadAsync(stream, deadline.Token).ConfigureAwait(false); }
        catch (JsonException) when (stream.Closed && stream.BytesRead == 0) { return null; }
    }

    // This stream owns one message boundary, while the caller retains the authenticated socket.
    private sealed class ConnectionMessageStream(WebSocket socket) : Stream
    {
        private bool _finished;
        internal bool Closed { get; private set; }
        internal long BytesRead { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (!_finished)
            {
                ValueWebSocketReceiveResult received = await socket.ReceiveAsync(buffer, cancellationToken).ConfigureAwait(false);
                if (received.MessageType == WebSocketMessageType.Close)
                {
                    Closed = true;
                    _finished = true;
                    if (BytesRead != 0) { throw new IOException("The connection message ended before its final frame."); }
                    return 0;
                }
                if (received.MessageType != WebSocketMessageType.Text) { throw new InvalidDataException("Expected a text connection frame."); }
                _finished = received.EndOfMessage;
                BytesRead += received.Count;
                if (received.Count != 0 || _finished) { return received.Count; }
            }
            return 0;
        }
    }
}
