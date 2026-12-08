using System.Collections.Concurrent;
using Majik.Core.Rules;

namespace Majik.Client.Session;

/// <summary>
/// Whether a deck, or a card, may be in a game of a format (#183). Every verdict and every deck
/// message is the engine's: <see cref="DeckValidator"/>, the deck and format half of its
/// <c>DeckCheck</c>. The other half (cards the engine cannot play yet) is not a matter of format
/// and is shown as before (<see cref="DeckSupport"/>).
/// </summary>
public static class DeckLegality
{
    private static readonly ConcurrentDictionary<(string Deck, string Format), IReadOnlyList<string>> BuiltIn = new();

    /// <summary>Everything that makes the list illegal in <paramref name="format"/>, in the
    /// engine's words; empty when it may be played.</summary>
    /// <param name="main">Card names of the main deck, one entry per copy.</param>
    /// <param name="sideboard">Card names of the sideboard, one entry per copy.</param>
    /// <param name="commanders">The cards of <paramref name="main"/> the list marks as its
    /// commander or partner pair (CR 903.3); null or empty when it marks none.</param>
    public static IReadOnlyList<string> Problems(IEnumerable<string> main, IEnumerable<string> sideboard, MatchFormat format,
        IReadOnlyCollection<string>? commanders = null)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(sideboard);
        ArgumentNullException.ThrowIfNull(format);
        return DeckValidator.Check(Entries(main, commanders), Entries(sideboard), format.Engine, CardPool.Value)
            .Select(p => p.Message).ToList();
    }

    /// <summary><see cref="Problems"/> of a built-in deck, kept per deck and format.</summary>
    /// <exception cref="ArgumentException">Unknown deck name.</exception>
    public static IReadOnlyList<string> OfBuiltIn(string deck, MatchFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        return BuiltIn.GetOrAdd((deck, format.Id),
            _ => Problems(BuiltInDecks.GetCardNames(deck), BuiltInDecks.GetSideboardNames(deck), format,
                BuiltInDecks.GetCommanderNames(deck)));
    }

    /// <summary>What <paramref name="format"/> says of the card, for where its text is shown:
    /// "Banned in Legacy", "Restricted in Vintage", "Not legal in Standard"; null for a legal card
    /// and for a name that is no card (a token).</summary>
    public static string? CardNote(string cardName, MatchFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (string.IsNullOrWhiteSpace(cardName) || CardNames.Resolve(cardName) is not { } name
            || CardPool.Value.GetByName(name) is not { } card) return null;
        return card.LegalityIn(format.Engine) switch
        {
            CardLegality.Banned => $"Banned in {format.Name}",
            CardLegality.Restricted => $"Restricted in {format.Name}",
            CardLegality.NotLegal => $"Not legal in {format.Name}",
            _ => null,
        };
    }

    // The engine takes one entry for each name.
    private static List<DeckListEntry> Entries(IEnumerable<string> names, IReadOnlyCollection<string>? commanders = null) =>
        names.GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .Select(g => new DeckListEntry(g.Key, g.Count(), commanders?.Contains(g.Key, StringComparer.OrdinalIgnoreCase) == true))
            .ToList();
}

/// <summary>A game was not started because a deck is illegal in its format. The message names the
/// deck and the format and gives every reason, one a line, ready to show.</summary>
public sealed class IllegalDeckException : InvalidOperationException
{
    /// <param name="deck">The deck as the player knows it ("The Burn deck", an imported list's name).</param>
    public IllegalDeckException(string deck, MatchFormat format, IReadOnlyList<string> problems)
        : base($"{deck} can't be played in {format.Name}:\n{string.Join('\n', problems)}")
    {
        Format = format;
        Problems = problems;
    }

    public MatchFormat Format { get; }

    public IReadOnlyList<string> Problems { get; }

    /// <summary>Throws when <paramref name="seat"/>'s deck is illegal in <paramref name="format"/>.</summary>
    internal static void ThrowIfIllegal(SeatOptions seat, MatchFormat format)
    {
        var problems = seat.List is { } list
            ? DeckLegality.Problems(list.Main, list.Sideboard, format, list.Commanders)
            : DeckLegality.OfBuiltIn(seat.Deck, format);
        if (problems.Count > 0)
            throw new IllegalDeckException(seat.List?.Name ?? $"The {BuiltInDecks.Label(seat.Deck)} deck", format, problems);
    }
}
