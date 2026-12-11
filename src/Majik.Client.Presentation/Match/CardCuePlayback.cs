namespace Majik.Client.Presentation.Match;

public readonly record struct CardCuePlayback(CueIdentity Identity, CardCueOnset Onset, CardCueSound Sound)
{
    /// <summary>Start the gesture and its sound in the same board update. An unavailable or
    /// reduced gesture still has a beat on that update. Nothing waits for an effect to finish.</summary>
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

/// <summary>Test the output at each live onset. Losing the device stops tails once and drops
/// arrivals until a new beat finds the device usable again.</summary>
public sealed class DeviceCardCuePlayback(Func<bool> available, Action<CardCuePlayback> start, Action onOutage)
    : ICardCuePlayback
{
    private bool _outage;

    public void Play(CardCuePlayback cue)
    {
        if (available())
        {
            _outage = false;
            start(cue);
        }
        else if (!_outage)
        {
            _outage = true;
            onOutage();
        }
    }
}

public sealed class SilentCardCuePlayback : ICardCuePlayback
{
    public static SilentCardCuePlayback Instance { get; } = new();

    private SilentCardCuePlayback() { }

    public void Play(CardCuePlayback cue) { }
}
