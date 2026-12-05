using System.Globalization;
using System.Runtime.CompilerServices;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Online.Lobbies;

/// <summary>
/// Hosts a game through a lobby. A lobby member is not yet a player: each member that joins has
/// <see cref="WireConstants.HandshakeTimeout"/> to open a link and send a <c>Hello</c> that
/// passes <see cref="Handshake.Check"/>; one that stays silent or is refused is kicked (its link
/// closed) and the lobby stays open, so a stranger cannot block a public game. A link is let
/// through only on this lobby's socket name and only from a current member other than the host;
/// once a guest is admitted the lobby is set <c>playing</c> and locked, other members are kicked,
/// and from then on only the admitted guest's links are let through (for resumes, whether or not
/// the service still lists it as a member). Disposing it leaves (destroys) the lobby.
/// </summary>
public sealed class LobbyHostTransport : IHostTransport
{
    private readonly ILobbyBackend _backend;
    private readonly TimeProvider _time;
    private readonly string _socket;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopToken;
    private readonly object _lock = new();
    private readonly Dictionary<string, CancellationTokenSource> _timers = new();
    private readonly Dictionary<string, List<Stream>> _links = new();
    private readonly HashSet<string> _kicked = new();
    private int _liveTimers;
    private string? _admitted;
    private int _disposed;

    private LobbyHostTransport(ILobbyBackend backend, TimeProvider time, LobbyInvite invite)
    {
        _backend = backend;
        _time = time;
        Invite = invite;
        _socket = LobbySocket.NameFor(invite.LobbyId);
        _stopToken = _stop.Token;
        _ = Task.Run(WatchMembersAsync);
    }

    /// <summary>Creates the lobby (listed when <paramref name="v"/> is public, with the host's
    /// cleaned name and the time it opened) and starts admitting members. <paramref name="code"/>
    /// is the join code the <see cref="OnlineHost"/> checks (pass the same one in
    /// <see cref="HostSettings.Code"/>). Throws <see cref="ArgumentException"/> for a name
    /// <see cref="Handshake.CleanName"/> rejects; a backend failure propagates.</summary>
    public static async Task<LobbyHostTransport> CreateAsync(ILobbyBackend backend, LobbyVisibility v, string hostName, string code,
        TimeProvider time, CancellationToken ct)
    {
        var name = Handshake.CleanName(hostName) ?? throw new ArgumentException("The host needs a name of 1 to 24 letters.", nameof(hostName));
        code = JoinCode.Normalize(code);
        var attributes = new Dictionary<string, string>
        {
            [LobbyAttributes.Code] = code,
            [LobbyAttributes.State] = LobbyAttributes.Open,
        };
        if (v == LobbyVisibility.Public)
        {
            attributes[LobbyAttributes.Name] = name;
            attributes[LobbyAttributes.Since] = time.GetUtcNow().UtcDateTime.ToString(LobbyAttributes.SinceFormat, CultureInfo.InvariantCulture);
        }
        var lobbyId = await backend.CreateAsync(v, LobbyBrowser.Bucket, attributes, ct).ConfigureAwait(false);
        return new LobbyHostTransport(backend, time, new LobbyInvite(lobbyId, code));
    }

    /// <summary>The lobby and its join code (for a private game, the text to send a friend).</summary>
    public LobbyInvite Invite { get; }

    /// <summary>Test seam: members waiting for their timer.</summary>
    internal int PendingMembersForTest { get { lock (_lock) return _timers.Count; } }

    /// <summary>Test seam: member timers created and not yet disposed.</summary>
    internal int LiveTimersForTest => Volatile.Read(ref _liveTimers);

