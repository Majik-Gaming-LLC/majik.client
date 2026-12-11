namespace Majik.Client.Presentation.Match;

public enum CueBus { Master, Music, Sfx, UI }
public enum CueProfile { Full, Essential }

public interface ICardCueVoice
{
    bool Playing { get; }
    void Start(CardCueSound sound);
    void Fade(TimeSpan duration);
    void Stop();
}

/// <summary>Three fixed voices. A replacement can wait only for its victim's fade.</summary>
public sealed class CardCueMixer(Func<TimeSpan> clock, ICardCueVoice first, ICardCueVoice second, ICardCueVoice ui)
    : ICardCuePlayback
{
    private static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(15);
    private static readonly TimeSpan FamilyInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan BurstInterval = TimeSpan.FromMilliseconds(500);

    private readonly Voice[] _sfx = [new(first), new(second)];
    private readonly Voice _ui = new(ui);
    private readonly Dictionary<CardCueSound, TimeSpan> _lastFamilyStart = [];
    private readonly Queue<TimeSpan> _starts = new(2);

    private CueProfile _profile;
    public bool IsFading => _ui.FadeEnds != null || _sfx.Any(voice => voice.FadeEnds != null);
    private bool _silent, _sfxMuted, _uiMuted;

    public void Configure(CueProfile profile, bool silent, bool sfxMuted, bool uiMuted)
    {
        _profile = profile;
        _silent = silent;
        _sfxMuted = sfxMuted;
        _uiMuted = uiMuted;
        if (silent || sfxMuted || profile == CueProfile.Essential)
            foreach (var voice in _sfx) voice.Stop();
        if (silent || uiMuted) _ui.Stop();
    }

    public void Play(CardCuePlayback cue)
    {
        if (_silent) return;
        var now = clock();
        if (cue.Sound == CardCueSound.Result)
            foreach (var voice in _sfx) voice.Replace(null, now);

        if (cue.Sound.Bus() == CueBus.UI)
        {
            if (!_uiMuted)
            {
                if (_ui.Rank == 0) Start(_ui, cue.Sound, now);
                else if (_ui.Rank < cue.Sound.Rank()) _ui.Replace(cue.Sound, now);
            }
        }
        else if (!_sfxMuted && _profile == CueProfile.Full && CanStart(cue.Sound, now))
            Offer(_sfx, cue.Sound, now);
    }

    private void Offer(Voice[] pool, CardCueSound sound, TimeSpan now)
    {
        var available = pool.FirstOrDefault(voice => voice.Rank == 0);
        if (available != null)
        {
            Start(available, sound, now);
            return;
        }
        var lowest = pool.MinBy(voice => voice.Rank)!;
        if (lowest.Rank < sound.Rank()) lowest.Replace(sound, now);
    }

    public void Tick()
    {
        var now = clock();
        Tick(_ui, now);
        foreach (var voice in _sfx) Tick(voice, now);
    }

    private void Tick(Voice voice, TimeSpan now)
    {
        if (voice.FadeEnds is not { } until || now < until) return;
        var next = voice.Next;
        voice.Stop();
        if (next is { } sound && (sound.Bus() == CueBus.UI || CanStart(sound, now)))
            Start(voice, sound, now);
    }

    private bool CanStart(CardCueSound sound, TimeSpan now)
    {
        while (_starts.TryPeek(out var start) && now - start >= BurstInterval) _starts.Dequeue();
        return _starts.Count < 2 && (!_lastFamilyStart.TryGetValue(sound.Family(), out var last)
            || now - last >= FamilyInterval);
    }

    private void Start(Voice voice, CardCueSound sound, TimeSpan now)
    {
        voice.Start(sound);
        if (sound.Bus() == CueBus.UI) return;
        _starts.Enqueue(now);
        _lastFamilyStart[sound.Family()] = now;
    }

    public void Stop()
    {
        foreach (var voice in _sfx) voice.Stop();
        _ui.Stop();
    }

    public void Reset()
    {
        Stop();
        _starts.Clear();
        _lastFamilyStart.Clear();
    }

    private sealed class Voice(ICardCueVoice output)
    {
        private CardCueSound _sound;
        public TimeSpan? FadeEnds { get; private set; }
        public CardCueSound? Next { get; private set; }
        public int Rank => Next?.Rank() ?? (output.Playing ? _sound.Rank() : 0);

        public void Start(CardCueSound sound)
        {
            Stop();
            _sound = sound;
            output.Start(sound);
        }

        public void Replace(CardCueSound? next, TimeSpan now)
        {
            if (!output.Playing && FadeEnds == null && next == null) return;
            Next = next;
            if (FadeEnds != null) return;
            FadeEnds = now + FadeTime;
            output.Fade(FadeTime);
        }

        public void Stop()
        {
            Next = null;
            FadeEnds = null;
            output.Stop();
        }
    }
}
