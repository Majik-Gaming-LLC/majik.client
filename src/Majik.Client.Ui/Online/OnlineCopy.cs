using System.Globalization;
using Majik.Client.Session.Online;

namespace Majik.Client.Ui.Online;

/// <summary>Every line the online screens and the connection banner show (pure, tested).</summary>
public static class OnlineCopy
{
    public const string FirewallNote = "Windows may ask to allow Majik on the network: allow it for private networks.";
    public const string Waiting = "Waiting for a friend";
    public const string Connecting = "Connecting…";
    public const string NameNeeded = "Choose a name of 1 to 24 letters.";
    public const string NoLongerAvailable = "That game is no longer available.";
    public const string EpicUnreachable = "Could not reach the online service. Check your internet connection, or use Direct connect.";

    public static string ReachNote(int port) =>
        $"Your friend needs to reach this computer. Easiest: both install Tailscale and use the Tailscale address. Otherwise forward port {port.ToString(CultureInfo.InvariantCulture)} on your router to this computer.";

    public static string PortInUse(int port) =>
        $"Port {port.ToString(CultureInfo.InvariantCulture)} is already in use on this computer. Close the other program, or set another port in Settings.";

    /// <summary>"1:12"; never negative.</summary>
    public static string Countdown(TimeSpan left)
    {
        var s = Math.Max(0, (int)Math.Ceiling(left.TotalSeconds));
        return $"{s / 60}:{s % 60:00}";
    }

    /// <summary>The banner over the match, or null when nothing is wrong with the link.</summary>
    public static string? Banner(ConnectionState state, bool isHost, string opponent, TimeSpan left) => state switch
    {
        ConnectionState.Reconnecting when isHost => $"{opponent} lost connection. Waiting {Countdown(left)}",
        ConnectionState.Reconnecting => $"Connection lost. Reconnecting… {Countdown(left)}",
        _ => null,
    };
}
