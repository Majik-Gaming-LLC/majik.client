using Majik.Client.Session;

namespace Majik.Client.Ui.Decks;

/// <summary>
/// Which built-in decks the deck pickers offer (#205). A deck the engine marks not available
/// (engine #4886: a game refuses too many of its cards, most because a printed line is not proved in a real game yet) is listed, greyed, with the
/// reason and the count, and can't be chosen for either seat. Availability is only ever the
/// engine's answer (<see cref="DeckAvailability.IsAvailable"/>); nothing here counts cards or
/// names a deck.
/// </summary>
public static class DeckOffer
{
    /// <summary>The deck names a game may start with, in list order.</summary>
    public static IReadOnlyList<string> Available(IEnumerable<DeckAvailability> decks) =>
        decks.Where(d => d.IsAvailable).Select(d => d.Deck).ToList();

    /// <summary>True when <paramref name="deck"/> is listed and the engine marks it available.</summary>
    public static bool CanChoose(IEnumerable<DeckAvailability> decks, string? deck) =>
        deck != null && decks.Any(d => d.IsAvailable && d.Deck == deck);

    /// <summary>The line on a deck that can't be chosen: "Not available yet: 25 of 60 cards are
    /// playable" (the engine's count of the copies a game does not refuse). Empty for an available deck.</summary>
    public static string Reason(DeckAvailability deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return deck.IsAvailable ? "" : $"Not available yet: {deck.PlayableCards} of {deck.MainDeckCards} cards are playable";
    }

    /// <summary>The reason with the cards the deck waits on, most copies first, for a tooltip:
    /// at most <paramref name="most"/> names, then "and N more".</summary>
    public static string Detail(DeckAvailability deck, int most = 8)
    {
        ArgumentNullException.ThrowIfNull(deck);
        if (deck.IsAvailable) return "";
        var waiting = deck.Refused.OrderByDescending(r => r.Copies).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();
        if (waiting.Count == 0) return Reason(deck);
        var lines = waiting.Take(most).Select(r => $"{r.Copies}  {r.Name}").ToList();
        if (waiting.Count > most) lines.Add($"and {waiting.Count - most} more");
        return $"{Reason(deck)}\nWaiting on:\n{string.Join("\n", lines)}";
    }

    /// <summary>The deck a picker shows as chosen: the remembered one while it is available, else
    /// the preferred one, else the first available deck; null when none is available. A remembered
    /// deck that is not available (or no longer listed) is never kept.</summary>
    public static string? Choice(IReadOnlyList<DeckAvailability> decks, string? remembered, string? preferred = null)
    {
        ArgumentNullException.ThrowIfNull(decks);
        if (CanChoose(decks, remembered)) return remembered;
        if (CanChoose(decks, preferred)) return preferred;
        return decks.FirstOrDefault(d => d.IsAvailable)?.Deck;
    }

    /// <summary>The random opponent's deck for <paramref name="seed"/>: one of the available
    /// decks; null when none is available.</summary>
    public static string? RandomBot(IReadOnlyList<DeckAvailability> decks, int seed)
    {
        var available = Available(decks);
        return available.Count == 0 ? null : available[new Random(seed).Next(available.Count)];
    }

    /// <summary>
    /// What Start does for a game against the bot. Both decks are available ones or the start is
    /// blocked with the reason: a deck that is not available is never dealt. With one deck
    /// available both seats play it (the notice says so); with none there is no game.
    /// </summary>
    /// <param name="player">The player's chosen deck.</param>
    /// <param name="bot">The bot's chosen deck (ignored with <paramref name="randomBot"/>).</param>
    /// <param name="label">A deck's name for people.</param>
    public static DeckStart Start(IReadOnlyList<DeckAvailability> decks, string? player, string? bot, bool randomBot, int seed,
        Func<string, string> label)
    {
        ArgumentNullException.ThrowIfNull(decks);
        ArgumentNullException.ThrowIfNull(label);
        var available = Available(decks);
        if (available.Count == 0) return new DeckStart(null, null, null, NoneAvailable);
        if (!CanChoose(decks, player)) return new DeckStart(null, null, null, "Choose a deck that is available");
        var botDeck = randomBot ? RandomBot(decks, seed) : Choice(decks, bot);
        return new DeckStart(player, botDeck, Notice(decks, label), null);
    }

    /// <summary>What Start does with an imported deck (#185). The list was already checked
    /// (<see cref="PlayableDeck"/>); only the bot's deck is chosen here, an available one or no game.</summary>
    public static DeckStart StartImported(IReadOnlyList<DeckAvailability> decks, string? bot, bool randomBot, int seed)
    {
        ArgumentNullException.ThrowIfNull(decks);
        if (Available(decks).Count == 0) return new DeckStart(null, null, null, NoneAvailable);
        return new DeckStart(LocalGameOptions.ImportedDeck, randomBot ? RandomBot(decks, seed) : Choice(decks, bot), null, null);
    }

    /// <summary>What Continue does for an online game: only your own deck is chosen here.</summary>
    public static DeckStart StartOnline(IReadOnlyList<DeckAvailability> decks, string? player)
    {
        ArgumentNullException.ThrowIfNull(decks);
        if (Available(decks).Count == 0) return new DeckStart(null, null, null, NoneAvailable);
        return CanChoose(decks, player)
            ? new DeckStart(player, null, null, null)
            : new DeckStart(null, null, null, "Choose a deck that is available");
    }

    /// <summary>The line under the bot's deck while fewer than two decks are available; null
    /// with two or more.</summary>
    public static string? Notice(IReadOnlyList<DeckAvailability> decks, Func<string, string> label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var available = Available(decks);
        return available.Count switch
        {
            0 => NoneAvailable,
            1 => $"Only {label(available[0])} is available, so the bot plays it too",
            _ => null,
        };
    }

    /// <summary>Shown instead of a game when the engine marks every deck not available.</summary>
    public const string NoneAvailable = "No deck is available yet: every deck has cards that are not playable yet";

    /// <summary>"2 of 21 decks available" under the tiles; empty when every deck is.</summary>
    public static string Count(IReadOnlyCollection<DeckAvailability> decks)
    {
        ArgumentNullException.ThrowIfNull(decks);
        var available = decks.Count(d => d.IsAvailable);
        return available == decks.Count ? "" : $"{available} of {decks.Count} available";
    }
}

/// <summary>What Start does: the two decks to deal, or why there is no game.</summary>
/// <param name="PlayerDeck">The player's deck; null when blocked.</param>
/// <param name="BotDeck">The bot's deck; null when blocked or online.</param>
/// <param name="Notice">A line to show beside a start that goes ahead (one deck for both seats).</param>
/// <param name="Blocked">Why no game starts; null when one does.</param>
public sealed record DeckStart(string? PlayerDeck, string? BotDeck, string? Notice, string? Blocked)
{
    public bool CanStart => Blocked == null;
}
