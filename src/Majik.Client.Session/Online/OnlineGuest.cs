using System.Net;
using System.Net.Sockets;
using System.Threading.Channels;

namespace Majik.Client.Session.Online;

/// <summary>Joins a friend's game from an invite.</summary>
public static class OnlineGuest
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Connects, says hello and returns the guest's session. A refusal is an
    /// <see cref="OnlineRefusedException"/>; an unreachable host an <see cref="OnlineConnectException"/>
    /// (both carry the text to show). A lost link later reconnects to the same address.</summary>
    public static async Task<RemoteGameSession> JoinAsync(Invite invite, string name, string deck, TimeProvider? time = null, CancellationToken ct = default)
    {
        time ??= TimeProvider.System;
        var (connection, inbox) = await ConnectAsync(invite, time, ct).ConfigureAwait(false);
        var hello = new Hello(WireConstants.ProtocolVersion, BuildIdentity.BuildId, BuildIdentity.CardPool, invite.Code, name, deck);
        var welcome = (Welcome)await Handshake.OpenAsync(connection, inbox, hello, time, ct).ConfigureAwait(false);
        connection.MaxFrameBytes = WireConstants.MaxFrameBytes;

        async Task<(Connection, ChannelReader<WireMessage>)> Reconnect(long lastSeq, CancellationToken token)
        {
            var (c, i) = await ConnectAsync(invite, time, token).ConfigureAwait(false);
            await Handshake.OpenAsync(c, i, new Resume(welcome.ResumeToken, lastSeq), time, token).ConfigureAwait(false);
            return (c, i);
        }

        return new RemoteGameSession(connection, inbox, welcome, time, Reconnect);
    }

    public static string CannotReach(Invite invite) =>
        $"Could not reach {invite.Host}:{invite.Port}. Check the address, that your friend is hosting, and that their firewall or router lets the game through.";

    private static async Task<(Connection, ChannelReader<WireMessage>)> ConnectAsync(Invite invite, TimeProvider time, CancellationToken ct)
    {
        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(invite.Host, out var ip) ? [ip] : await Dns.GetHostAddressesAsync(invite.Host, ct).ConfigureAwait(false);
        }
        catch (SocketException ex)
        {
            throw new OnlineConnectException(CannotReach(invite), ex);
        }
        Exception? last = null;
        foreach (var address in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetworkV6 ? 0 : 1))
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(ConnectTimeout);
                await socket.ConnectAsync(new IPEndPoint(address, invite.Port), timeout.Token).ConfigureAwait(false);
                var connection = new Connection(new NetworkStream(socket, ownsSocket: true), time, guardFloods: false);
                return (connection, connection.StartInbox());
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
        throw new OnlineConnectException(CannotReach(invite), last);
    }
}
