using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Tests.Online;

/// <summary>The one way a test hosts over TCP: loopback only, so a test run never opens a port
/// Windows Firewall asks about (#124). <see cref="LoopbackHostGuardTests"/> keeps it that way.</summary>
internal static class TestHost
{
    public static OnlineHost Listen(HostSettings settings, TimeProvider? time = null)
    {
        var host = OnlineHost.Listen(settings with { Scope = ListenScope.Loopback }, time);
        if (!System.Net.IPAddress.IsLoopback(host.TcpAddress())) throw new InvalidOperationException("A test host must bind loopback.");
        return host;
    }
}