    public async IAsyncEnumerable<IncomingPeer> AcceptAsync([EnumeratorCancellation] CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _stopToken);
        var peers = _backend.AcceptPeersAsync(_socket, linked.Token).GetAsyncEnumerator(linked.Token);
        try
        {
            while (true)
            {
                bool more;
                try { more = await peers.MoveNextAsync().ConfigureAwait(false); }
                catch (OperationCanceledException) when (linked.IsCancellationRequested) { yield break; }
                if (!more) yield break;
                var peer = peers.Current;
                if (!LetThrough(peer))
                {
                    try { await peer.Stream.DisposeAsync().ConfigureAwait(false); } catch { }
                    continue;
                }
                yield return peer;
            }
        }
        finally
        {
            try { await peers.DisposeAsync().ConfigureAwait(false); } catch { }
        }
    }

    /// <summary>The admitted guest once there is one; before that a current member other than
    /// the host. A pending member's link is remembered, to close it if the member is kicked.</summary>
    private bool LetThrough(IncomingPeer peer)
    {
        lock (_lock)
        {
            if (_disposed != 0) return false;
            if (_admitted != null) return peer.PeerId == _admitted;
            if (_kicked.Contains(peer.PeerId)) return false;
            if (peer.PeerId == _backend.LocalUserId || !_backend.Members(Invite.LobbyId).Contains(peer.PeerId)) return false;
            if (!_links.TryGetValue(peer.PeerId, out var links)) _links[peer.PeerId] = links = new List<Stream>();
            links.Add(peer.Stream);
            return true;
        }
    }

    public async ValueTask AdmittedAsync(string peerId)
    {
        List<string> others;
        lock (_lock)
        {
            // A member the timer just kicked (its handshake finished as it expired) is not admitted:
            // its links are closed and it is out of the lobby, so the lobby stays open.
            if (_admitted != null || _disposed != 0 || _kicked.Contains(peerId)) return;
            _admitted = peerId;
            if (_timers.Remove(peerId, out var timer)) timer.Cancel();
            _links.Remove(peerId);
            others = _timers.Keys.ToList();
        }
        var ct = _stopToken;
        try
        {
            await _backend.SetAttributesAsync(Invite.LobbyId, new Dictionary<string, string> { [LobbyAttributes.State] = LobbyAttributes.Playing }, ct)
                .ConfigureAwait(false);
        }
        catch (Exception) { }
        try { await _backend.LockAsync(Invite.LobbyId, ct).ConfigureAwait(false); } catch (Exception) { }
        foreach (var member in others.Concat(_backend.Members(Invite.LobbyId)).Distinct().ToList())
            if (member != peerId && member != _backend.LocalUserId) await KickAsync(member).ConfigureAwait(false);
    }

    public ValueTask RefusedAsync(string peerId)
    {
        lock (_lock) if (peerId == _admitted) return ValueTask.CompletedTask;
        return new ValueTask(KickAsync(peerId));
    }

    private async Task WatchMembersAsync()
    {
        try
        {
            await foreach (var (lobbyId, userId) in _backend.MemberJoins.ReadAllAsync(_stopToken).ConfigureAwait(false))
            {
                if (lobbyId != Invite.LobbyId || userId == _backend.LocalUserId) continue;
                bool kickNow;
                lock (_lock)
                {
                    if (_disposed != 0) return;
                    kickNow = _admitted != null;
                    if (!kickNow)
                    {
                        _kicked.Remove(userId); // a kicked user who joins again gets a new chance
                        if (_timers.Remove(userId, out var old)) old.Cancel();
                        var timer = new CancellationTokenSource();
                        _timers[userId] = timer;
                        Interlocked.Increment(ref _liveTimers);
                        // Started under the lock, so a member counted as pending has its clock running.
                        _ = ExpireAsync(userId, timer);
                    }
                }
                if (kickNow) await KickAsync(userId).ConfigureAwait(false);
            }
        }
        catch (Exception) when (_stopToken.IsCancellationRequested) { }
        catch (System.Threading.Channels.ChannelClosedException) { }
    }

    /// <summary>Kicks a member still not admitted after the handshake timeout. Owns
    /// <paramref name="timer"/>: whoever takes it out of the table cancels it, this disposes it.</summary>
    private async Task ExpireAsync(string userId, CancellationTokenSource timer)
    {
        try
        {
            try { await Task.Delay(WireConstants.HandshakeTimeout, _time, timer.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            lock (_lock)
            {
                if (!_timers.TryGetValue(userId, out var current) || current != timer) return;
            }
            await KickAsync(userId).ConfigureAwait(false);
        }
        finally
        {
            lock (_lock)
            {
                if (_timers.TryGetValue(userId, out var current) && current == timer) _timers.Remove(userId);
            }
            timer.Dispose();
            Interlocked.Decrement(ref _liveTimers);
        }
    }

    /// <summary>Closes the member's links and removes it from the lobby (never throws).</summary>
    private async Task KickAsync(string userId)
    {
        List<Stream>? links;
        lock (_lock)
        {
            if (_disposed != 0 || userId == _admitted) return;
            _kicked.Add(userId);
            if (_timers.Remove(userId, out var timer)) timer.Cancel();
            _links.Remove(userId, out links);
        }
        foreach (var link in links ?? [])
            try { await link.DisposeAsync().ConfigureAwait(false); } catch { }
        try { await _backend.KickAsync(Invite.LobbyId, userId, _stopToken).ConfigureAwait(false); }
        catch (Exception) { }
    }

    /// <summary>Stops admitting and leaves (destroys) the lobby. Links already handed out stay
    /// open until their own disposal.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (_lock)
        {
            if (_disposed != 0) return;
            _disposed = 1;
            // Cleared before cancelling: a cancelled timer's task may run inline and look itself up.
            var timers = _timers.Values.ToList();
            _timers.Clear();
            foreach (var timer in timers) timer.Cancel();
            _links.Clear();
        }
        _stop.Cancel();
        _stop.Dispose();
        try { await _backend.LeaveAsync(Invite.LobbyId, CancellationToken.None).ConfigureAwait(false); }
        catch (Exception) { }
    }
}
