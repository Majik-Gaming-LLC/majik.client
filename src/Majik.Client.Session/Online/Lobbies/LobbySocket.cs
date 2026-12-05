using System.Security.Cryptography;
using System.Text;

namespace Majik.Client.Session.Online.Lobbies;

/// <summary>The peer-to-peer socket name of a lobby's game: 32 characters of [A-Za-z0-9] from a
/// SHA-256 of the lobby id, so host and guest derive the same name and another lobby's guest
/// cannot land on this one's socket.</summary>
public static class LobbySocket
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
    public const int Length = 32;

    public static string NameFor(string lobbyId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(lobbyId));
        Span<char> name = stackalloc char[Length];
        for (var i = 0; i < Length; i++) name[i] = Alphabet[hash[i] % Alphabet.Length];
        return new string(name);
    }
}
