#nullable enable
using System.Collections.Concurrent;
using Epic.OnlineServices;
using Majik.Client.Session.Online.Lobbies;

namespace Majik.Client.Online.Eos;

/// <summary>What one <see cref="EosP2PStream.SendPending"/> pass achieved.</summary>
internal enum SendOutcome
{
    /// <summary>Everything queued went out.</summary>
    Drained,

    /// <summary>Epic's outgoing queue is full (<c>LimitExceeded</c>): try again next tick.</summary>
    Blocked,

    /// <summary>A send failed for good: the stream is ended.</summary>
    Failed,
}

/// <summary>
/// A byte stream over one peer-to-peer link (one remote user, one socket name). Writes are split
/// into packets of at most <see cref="PacketChunker.MaxPacketSize"/> bytes and queued; the EOS
/// thread sends them reliable and ordered on one channel (<see cref="SendPending"/>, retrying a
/// packet Epic refused with <c>LimitExceeded</c> on the next tick). Received packets are appended
/// to a <see cref="ReassemblyBuffer"/> by the EOS thread (<see cref="Deliver"/>). The link closing
/// or being interrupted ends the stream: reads drain then return 0, writes throw
/// <see cref="IOException"/>. Disposing asks the EOS thread to close the link once the bytes
/// already written are sent. No member touches an EOS handle.
/// </summary>
public sealed class EosP2PStream : Stream
{
    private readonly ConcurrentQueue<ReadOnlyMemory<byte>> _outgoing = new();
    private readonly ReassemblyBuffer _incoming = new();
    private readonly Action _wake;
    private volatile bool _ended;
    private volatile bool _disposed;

    internal EosP2PStream(string remoteUserId, string socketName, Action wake)
    {
        RemoteUserId = remoteUserId;
        SocketName = socketName;
        _wake = wake;
    }

    public string RemoteUserId { get; }

    public string SocketName { get; }

    /// <summary>Whether Epic carried the link through its relay (null until established).</summary>
    public bool? Relayed { get; internal set; }

    /// <summary>Disposed locally: the EOS thread closes the link once the queue is sent.</summary>
    internal bool CloseRequested => _disposed;

    /// <summary>Ended by the link (closed, interrupted or a failed send).</summary>
    internal bool Ended => _ended;

    /// <summary>EOS thread: sends queued packets until the queue is empty or Epic refuses one.</summary>
    internal SendOutcome SendPending(Func<ReadOnlyMemory<byte>, Result> send)
    {
        if (_ended) return SendOutcome.Failed;
        while (_outgoing.TryPeek(out var packet))
        {
            var result = send(packet);
            if (result == Result.LimitExceeded) return SendOutcome.Blocked;
            if (result != Result.Success)
            {
                Fail(new IOException($"The link failed to send ({result})."));
                return SendOutcome.Failed;
            }
            _outgoing.TryDequeue(out _);
        }
        return SendOutcome.Drained;
    }

    /// <summary>EOS thread: one received packet's bytes.</summary>
    internal void Deliver(ReadOnlySpan<byte> packet) => _incoming.Append(packet);

    /// <summary>EOS thread: the link closed (<paramref name="error"/> null: end of stream) or
    /// was interrupted (an error).</summary>
    internal void RemoteClosed(Exception? error)
    {
        _ended = true;
        _incoming.Complete(error);
    }

    private void Fail(Exception error)
    {
        _ended = true;
        _incoming.Complete(error);
    }

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override int Read(byte[] buffer, int offset, int count) =>
        ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => _incoming.ReadAsync(buffer, ct);

    public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) =>
        WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

    /// <summary>Queues the bytes (copied) and wakes the EOS thread; does not wait for delivery.</summary>
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_ended) throw new IOException("The link was closed.");
        if (buffer.IsEmpty) return ValueTask.CompletedTask;
        ReadOnlyMemory<byte> copy = buffer.ToArray();
        foreach (var packet in PacketChunker.Split(copy)) _outgoing.Enqueue(packet);
        _wake();
        return ValueTask.CompletedTask;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _incoming.Complete(null);
            _wake();
        }
        base.Dispose(disposing);
    }
}
