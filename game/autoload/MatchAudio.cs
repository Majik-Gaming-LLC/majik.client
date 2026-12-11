using Godot;
using Majik.Client.Presentation.Match;

namespace Majik.Client.Game.Autoload;

/// <summary>SessionHost owns the player across scenes. Cues always arrive on the main thread.</summary>
public partial class MatchAudio : Node
{
    private static readonly Dictionary<CardCueSound, string> Assets = new()
    {
        [CardCueSound.Riffle] = "res://assets/audio/riffle.wav",
    };
    private readonly Dictionary<CardCueSound, AudioStreamWav> _streams = new();
    private AudioStreamPlayer? _sfx;

    public ICardCuePlayback Playback { get; private set; } = SilentCardCuePlayback.Instance;

    public override void _Ready()
    {
        ApplyMasterMute();
        if (DisplayServer.GetName() == "headless") return;
        // A deliberately silent run needs no device. A fallback to Dummy after a device
        // failure still goes through the availability check and reports the outage once.
        var args = System.Environment.GetCommandLineArgs();
        var driver = Array.IndexOf(args, "--audio-driver");
        if (driver >= 0 && driver + 1 < args.Length && args[driver + 1] == "Dummy") return;

        Playback = new DeviceCardCuePlayback(OutputAvailable, Start, () =>
        {
            Stop();
            GD.PushWarning("[audio] Output unavailable. Gameplay cues are silent.");
        });
    }

    public void Prepare()
    {
        if (Playback == SilentCardCuePlayback.Instance || _sfx != null) return;
        foreach (var (sound, path) in Assets)
        {
            var stream = ResourceLoader.Load<AudioStreamWav>(path);
            if (stream == null) GD.PushWarning($"[audio] Could not load {sound}.");
            else _streams.Add(sound, stream);
        }

        _sfx = new AudioStreamPlayer { Bus = "Sfx", MaxPolyphony = 2 };
        AddChild(_sfx);
    }

    private static bool OutputAvailable()
    {
        var driver = AudioServer.GetDriverName();
        // WASAPI includes a synthetic Default even when there is no active endpoint.
        var devices = AudioServer.GetOutputDeviceList();
        return driver != "Dummy" && devices.Contains(AudioServer.OutputDevice)
            && (driver != "WASAPI" || devices.Any(device => device != "Default"));
    }

    private void Start(CardCuePlayback cue)
    {
        if (_sfx == null || !_streams.TryGetValue(cue.Sound, out var stream)) return;
        if (_sfx.Stream != stream) _sfx.Stream = stream;
        _sfx.Play();
    }

    public void ApplyMasterMute()
    {
        var mute = SessionHost.Instance.Settings.MasterMuted;
        AudioServer.SetBusMute(0, mute);
        if (mute) Stop();
    }

    public void Stop() => _sfx?.Stop();

    public override void _ExitTree()
    {
        Playback = SilentCardCuePlayback.Instance;
        _sfx = null;
        _streams.Clear();
    }
}
