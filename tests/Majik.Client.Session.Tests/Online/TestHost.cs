using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Tests.Online;

/// <summary>The one way a test hosts or joins over TCP: loopback only, so a test run never opens a
/// port Windows Firewall asks about (#124). The shipped game has no TCP transport at all (#143);
/// <see cref="LoopbackHostGuardTests"/> keeps both facts true.</summary>
internal static class TestHost
{
    /// <summary>Hosts over a loopback TCP listener on <paramref name="port"/> (0 picks a free one).</summary>
    public static OnlineHost Listen(HostSettings settings, int port = 0, TimeProvider? time = null)
    {
        var host = OnlineHost.Start(settings, TcpHostTransport.Listen(port, ListenScope.Loopback), time);
        if (!System.Net.IPAddress.IsLoopback(host.TcpAddress())) throw new InvalidOperationException("A test host must bind loopback.");
        return host;
    }

    /// <summary>Joins the game an address invite names, over TCP.</summary>
    public static Task<RemoteGameSession> Join(Invite invite, string name, string deck, TimeProvider? time = null, CancellationToken ct = default) =>
        OnlineGuest.JoinAsync(new TcpGuestTransport(invite), invite.Code, name, deck, time, ct);
}
