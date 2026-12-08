namespace Majik.Client.Ui.Decks;

/// <summary>One refused card of a deck: how many copies, and what it is missing.</summary>
/// <param name="Count">Copies in the main deck and the sideboard together.</param>
/// <param name="Why">The engine's plain words ("Dash is not supported yet.").</param>
public sealed record RefusedEntry(int Count, string Name, string Why)
{
    /// <summary>"4  Ragavan, Nimble Pilferer", as a deck list writes a line.</summary>
    public string Line => $"{Count}  {Name}";
}

/// <summary>
/// The cards of a deck the engine refuses (#52), for deck select and, later, deck import (#185):
/// a count for the deck's tile and a list with the reasons. A refused card stays in the deck: it
/// is drawn like any other and can't be cast or played. Which cards are refused, and why, is the
/// engine's verdict (<c>Session.DeckSupport</c>); this only counts and words it.
/// </summary>
/// <param name="Entries">Most copies first, then by name.</param>
public sealed record DeckRefusals(IReadOnlyList<RefusedEntry> Entries)
{
    public static readonly DeckRefusals None = new([]);

    /// <summary>Refused copies in the deck (four Ragavan count four).</summary>
    public int Copies => Entries.Sum(e => e.Count);

    public bool Any => Entries.Count > 0;

    /// <summary>The tile's mark: "4 not supported"; null for a deck with none.</summary>
    public string? Badge => Any ? $"{Copies} not supported" : null;

    /// <summary>The panel's line under the chosen deck; null for a deck with none.</summary>
    public string? Line => !Any ? null
        : Copies == 1 ? "1 card is not supported yet and can't be cast or played."
        : $"{Copies} cards are not supported yet and can't be cast or played.";

    /// <summary>The heading over the list of refused cards: "Not supported yet · 4 cards".</summary>
    public string Heading => $"Not supported yet · {Copies} card{(Copies == 1 ? "" : "s")}";

    /// <summary>What the list says under its heading.</summary>
    public const string Explanation = "These cards stay in the deck, but can't be cast or played.";

    /// <summary>The refused cards of a deck list.</summary>
    /// <param name="mainDeck">Card names, one entry per copy.</param>
    /// <param name="sideboard">Card names, one entry per copy.</param>
    /// <param name="whyRefused">A refused card's name → what it is missing; other cards are absent.</param>
    public static DeckRefusals From(IEnumerable<string> mainDeck, IEnumerable<string> sideboard,
        IReadOnlyDictionary<string, string> whyRefused)
    {
        ArgumentNullException.ThrowIfNull(mainDeck);
        ArgumentNullException.ThrowIfNull(sideboard);
        ArgumentNullException.ThrowIfNull(whyRefused);
        var entries = mainDeck.Concat(sideboard)
            .Where(whyRefused.ContainsKey)
            .GroupBy(n => n, StringComparer.Ordinal)
            .Select(g => new RefusedEntry(g.Count(), g.Key, whyRefused[g.Key]))
            .OrderByDescending(e => e.Count).ThenBy(e => e.Name, StringComparer.Ordinal)
            .ToList();
        return entries.Count == 0 ? None : new DeckRefusals(entries);
    }
}
