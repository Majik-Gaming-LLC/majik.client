using Godot;

namespace Majik.Client.Game.Autoload;

/// <summary>Player preferences, kept in <c>user://settings.cfg</c>. Display and convenience
/// only; nothing here changes what the engine allows.</summary>
public sealed class ClientSettings
{
    private const string Path = "user://settings.cfg";

    /// <summary>No tweens or glow pulses; state changes snap.</summary>
    public bool ReduceMotion { get; set; }

    /// <summary>Answer every pay-mana prompt with the engine's auto-payment.</summary>
    public bool AutoPayMana { get; set; } = true;

    /// <summary>Fetch card images from Scryfall into the local cache.</summary>
    public bool DownloadImages { get; set; } = true;

    /// <summary>Stop at every priority window, even when only mana abilities are available.</summary>
    public bool FullControl { get; set; }

    /// <summary>Steps (phase-track segment names) where the client stops during the bot's
    /// turn even when you have nothing but mana abilities.</summary>
    public HashSet<string> PhaseStops { get; } = new(StringComparer.Ordinal) { "Combat", "End" };

    /// <summary>The window as last left (#39): "windowed", "maximized" or "fullscreen".</summary>
    public string WindowMode { get; set; } = "windowed";

    /// <summary>The last windowed size, or null for the default (<c>Ui.Layout.WindowPlacement</c>).</summary>
    public (int W, int H)? WindowSize { get; set; }

    /// <summary>The name a friend sees in an online game (asked the first time).</summary>
    public string OnlineName { get; set; } = "";

    /// <summary>The port this computer hosts on.</summary>
    public int OnlinePort { get; set; } = Majik.Client.Session.Online.WireConstants.DefaultPort;

    /// <summary>Send every online-lobby game through the online service's relay, so the other
    /// player never sees this computer's address (slower). Direct connect is not affected.</summary>
    public bool HideIp { get; set; }

    public static ClientSettings Load()
    {
        var s = new ClientSettings();
        var cfg = new ConfigFile();
        if (cfg.Load(Path) != Error.Ok) return s;
        s.ReduceMotion = (bool)cfg.GetValue("display", "reduce_motion", false);
        s.AutoPayMana = (bool)cfg.GetValue("play", "auto_pay_mana", true);
        s.DownloadImages = (bool)cfg.GetValue("images", "download", true);
        s.FullControl = (bool)cfg.GetValue("play", "full_control", false);
        var stops = (string)cfg.GetValue("play", "phase_stops", "Combat,End");
        s.WindowMode = (string)cfg.GetValue("window", "mode", "windowed");
        var ww = (int)cfg.GetValue("window", "width", 0);
        var wh = (int)cfg.GetValue("window", "height", 0);
        s.WindowSize = ww > 0 && wh > 0 ? (ww, wh) : null;
        s.OnlineName = (string)cfg.GetValue("online", "name", "");
        s.OnlinePort = (int)cfg.GetValue("online", "port", Majik.Client.Session.Online.WireConstants.DefaultPort);
        s.HideIp = (bool)cfg.GetValue("online", "hide_ip", false);
        s.PhaseStops.Clear();
        foreach (var stop in stops.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            s.PhaseStops.Add(stop);
        return s;
    }

    public void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue("display", "reduce_motion", ReduceMotion);
        cfg.SetValue("play", "auto_pay_mana", AutoPayMana);
        cfg.SetValue("images", "download", DownloadImages);
        cfg.SetValue("play", "full_control", FullControl);
        cfg.SetValue("play", "phase_stops", string.Join(",", PhaseStops));
        cfg.SetValue("window", "mode", WindowMode);
        cfg.SetValue("online", "name", OnlineName);
        cfg.SetValue("online", "port", OnlinePort);
        cfg.SetValue("online", "hide_ip", HideIp);
        if (WindowSize is { } ws) { cfg.SetValue("window", "width", ws.W); cfg.SetValue("window", "height", ws.H); }
        var err = cfg.Save(Path);
        if (err != Error.Ok) GD.PushWarning($"Could not save settings: {err}");
    }
}
