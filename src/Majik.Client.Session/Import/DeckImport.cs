using Majik.Core.Api;
using Majik.Core.Rules;

namespace Majik.Client.Session;

/// <summary>A card of an imported list that a game refuses.</summary>
/// <param name="Copies">Its copies in the main deck and the sideboard together.</param>
/// <param name="Why">The engine's plain words (<c>CardRefusal.Summary</c>).</param>
public sealed record RefusedImportCard(string Name, int Copies, string Why);

/// <summary>
/// A deck list a game can be dealt. Only <see cref="DeckImport.Check"/> makes one, and only for a
/// list nothing refuses: a card a game refuses must never enter a game, because one put onto the
/// battlefield by an effect is not checked again (engine #4945).
/// </summary>
public sealed class PlayableDeck
{
    internal PlayableDeck(string name, IReadOnlyList<string> main, IReadOnlyList<string> sideboard) =>
        (Name, Main, Sideboard) = (name, main, sideboard);

    /// <summary>The list's own name, else "Imported deck".</summary>
    public string Name { get; }

    /// <summary>Card names of the main deck, one entry per copy, as the card pool names them.</summary>
    public IReadOnlyList<string> Main { get; }

    /// <summary>Card names of the sideboard, one entry per copy.</summary>
    public IReadOnlyList<string> Sideboard { get; }
}

/// <summary>What a pasted list holds and everything that keeps it from being played.</summary>
/// <param name="Main">The main deck, one line a card, under the pool's names (an unknown card
/// under the name written).</param>
/// <param name="Unreadable">Lines of the text that were not understood.</param>
/// <param name="Unknown">Cards no card in the pool is called.</param>
/// <param name="Problems">The engine's deck and format check, in its words.</param>
/// <param name="Refused">The cards a game refuses, most copies first.</param>
/// <param name="Notes">What was left out or moved while reading; none of it blocks the deck.</param>
/// <param name="Deck">The deck to deal; null when anything above (but a note) stands.</param>
public sealed record DeckImportResult(IReadOnlyList<DeckListLine> Main, IReadOnlyList<DeckListLine> Sideboard,
    IReadOnlyList<string> Unreadable, IReadOnlyList<DeckListLine> Unknown, IReadOnlyList<string> Problems,
    IReadOnlyList<RefusedImportCard> Refused, IReadOnlyList<string> Notes, PlayableDeck? Deck)
{
    public int MainCount => Main.Sum(l => l.Count);
    public int SideboardCount => Sideboard.Sum(l => l.Count);
}

/// <summary>
/// Import of a pasted deck list (#185). The client reads the text and looks the names up; the
/// verdict is the engine's own: <see cref="DeckCheck.Problems"/> (deck rules, format legality,
/// cards it cannot play) and, for the plain words, <see cref="DeckSupport.Unsupported"/>.
/// </summary>
public static class DeckImport
{
    /// <summary>The name of an imported deck whose list gives none.</summary>
    public const string DefaultName = "Imported deck";

    private const int MaxNameLength = 40;

    /// <summary>Read and check <paramref name="text"/>. Safe to call off the main thread; the first
    /// call reads the card pool.</summary>
    public static DeckImportResult Check(string text, MatchFormat? format = null)
    {
        var parsed = DeckListParser.Parse(text);
        var unknown = new List<DeckListLine>();
        var main = Resolve(parsed.Main, unknown);
        var side = Resolve(parsed.Sideboard, unknown);
        unknown = Merge(unknown);
        var unknownNames = unknown.Select(u => u.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var copies = Merge(main.Concat(side).Where(l => !unknownNames.Contains(l.Name)));
        var count = copies.ToDictionary(l => l.Name, l => l.Count, StringComparer.Ordinal);
        var refused = DeckSupport.Unsupported(count.Keys)
            .Select(c => new RefusedImportCard(c.Name, count[c.Name], c.Why))
            .OrderByDescending(c => c.Copies).ThenBy(c => c.Name, StringComparer.Ordinal)
            .ToList();

        // CR 100.2, 100.4 — in the format the player chose (#183), Modern unless said.
        var engine = DeckCheck.Problems(
            main.Select(l => new DeckListEntry(l.Name, l.Count)).ToList(),
            side.Select(l => new DeckListEntry(l.Name, l.Count)).ToList(),
            (format ?? MatchFormat.Modern).Engine, CardPool.Value);

        // A refused card is listed once, with the plain words; whatever else the engine says is shown.
        var named = refused.Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var problems = engine
            .Where(p => p.Kind != DeckProblemKind.UnknownCard)
            .Where(p => !(p.Kind is DeckProblemKind.NotImplemented or DeckProblemKind.NotPlayable
                && p.CardName != null && named.Contains(CardNames.Resolve(p.CardName) ?? p.CardName)))
            .Select(p => p.Message)
            .ToList();
        if (parsed.HasCommander) problems.Insert(0, "This list has a commander. Commander decks can't be imported yet.");

        // The engine's whole answer decides, whatever the screen leaves out.
        var playable = parsed.Unreadable.Count == 0 && unknown.Count == 0 && engine.Count == 0
            && refused.Count == 0 && !parsed.HasCommander;
        var name = parsed.Name is { Length: > 0 } given
            ? given[..Math.Min(given.Length, MaxNameLength)].Trim()
            : DefaultName;
        return new DeckImportResult(main, side, parsed.Unreadable, unknown, problems, refused, parsed.Notes,
            playable ? new PlayableDeck(name, Copies(main).AsReadOnly(), Copies(side).AsReadOnly()) : null);
    }

    private static List<DeckListLine> Resolve(IEnumerable<DeckListLine> lines, List<DeckListLine> unknown) =>
        Merge(lines.Select(line =>
        {
            if (CardNames.Resolve(line.Name) is { } name) return line with { Name = name };
            unknown.Add(line);
            return line;
        }).ToList());

    // The engine's check takes one entry for each name.
    private static List<DeckListLine> Merge(IEnumerable<DeckListLine> lines) =>
        lines.GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DeckListLine(g.Sum(l => l.Count), g.First().Name))
            .ToList();

    private static List<string> Copies(IEnumerable<DeckListLine> lines) =>
        lines.SelectMany(l => Enumerable.Repeat(l.Name, l.Count)).ToList();
}
