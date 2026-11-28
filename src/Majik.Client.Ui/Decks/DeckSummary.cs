using Majik.Client.Presentation.Cards;

namespace Majik.Client.Ui.Decks;

/// <summary>One line of a deck list: a card name and how many copies.</summary>
public sealed record DeckEntry(int Count, string Name, string TypeLine, string ManaCost)
{
    public bool IsLand => TypeLine.Contains("Land", StringComparison.Ordinal);
    public bool IsCreature => TypeLine.Contains("Creature", StringComparison.Ordinal);
}

/// <summary>What the deck-select screen says about a built-in deck: only facts read from the
/// card list and the printed card text (no invented descriptions or archetype labels).</summary>
public sealed record DeckSummary(string Name, int CardCount, int Lands, int Creatures, int Others,
    string Colours, IReadOnlyList<DeckEntry> Entries)
{
    /// <summary>"60 cards · 20 lands · 16 creatures · 24 other".</summary>
    public string CountsLine => $"{CardCount} cards · {Lands} lands · {Creatures} creatures · {Others} other";

    /// <summary>Summarise <paramref name="cardNames"/> (one entry per copy). Unknown names count
    /// as "other" with an empty type line.</summary>
    public static DeckSummary From(string deckName, IReadOnlyList<string> cardNames, ICardInfoService cards)
    {
        ArgumentNullException.ThrowIfNull(cardNames);
        ArgumentNullException.ThrowIfNull(cards);
        var entries = cardNames
            .GroupBy(n => n, StringComparer.Ordinal)
            .Select(g =>
            {
                var info = cards.Get(g.Key);
                return new DeckEntry(g.Count(), g.Key, info?.TypeLine ?? "", info?.ManaCost ?? "");
            })
            // Creatures, then other spells, then lands; most copies first, then by name.
            .OrderBy(e => e.IsLand ? 2 : e.IsCreature ? 0 : 1)
            .ThenByDescending(e => e.Count)
            .ThenBy(e => e.Name, StringComparer.Ordinal)
            .ToList();
        var lands = entries.Where(e => e.IsLand).Sum(e => e.Count);
        var creatures = entries.Where(e => !e.IsLand && e.IsCreature).Sum(e => e.Count);
        return new DeckSummary(deckName, cardNames.Count, lands, creatures, cardNames.Count - lands - creatures,
            ColoursOf(entries.Select(e => e.ManaCost)), entries);
    }

    /// <summary>The colours named by mana symbols in <paramref name="costs"/>, in WUBRG order
    /// (hybrid and Phyrexian symbols count for each colour they name).</summary>
    public static string ColoursOf(IEnumerable<string> costs)
    {
        var seen = new HashSet<char>();
        foreach (var cost in costs)
        {
            var inSymbol = false;
            foreach (var ch in cost)
            {
                if (ch == '{') inSymbol = true;
                else if (ch == '}') inSymbol = false;
                else if (inSymbol && "WUBRG".Contains(ch)) seen.Add(ch);
            }
        }
        return new string("WUBRG".Where(seen.Contains).ToArray());
    }
}
