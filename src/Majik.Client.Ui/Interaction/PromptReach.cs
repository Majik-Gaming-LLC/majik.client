using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Ui.Interaction;

/// <summary>One thing a person could not do at a prompt with the controls on screen.</summary>
/// <param name="PromptKind">The prompt model ("Targets", "Choice", ...).</param>
/// <param name="Card">The card the prompt belongs to (what is paid for, else the top of the stack,
/// else the prompt's label), or null.</param>
/// <param name="Choice">The unreachable choice (a card or player name), or "no action" when the
/// screen offers nothing to click at all.</param>
/// <param name="Zone">Where the choice is in the game ("Graveyard of Bot", "Library of You", ...), or
/// "" for "no action".</param>
public sealed record Unreachable(string PromptKind, string? Card, string Choice, string Zone)
{
    public override string ToString() => Choice == PromptReach.NoAction
        ? $"{PromptKind} prompt{(Card is null ? "" : $" for {Card}")}: nothing on screen answers it"
        : $"{PromptKind} prompt{(Card is null ? "" : $" for {Card}")}: {Choice} ({Zone}) has no clickable home";
}

/// <summary>
/// #93: whether a person could answer a prompt with the controls on screen, from the same
/// Presentation / Ui model the match screen draws (<see cref="PromptSurfaces"/>,
/// <see cref="PickHomes"/>, <see cref="HandPick"/>). Two rules: every legal choice the prompt
/// identifies (target, card choice, option, revealed or searched card, priority action) has a
/// clickable home (board, hand, stack, a lit pile and the fan it opens into, the zone fan, or the prompt's panel), and there
/// is always at least one available action (a choice, pass, done, decline, "No target" or cancel). Choices the
/// prompt carries without ids (modes, X, piles, trigger order) live in the prompt's own panel,
/// which every surface but <see cref="PromptSurface.Unknown"/> draws. Godot-free, so the
/// full-game suite checks every prompt headless.
/// </summary>
public static class PromptReach
{
    public const string NoAction = "no action";

