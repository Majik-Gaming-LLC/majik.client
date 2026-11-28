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
        var err = cfg.Save(Path);
        if (err != Error.Ok) GD.PushWarning($"Could not save settings: {err}");
    }
}
