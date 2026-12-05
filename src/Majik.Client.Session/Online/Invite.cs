using System.Globalization;
using System.Net;
using System.Net.Sockets;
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

/// <summary>What a host shares: "100.101.1.2:42420#K7FQ2M" (an IPv6 address in brackets).</summary>
public sealed record Invite(string Host, int Port, string Code)
{
    public const string Scheme = "majik://";

    public override string ToString()
    {
        var host = IPAddress.TryParse(Host, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{Host}]" : Host;
        return $"{host}:{Port.ToString(CultureInfo.InvariantCulture)}#{Code}";
    }

    public static bool TryParse(string? text, out Invite? invite, out string? error)
    {
        invite = null;
        error = null;
        var s = (text ?? "").Trim();
        if (s.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase)) s = s[Scheme.Length..];
        s = s.TrimEnd('/');
        var hash = s.LastIndexOf('#');
        if (hash < 0 || hash == s.Length - 1) return Fail("The invite has no code. It looks like 100.101.1.2:42420#K7FQ2M.", out error);
        var code = JoinCode.Normalize(s[(hash + 1)..]);
        if (code.Length != WireConstants.JoinCodeLength || code.Any(c => !JoinCode.Alphabet.Contains(c)))
            return Fail("The code at the end of the invite is not right.", out error);
        var address = s[..hash].TrimEnd('/');
        string host;
        var port = WireConstants.DefaultPort;
        string? portText = null;
        if (address.StartsWith('['))
        {
            var close = address.IndexOf(']');
            if (close < 0) return Fail("The address in the invite is not right.", out error);
            host = address[1..close];
            var rest = address[(close + 1)..];
            if (rest.Length > 0)
            {
                if (!rest.StartsWith(':')) return Fail("The address in the invite is not right.", out error);
                portText = rest[1..];
            }
        }
        else if (address.Count(c => c == ':') > 1)
        {
            host = address; // a bare IPv6 address, no port
        }
        else
        {
            var colon = address.LastIndexOf(':');
            host = colon < 0 ? address : address[..colon];
            if (colon >= 0) portText = address[(colon + 1)..];
        }
        if (portText != null && (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is < 1 or > 65535))
            return Fail("The port in the invite must be a number from 1 to 65535.", out error);
        if (host.Length == 0 || host.Any(char.IsWhiteSpace)) return Fail("The invite has no address.", out error);
        invite = new Invite(host, port, code);
        return true;
    }

    private static bool Fail(string message, out string? error)
    {
        error = message;
        return false;
    }
}

/// <summary>Reads a pasted invite of either kind: a lobby invite ("majik://eos/&lt;id&gt;#CODE")
/// or a direct one ("majik://100.101.1.2:42420#CODE", as <see cref="Invite.TryParse"/> reads it).</summary>
public static class InviteText
{
    public static bool TryParse(string? text, out Invite? direct, out LobbyInvite? lobby, out string? error)
    {
        direct = null;
        lobby = null;
        return LobbyInvite.Looks(text) ? LobbyInvite.TryParse(text, out lobby, out error) : Invite.TryParse(text, out direct, out error);
    }
}
