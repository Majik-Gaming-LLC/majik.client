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
    public const string EpicSignInFailed = "Could not sign in to the online service. Try again later, or use Direct connect.";
    public const string NoLobbiesInThisBuild = "This version has no public or private online games. You can still play a friend with Direct connect.";
    public const string SigningIn = "Connecting to the online service…";
    public const string LookingForGames = "Looking for games…";
    public const string NoPublicGames = "No public games right now. Host one, or check again in a moment.";
    public const string WaitingForPlayer = "Waiting for a player";
    public const string Opening = "Opening your game…";
    public const string Listed = "Your game is in the public list. Anyone on this version of Majik can join.";
    public const string PrivateNote = "Only someone with this invite can join.";
    public const string HideIp = "Hide my IP address (slower)";
    public const string ForgetOnlineId = "Forget my online id";
    public const string OnlineIdForgotten = "Your online id was forgotten. A new one is made the next time you play online.";
    public const string OnlineIdNotForgotten = "Could not forget your online id. Check your internet connection and try again.";
    public const string OnlineIdCacheLeft = "Your online id was forgotten, but its cache folder could not be deleted. Close Majik and delete the eos folder in Majik's user data folder.";
    public const string LobbyInviteNeedsLobbies = "This invite needs the online service, which this version cannot reach. Ask your friend for a Direct connect invite.";
    public const string InvitePlaceholder = "Paste an invite: majik://eos/...#K7FQ2M or 100.101.1.2:42420#K7FQ2M";

    /// <summary>How long a public game's host has been waiting: "waiting 2 min".</summary>
    public static string WaitingFor(TimeSpan waited)
    {
        var minutes = (int)Math.Floor(Math.Max(0, waited.TotalMinutes));
        return minutes switch
        {
            0 => "waiting under a minute",
            < 60 => $"waiting {minutes.ToString(CultureInfo.InvariantCulture)} min",
            _ => "waiting over an hour",
        };
    }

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
