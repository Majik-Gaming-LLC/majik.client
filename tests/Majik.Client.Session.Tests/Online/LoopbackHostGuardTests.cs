using System.Net;
using System.Net.Sockets;
using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Tests.Online;

/// <summary>#124: tests that listen on all interfaces make Windows Firewall prompt for testhost.
/// Real hosting still listens on all interfaces; every test binds loopback.</summary>
public sealed class LoopbackHostGuardTests
{
    [Fact]
    public async Task TestHelperBindsLoopbackOnly()
    {
        await using var host = TestHost.Listen(new HostSettings("Brett", "Burn"));
        host.TcpAddress().Should().Match<IPAddress>(a => IPAddress.IsLoopback(a));
    }

    [Fact]
    public async Task LoopbackScopeBindsLoopbackAndAcceptsConnections()
    {
        await using var transport = TcpHostTransport.Listen(0, ListenScope.Loopback);
        IPAddress.IsLoopback(transport.BoundAddress).Should().BeTrue();
        using var client = new TcpClient(transport.BoundAddress.AddressFamily);
        await client.ConnectAsync(transport.BoundAddress, transport.Port);
        client.Connected.Should().BeTrue();
    }

    [Fact]
    public async Task LoopbackPrefersIpv6WhereAvailable()
    {
        await using var transport = TcpHostTransport.Listen(0, ListenScope.Loopback);
        transport.BoundAddress.Should().Be(Socket.OSSupportsIPv6 ? IPAddress.IPv6Loopback : IPAddress.Loopback);
    }

    [Fact]
    public void NoTestListensOnAllInterfacesDirectly()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "tests", "Majik.Client.Session.Tests"))) dir = dir.Parent;
        dir.Should().NotBeNull("the tests folder is found from the test output");
        var offenders = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => Path.GetFileName(f) is not ("TestHost.cs" or "LoopbackHostGuardTests.cs" or "TcpHostTransport.cs"))
            .Where(f =>
            {
                var text = File.ReadAllText(f);
                return text.Contains("TcpHostTransport.Listen(")
                    || text.Contains("IPAddress.Any") || text.Contains("IPAddress.IPv6Any");
            })
            .Select(Path.GetFileName).ToList();
        offenders.Should().BeEmpty("tests host through TestHost.Listen, which binds loopback only");
    }

    [Fact]
    public void TheShippedGameAndEngineSessionHaveNoTcpPlay()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "game"))) root = root.Parent;
        root.Should().NotBeNull();
        // Any raw socket or listener, and any relay mode but ForceRelays, could show a player's
        // address to another (#141). Outbound HTTP (card images) uses HttpClient, which is allowed.
        string[] banned = ["TcpHostTransport", "TcpGuestTransport", "OnlineHost.Listen", "ListenScope", "TcpListener", "TcpClient",
            "UdpClient", "HttpListener", "new Socket(", ".Bind(", "IPAddress.Any", "IPAddress.IPv6Any",
            "RelayControl.AllowRelays", "RelayControl.NoRelays", "Direct connect", "\"direct\""];
        var offenders = new[] { "game", "src" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root!.FullName, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            // ScenarioHost is the UI-scenario test driver's own debug channel (--scenario-host), not game play.
            .Where(f => Path.GetFileName(f) != "ScenarioHost.cs")
            .Where(f => { var t = File.ReadAllText(f); return banned.Any(t.Contains); })
            .Select(Path.GetFileName).ToList();
        offenders.Should().BeEmpty("playing a friend goes only through Epic's lobbies (#143)");
    }
}
