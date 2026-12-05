namespace Majik.Client.Session.Online.Lobbies;

/// <summary>Splits a write into peer-to-peer packets: Epic's P2P service carries at most
/// <see cref="MaxPacketSize"/> bytes a packet (<c>P2PInterface.MAX_PACKET_SIZE</c>). Packets go
/// reliable and ordered on one channel, so they need no header: the receiver appends them in turn
/// (<see cref="ReassemblyBuffer"/>).</summary>
public static class PacketChunker
{
    public const int MaxPacketSize = 1170;

    /// <summary>Consecutive slices of <paramref name="data"/>, each at most <paramref name="max"/>
    /// bytes (none for empty data). The slices share <paramref name="data"/>'s memory.</summary>
    public static IEnumerable<ReadOnlyMemory<byte>> Split(ReadOnlyMemory<byte> data, int max = MaxPacketSize)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(max, 1);
        return Slices(data, max);
    }

    private static IEnumerable<ReadOnlyMemory<byte>> Slices(ReadOnlyMemory<byte> data, int max)
    {
        for (var offset = 0; offset < data.Length; offset += max)
            yield return data.Slice(offset, Math.Min(max, data.Length - offset));
    }
}

/// <summary>
/// The receive side of a peer-to-peer stream: the network thread appends each packet's bytes in
/// order, and one reader reads them back as a byte stream. <see cref="Complete"/> ends it: with no
/// error the reader drains what arrived and then reads end of stream; with an error a pending and
/// every later read throws it. Thread-safe: one appender, one reader.
/// </summary>
public sealed class ReassemblyBuffer
{
    private readonly object _lock = new();
    private readonly Queue<byte[]> _packets = new();
    private byte[]? _current;
    private int _offset;
    private bool _completed;
    private Exception? _error;
    private TaskCompletionSource? _waiter;

    /// <summary>Adds one packet's bytes (copied). Ignored once completed.</summary>
    public void Append(ReadOnlySpan<byte> packet)
    {
        if (packet.IsEmpty) return;
        TaskCompletionSource? wake;
        lock (_lock)
        {
            if (_completed) return;
            _packets.Enqueue(packet.ToArray());
            wake = _waiter;
            _waiter = null;
        }
        wake?.TrySetResult();
    }

    /// <summary>Ends the stream: <paramref name="error"/> null is a clean close (end of stream
    /// after the buffered bytes); otherwise reads throw it. Only the first call counts.</summary>
    public void Complete(Exception? error)
    {
        TaskCompletionSource? wake;
        lock (_lock)
        {
            if (_completed) return;
            _completed = true;
            _error = error;
            wake = _waiter;
            _waiter = null;
        }
        wake?.TrySetResult();
    }

    /// <summary>Reads up to <paramref name="buffer"/>'s length, waiting for at least one byte;
    /// 0 at end of stream. A cancelled read takes nothing.</summary>
    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct)
    {
        if (buffer.Length == 0) return 0;
        while (true)
        {
            Task wait;
            lock (_lock)
            {
                if (_error != null) throw Rethrowable(_error);
                var n = Take(buffer.Span);
                if (n > 0) return n;
                if (_completed) return 0;
                _waiter ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                wait = _waiter.Task;
            }
            await wait.WaitAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Copies buffered bytes into <paramref name="target"/> (under the lock).</summary>
    private int Take(Span<byte> target)
    {
        var copied = 0;
        while (copied < target.Length)
        {
            if (_current == null || _offset >= _current.Length)
            {
                if (!_packets.TryDequeue(out _current)) { _current = null; break; }
                _offset = 0;
            }
            var n = Math.Min(target.Length - copied, _current.Length - _offset);
            _current.AsSpan(_offset, n).CopyTo(target[copied..]);
            _offset += n;
            copied += n;
        }
        return copied;
    }

    private static Exception Rethrowable(Exception error) =>
        error is IOException io ? new IOException(io.Message, io) : new IOException(error.Message, error);
}
