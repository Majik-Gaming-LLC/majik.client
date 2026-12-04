namespace Majik.Client.Session.Online.Transport;

/// <summary>A peer that opened a link to the host: its byte stream and an id that names the
/// peer for as long as the transport knows it (a reconnect from the same peer may carry the same
/// id; over TCP it is the remote endpoint).</summary>
public sealed record IncomingPeer(Stream Stream, string PeerId);

/// <summary>
/// The host's side of a transport: yields a <see cref="Stream"/> for each peer that connects, for
/// the host's whole life. <see cref="OnlineHost"/> runs the handshake and the game over those
/// streams and tells the transport how each <c>Hello</c> went. Disposing it stops accepting (a
/// stream already handed out stays open until its own <see cref="Stream.Dispose()"/>).
/// </summary>
public interface IHostTransport : IAsyncDisposable
{
    /// <summary>Incoming peers until <paramref name="ct"/> is cancelled or the transport is
    /// disposed (then the sequence ends).</summary>
    IAsyncEnumerable<IncomingPeer> AcceptAsync(CancellationToken ct);

    /// <summary>The peer's <c>Hello</c> passed <see cref="Handshake.Check"/> and the game started.</summary>
    ValueTask AdmittedAsync(string peerId);

    /// <summary>The peer's <c>Hello</c> was refused (after the refusal was sent).</summary>
    ValueTask RefusedAsync(string peerId);
}
