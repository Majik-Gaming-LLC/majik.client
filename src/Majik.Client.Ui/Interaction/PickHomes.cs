using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;

namespace Majik.Client.Ui.Interaction;

/// <summary>Where a legal pick of a prompt can be clicked.</summary>
public enum PickHomeKind
{
    /// <summary>Nowhere: the player cannot pick it (a defect; <see cref="PickHomes.Unhomed"/>).</summary>
    None,

    /// <summary>On the board: a permanent, a card in your hand (or a revealed one in the opponent's),
    /// a stack object, or a player's life sphere.</summary>
    Board,

    /// <summary>In a graveyard or exile pile (either player's): the pile is lit and its viewer lists
    /// the card, clickable (#92).</summary>
    Pile,

    /// <summary>In the prompt's own modal (a card row, a list, a sheet).</summary>
    Modal,

    /// <summary>In the zone fan the prompt opens (#166): a card of the arc.</summary>
    Fan,
}

/// <summary>The clickable home of one legal pick: for <see cref="PickHomeKind.Pile"/>, whose pile
/// (<paramref name="OwnerId"/>) and which (<paramref name="Zone"/>: <c>"Graveyard"</c> / <c>"Exile"</c>).</summary>
public sealed record PickHome(Guid Id, PickHomeKind Kind, Guid? OwnerId = null, string? Zone = null);

/// <summary>
/// #92 (class): every legal candidate of a prompt must have a clickable home on screen. The board
/// draws battlefields, your hand, the stack and the players card by card, but graveyards and exiles
/// only as piles ("Grave 3"): a target or card choice whose candidate lives there (Agatha's Soul
/// Cauldron, "exile target card from a graveyard", with the card in the opponent's graveyard) lights
/// that pile, and its viewer lists the candidate to click (cyan for a pick, gold for a cast).
/// This is the one place that says where a candidate is clicked; the pile lights, the zone viewer
/// and the guard tests all read it. No legality is decided here: the ids are the prompt's.
/// </summary>
public static class PickHomes
{
    public const string Graveyard = "Graveyard";
    public const string Exile = "Exile";

    /// <summary>The ids the prompt lets the viewer pick or act on: targets (cards, players, stack
    /// objects), card and other choice options, revealed or searched cards, cards to put on the
    /// bottom, and the priority prompt's lands, casts and ability sources. Empty for prompts that
    /// pick no object (X, yes/no, modes, mana, combat: its creatures are on the board by rule).</summary>
    public static IReadOnlyList<Guid> Candidates(PromptModel prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        return prompt switch
        {
            TargetsPrompt t => t.CandidateIds,
            ChoicePrompt c when !c.IsYesNo => c.Options.Where(o => o.Kind != "Value").Select(o => o.Id).ToList(),
            RevealPrompt r => r.EligibleIds.ToList(),
            LibraryPickPrompt l => l.Candidates.Select(c => c.InstanceId).ToList(),
            PriorityPrompt p => p.PlayableLandIds.Concat(p.CastableCardIds)
                .Concat(p.Abilities.Select(a => a.PermanentInstanceId)).Distinct().ToList(),
            _ => [],
        };
    }

