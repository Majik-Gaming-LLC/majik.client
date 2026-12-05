using System.Net;
using System.Net.Sockets;

namespace Majik.Client.Session.Online.Transport;

/// <summary>Today's direct connection, guest side: a TCP connection to the address and port an
/// invite names (each address the name resolves to, IPv6 first).</summary>
public sealed class TcpGuestTransport(Invite invite) : IGuestTransport
{
    public Invite Invite { get; } = invite;

    public static string CannotReach(Invite invite) =>
        $"Could not reach {invite.Host}:{invite.Port}. Check the address, that your friend is hosting, and that their firewall or router lets the game through.";

    public async Task<Stream> ConnectAsync(CancellationToken ct)
    {
        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(Invite.Host, out var ip) ? [ip] : await Dns.GetHostAddressesAsync(Invite.Host, ct).ConfigureAwait(false);
        }
        catch (SocketException ex)
        {
            throw new OnlineConnectException(CannotReach(Invite), ex);
        }
        Exception? last = null;
        foreach (var address in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetworkV6 ? 0 : 1))
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(OnlineGuest.ConnectTimeout);
                await socket.ConnectAsync(new IPEndPoint(address, Invite.Port), timeout.Token).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException && !ct.IsCancellationRequested)
            {
                socket.Dispose();
                last = ex;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        throw new OnlineConnectException(CannotReach(Invite), last);
    }
}
