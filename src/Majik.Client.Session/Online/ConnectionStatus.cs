namespace Majik.Client.Session.Online;

public enum ConnectionState { Connecting, Connected, Reconnecting, Ended }

/// <summary>What the UI shows about an online game's link (read on the main thread; the
/// properties are safe to read from any thread).</summary>
public interface IOnlineStatus
{
    ConnectionState State { get; }

    /// <summary>While <see cref="ConnectionState.Reconnecting"/>: when the missing player loses.</summary>
    DateTimeOffset? GraceEndsAt { get; }

    /// <summary>The other player's name.</summary>
    string OpponentName { get; }

    /// <summary>Why the game ended because of the link, for the game-over line; null otherwise.</summary>
    string? EndText { get; }

    /// <summary>The clock the grace deadline is on.</summary>
    TimeProvider Time { get; }
}
