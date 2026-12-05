using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Majik.Client.Session.Online;

/// <summary>Test-only: the address invite of the TCP transport that tests keep (Direct connect is gone, #143).</summary>
/// <summary>""100.101.1.2:42420#K7FQ2M" (an IPv6 address in brackets).</summary>
public sealed record Invite(string Host, int Port, string Code)
{
    public const int DefaultPort = 42420;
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
        var port = DefaultPort;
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