    /// <summary>Where <paramref name="id"/>, a candidate of <paramref name="prompt"/>, is clicked
    /// in <paramref name="view"/>.</summary>
    public static PickHome HomeOf(Guid id, PromptModel prompt, MatchView view)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(view);
        var none = new PickHome(id, PickHomeKind.None);
        if (id == Guid.Empty) return none;
        switch (prompt)
        {
            case TargetsPrompt:
                return OnBoard(id, view) ? new PickHome(id, PickHomeKind.Board) : PileOf(id, view, anyOwner: true) ?? none;

            case PriorityPrompt p:
                if (OnBoard(id, view)) return new PickHome(id, PickHomeKind.Board);
                // Cast or used from your own graveyard / exile: the gold pile and its viewer.
                foreach (var zone in new[] { Graveyard, Exile })
                    if (PriorityPile(p, view, zone).Contains(id)) return new PickHome(id, PickHomeKind.Pile, view.You.Id, zone);
                return none;

            case ChoicePrompt c:
                if (HandPick.Applies(c, view.You.Hand.Select(h => h.InstanceId)))
                    return view.You.Hand.Any(h => h.InstanceId == id) ? new PickHome(id, PickHomeKind.Board) : none;
                return PromptSurfaces.For(c) switch
                {
                    // A card row draws each option from its snapshot.
                    PromptSurface.ModalRow => c.Cards.Any(card => card.InstanceId == id) ? new PickHome(id, PickHomeKind.Modal) : none,
                    PromptSurface.ModalList or PromptSurface.ModalPiles => c.Options.Any(o => o.Id == id) ? new PickHome(id, PickHomeKind.Modal) : none,
                    _ => none,
                };

            case RevealPrompt r:
                return r.Revealed.Any(c => c.InstanceId == id) ? new PickHome(id, PickHomeKind.Modal) : none;

            case LibraryPickPrompt l:
                return (l.Library.Count > 0 ? l.Library : l.Candidates).Any(c => c.InstanceId == id) ? new PickHome(id, PickHomeKind.Fan) : none;

            default:
                return none;
        }
    }

    /// <summary>The candidates this model homes on the board (a card node, a stack node or a player's
    /// life sphere). The click-driven autoplay (#94) checks each against the real <c>BoardView</c>, so
    /// the board's own drawing and this model cannot drift apart (#102).</summary>
    public static IReadOnlyList<Guid> OnBoardCandidates(PromptModel prompt, MatchView view)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(view);
        return Candidates(prompt).Where(id => HomeOf(id, prompt, view).Kind == PickHomeKind.Board).Distinct().ToList();
    }

    /// <summary>The candidates with no clickable home: must always be empty (the guard).</summary>
    public static IReadOnlyList<PickHome> Unhomed(PromptModel prompt, MatchView view) =>
        Candidates(prompt).Select(id => HomeOf(id, prompt, view)).Where(h => h.Kind == PickHomeKind.None).ToList();

    /// <summary>The candidates of <paramref name="prompt"/> in <paramref name="ownerId"/>'s
    /// <paramref name="zone"/> pile, in the pile's order: the count on the lit pile and the cards its
    /// viewer lights.</summary>
    public static IReadOnlyList<Guid> InPile(PromptModel? prompt, MatchView view, Guid ownerId, string zone)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (prompt == null) return [];
        if (prompt is PriorityPrompt p) return ownerId == view.You.Id ? PriorityPile(p, view, zone) : [];
        var pile = PileCards(view, ownerId, zone);
        var candidates = Candidates(prompt).ToHashSet();
        return pile.Where(c => candidates.Contains(c.InstanceId)
                && HomeOf(c.InstanceId, prompt, view) is { Kind: PickHomeKind.Pile } h && h.OwnerId == ownerId && h.Zone == zone)
            .Select(c => c.InstanceId).ToList();
    }

    /// <summary>The pick prompt has a candidate in some pile (the hint names the lit piles).</summary>
    public static IReadOnlyList<(Guid OwnerId, string Zone, int Count)> LitPiles(PromptModel? prompt, MatchView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var lit = new List<(Guid, string, int)>();
        foreach (var owner in new[] { view.You.Id, view.Opponent.Id })
            foreach (var zone in new[] { Graveyard, Exile })
                if (InPile(prompt, view, owner, zone).Count is > 0 and var n) lit.Add((owner, zone, n));
        return lit;
    }

    /// <summary>The targets prompt's hint: blue outlines on the board, and the lit piles that hold
    /// more legal targets ("the opponent's lit Grave pile").</summary>
    public static string TargetHint(TargetsPrompt prompt, MatchView view)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(view);
        var piles = LitPiles(prompt, view);
        if (piles.Count == 0) return "Everything outlined in blue is a legal target.";
        var names = piles.Select(p => (p.OwnerId == view.You.Id ? "your " : $"{view.Opponent.ShortName}'s ") + (p.Zone == Graveyard ? "Grave" : "Exile")).ToList();
        var where = names.Count == 1 ? names[0] + " pile" : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1] + " piles";
        var onBoard = Candidates(prompt).Any(id => HomeOf(id, prompt, view).Kind == PickHomeKind.Board);
        return onBoard
            ? $"Everything outlined in blue is a legal target; open the lit {where} for more."
            : $"The legal targets are in the lit {where}: open it to choose.";
    }

    /// <summary>A card of the board: either battlefield, your hand, a revealed card in the opponent's
    /// hand (drawn face up), a stack object or a player.</summary>
    private static bool OnBoard(Guid id, MatchView view) =>
        id == view.You.Id || id == view.Opponent.Id
        || view.Stack.Any(s => s.Id == id)
        || view.You.Battlefield.Concat(view.Opponent.Battlefield).Any(c => c.InstanceId == id)
        || view.You.Hand.Any(c => c.InstanceId == id)
        || view.Opponent.Hand.Any(c => c.InstanceId == id && !c.IsHidden);

    private static PickHome? PileOf(Guid id, MatchView view, bool anyOwner)
    {
        foreach (var player in anyOwner ? new[] { view.You, view.Opponent } : [view.You])
        {
            if (player.Graveyard.Any(c => c.InstanceId == id)) return new PickHome(id, PickHomeKind.Pile, player.Id, Graveyard);
            if (player.Exile.Any(c => c.InstanceId == id)) return new PickHome(id, PickHomeKind.Pile, player.Id, Exile);
        }
        return null;
    }

    private static IReadOnlyList<CardView> PileCards(MatchView view, Guid ownerId, string zone)
    {
        var player = ownerId == view.You.Id ? view.You : ownerId == view.Opponent.Id ? view.Opponent : null;
        return player == null ? [] : zone == Graveyard ? player.Graveyard : zone == Exile ? player.Exile : [];
    }

    /// <summary>Cards in your <paramref name="zone"/> the priority prompt lets you do something
    /// with: cast (flashback, from exile, CR 601.2b), play as a land, or use a listed non-mana
    /// ability (engine #3716).</summary>
    private static IReadOnlyList<Guid> PriorityPile(PriorityPrompt prompt, MatchView view, string zone)
    {
        var cards = PileCards(view, view.You.Id, zone);
        return prompt.CastableFrom(zone)
            .Concat(cards.Where(c => prompt.CastableCardIds.Contains(c.InstanceId)
                || prompt.PlayableLandIds.Contains(c.InstanceId)
                || prompt.AbilitiesOf(c.InstanceId).Any(a => a.Kind != "Mana")).Select(c => c.InstanceId))
            .Distinct().ToList();
    }
}
