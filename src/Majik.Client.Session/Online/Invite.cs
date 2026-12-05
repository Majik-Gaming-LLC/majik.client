using System.Security.Cryptography;
using System.Text;
using Majik.Client.Session.Online.Lobbies;

namespace Majik.Client.Session.Online;

/// <summary>The random code a host's invite carries; only a guest who knows it is admitted.</summary>
public static class JoinCode
{
    /// <summary>Crockford base32 without I, L, O and U (and without 0/1 lookalikes' twins).</summary>
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    public static string New()
    {
        Span<char> code = stackalloc char[WireConstants.JoinCodeLength];
        for (var i = 0; i < code.Length; i++) code[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return new string(code);
    }

    /// <summary>Upper case, dashes and spaces dropped; the confusable letters read as Crockford
    /// does (O as 0, I and L as 1).</summary>
    public static string Normalize(string code)
    {
        var sb = new StringBuilder(code.Length);
        foreach (var ch in code.ToUpperInvariant())
        {
            if (ch is '-' or ' ') continue;
            sb.Append(ch switch { 'O' => '0', 'I' or 'L' => '1', _ => ch });
        }
        return sb.ToString();
    }

    /// <summary>Constant-time comparison of the normalized codes.</summary>
    public static bool Matches(string expected, string given)
    {
        var a = Encoding.ASCII.GetBytes(Normalize(expected));
        var b = Encoding.ASCII.GetBytes(Normalize(given));
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}
