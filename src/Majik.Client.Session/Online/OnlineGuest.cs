using System.Threading.Channels;
using Majik.Client.Session.Online.Transport;

namespace Majik.Client.Session.Online;

/// <summary>Joins a friend's game, over a transport or from a direct (TCP) invite.</summary>
public static class OnlineGuest
{
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Joins the game a direct invite names, over TCP.</summary>
    public static Task<RemoteGameSession> JoinAsync(Invite invite, string name, string deck, TimeProvider? time = null, CancellationToken ct = default) =>
        JoinAsync(new TcpGuestTransport(invite), invite.Code, name, deck, time, ct);

    /// <summary>Connects, says hello with <paramref name="code"/> and returns the guest's session.
    /// A refusal is an <see cref="OnlineRefusedException"/>; an unreachable host an
    /// <see cref="OnlineConnectException"/> (both carry the text to show). A lost link later
    /// reconnects through the same transport.</summary>
    public static async Task<RemoteGameSession> JoinAsync(IGuestTransport transport, string code, string name, string deck, TimeProvider? time = null, CancellationToken ct = default)
    {
        time ??= TimeProvider.System;
        var (connection, inbox) = await ConnectAsync(transport, time, ct).ConfigureAwait(false);
        var hello = new Hello(WireConstants.ProtocolVersion, BuildIdentity.BuildId, BuildIdentity.CardPool, code, name, deck);
        var welcome = (Welcome)await Handshake.OpenAsync(connection, inbox, hello, time, ct).ConfigureAwait(false);
        connection.MaxFrameBytes = WireConstants.MaxFrameBytes;

        async Task<(Connection, ChannelReader<WireMessage>)> Reconnect(long lastSeq, CancellationToken token)
        {
            var (c, i) = await ConnectAsync(transport, time, token).ConfigureAwait(false);
            await Handshake.OpenAsync(c, i, new Resume(welcome.ResumeToken, lastSeq), time, token).ConfigureAwait(false);
            return (c, i);
        }

        return new RemoteGameSession(connection, inbox, welcome, time, Reconnect);
    }

    private static async Task<(Connection, ChannelReader<WireMessage>)> ConnectAsync(IGuestTransport transport, TimeProvider time, CancellationToken ct)
    {
        var stream = await transport.ConnectAsync(ct).ConfigureAwait(false);
        var connection = new Connection(stream, time, guardFloods: false);
        return (connection, connection.StartInbox());
    }
}
