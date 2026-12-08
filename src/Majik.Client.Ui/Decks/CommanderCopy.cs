using Majik.Client.Session;

namespace Majik.Client.Ui.Decks;

/// <summary>
/// The commander of a deck as the screens word it (#186), and what a click on a card of the list
/// of legendary cards does. Whether a card or a pair may be the commander is the engine's check
/// (<see cref="DeckImport"/>); nothing here judges one.
/// </summary>
public static class CommanderCopy
{
    /// <summary>The heading over the commander, or the question when none is marked.</summary>
    public static string Heading(DeckImportResult deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return deck.Commanders.Count switch
        {
            0 when deck.Candidates.Count == 0 => "No legendary card in the list, so no commander",
            0 => "Which legendary card is the commander?",
            1 => "Commander",
            _ => "Commanders",
        };
    }

    /// <summary>The line under the heading: how to mark one, or a pair.</summary>
    public const string HowToMark = "Click a card to mark it. Two cards mark a pair.";

    /// <summary>"Thrasios, Triton Hero + Tymna the Weaver"; "No commander marked" with none.</summary>
    public static string Names(DeckImportResult deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return deck.Commanders.Count == 0 ? "No commander marked" : string.Join(" + ", deck.Commanders.Select(c => c.Name));
    }

    /// <summary>A colour identity as mana symbols ("{W}{U}", "{C}" when colourless).</summary>
    public static string Pips(string colours)
    {
        ArgumentNullException.ThrowIfNull(colours);
        return colours.Length == 0 ? "{C}" : string.Concat(colours.Select(c => $"{{{c}}}"));
    }

    /// <summary>The marks after a click on <paramref name="name"/>: a marked card is unmarked,
    /// another is marked; a third takes the place of the one marked longest (CR 702.124g: never
    /// more than two).</summary>
    public static IReadOnlyList<string> Toggle(IReadOnlyList<CommanderCard> marked, string name)
    {
        ArgumentNullException.ThrowIfNull(marked);
        var names = marked.Select(c => c.Name).ToList();
        if (!names.Remove(name)) names.Add(name);
        return names.TakeLast(2).ToList();
    }
}
