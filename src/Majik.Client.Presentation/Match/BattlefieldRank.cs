namespace Majik.Client.Presentation.Match;

/// <summary>Where a permanent sits on its controller's side of the table.</summary>
public enum Rank
{
    /// <summary>The front rank, by the combat line.</summary>
    Creatures,

    /// <summary>The back rank.</summary>
    Lands,

    /// <summary>The half row between them (#34): artifacts, enchantments, noncreature tokens.</summary>
    Others,

    /// <summary>Planeswalkers and battles that are not creatures: things that can be attacked
    /// (CR 506.3, 508.1b), full-size in their own spot of the front rank, by the life plate.</summary>
    Attackable,
}

/// <summary>
/// The placement rule (#34), only from the permanent's current types in the engine's state (CR
/// 205.2a card types; layers already applied, CR 613): never its name, never being a token. A
/// creature goes to the creature rank (an animated land or artifact, a crewed Vehicle, a
/// planeswalker that is a creature, Majik-Gaming-LLC/majik#3636); a land that is not a creature to the land
/// rank; a planeswalker or battle to its own spot in the front rank; anything else (artifact,
/// enchantment, Clue, Treasure...) to the half row. A type change moves the card when the state changes.
/// </summary>
public static class BattlefieldRank
{
    public static Rank Of(CardView card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return card.IsCreature ? Rank.Creatures
            : card.IsLand ? Rank.Lands
            : card.Types.Contains("Planeswalker") || card.Types.Contains("Battle") ? Rank.Attackable
            : Rank.Others;
    }
}
