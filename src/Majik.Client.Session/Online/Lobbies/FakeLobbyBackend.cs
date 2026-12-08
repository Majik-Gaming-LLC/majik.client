using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading.Channels;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Online.Lobbies;

/// <summary>One lobby as the <see cref="FakeLobbyNetwork"/> holds it.</summary>
public sealed record FakeLobbyState(string Id, string Owner, LobbyVisibility Visibility, string Bucket,
    IReadOnlyDictionary<string, string> Attributes, IReadOnlyCollection<string> Members, bool Locked);

/// <summary>
/// An in-memory lobby service shared by any number of users in one process (tests and the UI's
/// no-network preview). It behaves as the real service is understood to: lobbies of at most two
/// members, locked lobbies refuse joins and are not listed, the owner leaving destroys the lobby,
/// a link to a user waits until that user listens on the socket name, and a vanished user's
/// lobbies linger with it still a member. The switches model the service's unknowns and failures.
/// </summary>
public sealed class FakeLobbyNetwork
{
    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _lobbies = new();
    private readonly Dictionary<string, FakeLobbyBackend> _users = new();
    private readonly HashSet<string> _vanished = new();
    private readonly Dictionary<(string User, string Socket), Channel<IncomingPeer>> _listeners = new();
    private readonly List<(string LobbyId, string UserId)> _kicked = new();
    private readonly Dictionary<string, int> _joins = new();
    private int _nextUser;
    private int _pendingConnects;

    /// <summary>When true the service removes a member whose link closed (the spec's unverified
    /// case); by default a dropped guest stays a member.</summary>
    public bool RemoveMemberOnLinkClose { get; set; }

    /// <summary>When true every call fails as if the service could not be reached.</summary>
    public bool Unreachable { get; set; }

    /// <summary>When true every kick fails as if the service did not answer it.</summary>
    public bool FailKicks { get; set; }

    /// <summary>When true nobody is told of a join (a lost notice).</summary>
    public bool DropJoinNotices { get; set; }

    /// <summary>A new logged-in user ("user-1", "user-2", ...).</summary>
    public FakeLobbyBackend NewUser()
    {
        lock (_lock)
        {
            var user = new FakeLobbyBackend(this, $"user-{++_nextUser}");
            _users[user.LocalUserId] = user;
            return user;
        }
    }

    public FakeLobbyState? Lobby(string lobbyId)
    {
        lock (_lock) return _lobbies.TryGetValue(lobbyId, out var l) ? l.Snapshot() : null;
    }

    public IReadOnlyCollection<string> Members(string lobbyId)
    {
        lock (_lock) return _lobbies.TryGetValue(lobbyId, out var l) ? l.Members.ToArray() : [];
    }

    /// <summary>Every kick so far, in order.</summary>
    public IReadOnlyList<(string LobbyId, string UserId)> Kicked
    {
        get { lock (_lock) return _kicked.ToArray(); }
    }

    /// <summary>How many times the user joined a lobby.</summary>
    public int Joins(string userId)
    {
        lock (_lock) return _joins.GetValueOrDefault(userId);
    }

    /// <summary>Links waiting for their host to listen.</summary>
    public int PendingConnects => Volatile.Read(ref _pendingConnects);

    /// <summary>Removes a member as the service might on its own (no kick recorded).</summary>
    public void RemoveMember(string lobbyId, string userId)
    {
        lock (_lock) if (_lobbies.TryGetValue(lobbyId, out var l)) l.Members.Remove(userId);
    }

    /// <summary>Adds a member past every rule (a join racing the lock), telling the other members.</summary>
    public void AddMember(string lobbyId, string userId)
    {
        lock (_lock)
        {
            if (!_lobbies.TryGetValue(lobbyId, out var l) || !l.Members.Add(userId)) return;
            Announce(l, userId);
        }
    }

    /// <summary>The user's app was killed: it stops answering links, and its lobbies linger with
    /// it still a member until the service times them out (never, here).</summary>
    public void Vanish(string userId)
    {
        lock (_lock)
        {
            _vanished.Add(userId);
            foreach (var key in _listeners.Keys.Where(k => k.User == userId).ToList())
            {
                _listeners[key].Writer.TryComplete();
                _listeners.Remove(key);
            }
        }
    }

    private void Check()
    {
        if (Unreachable) throw new IOException("The lobby service cannot be reached.");
    }

    private void Announce(Entry lobby, string joined)
    {
        if (DropJoinNotices) return;
        foreach (var member in lobby.Members)
            if (member != joined && _users.TryGetValue(member, out var backend)) backend.Joins.Writer.TryWrite((lobby.Id, joined));
    }

