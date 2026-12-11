namespace Majik.Client.Presentation.Match;

// In ascending order within each bus. Only mapped groups can select a sound.
public enum CardCueSound
{
    Resolve = 1, Cast, Riffle, Block, LifeGain, LifeLoss, Attack, Graveyard, Exile, Counter,
    Turn, Attention, Result
}

public static class CardCueMix
{
    public static CueBus Bus(this CardCueSound sound) => sound >= CardCueSound.Turn ? CueBus.UI : CueBus.Sfx;
    public static CardCueSound Family(this CardCueSound sound) => sound == CardCueSound.LifeLoss ? CardCueSound.LifeGain : sound;
    public static int Rank(this CardCueSound sound) => (int)sound.Family();
}

public readonly record struct CardCuePlayback(CueIdentity Identity, CardCueOnset Onset, CardCueSound Sound)
{
    /// <summary>Choose once per board update, independently of which gestures can be drawn.</summary>
    public static void Present(IReadOnlyList<CardMotionCue> cues, bool reduceMotion,
        Func<CardMotionCue, bool> startMotion, ICardCuePlayback playback)
    {
        CardMotionCue? sfx = null, ui = null;
        foreach (var cue in cues)
        {
            if (cue.Sound is not { } sound) continue;
            if (sound.Bus() == CueBus.UI) Choose(ref ui, cue, sound);
            else Choose(ref sfx, cue, sound);
        }
        foreach (var cue in cues)
        {
            var muted = ui?.Sound == CardCueSound.Result
                ? !ReferenceEquals(cue, ui)
                : !ReferenceEquals(cue, ui) && !ReferenceEquals(cue, sfx);
            Present(cue, reduceMotion, muted, startMotion, playback);
        }
    }

    private static void Choose(ref CardMotionCue? chosen, CardMotionCue cue, CardCueSound sound)
    {
        if (chosen?.Sound is not { } old || sound.Rank() > old.Rank()
            || sound.Rank() == old.Rank() && cue.Identity.Number < chosen.Identity.Number)
            chosen = cue;
    }

    /// <summary>An unavailable or reduced gesture still has a beat on its board update.</summary>
    public static void Present(CardMotionCue cue, bool reduceMotion, bool muted,
        Func<CardMotionCue, bool> startMotion, ICardCuePlayback playback)
    {
        var onset = !reduceMotion && startMotion(cue) ? cue.Onset : CardCueOnset.BoardUpdate;
        if (!muted && cue.Sound is { } sound)
            playback.Play(new(cue.Identity, onset, sound));
    }
}

public interface ICardCuePlayback
{
    void Play(CardCuePlayback cue);
}

/// <summary>Losing the device stops tails once and drops arrivals until a live beat
/// finds the device usable again.</summary>
public sealed class DeviceCardCuePlayback(Func<bool> available, Action<CardCuePlayback> start, Action onOutage)
    : ICardCuePlayback
{
    private bool _outage;

    public bool CheckDevice()
    {
        var usable = available();
        if (!usable && !_outage) onOutage();
        _outage = !usable;
        return usable;
    }

    public void Play(CardCuePlayback cue)
    {
        if (CheckDevice()) start(cue);
    }
}

public sealed class SilentCardCuePlayback : ICardCuePlayback
{
    public static SilentCardCuePlayback Instance { get; } = new();

    private SilentCardCuePlayback() { }

    public void Play(CardCuePlayback cue) { }
}
