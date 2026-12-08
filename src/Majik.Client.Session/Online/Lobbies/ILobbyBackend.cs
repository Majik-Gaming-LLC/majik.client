using System.Globalization;
using System.Threading.Channels;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Online.Lobbies;

/// <summary>Who can find a lobby: anyone on the same build (listed) or only who holds its id.</summary>
public enum LobbyVisibility { Public, Private }

/// <summary>A public game a search found.</summary>
/// <param name="State"><see cref="LobbyAttributes.Open"/> or <see cref="LobbyAttributes.Playing"/>.</param>
public sealed record LobbyListing(string LobbyId, string HostUserId, string HostName, DateTimeOffset Since, string Code,
    string State = LobbyAttributes.Open)
{
    /// <summary>A listing from a lobby's public attributes, or null when they do not describe a
    /// public game (no name or code, or a <c>since</c> that is not a UTC time). Backends build
    /// their search results with this, so only this layer knows the attribute keys.</summary>
    public static LobbyListing? FromAttributes(string lobbyId, string hostUserId, IReadOnlyDictionary<string, string> attributes)
    {
        if (!attributes.TryGetValue(LobbyAttributes.Name, out var name) || string.IsNullOrWhiteSpace(name)) return null;
        if (!attributes.TryGetValue(LobbyAttributes.Code, out var code) || string.IsNullOrWhiteSpace(code)) return null;
        if (!attributes.TryGetValue(LobbyAttributes.Since, out var sinceText)
            || !DateTimeOffset.TryParseExact(sinceText, LobbyAttributes.SinceFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var since)) return null;
        var state = attributes.TryGetValue(LobbyAttributes.State, out var s) ? s : "";
        return new LobbyListing(lobbyId, hostUserId, name, since, code, state);
    }
}

/// <summary>What joining a lobby tells the guest.</summary>
public sealed record LobbyJoined(string LobbyId, string HostUserId, IReadOnlyDictionary<string, string> Attributes);

/// <summary>The lobby attribute keys and values (all public: a guest reads them). Nothing else is
/// sent to the lobby service: no card, deck or game names.</summary>
public static class LobbyAttributes
{
    public const string Name = "name";
    public const string Since = "since";
    public const string Code = "code";
    public const string State = "state";

    public const string Open = "open";
    public const string Playing = "playing";

    /// <summary>UTC ISO-8601 to the second: "2026-12-04T10:00:00Z".</summary>
    public const string SinceFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";
}

/// <summary>The lobby is gone, full or locked: the guest cannot join it (shown as "That game is
/// no longer available."). Any other failure of a backend call means the service could not be
/// reached.</summary>
public sealed class LobbyUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// A lobby service (Epic's in release builds, <see cref="FakeLobbyBackend"/> in tests) as one
/// logged-in user sees it: host and find lobbies of at most two members, and open byte streams to
/// other users by a socket name. The admission rules live above it, in
/// <see cref="LobbyHostTransport"/> and <see cref="LobbyGuestTransport"/>. User and lobby ids are
/// opaque strings. A call that fails because the lobby is gone, full or locked throws
/// <see cref="LobbyUnavailableException"/>; any other failure (service unreachable, login lost) may
/// throw anything else. Disposing it is its owner's business, never a transport's.
/// </summary>
public interface ILobbyBackend : IAsyncDisposable
{
    string LocalUserId { get; }

    /// <summary>Creates a lobby owned by the local user (a member of it) and returns its id.
    /// Public lobbies are listed under <paramref name="bucket"/>; private ones only joined by id.</summary>
    Task<string> CreateAsync(LobbyVisibility v, string bucket, IReadOnlyDictionary<string, string> attributes, CancellationToken ct);

    /// <summary>Adds or replaces public attributes of a lobby the local user owns.</summary>
    Task SetAttributesAsync(string lobbyId, IReadOnlyDictionary<string, string> attributes, CancellationToken ct);

    /// <summary>Stops listing the lobby and refuses new members.</summary>
    Task LockAsync(string lobbyId, CancellationToken ct);

    /// <summary>Removes a member from a lobby the local user owns (no-op when it is not a member).</summary>
    Task KickAsync(string lobbyId, string userId, CancellationToken ct);

    /// <summary>Leaves the lobby; the owner leaving destroys it.</summary>
    Task LeaveAsync(string lobbyId, CancellationToken ct);

    /// <summary>The lobby's members as last known (owner included) for a lobby the local user is
    /// in or that its latest <see cref="SearchAsync"/> returned; empty for any other.</summary>
    IReadOnlyCollection<string> Members(string lobbyId);

    /// <summary>Re-reads the service's copy of a lobby the local user is in and, when it shows
    /// <paramref name="userId"/>, adds that user to <see cref="Members"/> (a membership notice can
    /// arrive after the user's link). It never removes anyone: only the service's notices do, so a
    /// copy that lags behind cannot drop a member.</summary>
    Task LookForMemberAsync(string lobbyId, string userId, CancellationToken ct);

    /// <summary>Another user joined a lobby the local user is in.</summary>
    ChannelReader<(string LobbyId, string UserId)> MemberJoins { get; }

    /// <summary>The public, unlocked lobbies under <paramref name="bucket"/> (built with
    /// <see cref="LobbyListing.FromAttributes"/>; lobbies it rejects are left out).</summary>
    Task<IReadOnlyList<LobbyListing>> SearchAsync(string bucket, CancellationToken ct);

    /// <summary>Joins a lobby by id (public or private).</summary>
    Task<LobbyJoined> JoinAsync(string lobbyId, CancellationToken ct);

    /// <summary>Streams other users open to the local user on <paramref name="socketName"/>
    /// (any other socket name is refused), each with <see cref="IncomingPeer.PeerId"/> = the
    /// remote user id, until <paramref name="ct"/> is cancelled. The backend checks no membership
    /// and yields each as it arrives: it never waits on one peer before the next.</summary>
    IAsyncEnumerable<IncomingPeer> AcceptPeersAsync(string socketName, CancellationToken ct);

    /// <summary>Opens a stream to <paramref name="hostUserId"/> on <paramref name="socketName"/>;
    /// completes once the host accepted it, and waits (until <paramref name="ct"/>) while it has not.</summary>
    Task<Stream> ConnectPeerAsync(string hostUserId, string socketName, CancellationToken ct);
}