    /// <summary>The problems at <paramref name="prompt"/>; empty when a person can answer it.</summary>
    /// <param name="state">The snapshot the view was built from, to say where an unreachable choice is.</param>
    public static IReadOnlyList<Unreachable> Check(PromptModel prompt, MatchView view, GameStateDto? state = null)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(view);
        var kind = prompt.GetType().Name.Replace("Prompt", "", StringComparison.Ordinal);
        var card = Subject(prompt, view);
        var problems = new List<Unreachable>();
        if (PromptSurfaces.For(prompt) == PromptSurface.Unknown)
        {
            problems.Add(new Unreachable(kind, card, NoAction, ""));
            return problems;
        }
        foreach (var id in Choices(prompt))
            if (PickHomes.HomeOf(id, prompt, view).Kind == PickHomeKind.None)
                problems.Add(new Unreachable(kind, card, NameOf(id, prompt, view, state), ZoneOf(id, state)));
        if (!HasAction(prompt, view)) problems.Add(new Unreachable(kind, card, NoAction, ""));
        return problems;
    }

    /// <summary>A prompt that opens a pile in the fan also offers something outside it (a permanent,
    /// a card in hand, a player, a stack object): the board stays bright and clickable and the fan
    /// stands at its foot (#153).</summary>
    public static bool BoardStaysLive(PromptModel prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var inPiles = ZoneFan.PileCandidates(prompt).Select(c => c.InstanceId).ToHashSet();
        return PickHomes.Candidates(prompt).Any(id => !inPiles.Contains(id));
    }

    /// <summary>Every choice the prompt identifies by id: <see cref="PickHomes.Candidates"/>, plus a
    /// choice's value options (drawn as list rows).</summary>
    private static IEnumerable<Guid> Choices(PromptModel prompt) => prompt switch
    {
        ChoicePrompt c when !c.IsYesNo => c.Options.Select(o => o.Id),
        _ => PickHomes.Candidates(prompt),
    };

    /// <summary>At least one thing to click that answers or backs out of the prompt.</summary>
    private static bool HasAction(PromptModel prompt, MatchView view)
    {
        if (prompt.CanCancelCast) return true;
        int Homed(IEnumerable<Guid> ids) => ids.Count(id => PickHomes.HomeOf(id, prompt, view).Kind != PickHomeKind.None);
        return prompt switch
        {
            // Pass is always there.
            PriorityPrompt => true,
            // With no list the pick is free: any board card or player may be tried.
            // "Up to" (CR 115.1b, engine #4356): the primary's "No target" / "Choose none" answers it.
            TargetsPrompt t => t.CandidateIds.Count == 0 || t.MinTargets == 0 || Homed(t.CandidateIds) > 0,
            ChoicePrompt c => c.IsYesNo || c.Min == 0 || (c.IsOrderAll ? c.Options.Count > 0 : Homed(c.Options.Select(o => o.Id)) >= c.Min),
            RevealPrompt r => r.CanDecline || Homed(r.EligibleIds) > 0,
            // "Find nothing" is always offered (CR 701.19b).
            LibraryPickPrompt => true,
            ModePrompt m => m.Modes.Any(x => x.IsChoosable),
            ChooseXPrompt x => x.Max is not int max || max >= x.Min,
            BottomCardsPrompt b => view.You.Hand.Count >= b.Count,
            DamageDivisionPrompt d => d.Targets.Count > 0,
            OrderTriggersPrompt o => o.Triggers.Count > 0,
            // Auto-pay, a lit source, or life for Phyrexian pips; the engine refuses a payment that
            // cannot pay and keeps the prompt.
            PayManaPrompt p => p.CanAutoPay || p.CanCancel || p.PhyrexianPips.Count > 0
                || view.You.Battlefield.Any(c => c.Highlight == CardHighlight.Selectable),
            // Declare nothing, keep / mulligan, confirm the piles, yes / no.
            AttackersPrompt or BlockersPrompt or MulliganPrompt or ScryPrompt or SurveilPrompt or YesNoPrompt => true,
            _ => false,
        };
    }

    /// <summary>The card a prompt belongs to: what is being paid for, else the top of the stack,
    /// else the prompt's label.</summary>
    private static string? Subject(PromptModel prompt, MatchView view) =>
        prompt.Raw.ManaPayment?.SourceName
        ?? (view.Stack.Count > 0 ? view.Stack[0].Description : null)
        ?? (string.IsNullOrWhiteSpace(prompt.Raw.Label) ? null : prompt.Raw.Label);

    private static string NameOf(Guid id, PromptModel prompt, MatchView view, GameStateDto? state) =>
        view.FindCard(id)?.Name
        ?? (id == view.You.Id ? "you" : id == view.Opponent.Id ? view.Opponent.ShortName : null)
        ?? view.Stack.FirstOrDefault(s => s.Id == id)?.Description
        ?? Cards(state).FirstOrDefault(c => c.Card.InstanceId == id).Card?.Name
        ?? (prompt.Raw.Candidates ?? []).FirstOrDefault(c => c.InstanceId == id)?.Name
        ?? (prompt.Raw.ChoiceOptions ?? []).FirstOrDefault(o => o.Id == id)?.Label
        ?? id.ToString();

    /// <summary>"Graveyard of Bot — Burn", or "not in any zone the viewer sees".</summary>
    private static string ZoneOf(Guid id, GameStateDto? state) =>
        Cards(state).FirstOrDefault(c => c.Card.InstanceId == id) is { Card: not null } found
            ? $"{found.Zone} of {found.Owner}"
            : state?.Players.Any(p => p.Id == id) == true ? "Player"
            : state?.Stack.Any(s => s.Id == id) == true ? "Stack"
            : "not in any zone the viewer sees";

    private static IEnumerable<(CardSnapshotDto Card, string Zone, string Owner)> Cards(GameStateDto? state) =>
        state is null ? [] : state.Players.SelectMany(p => new[]
        {
            ("Hand", p.Hand), ("Battlefield", p.Battlefield), ("Graveyard", p.Graveyard), ("Library", p.Library), ("Exile", p.Exile),
        }.SelectMany(z => z.Item2.Cards.Select(c => (c, z.Item1, p.Name))));
}