    internal string Create(string user, LobbyVisibility v, string bucket, IReadOnlyDictionary<string, string> attributes)
    {
        Check();
        lock (_lock)
        {
            var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            var lobby = new Entry(id, user, v, bucket);
            foreach (var (k, value) in attributes) lobby.Attributes[k] = value;
            lobby.Members.Add(user);
            _lobbies[id] = lobby;
            return id;
        }
    }

    private Entry Owned(string user, string lobbyId)
    {
        if (!_lobbies.TryGetValue(lobbyId, out var lobby)) throw new LobbyUnavailableException("No such lobby.");
        if (lobby.Owner != user) throw new InvalidOperationException("Only the lobby's owner may change it.");
        return lobby;
    }

    internal void SetAttributes(string user, string lobbyId, IReadOnlyDictionary<string, string> attributes)
    {
        Check();
        lock (_lock)
        {
            var lobby = Owned(user, lobbyId);
            foreach (var (k, value) in attributes) lobby.Attributes[k] = value;
        }
    }

    internal void Lock(string user, string lobbyId)
    {
        Check();
        lock (_lock) Owned(user, lobbyId).Locked = true;
    }

    internal void Kick(string user, string lobbyId, string member)
    {
        Check();
        if (FailKicks) throw new IOException("The kick was not answered.");
        lock (_lock)
        {
            var lobby = Owned(user, lobbyId);
            if (member == user || !lobby.Members.Remove(member)) return;
            _kicked.Add((lobbyId, member));
        }
    }

    internal void Leave(string user, string lobbyId)
    {
        Check();
        lock (_lock)
        {
            if (!_lobbies.TryGetValue(lobbyId, out var lobby)) return;
            if (lobby.Owner == user) _lobbies.Remove(lobbyId);
            else lobby.Members.Remove(user);
        }
    }

    internal IReadOnlyList<LobbyListing> Search(string bucket)
    {
        Check();
        lock (_lock)
        {
            return _lobbies.Values
                .Where(l => l.Visibility == LobbyVisibility.Public && !l.Locked && l.Bucket == bucket)
                .Select(l => LobbyListing.FromAttributes(l.Id, l.Owner, l.Attributes))
                .OfType<LobbyListing>()
                .ToList();
        }
    }

    internal LobbyJoined Join(string user, string lobbyId)
    {
        Check();
        lock (_lock)
        {
            if (!_lobbies.TryGetValue(lobbyId, out var lobby)) throw new LobbyUnavailableException("No such lobby.");
            if (!lobby.Members.Contains(user))
            {
                if (lobby.Locked) throw new LobbyUnavailableException("The lobby is locked.");
                if (lobby.Members.Count >= 2) throw new LobbyUnavailableException("The lobby is full.");
                lobby.Members.Add(user);
                _joins[user] = _joins.GetValueOrDefault(user) + 1;
                Announce(lobby, user);
            }
            return new LobbyJoined(lobby.Id, lobby.Owner, new Dictionary<string, string>(lobby.Attributes));
        }
    }

    internal async IAsyncEnumerable<IncomingPeer> Accept(string user, string socket, [EnumeratorCancellation] CancellationToken ct)
    {
        Check();
        Channel<IncomingPeer> channel;
        lock (_lock)
        {
            if (_vanished.Contains(user)) yield break;
            channel = Channel.CreateUnbounded<IncomingPeer>();
            _listeners[(user, socket)] = channel;
        }
        try
        {
            while (true)
            {
                IncomingPeer peer;
                try { peer = await channel.Reader.ReadAsync(ct).ConfigureAwait(false); }
                catch (ChannelClosedException) { yield break; }
                yield return peer;
            }
        }
        finally
        {
            lock (_lock)
                if (_listeners.TryGetValue((user, socket), out var current) && current == channel) _listeners.Remove((user, socket));
            channel.Writer.TryComplete();
            while (channel.Reader.TryRead(out var left)) left.Stream.Dispose();
        }
    }

    internal async Task<Stream> Connect(string user, string host, string socket, CancellationToken ct)
    {
        Check();
        var waiting = false;
        try
        {
            while (true)
            {
                lock (_lock)
                {
                    if (!_vanished.Contains(host) && _listeners.TryGetValue((host, socket), out var listener))
                    {
                        var (guestEnd, hostEnd) = LoopbackStream.Pair();
                        Stream guest = RemoveMemberOnLinkClose ? new ClosingStream(guestEnd, () => DropMember(user, host)) : guestEnd;
                        if (listener.Writer.TryWrite(new IncomingPeer(hostEnd, user))) return guest;
                        guestEnd.Dispose();
                    }
                }
                if (!waiting)
                {
                    waiting = true;
                    Interlocked.Increment(ref _pendingConnects);
                }
                await Task.Delay(10, ct).ConfigureAwait(false); // real time: the link waits for a listener
            }
        }
        finally
        {
            if (waiting) Interlocked.Decrement(ref _pendingConnects);
        }
    }

