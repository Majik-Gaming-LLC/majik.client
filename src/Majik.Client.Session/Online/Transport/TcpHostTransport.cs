using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace Majik.Client.Session.Online.Transport;

/// <summary>Today's direct connection, host side: a TCP listener (IPv6 dual mode, else IPv4) on
/// one port. The invite names one of this computer's addresses and the port.</summary>
public sealed class TcpHostTransport : IHostTransport
{
    private readonly Socket _listener;

    private TcpHostTransport(Socket listener)
    {
        _listener = listener;
        var local = (IPEndPoint)listener.LocalEndPoint!;
        Port = local.Port;
        BoundAddress = local.Address;
        Addresses = LocalAddresses.Find();
    }

    /// <summary>Starts listening on <paramref name="port"/> (0 picks a free port): on every
    /// interface for real hosting, or loopback only for tests and local smoke runs (no firewall
    /// prompt). Throws <see cref="SocketException"/> when the port is taken.</summary>
    public static TcpHostTransport Listen(int port, ListenScope scope = ListenScope.AllInterfaces)
    {
        var loopback = scope == ListenScope.Loopback;
        Socket socket;
        try
        {
            socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Stream, ProtocolType.Tcp) { DualMode = !loopback };
            try { socket.Bind(new IPEndPoint(loopback ? IPAddress.IPv6Loopback : IPAddress.IPv6Any, port)); }
            catch { socket.Dispose(); throw; }
        }
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.AddressFamilyNotSupported or SocketError.ProtocolNotSupported)
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            socket.Bind(new IPEndPoint(loopback ? IPAddress.Loopback : IPAddress.Any, port));
        }
        socket.Listen(8);
        return new TcpHostTransport(socket);
    }

    /// <summary>The address the listener is bound to (a wildcard address, or loopback).</summary>
    public IPAddress BoundAddress { get; }

    public int Port { get; }

    /// <summary>This computer's addresses a friend might reach, best first.</summary>
    public IReadOnlyList<HostAddress> Addresses { get; }

    public Invite InviteFor(HostAddress address, string code) => new(address.Address, Port, code);

    public async IAsyncEnumerable<IncomingPeer> AcceptAsync([EnumeratorCancellation] CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            Socket? peer = null;
            var done = false;
            try { peer = await _listener.AcceptAsync(ct).ConfigureAwait(false); }
            catch (Exception) when (ct.IsCancellationRequested) { done = true; }
            catch (SocketException) { }
            catch (ObjectDisposedException) { done = true; }
            if (done) yield break;
            if (peer == null) continue;
            peer.NoDelay = true;
            yield return new IncomingPeer(new NetworkStream(peer, ownsSocket: true), peer.RemoteEndPoint?.ToString() ?? "");
        }
    }

    public ValueTask AdmittedAsync(string peerId) => ValueTask.CompletedTask;

    public ValueTask RefusedAsync(string peerId) => ValueTask.CompletedTask;

    /// <summary>Stops listening and frees the port at once.</summary>
    public ValueTask DisposeAsync()
    {
        try { _listener.Dispose(); } catch { }
        return ValueTask.CompletedTask;
    }
}

/// <summary>Which interfaces a TCP host listens on.</summary>
public enum ListenScope
{
    /// <summary>Every interface: what a player hosting for a friend needs.</summary>
    AllInterfaces,

    /// <summary>Loopback only (IPv6 where available, else IPv4): tests and local smoke runs.</summary>
    Loopback,
}
