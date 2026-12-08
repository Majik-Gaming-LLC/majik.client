using Majik.Client.Session;

namespace Majik.Client.Ui.Decks;

/// <summary>One block of the import screen: what is wrong and which cards or lines.</summary>
public sealed record ImportSection(string Heading, string Text);

/// <summary>
/// A checked deck list as the import screen words it (#185). Cards the engine refuses for the same
/// reason are one group with a count: an imported list often has most of its cards waiting on the
/// same thing ("Not yet proved in a game"), and a line each would bury the rest. Every verdict is
/// <see cref="DeckImport"/>'s; this only counts and words it.
/// </summary>
/// <param name="Counts">"Main deck 60 · Sideboard 15": how the list was read.</param>
/// <param name="Verdict">One sentence: playable, or why not.</param>
/// <param name="CanUse">The list can be held as your deck (<see cref="DeckImportResult.CanKeep"/>).</param>
public sealed record ImportReport(string Counts, string Verdict, bool CanUse, IReadOnlyList<ImportSection> Sections,
    IReadOnlyList<string> Notes)
{
    /// <summary>The most unreadable lines listed before "and N more". Every deck-rule message is
    /// listed (#186: each names the card it is about).</summary>
    public const int MostLines = 8;

    public static ImportReport From(DeckImportResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var sections = new List<ImportSection>();
        if (result.Unreadable.Count > 0)
            sections.Add(new($"Lines that were not understood: {result.Unreadable.Count}", Lines(result.Unreadable)));
        if (result.Unknown.Count > 0)
            sections.Add(new($"Unknown cards: {result.Unknown.Count}", Names(result.Unknown.Select(u => (u.Count, u.Name)))));
        if (result.Problems.Count > 0)
            sections.Add(new("Deck rules", string.Join('\n', result.Problems)));
        sections.AddRange(result.Refused
            .GroupBy(r => r.Why, StringComparer.Ordinal)
            .Select(g => (Why: g.Key, Copies: g.Sum(r => r.Copies), Cards: g.ToList()))
            .OrderByDescending(g => g.Copies).ThenBy(g => g.Why, StringComparer.Ordinal)
            .Select(g => new ImportSection($"{g.Copies} {(g.Copies == 1 ? "card" : "cards")}: {g.Why}",
                Names(g.Cards.Select(c => (c.Copies, c.Name))))));

        var commander = result.Format.HasCommander;
        var counts = !commander ? $"Main deck {result.MainCount} · Sideboard {result.SideboardCount}"
            : result.SideboardCount == 0 ? $"{result.Format.Name} deck · {result.MainCount} cards"
            : $"{result.Format.Name} deck · {result.MainCount} cards · {result.SideboardCount} outside it";
        return new ImportReport(counts, Judge(result), result.CanKeep, sections, result.Notes);
    }

    private static string Judge(DeckImportResult result)
    {
        var refused = result.Refused.Sum(r => r.Copies);
        var total = result.MainCount + result.SideboardCount;
        if (result.Format.HasCommander)
        {
            if (result.Unreadable.Count > 0) return "Fix the lines that were not understood and check the list again.";
            if (result.Deck != null) return $"A legal {result.Format.Name} deck, and every card can be played. {result.Format.WhyNoGame}";
            return result.Illegalities.Count > 0 ? $"Not a legal {result.Format.Name} deck yet."
                : $"A legal {result.Format.Name} deck, but {refused} of {total} cards can't be played yet.";
        }
        return result.Deck != null ? "Every card can be played."
            : refused > 0 ? $"{refused} of {total} cards can't be played yet, "
                + "so this deck can't start a game. Take them out or swap them."
            : "This deck can't start a game yet. Fix the list and check it again.";
    }

    // Card names hold commas, so they are set apart with a middle dot.
    private static string Names(IEnumerable<(int Count, string Name)> cards) =>
        string.Join(" · ", cards.Select(c => $"{c.Count} {c.Name}"));

    private static string Lines(IReadOnlyList<string> lines) => string.Join('\n', lines.Count <= MostLines ? lines
        : lines.Take(MostLines).Append($"and {lines.Count - MostLines} more"));
}