    private void DropMember(string user, string host)
    {
        lock (_lock)
            foreach (var lobby in _lobbies.Values.Where(l => l.Owner == host)) lobby.Members.Remove(user);
    }

    private sealed class Entry(string id, string owner, LobbyVisibility visibility, string bucket)
    {
        public string Id { get; } = id;
        public string Owner { get; } = owner;
        public Dictionary<string, string> Attributes { get; } = new();
        public HashSet<string> Members { get; } = new();
        public bool Locked { get; set; }

        public FakeLobbyState Snapshot() =>
            new(Id, Owner, visibility, bucket, new Dictionary<string, string>(Attributes), Members.ToArray(), Locked);

        public LobbyVisibility Visibility => visibility;
        public string Bucket => bucket;
    }

    /// <summary>A stream that runs an action once when disposed.</summary>
    private sealed class ClosingStream(Stream inner, Action onClose) : Stream
    {
        private int _closed;
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken ct) => inner.FlushAsync(ct);
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => inner.ReadAsync(buffer, offset, count, ct);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => inner.ReadAsync(buffer, ct);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct) => inner.WriteAsync(buffer, offset, count, ct);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => inner.WriteAsync(buffer, ct);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _closed, 1) == 0)
            {
                inner.Dispose();
                onClose();
            }
            base.Dispose(disposing);
        }
    }
}

/// <summary>One user's view of a <see cref="FakeLobbyNetwork"/>.</summary>
public sealed class FakeLobbyBackend : ILobbyBackend
{
    private readonly FakeLobbyNetwork _network;

    internal FakeLobbyBackend(FakeLobbyNetwork network, string userId)
    {
        _network = network;
        LocalUserId = userId;
    }

    internal Channel<(string LobbyId, string UserId)> Joins { get; } = Channel.CreateUnbounded<(string, string)>();

    public string LocalUserId { get; }

    public ChannelReader<(string LobbyId, string UserId)> MemberJoins => Joins.Reader;

    public Task<string> CreateAsync(LobbyVisibility v, string bucket, IReadOnlyDictionary<string, string> attributes, CancellationToken ct) =>
        Run(() => _network.Create(LocalUserId, v, bucket, attributes), ct);

    public Task SetAttributesAsync(string lobbyId, IReadOnlyDictionary<string, string> attributes, CancellationToken ct) =>
        Run(() => _network.SetAttributes(LocalUserId, lobbyId, attributes), ct);

    public Task LockAsync(string lobbyId, CancellationToken ct) => Run(() => _network.Lock(LocalUserId, lobbyId), ct);

    public Task KickAsync(string lobbyId, string userId, CancellationToken ct) => Run(() => _network.Kick(LocalUserId, lobbyId, userId), ct);

    public Task LeaveAsync(string lobbyId, CancellationToken ct) => Run(() => _network.Leave(LocalUserId, lobbyId), ct);

    public IReadOnlyCollection<string> Members(string lobbyId) => _network.Members(lobbyId);

    /// <summary>Nothing to re-read: <see cref="Members"/> is the service's own list here.</summary>
    public Task LookForMemberAsync(string lobbyId, string userId, CancellationToken ct) => Task.CompletedTask;

    public Task<IReadOnlyList<LobbyListing>> SearchAsync(string bucket, CancellationToken ct) => Run(() => _network.Search(bucket), ct);

    public Task<LobbyJoined> JoinAsync(string lobbyId, CancellationToken ct) => Run(() => _network.Join(LocalUserId, lobbyId), ct);

    public IAsyncEnumerable<IncomingPeer> AcceptPeersAsync(string socketName, CancellationToken ct) => _network.Accept(LocalUserId, socketName, ct);

    public Task<Stream> ConnectPeerAsync(string hostUserId, string socketName, CancellationToken ct) =>
        _network.Connect(LocalUserId, hostUserId, socketName, ct);

    public ValueTask DisposeAsync()
    {
        Joins.Writer.TryComplete();
        return ValueTask.CompletedTask;
    }

    private static Task<T> Run<T>(Func<T> call, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromCanceled<T>(ct);
        try { return Task.FromResult(call()); }
        catch (Exception ex) { return Task.FromException<T>(ex); }
    }

    private static Task Run(Action call, CancellationToken ct) => Run<bool>(() => { call(); return true; }, ct);
}
