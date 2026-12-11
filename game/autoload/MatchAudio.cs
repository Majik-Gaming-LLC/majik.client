using Godot;
using Majik.Client.Presentation.Match;

namespace Majik.Client.Game.Autoload;

/// <summary>SessionHost owns the player across scenes. Cues always arrive on the main thread.</summary>
public partial class MatchAudio : Node, ICardCuePlayback
{
    private const string RifflePath = "res://assets/audio/riffle.wav";
    private AudioStreamPlayer? _sfx;
    private bool _outage;

    public ICardCuePlayback Playback { get; private set; } = SilentCardCuePlayback.Instance;

    public override void _Ready()
    {
        ApplyMasterMute();
        // Godot also falls back to Dummy when its output driver fails to initialize.
        if (DisplayServer.GetName() == "headless" || AudioServer.GetDriverName() == "Dummy") return;

        Playback = this;
    }

    public void Prepare()
    {
        if (Playback != this || _sfx != null) return;
        var riffle = ResourceLoader.Load<AudioStreamWav>(RifflePath);
        if (riffle == null)
        {
            GD.PushWarning("[audio] Riffle could not be loaded.");
            Playback = SilentCardCuePlayback.Instance;
            return;
        }

        _sfx = new AudioStreamPlayer { Bus = "Sfx", Stream = riffle, MaxPolyphony = 2 };
        AddChild(_sfx);
    }

    public void Play(CardCuePlayback cue)
    {
        if (_sfx == null || cue.Sound != CardCueSound.Riffle) return;
        var driver = AudioServer.GetDriverName();
        // WASAPI includes a synthetic Default even when there is no active endpoint.
        var devices = AudioServer.GetOutputDeviceList();
        var available = driver != "Dummy" && devices.Contains(AudioServer.OutputDevice)
            && (driver != "WASAPI" || devices.Any(device => device != "Default"));
        if (!available)
        {
            Stop();
            ReportUnavailable();
            SilentCardCuePlayback.Instance.Play(cue);
            return;
        }

        _outage = false;
        _sfx.Play();
    }

    public void ApplyMasterMute()
    {
        var mute = SessionHost.Instance.Settings.MasterMuted;
        AudioServer.SetBusMute(0, mute);
        if (mute) Stop();
    }

    public void Stop() => _sfx?.Stop();

    private void ReportUnavailable()
    {
        if (_outage) return;
        _outage = true;
        GD.PushWarning("[audio] Output unavailable. Gameplay cues are silent.");
    }
}
