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

public sealed class SilentCardCuePlayback : ICardCuePlayback
{
    public static SilentCardCuePlayback Instance { get; } = new();

    private SilentCardCuePlayback() { }

    public void Play(CardCuePlayback cue) { }
}
