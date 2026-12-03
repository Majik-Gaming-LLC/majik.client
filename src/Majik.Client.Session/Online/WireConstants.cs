namespace Majik.Client.Session.Online;

/// <summary>
/// The fixed values of the player-hosted online protocol (M2 plan,
/// docs/superpowers/plans/2026-12-03-m2-online-play.md in the umbrella repo).
/// </summary>
public static class WireConstants
{
    /// <summary>Bumped on any change to the wire; a different version is refused at the handshake.</summary>
    public const int ProtocolVersion = 1;

    /// <summary>The default TCP port (a setting; the invite carries the real one).</summary>
    public const int DefaultPort = 42420;

    /// <summary>The largest frame either side accepts. At least four times the largest batch
    /// measured in real games (WireFidelityTests prints it).</summary>
    public const int MaxFrameBytes = 8 * 1024 * 1024;

    /// <summary>The largest frame accepted before a guest is admitted.</summary>
    /// <summary>The largest frame a host accepts from an admitted guest (it sends only small
    /// commands).</summary>
    public const int MaxGuestFrameBytes = 64 * 1024;

    public const int MaxHelloBytes = 16 * 1024;

    /// <summary>Deepest JSON nesting accepted.</summary>
    public const int MaxJsonDepth = 64;

    public static readonly TimeSpan HandshakeTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan SilenceTimeout = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan ResumeGrace = TimeSpan.FromSeconds(90);

    /// <summary>Frames a guest may send in any <see cref="GuestFrameWindow"/> (heartbeats included).</summary>
    public const int GuestFrameBudget = 1000;  // auto-pass answers in bursts; scripted games reach ~25 a second
    public static readonly TimeSpan GuestFrameWindow = TimeSpan.FromSeconds(10);

    /// <summary>Submit results the host remembers by id, to answer a resent submit without applying it again.</summary>
    public const int ResultCacheSize = 64;

    /// <summary>Characters in a join code (Crockford base32, no I, L, O or U).</summary>
    public const int JoinCodeLength = 6;
}
