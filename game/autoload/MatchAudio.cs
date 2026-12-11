using Godot;
using Majik.Client.Presentation.Match;

namespace Majik.Client.Game.Autoload;

/// <summary>SessionHost owns the fixed voices across scenes. All mixer calls are on the main thread.</summary>
public partial class MatchAudio : Node
{
    private static readonly Dictionary<CardCueSound, string> Assets = new()
    {
        [CardCueSound.Riffle] = "res://assets/audio/riffle.wav",
        [CardCueSound.Turn] = "res://assets/audio/turn.wav",
        [CardCueSound.Attention] = "res://assets/audio/prompt.wav",
        [CardCueSound.Result] = "res://assets/audio/result.wav",
    };

    private readonly Dictionary<CardCueSound, AudioStreamWav> _streams = new();
    private CardCueMixer? _mixer;
    private DeviceCardCuePlayback? _device;
    private ulong _nextProbe;
    private bool _focused;

    private static ClientSettings Settings => SessionHost.Instance.Settings;
    public ICardCuePlayback Playback { get; private set; } = SilentCardCuePlayback.Instance;

    public override void _Ready()
    {
        var root = GetTree().Root;
        _focused = root.HasFocus();
        root.FocusEntered += FocusEntered;
        root.FocusExited += FocusExited;
        ApplySettings();
        if (DisplayServer.GetName() == "headless") return;

        // The hidden launcher passes Dummy explicitly. An automatic fallback is an outage.
        var args = System.Environment.GetCommandLineArgs();
        var driver = Array.IndexOf(args, "--audio-driver");
        if (driver >= 0 && driver + 1 < args.Length && args[driver + 1] == "Dummy") return;

        _mixer = new CardCueMixer(() => TimeSpan.FromMilliseconds(Time.GetTicksMsec()),
            AddVoice(CueBus.Sfx), AddVoice(CueBus.Sfx), AddVoice(CueBus.UI));
        Playback = _device = new DeviceCardCuePlayback(OutputAvailable, cue =>
        {
            if (_streams.ContainsKey(cue.Sound)) _mixer.Play(cue);
        }, () =>
        {
            _mixer.Stop();
            GD.PushWarning("[audio] Output unavailable. Gameplay cues are silent.");
        });
        ApplySettings();
    }

    private PlayerVoice AddVoice(CueBus bus)
    {
        var player = new AudioStreamPlayer { Bus = bus.ToString() };
        AddChild(player);
        return new PlayerVoice(player, _streams);
    }

    public void Prepare()
    {
        if (_device == null || _streams.Count != 0) return;
        foreach (var (sound, path) in Assets)
        {
            var stream = ResourceLoader.Load<AudioStreamWav>(path);
            if (stream == null) GD.PushWarning($"[audio] Could not load {sound}.");
            else _streams.Add(sound, stream);
        }
    }

    public override void _Process(double delta)
    {
        if (_device == null) return;
        var now = Time.GetTicksMsec();
        if (_mixer!.IsFading || now >= _nextProbe)
        {
            _device.CheckDevice();
            _nextProbe = now + 250;
        }
        _mixer.Tick();
    }

    private static bool OutputAvailable()
    {
        var driver = AudioServer.GetDriverName();
        if (driver == "Dummy") return false;
        // WASAPI includes a synthetic Default even when there is no active endpoint.
        var devices = AudioServer.GetOutputDeviceList();
        return devices.Contains(AudioServer.OutputDevice)
            && (driver != "WASAPI" || devices.Any(device => device != "Default"));
    }

    private void FocusEntered() { _focused = true; ApplySettings(); }
    private void FocusExited() { _focused = false; ApplySettings(); }

    public void ApplySettings()
    {
        var silence = Settings.Audio(CueBus.Master).Muted || (!_focused && Settings.MuteOnFocusLoss);
        foreach (var bus in Enum.GetValues<CueBus>())
        {
            var (volume, muted) = Settings.Audio(bus);
            var index = AudioServer.GetBusIndex(bus.ToString());
            if (index < 0) continue;
            AudioServer.SetBusVolumeDb(index, Mathf.LinearToDb(Math.Max(0.0001f, volume / 100f)));
            AudioServer.SetBusMute(index, muted || volume == 0 || (bus == CueBus.Master && silence));
        }
        _mixer?.Configure(Settings.AudioProfile, silence || Settings.Audio(CueBus.Master).Volume == 0,
            Inaudible(CueBus.Sfx), Inaudible(CueBus.UI));
    }

    private static bool Inaudible(CueBus bus)
    {
        var (volume, muted) = Settings.Audio(bus);
        return muted || volume == 0;
    }

    public void Stop() => _mixer?.Reset();

    public override void _ExitTree()
    {
        var root = GetTree().Root;
        root.FocusEntered -= FocusEntered;
        root.FocusExited -= FocusExited;
        Playback = SilentCardCuePlayback.Instance;
        _device = null;
        _mixer = null;
        _streams.Clear();
    }

    private sealed class PlayerVoice(AudioStreamPlayer player, Dictionary<CardCueSound, AudioStreamWav> streams)
        : ICardCueVoice
    {
        private Tween? _fade;
        public bool Playing => player.Playing;

        public void Start(CardCueSound sound)
        {
            player.Stream = streams[sound];
            player.Play();
        }

        public void Fade(TimeSpan duration)
        {
            _fade = player.CreateTween();
            _fade.TweenProperty(player, "volume_linear", 0f, duration.TotalSeconds);
        }

        public void Stop()
        {
            _fade?.Kill();
            _fade = null;
            player.Stop();
            player.VolumeLinear = 1f;
        }
    }
}
