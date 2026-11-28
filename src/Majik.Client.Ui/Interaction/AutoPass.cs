using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Board;

namespace Majik.Client.Ui.Interaction;

/// <summary>
/// The client's pass preference, on top of the engine's own auto-pass (which already skips
/// windows where passing is the only legal action). The engine still stops whenever an
/// untapped land could make mana, so the client passes for the player when the engine's own
/// action list offers nothing but mana abilities: no land to play, no card to cast, no other
/// ability. Not rules logic: it reads only the lists in the prompt. The player keeps control
/// with Full control (never pass for me) and phase stops (stop at that step of the bot's turn).
/// </summary>
public static class AutoPass
{
    public static bool ShouldPass(PriorityPrompt prompt, MatchView view, bool fullControl, IReadOnlySet<string> phaseStops)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(view);
        if (fullControl || !prompt.HasActionList) return false;
        if (prompt.PlayableLandIds.Count > 0 || prompt.CastableCardIds.Count > 0) return false;
        if (prompt.Abilities.Any(a => a.Kind != "Mana")) return false;
        var segment = PhaseTrack.SegmentOf(view.Phase);
        if (!view.IsYourTurn && segment >= 0 && phaseStops.Contains(PhaseTrack.Segments[segment])) return false;
        return true;
    }
}

/// <summary>Words for the priority prompt's action cluster.</summary>
public static class PriorityCopy
{
    /// <summary>Heading: what the window is about.</summary>
    public static string Heading(PriorityPrompt prompt, MatchView view)
    {
        // Literal: whose object is on top and what passing does (CR 117.4: it resolves once
        // every player passes in succession).
        if (view.Stack.Count > 0)
        {
            var top = view.Stack[0];
            return top.ControllerId == view.ViewerId
                ? $"Your {top.Description} resolves if {view.Opponent.ShortName} passes too"
                : $"{view.Opponent.ShortName}'s {top.Description} will resolve if you pass";
        }
        if (prompt.PlayableLandIds.Count + prompt.CastableCardIds.Count + prompt.Abilities.Count(a => a.Kind != "Mana") == 0)
            return view.IsYourTurn ? $"{PhaseTrack.StepName(view.Phase)}: nothing to play" : $"Bot's turn: {PhaseTrack.StepName(view.Phase).ToLowerInvariant()}";
        return view.IsYourTurn ? $"Your turn: {PhaseTrack.StepName(view.Phase).ToLowerInvariant()}" : "Your move";
    }

    public static string Hint(PriorityPrompt prompt, MatchView view) =>
        view.Stack.Count > 0
            ? HasActions(prompt) ? "Click a glowing card to respond first, or pass." : "Pass to let it resolve."
            : Hint(prompt);

    private static bool HasActions(PriorityPrompt prompt) =>
        prompt.PlayableLandIds.Count + prompt.CastableCardIds.Count + prompt.Abilities.Count(a => a.Kind != "Mana") > 0;

    public static string Hint(PriorityPrompt prompt) =>
        prompt.PlayableLandIds.Count + prompt.CastableCardIds.Count + prompt.Abilities.Count(a => a.Kind != "Mana") > 0
            ? "Click a glowing card to play it, or pass."
            : "Pass to move on.";

    /// <summary>The big button. It always passes priority; it says "Resolve" only when the top
    /// object is yours (then resolving is what you are asking for). What an empty-stack pass leads
    /// to is not in the prompt data, so it stays "Pass".</summary>
    public static string Primary(MatchView view) =>
        view.Stack.Count > 0 && view.Stack[0].ControllerId == view.ViewerId ? "Resolve" : "Pass";
}
