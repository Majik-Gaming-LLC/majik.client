using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Online.Lobbies;

/// <summary>
/// Joins a game through its lobby. The first <see cref="ConnectAsync"/> joins the lobby and opens
/// a link to its host; later calls (resumes) only open a new link. A host that does not accept
/// the link within <see cref="OnlineGuest.ConnectTimeout"/> (its app was killed and the lobby
/// lingers) fails with <paramref name="noLongerAvailable"/>, as does a lobby that is gone, full
/// or locked; the guest then leaves the lobby. Any other service failure fails with
/// <paramref name="unreachable"/>. The texts come from the UI's copy, so this layer names none.
/// Disposing it leaves the lobby.
/// </summary>
public sealed class LobbyGuestTransport(ILobbyBackend backend, string lobbyId, TimeProvider time, string noLongerAvailable, string unreachable)
    : IGuestTransport, IAsyncDisposable
{
    private readonly string _socket = LobbySocket.NameFor(lobbyId);
    private string? _host;
    private bool _joined;

    public string LobbyId { get; } = lobbyId;

    public async Task<Stream> ConnectAsync(CancellationToken ct)
    {
        var first = _host == null;
        var host = _host ?? await JoinAsync(ct).ConfigureAwait(false);
        using var timeout = new CancellationTokenSource(OnlineGuest.ConnectTimeout, time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        try
        {
            var stream = await backend.ConnectPeerAsync(host, _socket, linked.Token).ConfigureAwait(false);
            _host = host;
            return stream;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            if (first) await LeaveAsync().ConfigureAwait(false);
            throw new OnlineConnectException(ex is OperationCanceledException or LobbyUnavailableException ? noLongerAvailable : unreachable, ex);
        }
    }

    private async Task<string> JoinAsync(CancellationToken ct)
    {
        LobbyJoined joined;
        try { joined = await backend.JoinAsync(LobbyId, ct).ConfigureAwait(false); }
        catch (LobbyUnavailableException ex) { throw new OnlineConnectException(noLongerAvailable, ex); }
        catch (Exception ex) when (!ct.IsCancellationRequested) { throw new OnlineConnectException(unreachable, ex); }
        _joined = true;
        if (!backend.Members(LobbyId).Contains(joined.HostUserId))
        {
            await LeaveAsync().ConfigureAwait(false);
            throw new OnlineConnectException(noLongerAvailable);
        }
        return joined.HostUserId;
    }

    private async Task LeaveAsync()
    {
        if (!_joined) return;
        _joined = false;
        try { await backend.LeaveAsync(LobbyId, CancellationToken.None).ConfigureAwait(false); }
        catch (Exception) { }
    }

    /// <summary>Leaves the lobby (when the game is over or the guest gave up).</summary>
    public async ValueTask DisposeAsync() => await LeaveAsync().ConfigureAwait(false);
}
