using System.Buffers.Binary;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace ClashSharp.ServiceProtocol;

/// <summary>Reads and writes strict length-prefixed JSON service IPC frames.</summary>
public static class MihomoServiceIpcFrameCodec
{
    private const int HeaderLength = sizeof(int);

    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        AllowDuplicateProperties = false,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16,
    };

    /// <summary>Checks a controller payload using the wire encoder with space reserved for its response envelope.</summary>
    public static bool FitsControllerFrame(MihomoServiceIpcProxyRuntimeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return JsonSerializer.SerializeToUtf8Bytes(snapshot, SerializerOptions).Length <= MihomoServiceIpcProtocol.MaximumFrameBytes - 64 * 1024;
    }

    /// <summary>Writes one request frame and flushes the supplied stream.</summary>
    /// <param name="stream">Connected duplex pipe stream.</param>
    /// <param name="request">Request to encode.</param>
    /// <param name="cancellationToken">Cancels the pending write.</param>
    public static Task WriteRequestAsync(
        Stream stream,
        MihomoServiceIpcRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WriteAsync(stream, request, cancellationToken);
    }

    /// <summary>Writes one response frame and flushes the supplied stream.</summary>
    /// <param name="stream">Connected duplex pipe stream.</param>
    /// <param name="response">Response to encode.</param>
    /// <param name="cancellationToken">Cancels the pending write.</param>
    public static Task WriteResponseAsync(
        Stream stream,
        MihomoServiceIpcResponse response,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        return WriteAsync(stream, response, cancellationToken);
    }

    /// <summary>Reads exactly one request frame.</summary>
    /// <param name="stream">Connected duplex pipe stream.</param>
    /// <param name="cancellationToken">Cancels the pending read.</param>
    /// <returns>The decoded request.</returns>
    public static Task<MihomoServiceIpcRequest> ReadRequestAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        return ReadAsync<MihomoServiceIpcRequest>(stream, cancellationToken);
    }

    /// <summary>Reads exactly one response frame.</summary>
    /// <param name="stream">Connected duplex pipe stream.</param>
    /// <param name="cancellationToken">Cancels the pending read.</param>
    /// <returns>The decoded response.</returns>
    public static Task<MihomoServiceIpcResponse> ReadResponseAsync(
        Stream stream,
        CancellationToken cancellationToken)
    {
        return ReadAsync<MihomoServiceIpcResponse>(stream, cancellationToken);
    }

    private static async Task WriteAsync<T>(
        Stream stream,
        T value,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(value, SerializerOptions);
        if (payload.Length is <= 0 or > MihomoServiceIpcProtocol.MaximumFrameBytes)
        {
            throw new InvalidDataException("The service IPC frame exceeds its size limit.");
        }

        byte[] header = new byte[HeaderLength];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<T> ReadAsync<T>(
        Stream stream,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        byte[] header = new byte[HeaderLength];
        await ReadExactlyAsync(stream, header, cancellationToken).ConfigureAwait(false);
        int payloadLength = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (payloadLength is <= 0 or > MihomoServiceIpcProtocol.MaximumFrameBytes)
        {
            throw new InvalidDataException("The service IPC frame has an invalid size.");
        }

        byte[] payload = new byte[payloadLength];
        await ReadExactlyAsync(stream, payload, cancellationToken).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize<T>(payload, SerializerOptions)
                ?? throw new InvalidDataException("The service IPC frame is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The service IPC frame is invalid.", exception);
        }
    }

    private static async Task ReadExactlyAsync(
        Stream stream,
        Memory<byte> buffer,
        CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer[offset..], cancellationToken)
                .ConfigureAwait(false);
            if (read == 0)
            {
                throw new EndOfStreamException("The service IPC frame ended unexpectedly.");
            }

            offset += read;
        }
    }
}
