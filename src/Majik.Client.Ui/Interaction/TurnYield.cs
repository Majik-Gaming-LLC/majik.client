using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;

namespace Majik.Client.Ui.Interaction;

/// <summary>What the yield does with a prompt.</summary>
public enum YieldDecision
{
    /// <summary>The yield is off: the usual rules (AutoPass) apply.</summary>
    NotYielding,

    /// <summary>A plain priority window: pass it.</summary>
    Pass,

    /// <summary>Show the prompt: it is not a plain priority pass, or it is your next turn's first priority.</summary>
    Stop,
}

/// <summary>
/// F6 (#150): yield until my next turn. While on, every plain priority window is passed (even with
/// something to cast, Full control or a phase stop); any other prompt (blockers, targets, choices)
/// is shown and leaves the yield on; at the first priority of your next turn it turns itself off and
/// shows that window. Client preference only: it decides no legality.
/// </summary>
public sealed class TurnYield
{
    private int _armedTurn;

    public bool On { get; private set; }

    /// <summary>Turn it on (from this turn) or off.</summary>
    public void Toggle(MatchView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        On = !On;
        _armedTurn = view.TurnNumber;
    }

    public void Cancel() => On = false;

    public YieldDecision Decide(PromptModel prompt, MatchView view)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(view);
        if (!On) return YieldDecision.NotYielding;
        if (prompt is not PriorityPrompt) return YieldDecision.Stop;
        if (view.IsYourTurn && view.TurnNumber > _armedTurn)
        {
            On = false;
            return YieldDecision.Stop;
        }
        return YieldDecision.Pass;
    }
}
