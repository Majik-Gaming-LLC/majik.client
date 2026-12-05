namespace Majik.Client.Session.Online.Transport;

/// <summary>The guest's side of a transport: opens a link to one host.</summary>
public interface IGuestTransport
{
    /// <summary>Opens a fresh stream to the host (each call a new one: a resume calls it again).
    /// A failure throws <see cref="OnlineConnectException"/> carrying the text to show.</summary>
    Task<Stream> ConnectAsync(CancellationToken ct);
}
