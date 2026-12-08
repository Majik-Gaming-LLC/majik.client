using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Majik.Client.Session.Online.Transport;

/// <summary>
/// An in-memory transport: a host and any number of guests in one process, for tests and UI
/// runs without sockets. Each guest transport is one peer (its <see cref="IncomingPeer.PeerId"/>
/// stays the same across its reconnects, as a lobby member's would); every
/// <see cref="IGuestTransport.ConnectAsync"/> opens a fresh duplex stream.
/// </summary>
public static class LoopbackTransport
{
    public static (LoopbackHost Host, Func<IGuestTransport> NewGuest) Create()
    {
        var host = new LoopbackHost();
        var next = 0;
        return (host, () => new LoopbackGuest(host, $"loopback-{Interlocked.Increment(ref next)}"));
    }

    private sealed class LoopbackGuest(LoopbackHost host, string peerId) : IGuestTransport
    {
        public Task<Stream> ConnectAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var (guestEnd, hostEnd) = LoopbackStream.Pair();
            if (!host.Offer(new IncomingPeer(hostEnd, peerId)))
            {
                guestEnd.Dispose();
                hostEnd.Dispose();
                throw new OnlineConnectException(LoopbackHost.Gone);
            }
            return Task.FromResult<Stream>(guestEnd);
        }
    }
}

/// <summary>The host's side of a <see cref="LoopbackTransport"/>.</summary>
public sealed class LoopbackHost : IHostTransport
{
    internal const string Gone = "That game is no longer available.";

    private readonly Channel<IncomingPeer> _incoming = Channel.CreateUnbounded<IncomingPeer>();

    internal bool Offer(IncomingPeer peer) => _incoming.Writer.TryWrite(peer);

    public async IAsyncEnumerable<IncomingPeer> AcceptAsync([EnumeratorCancellation] CancellationToken ct)
    {
        while (true)
        {
            IncomingPeer peer;
            try { peer = await _incoming.Reader.ReadAsync(ct).ConfigureAwait(false); }
            catch (Exception ex) when (ex is ChannelClosedException or OperationCanceledException) { yield break; }
            yield return peer;
        }
    }

    public bool TryAdmit(string peerId) => true;

    public ValueTask AdmittedAsync(string peerId) => ValueTask.CompletedTask;

    public ValueTask RefusedAsync(string peerId) => ValueTask.CompletedTask;

    /// <summary>Stops accepting; a guest connecting afterwards fails, and streams offered but not
    /// yet accepted are closed.</summary>
    public ValueTask DisposeAsync()
    {
        _incoming.Writer.TryComplete();
        while (_incoming.Reader.TryRead(out var peer)) peer.Stream.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>One end of an in-memory duplex link. Disposing either end cuts the link: the other
/// end reads end of stream and its writes fail with <see cref="IOException"/>, as a closed socket
/// would.</summary>
internal sealed class LoopbackStream : Stream
{
    private readonly Link _link;
    private readonly Channel<byte[]> _in;
    private readonly Channel<byte[]> _out;
    private byte[] _current = [];
    private int _offset;

    private LoopbackStream(Link link, Channel<byte[]> input, Channel<byte[]> output)
    {
        _link = link;
        _in = input;
        _out = output;
    }

    public static (LoopbackStream A, LoopbackStream B) Pair()
    {
        var ab = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        var ba = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
        var link = new Link(ab, ba);
        return (new LoopbackStream(link, ba, ab), new LoopbackStream(link, ab, ba));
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

    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => ReadAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (buffer.Length == 0) return 0;
        while (_offset >= _current.Length)
        {
            if (_link.IsCut && !_in.Reader.TryPeek(out _)) return 0;
            try
            {
                if (!await _in.Reader.WaitToReadAsync(ct).ConfigureAwait(false)) return 0;
            }
            catch (ChannelClosedException) { return 0; }
            if (!_in.Reader.TryRead(out var next)) continue;
            (_current, _offset) = (next, 0);
        }
        var n = Math.Min(buffer.Length, _current.Length - _offset);
        _current.AsMemory(_offset, n).CopyTo(buffer);
        _offset += n;
        return n;
    }

    public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => WriteAsync(buffer.AsMemory(offset, count), ct).AsTask();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (buffer.Length == 0) return ValueTask.CompletedTask;
        if (_link.IsCut || !_out.Writer.TryWrite(buffer.ToArray())) throw new IOException("The link was closed.");
        return ValueTask.CompletedTask;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _link.Cut();
        base.Dispose(disposing);
    }

    private sealed class Link(Channel<byte[]> ab, Channel<byte[]> ba)
    {
        private int _cut;

        public bool IsCut => Volatile.Read(ref _cut) != 0;

        public void Cut()
        {
            if (Interlocked.Exchange(ref _cut, 1) != 0) return;
            ab.Writer.TryComplete();
            ba.Writer.TryComplete();
        }
    }
}
