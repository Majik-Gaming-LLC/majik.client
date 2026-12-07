using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

/// <summary>
/// Immutable view of the match for one viewer, rebuilt wholesale from a <see cref="GameStateDto"/>
/// snapshot plus the current prompt (<see cref="MatchViewBuilder"/>). Nothing here is computed by
/// rules logic: zones, P/T, tapped state and counters are the snapshot's; highlights are the ids
/// the current prompt offered.
/// </summary>
/// <param name="GameId">Engine game id (empty before the first snapshot).</param>
/// <param name="ViewerId">The seat this view is for (never assumed to be the Alice seat).</param>
/// <param name="TurnNumber">CR 500 turn counter; 0 during the mulligan.</param>
/// <param name="Phase">Engine phase/step label (e.g. <c>PreCombatMain</c>, <c>DeclareAttackers</c>); null before the game starts.</param>
/// <param name="ActivePlayerId">Whose turn it is.</param>
/// <param name="PriorityPlayerId">The player whose priority decision (CR 117) the engine is
/// waiting for right now: the viewer whenever a priority prompt is pending for them, else the
/// snapshot's <c>GameStateDto.PriorityPlayerId</c>. Null at every other time (state-based
/// actions, triggers going on the stack, resolution, a non-priority prompt). Never use it to hide
/// or disable a prompt: a prompt for the viewer is authoritative.</param>
/// <param name="You">The viewer.</param>
/// <param name="Opponent">The other seat.</param>
/// <param name="Stack">The stack, top first (CR 405).</param>
/// <param name="Seq">Seq of the last event folded into the snapshot.</param>
public sealed record MatchView(
    Guid GameId,
    Guid ViewerId,
    int TurnNumber,
    string? Phase,
    Guid ActivePlayerId,
    Guid? PriorityPlayerId,
    PlayerView You,
    PlayerView Opponent,
    IReadOnlyList<StackItemView> Stack,
    long Seq)
{
    /// <summary>The view before the first snapshot arrives.</summary>
    public static MatchView Empty(Guid viewerId) => new(Guid.Empty, viewerId, 0, null, Guid.Empty, null,
        PlayerView.Empty(viewerId), PlayerView.Empty(Guid.Empty), [], 0);

    /// <summary>It is the viewer's turn.</summary>
    public bool IsYourTurn => ActivePlayerId == ViewerId && ViewerId != Guid.Empty;

    /// <summary>Find a card in any visible zone of either player, or on neither (null).</summary>
    public CardView? FindCard(Guid instanceId) => instanceId == Guid.Empty ? null
        : You.AllCards.Concat(Opponent.AllCards).FirstOrDefault(c => c.InstanceId == instanceId);
}

/// <summary>One player as the viewer sees them.</summary>
/// <param name="Hand">Hand cards; the opponent's are hidden placeholders (<see cref="CardView.IsHidden"/>), one per card.</param>
/// <param name="Lands">Battlefield permanents that are lands and not creatures (the back row).</param>
/// <param name="NonLands">Every other battlefield permanent, creatures (animated lands too) first
/// (<see cref="Creatures"/> then <see cref="Others"/>).</param>
/// <param name="IsSelectable">The player is a candidate of the current prompt (a target or choice option).</param>
public sealed record PlayerView(
    Guid Id,
    string Name,
    int Life,
    bool HasLost,
    ManaPoolDto Mana,
    bool IsActive,
    IReadOnlyList<CardView> Hand,
    IReadOnlyList<CardView> Lands,
    IReadOnlyList<CardView> NonLands,
    IReadOnlyList<CardView> Graveyard,
    IReadOnlyList<CardView> Exile,
    int LibraryCount,
    bool IsSelectable)
{
    public int HandCount => Hand.Count;

    /// <summary>The front rank: battlefield creatures (animated lands and artifacts too).</summary>
    public IReadOnlyList<CardView> Creatures => NonLands.Where(c => BattlefieldRank.Of(c) == Rank.Creatures).ToList();

    /// <summary>Planeswalkers and battles that are not creatures: their own spot in the front rank (#34).</summary>
    public IReadOnlyList<CardView> Attackables => NonLands.Where(c => BattlefieldRank.Of(c) == Rank.Attackable).ToList();

    /// <summary>The half row (#34): every other permanent that is neither a creature nor a land
    /// (artifacts, enchantments, tokens such as Clue), battlefield order.</summary>
    public IReadOnlyList<CardView> Others => NonLands.Where(c => BattlefieldRank.Of(c) == Rank.Others).ToList();

    /// <summary>One flag per hand card, in hand order: revealed (<see cref="CardView.IsRevealed"/>).</summary>
    public IReadOnlyList<bool> HandRevealed => Hand.Select(c => c.IsRevealed).ToList();

    /// <summary>The name for sentences and status text: the engine names the bot seat
    /// "Bot — Burn" (name, dash, deck), so the part before " — " ("Bot"). The plate shows
    /// <see cref="Name"/> in full.</summary>
    public string ShortName => Short(Name);

    /// <summary>"Bot — Burn" → "Bot"; a name without the separator is returned as is.</summary>
    public static string Short(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var cut = name.IndexOf(" — ", StringComparison.Ordinal);
        return cut > 0 ? name[..cut] : name;
    }
    public int GraveyardCount => Graveyard.Count;
    public int ExileCount => Exile.Count;

    /// <summary>Battlefield permanents, lands last.</summary>
    public IEnumerable<CardView> Battlefield => NonLands.Concat(Lands);

    internal IEnumerable<CardView> AllCards => Hand.Concat(NonLands).Concat(Lands).Concat(Graveyard).Concat(Exile);

    public static PlayerView Empty(Guid id) => new(id, "", 0, false, ManaPoolDto.Empty, false, [], [], [], [], [], 0, false);
}

