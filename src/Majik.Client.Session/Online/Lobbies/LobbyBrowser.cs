namespace Majik.Client.Session.Online.Lobbies;

/// <summary>Finds public games that this build can play.</summary>
public static class LobbyBrowser
{
    /// <summary>"majik/p1/0123456789abcdef": the protocol version and the card-pool fingerprint,
    /// exactly what <see cref="Handshake.Check"/> needs to match, so a listed game is one this
    /// build can join. Only digits and hex: no names go to the lobby service.</summary>
    public static string Bucket { get; } = $"majik/p{WireConstants.ProtocolVersion}/{BuildIdentity.CardPool}";

    /// <summary>The open public games, oldest first; never the local user's own, a game already
    /// playing, or a lobby whose host has left it.</summary>
    public static async Task<IReadOnlyList<LobbyListing>> SearchAsync(ILobbyBackend backend, CancellationToken ct)
    {
        var found = await backend.SearchAsync(Bucket, ct).ConfigureAwait(false);
        return found
            .Where(l => l.State == LobbyAttributes.Open
                        && l.HostUserId != backend.LocalUserId
                        && backend.Members(l.LobbyId).Contains(l.HostUserId))
            .OrderBy(l => l.Since)
            .ToList();
    }
}
