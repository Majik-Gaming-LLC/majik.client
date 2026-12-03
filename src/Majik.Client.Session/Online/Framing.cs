using System.Buffers.Binary;

namespace Majik.Client.Session.Online;

/// <summary>
/// Frames on a byte stream: a 4-byte big-endian length, then that many bytes of UTF-8 JSON.
/// The length is checked against the cap before anything is allocated (a hostile peer can
/// announce gigabytes).
/// </summary>
public static class Framing
{
    /// <summary>Writes one frame in a single write (header and payload together) and flushes.</summary>
    public static async ValueTask WriteAsync(Stream stream, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        if (payload.Length == 0) throw new ArgumentException("A frame is never empty.", nameof(payload));
        var buffer = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)payload.Length);
        payload.CopyTo(buffer.AsMemory(4));
        await stream.WriteAsync(buffer, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Reads one frame. Null at a clean end of stream between frames; a
    /// <see cref="ProtocolException"/> for an end mid-frame, a zero length or one over
    /// <paramref name="maxBytes"/>.</summary>
    public static async ValueTask<byte[]?> ReadAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        var header = new byte[4];
        var first = await stream.ReadAsync(header.AsMemory(0, 1), ct).ConfigureAwait(false);
        if (first == 0) return null;
        try
        {
            await stream.ReadExactlyAsync(header.AsMemory(1, 3), ct).ConfigureAwait(false);
            var length = BinaryPrimitives.ReadUInt32BigEndian(header);
            if (length == 0) throw new ProtocolException("Empty frame.");
            if (length > (uint)maxBytes) throw new ProtocolException($"Frame of {length} bytes is over the {maxBytes}-byte limit.");
            var payload = new byte[length];
            await stream.ReadExactlyAsync(payload, ct).ConfigureAwait(false);
            return payload;
        }
        catch (EndOfStreamException ex)
        {
            throw new ProtocolException("The stream ended in the middle of a frame.", ex);
        }
    }
}
