#nullable enable
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Epic.OnlineServices;
using Epic.OnlineServices.P2P;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Online.Eos;

/// <summary>
/// The peer-to-peer side of one runtime, on the EOS thread: listens per socket name (a request
/// on any other socket is refused), opens links, and pumps packets between Epic and the
/// <see cref="EosP2PStream"/>s. Application bytes go reliable and ordered on channel 0. A link is
/// opened by sending one empty-content marker on channel 1, which the receiver drops: Epic has no
/// connect call, a first packet is the request. Every member except the async wrappers runs on
/// the EOS thread.
/// </summary>
internal sealed class EosP2PHub
{
    private const byte DataChannel = 0;
    private const byte OpenChannel = 1;
    private static readonly TimeSpan RetryOpen = TimeSpan.FromMilliseconds(500);

    private readonly P2PInterface _p2p;
    private readonly ProductUserId _local;
    private readonly Dictionary<string, Channel<IncomingPeer>> _listeners = new();
    private readonly Dictionary<(string User, string Socket), Link> _links = new();
    private readonly byte[] _receive = new byte[P2PInterface.MAX_PACKET_SIZE];
    private readonly ulong[] _notifications;
    private long _limitExceeded;
    private int _lastRelayed = -1;

    public EosP2PHub(P2PInterface p2p, ProductUserId local)
    {
        _p2p = p2p;
        _local = local;
        var request = new AddNotifyPeerConnectionRequestOptions { LocalUserId = local, SocketId = null };
        var established = new AddNotifyPeerConnectionEstablishedOptions { LocalUserId = local, SocketId = null };
        var closed = new AddNotifyPeerConnectionClosedOptions { LocalUserId = local, SocketId = null };
        var interrupted = new AddNotifyPeerConnectionInterruptedOptions { LocalUserId = local, SocketId = null };
        _notifications =
        [
            p2p.AddNotifyPeerConnectionRequest(ref request, null, (ref OnIncomingConnectionRequestInfo i) => OnRequest(i.RemoteUserId, i.SocketId)),
            p2p.AddNotifyPeerConnectionEstablished(ref established, null,
                (ref OnPeerConnectionEstablishedInfo i) => OnEstablished(i.RemoteUserId, i.SocketId, i.NetworkType)),
            p2p.AddNotifyPeerConnectionClosed(ref closed, null, (ref OnRemoteConnectionClosedInfo i) => OnClosed(i.RemoteUserId, i.SocketId, i.Reason)),
            p2p.AddNotifyPeerConnectionInterrupted(ref interrupted, null, (ref OnPeerConnectionInterruptedInfo i) => OnInterrupted(i.RemoteUserId, i.SocketId)),
        ];
    }

    public long LimitExceeded => Interlocked.Read(ref _limitExceeded);

    public bool? LastRelayed => Volatile.Read(ref _lastRelayed) switch { 1 => true, 0 => false, _ => null };

    private sealed class Link(EosP2PStream stream, ProductUserId remote, string socket)
    {
        public EosP2PStream Stream { get; } = stream;
        public ProductUserId Remote { get; } = remote;
        public string Socket { get; } = socket;

        /// <summary>An outgoing link not yet established: completed when it is.</summary>
        public TaskCompletionSource<Stream>? Opening { get; set; }

        public long RetryAt { get; set; }
    }