/// <summary>Why a card glows (spec art direction: gold = playable now, cyan = selectable/targeted).</summary>
public enum CardHighlight
{
    /// <summary>Nothing to do with this card right now.</summary>
    None,

    /// <summary>Priority: the engine lists it as a land to play, a card to cast or a permanent
    /// with an activatable ability (gold).</summary>
    Playable,

    /// <summary>The current pick prompt offers it: a target, an eligible attacker or blocker, a
    /// choice option, a card to put on the bottom (cyan).</summary>
    Selectable,

    /// <summary>Declare-blockers: an attacking creature the viewer may block.</summary>
    Attacking,
}

/// <summary>One card in a zone.</summary>
/// <param name="InstanceId">Engine instance id; <see cref="Guid.Empty"/> for a hidden card.</param>
/// <param name="Name">Card name; "(hidden)" for a hidden card.</param>
/// <param name="Power">Current power from the snapshot (layers applied), null for non-creatures.</param>
/// <param name="Toughness">Current toughness from the snapshot.</param>
/// <param name="Counters">Counter type → count.</param>
/// <param name="Abilities">The card's abilities as the snapshot describes them (match
/// <see cref="AbilityDto.Id"/> against <see cref="Activatable"/> for menu labels).</param>
/// <param name="Activatable">Abilities of this permanent the current priority prompt lists as activatable.</param>
/// <param name="Attached">Cards exiled with / imprinted on this permanent (CR 702.49).</param>
/// <param name="ProducedManaColors">Colours its mana abilities can make, WUBRG then C (the snapshot's
/// <see cref="CardSnapshotDto.ProducedManaColors"/>); the colour argument of a mana activation.</param>
/// <param name="IsFaceDown">A face-down permanent (CR 708.2). Unless <paramref name="FaceDownCard"/>
/// is set, the name and text are only what the rules let the viewer see ("Face-down permanent", a
/// 2/2 creature): never show anything else.</param>
/// <param name="FaceDownCard">The real card, given only to its controller (CR 708.6), for a peek.</param>
/// <param name="IsRevealed">A hand card known to a player other than its owner (CR 701.20,
/// <see cref="HandReveal"/>): in the opponent's hand, one the viewer may see now; in the
/// viewer's own hand, one the opponent can see now.</param>
public sealed record CardView(
    Guid InstanceId,
    string Name,
    string ManaCost,
    IReadOnlyList<string> Types,
    int? Power,
    int? Toughness,
    bool Tapped,
    bool SummoningSick,
    IReadOnlyDictionary<string, int> Counters,
    IReadOnlyList<AbilityDto> Abilities,
    IReadOnlyList<AbilityRefDto> Activatable,
    IReadOnlyList<CardView> Attached,
    CardHighlight Highlight,
    string ProducedManaColors = "",
    bool IsFaceDown = false,
    CardView? FaceDownCard = null,
    bool IsRevealed = false,
    IReadOnlyList<string>? Keywords = null,
    IReadOnlyList<string>? Colors = null)
{
    /// <summary>A face-down / hidden card (opponent's hand, a masked move).</summary>
    public bool IsHidden => InstanceId == Guid.Empty;

    /// <summary>The current prompt involves this card (plan: <c>IsHighlighted</c>).</summary>
    public bool IsHighlighted => Highlight != CardHighlight.None;

    public bool IsCreature => Types.Contains("Creature");

    public bool IsLand => Types.Contains("Land");
}

/// <summary>One object on the stack.</summary>
/// <param name="Kind">Engine kind (spell, triggered or activated ability).</param>
/// <param name="Description">Engine description (card name for a spell).</param>
/// <param name="IsSelectable">The current targets prompt offers this spell as a target.</param>
/// <param name="Targets">Its chosen targets in announcement order (CR 601.2c); empty when it has
/// none. While it is being cast these are the targets chosen so far.</param>
/// <param name="IsBeingCast">A spell still being cast (CR 601.2a-h): it moved to the stack as the
/// first step and its caster is choosing modes, X, targets or paying. Always the top item; it
/// keeps its id once cast, and disappears if the cast is cancelled.</param>
/// <param name="SourceCardId">The card it comes from (the spell's card, an ability's source),
/// the instance id the viewer saw in a hand or on the battlefield; null when there is none or
/// it is in a zone hidden from the viewer.</param>
/// <param name="RulesText">An ability's text (CR 113.1); null for spells and when hidden.</param>
/// <param name="AbilityId">The ability it comes from; <c>TriggeredAbilityTriggeredPayload.AbilityId</c>
/// names the same id.</param>
public sealed record StackItemView(Guid Id, string Kind, Guid? ControllerId, string Description, bool IsSelectable,
    IReadOnlyList<StackTargetView> Targets, bool IsBeingCast = false, Guid? SourceCardId = null,
    string? RulesText = null, Guid? AbilityId = null)
{
    public StackItemView(Guid id, string kind, Guid? controllerId, string description, bool isSelectable)
        : this(id, kind, controllerId, description, isSelectable, []) { }
}

/// <summary>One chosen target of a stack object.</summary>
/// <param name="Id">Card instance id, player id or stack object id; <see cref="Guid.Empty"/> when
/// the viewer may not identify it (a hidden card).</param>
/// <param name="Kind">"Card", "Player" or "Spell".</param>
public sealed record StackTargetView(Guid Id, string Kind)
{
    /// <summary>The viewer cannot tell what it is (no arrow can be drawn to it).</summary>
    public bool IsHidden => Id == Guid.Empty;

    public bool IsPlayer => Kind == "Player";

    public bool IsSpell => Kind == "Spell";
}
