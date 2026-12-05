namespace Majik.Client.Session.Online.Lobbies;

/// <summary>A private game's invite: "majik://eos/&lt;lobbyId&gt;#K7FQ2M".</summary>
public sealed record LobbyInvite(string LobbyId, string Code)
{
    public const string Prefix = "majik://eos/";

    public override string ToString() => $"{Prefix}{LobbyId}#{Code}";

    /// <summary>True when <paramref name="text"/> is meant as a lobby invite (it starts with
    /// <see cref="Prefix"/>), whether or not it is a good one.</summary>
    public static bool Looks(string? text) => (text ?? "").Trim().StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public static bool TryParse(string? text, out LobbyInvite? invite, out string? error)
    {
        invite = null;
        error = null;
        var s = (text ?? "").Trim();
        if (!s.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        {
            error = "That is not an online game invite. Invites look like majik://eos/...#K7FQ2M; playing by address is not supported.";
            return false;
        }
        s = s[Prefix.Length..];
        var hash = s.LastIndexOf('#');
        if (hash < 0 || hash == s.Length - 1)
        {
            error = "The invite has no code. It looks like majik://eos/...#K7FQ2M.";
            return false;
        }
        var id = s[..hash].TrimEnd('/');
        if (id.Length == 0 || id.Length > 128 || !id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            error = "The game in the invite is not right. Ask your friend for the invite again.";
            return false;
        }
        var code = JoinCode.Normalize(s[(hash + 1)..]);
        if (code.Length != WireConstants.JoinCodeLength || code.Any(c => !JoinCode.Alphabet.Contains(c)))
        {
            error = "The code at the end of the invite is not right.";
            return false;
        }
        invite = new LobbyInvite(id, code);
        return true;
    }
}
