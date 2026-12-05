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
        await using var host = TestHost.Listen(new HostSettings("Brett", "Burn", Port: 0));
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
    public async Task DefaultScopeListensOnAllInterfaces()
    {
        await using var transport = TcpHostTransport.Listen(0);
        transport.BoundAddress.Should().Match<IPAddress>(a => a.Equals(IPAddress.IPv6Any) || a.Equals(IPAddress.Any));
        new HostSettings("a", "b").Scope.Should().Be(ListenScope.AllInterfaces);
    }

    [Fact]
    public void NoTestListensOnAllInterfacesDirectly()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "tests", "Majik.Client.Session.Tests"))) dir = dir.Parent;
        dir.Should().NotBeNull("the tests folder is found from the test output");
        var offenders = Directory.EnumerateFiles(Path.Combine(dir!.FullName, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => Path.GetFileName(f) is not ("TestHost.cs" or "LoopbackHostGuardTests.cs"))
            .Where(f =>
            {
                var text = File.ReadAllText(f);
                return text.Contains("OnlineHost.Listen(") || text.Contains("TcpHostTransport.Listen(")
                    || text.Contains("IPAddress.Any") || text.Contains("IPAddress.IPv6Any");
            })
            .Select(Path.GetFileName).ToList();
        offenders.Should().BeEmpty("tests host through TestHost.Listen, which binds loopback only");
    }
}