    /// <summary>Peers that open links on <paramref name="socketName"/> until <paramref name="ct"/>.</summary>
    public async IAsyncEnumerable<IncomingPeer> AcceptAsync(EosRuntime runtime, string socketName, [EnumeratorCancellation] CancellationToken ct)
    {
        var channel = Channel.CreateUnbounded<IncomingPeer>();
        await runtime.RunAsync(() => _listeners[socketName] = channel).ConfigureAwait(false);
        try
        {
            while (true)
            {
                IncomingPeer peer;
                try { peer = await channel.Reader.ReadAsync(ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { yield break; }
                catch (ChannelClosedException) { yield break; }
                yield return peer;
            }
        }
        finally
        {
            EosRuntime.Post(() =>
            {
                if (_listeners.TryGetValue(socketName, out var current) && current == channel) _listeners.Remove(socketName);
                channel.Writer.TryComplete();
                while (channel.Reader.TryRead(out var left)) left.Stream.Dispose();
            });
        }
    }

    /// <summary>Opens a link to <paramref name="remoteUserId"/> on <paramref name="socketName"/>
    /// and completes once Epic reports it established; until then (or <paramref name="ct"/>) a
    /// refused or failed attempt is retried every half second.</summary>
    public Task<Stream> ConnectAsync(string remoteUserId, string socketName, CancellationToken ct)
    {
        var opening = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
        Link? link = null;
        EosRuntime.Post(() =>
        {
            try
            {
                if (ct.IsCancellationRequested) { opening.TrySetCanceled(ct); return; }
                var remote = ProductUserId.FromString(remoteUserId);
                if (remote == null || !remote.IsValid()) throw new ArgumentException("Not a user id.", nameof(remoteUserId));
                var key = (remoteUserId, socketName);
                if (_links.Remove(key, out var old)) old.Stream.RemoteClosed(new IOException("The link was replaced."));
                link = new Link(new EosP2PStream(remoteUserId, socketName, EosThread.Wake), remote, socketName) { Opening = opening };
                _links[key] = link;
                SendOpen(link);
            }
            catch (Exception ex) { opening.TrySetException(ex); }
        });
        var registration = ct.Register(() => EosRuntime.Post(() =>
        {
            if (link == null || link.Opening != opening) return;
            if (_links.TryGetValue((link.Stream.RemoteUserId, link.Socket), out var current) && current == link)
            {
                _links.Remove((link.Stream.RemoteUserId, link.Socket));
                Close(link.Remote, link.Socket);
            }
            link.Opening = null;
            opening.TrySetCanceled(ct);
        }));
        _ = opening.Task.ContinueWith(_ => registration.Dispose(), TaskScheduler.Default);
        return opening.Task;
    }

    private void SendOpen(Link link)
    {
        var options = new SendPacketOptions
        {
            LocalUserId = _local, RemoteUserId = link.Remote, SocketId = new SocketId { SocketName = link.Socket },
            Channel = OpenChannel, Data = new ArraySegment<byte>([0]), AllowDelayedDelivery = true,
            Reliability = PacketReliability.ReliableOrdered,
        };
        var r = _p2p.SendPacket(ref options);
        link.RetryAt = r == Result.Success ? 0 : Stopwatch.GetTimestamp() + (long)(RetryOpen.TotalSeconds * Stopwatch.Frequency);
    }

    private void OnRequest(ProductUserId remote, SocketId? socketId)
    {
        var socket = socketId?.SocketName ?? "";
        if (!_listeners.TryGetValue(socket, out var listener))
        {
            Close(remote, socket); // not a socket this user listens on: refused
            return;
        }
        var options = new AcceptConnectionOptions { LocalUserId = _local, RemoteUserId = remote, SocketId = new SocketId { SocketName = socket } };
        if (_p2p.AcceptConnection(ref options) != Result.Success) return;
        var user = remote.ToString();
        if (_links.Remove((user, socket), out var old)) old.Stream.RemoteClosed(new IOException("The link was replaced."));
        var link = new Link(new EosP2PStream(user, socket, EosThread.Wake), remote, socket);
        _links[(user, socket)] = link;
        if (!listener.Writer.TryWrite(new IncomingPeer(link.Stream, user)))
        {
            _links.Remove((user, socket));
            Close(remote, socket);
        }
    }

    private void OnEstablished(ProductUserId remote, SocketId? socketId, NetworkConnectionType network)
    {
        var relayed = network == NetworkConnectionType.RelayedConnection;
        Volatile.Write(ref _lastRelayed, relayed ? 1 : 0);
        if (!_links.TryGetValue((remote.ToString(), socketId?.SocketName ?? ""), out var link)) return;
        link.Stream.Relayed = relayed;
        var opening = link.Opening;
        link.Opening = null;
        opening?.TrySetResult(link.Stream);
    }

    private void OnClosed(ProductUserId remote, SocketId? socketId, ConnectionClosedReason reason)
    {
        // A link this side closed was already forgotten; its late notice must not end a newer
        // link to the same user and socket (a resume).
        if (reason == ConnectionClosedReason.ClosedByLocalUser) return;
        var key = (remote.ToString(), socketId?.SocketName ?? "");
        if (!_links.TryGetValue(key, out var link)) return;
        if (link.Opening != null)
        {
            link.RetryAt = Stopwatch.GetTimestamp() + (long)(RetryOpen.TotalSeconds * Stopwatch.Frequency);
            return;
        }
        _links.Remove(key);
        link.Stream.RemoteClosed(null);
    }

    private void OnInterrupted(ProductUserId remote, SocketId? socketId)
    {
        var key = (remote.ToString(), socketId?.SocketName ?? "");
        if (!_links.TryGetValue(key, out var link) || link.Opening != null) return;
        _links.Remove(key);
        Close(link.Remote, link.Socket);
        link.Stream.RemoteClosed(new IOException("The link was interrupted."));
    }

    private void Close(ProductUserId remote, string socket)
    {
        var options = new CloseConnectionOptions { LocalUserId = _local, RemoteUserId = remote, SocketId = new SocketId { SocketName = socket } };
        _p2p.CloseConnection(ref options);
    }

    /// <summary>One tick: deliver received packets, send queued ones, retry opens, close disposed links.</summary>
    public void Pump()
    {
        Receive();
        Send();
    }

    private void Receive()
    {
        var options = new ReceivePacketOptions { LocalUserId = _local, MaxDataSizeBytes = (uint)_receive.Length };
        while (true)
        {
            ProductUserId peer = null!;
            var socket = new SocketId();
            var r = _p2p.ReceivePacket(ref options, ref peer, ref socket, out var channel, new ArraySegment<byte>(_receive), out var length);
            if (r != Result.Success) return; // NotFound: nothing waiting
            if (channel != DataChannel || peer == null) continue;
            if (_links.TryGetValue((peer.ToString(), socket.SocketName ?? ""), out var link))
                link.Stream.Deliver(_receive.AsSpan(0, (int)length));
        }
    }

    private void Send()
    {
        var now = Stopwatch.GetTimestamp();
        var blocked = false;
        foreach (var (key, link) in _links.ToArray())
        {
            if (link.Opening != null)
            {
                if (link.RetryAt != 0 && now >= link.RetryAt) SendOpen(link);
                continue;
            }
            var outcome = SendOutcome.Drained;
            if (!blocked)
            {
                outcome = link.Stream.SendPending(packet => SendData(link, packet));
                if (outcome == SendOutcome.Blocked)
                {
                    Interlocked.Increment(ref _limitExceeded);
                    blocked = true; // Epic's queue is shared: wait for the next tick
                }
            }
            if (outcome == SendOutcome.Failed || (outcome == SendOutcome.Drained && link.Stream.CloseRequested))
            {
                _links.Remove(key);
                Close(link.Remote, link.Socket);
            }
        }
    }

    private Result SendData(Link link, ReadOnlyMemory<byte> packet)
    {
        if (!MemoryMarshal.TryGetArray(packet, out var segment)) segment = new ArraySegment<byte>(packet.ToArray());
        var options = new SendPacketOptions
        {
            LocalUserId = _local, RemoteUserId = link.Remote, SocketId = new SocketId { SocketName = link.Socket },
            Channel = DataChannel, Data = segment, AllowDelayedDelivery = true, Reliability = PacketReliability.ReliableOrdered,
        };
        return _p2p.SendPacket(ref options);
    }

    /// <summary>Closes every link and stops listening (the runtime is going away).</summary>
    public void Shutdown()
    {
        _p2p.RemoveNotifyPeerConnectionRequest(_notifications[0]);
        _p2p.RemoveNotifyPeerConnectionEstablished(_notifications[1]);
        _p2p.RemoveNotifyPeerConnectionClosed(_notifications[2]);
        _p2p.RemoveNotifyPeerConnectionInterrupted(_notifications[3]);
        foreach (var link in _links.Values)
        {
            Close(link.Remote, link.Socket);
            link.Opening?.TrySetException(new IOException("The online service was shut down."));
            link.Stream.RemoteClosed(new IOException("The online service was shut down."));
        }
        _links.Clear();
        foreach (var listener in _listeners.Values) listener.Writer.TryComplete();
        _listeners.Clear();
    }
}
