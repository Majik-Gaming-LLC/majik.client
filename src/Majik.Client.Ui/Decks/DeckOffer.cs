using Majik.Client.Session;

namespace Majik.Client.Ui.Decks;

/// <summary>
/// Which built-in decks the deck pickers offer (#205). A deck the engine marks not available
/// (engine #4886: a game refuses too many of its cards, most because a printed line is not proved in a real game yet) is listed, greyed, with the
/// reason and the count, and can't be chosen for either seat. Availability is only ever the
/// engine's answer (<see cref="DeckAvailability.IsAvailable"/>); nothing here counts cards or
/// names a deck. A deck illegal in the chosen format (#183, <see cref="DeckAvailability.Illegal"/>)
/// is marked with the engine's reason: you can still choose it to read why, and no seat is dealt it.
/// Online (#219) the chosen format is only the one you would host (<see cref="StartOnline"/>).
/// </summary>
public static class DeckOffer
{
    /// <summary>The deck names a game may start with, in list order.</summary>
    public static IReadOnlyList<string> Available(IEnumerable<DeckAvailability> decks) =>
        decks.Where(Dealable).Select(d => d.Deck).ToList();

    private static bool Dealable(DeckAvailability d) => d.IsAvailable && d.Illegal == null;

    /// <summary>True when <paramref name="deck"/> may be your choice: the engine marks it available.
    /// One that is illegal in the format may be chosen, to read why; Start refuses it.</summary>
    public static bool CanChoose(IEnumerable<DeckAvailability> decks, string? deck) =>
        deck != null && decks.Any(d => d.IsAvailable && d.Deck == deck);

    /// <summary>True when a seat may be dealt <paramref name="deck"/>: available and legal.</summary>
    public static bool CanDeal(IEnumerable<DeckAvailability> decks, string? deck) =>
        deck != null && decks.Any(d => Dealable(d) && d.Deck == deck);

    /// <summary>The line on a deck no game starts with: "Not legal in Legacy", or "Not available
    /// yet: 25 of 60 cards are playable" (the engine's count of the copies a game does not refuse).
    /// Empty for a deck a game can start with.</summary>
    public static string Reason(DeckAvailability deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        if (!deck.IsAvailable) return $"Not available yet: {deck.PlayableCards} of {deck.MainDeckCards} cards are playable";
        return deck.Illegal is { } illegal ? $"Not legal in {illegal.Format}" : "";
    }

    /// <summary>The engine's first reason a deck is illegal and how many more there are; empty for
    /// a legal deck.</summary>
    public static string Problems(DeckAvailability deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return deck.Illegal is { } illegal ? First(illegal) : "";
    }

    private static string First(IllegalInFormat illegal) => illegal.Problems.Count == 1
        ? illegal.Problems[0]
        : $"{illegal.Problems[0]} · {illegal.Problems.Count - 1} more";

    private static string Refusal(IllegalInFormat illegal) => $"Not legal in {illegal.Format}: {First(illegal)}";

    /// <summary>The reason in full, for a tooltip: the cards the deck waits on, most copies first
    /// (at most <paramref name="most"/> names, then "and N more"), then every reason the format
    /// refuses it.</summary>
    public static string Detail(DeckAvailability deck, int most = 8)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var illegal = deck.Illegal;
        if (deck.IsAvailable) return illegal == null ? "" : $"{Reason(deck)}\n{string.Join('\n', illegal.Problems)}";
        var lines = new List<string> { Reason(deck) };
        var waiting = deck.Refused.OrderByDescending(r => r.Copies).ThenBy(r => r.Name, StringComparer.Ordinal).ToList();
        if (waiting.Count > 0) lines.Add("Waiting on:");
        lines.AddRange(waiting.Take(most).Select(r => $"{r.Copies}  {r.Name}"));
        if (waiting.Count > most) lines.Add($"and {waiting.Count - most} more");
        if (illegal != null) lines.AddRange(illegal.Problems.Prepend($"Not legal in {illegal.Format}:"));
        return string.Join('\n', lines);
    }

    /// <summary>The deck your picker shows as chosen: the remembered one while it is available,
    /// else the preferred one, else the first a game can start with, else the first available (so
    /// its reason shows); null when none is available. A remembered deck that is not available (or
    /// no longer listed) is never kept.</summary>
    public static string? Choice(IReadOnlyList<DeckAvailability> decks, string? remembered, string? preferred = null)
    {
        ArgumentNullException.ThrowIfNull(decks);
        if (CanChoose(decks, remembered)) return remembered;
        return BotChoice(decks, preferred) ?? decks.FirstOrDefault(d => d.IsAvailable)?.Deck;
    }

    /// <summary>The bot's deck: the remembered one while a seat can be dealt it, else the
    /// preferred one, else the first that can; null when none can.</summary>
    public static string? BotChoice(IReadOnlyList<DeckAvailability> decks, string? remembered, string? preferred = null)
    {
        ArgumentNullException.ThrowIfNull(decks);
        if (CanDeal(decks, remembered)) return remembered;
        if (CanDeal(decks, preferred)) return preferred;
        return decks.FirstOrDefault(Dealable)?.Deck;
    }

    /// <summary>The random opponent's deck for <paramref name="seed"/>: one a seat can be dealt;
    /// null when none can.</summary>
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
        if (Refused(decks, player) is { } blocked) return blocked;
        var botDeck = randomBot ? RandomBot(decks, seed) : BotChoice(decks, bot);
        return new DeckStart(player, botDeck, Notice(decks, label), null);
    }

    // Your own deck first: its reason is the one to act on. Then whether there is any game at all.
    private static DeckStart? Refused(IReadOnlyList<DeckAvailability> decks, string? player)
    {
        if (decks.FirstOrDefault(d => d.Deck == player && d.IsAvailable) is { Illegal: { } illegal })
            return Blocked(Refusal(illegal));
        if (Available(decks).Count == 0) return Blocked(Nothing(decks));
        return CanDeal(decks, player) ? null : Blocked("Choose a deck that is available");
    }

    private static DeckStart Blocked(string why) => new(null, null, null, why);

    /// <summary>No game against the bot in <paramref name="format"/> at all (#186: Commander, until
    /// #188), whatever the decks; null when games can be started in it.</summary>
    public static DeckStart? NoGame(MatchFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        return format.WhyNoGame is { } why ? Blocked(why) : null;
    }

    // Why no built-in deck can be dealt: the format, or cards that are not playable yet.
    private static string Nothing(IReadOnlyList<DeckAvailability> decks) =>
        decks.FirstOrDefault(d => d.IsAvailable && d.Illegal != null)?.Illegal is { } illegal
            ? $"No built-in deck is legal in {illegal.Format} and ready, so the bot has no deck"
            : NoneAvailable;

    /// <summary>What Start does with an imported deck (#185). The list's cards were already checked
    /// (<see cref="PlayableDeck"/>); <paramref name="illegal"/> is what the format chosen now says
    /// of it (#183), and the bot's deck is one a seat can be dealt or there is no game.</summary>
    public static DeckStart StartImported(IReadOnlyList<DeckAvailability> decks, string? bot, bool randomBot, int seed,
        IllegalInFormat? illegal = null)
    {
        ArgumentNullException.ThrowIfNull(decks);
        if (illegal != null) return Blocked(Refusal(illegal));
        if (Available(decks).Count == 0) return Blocked(Nothing(decks));
        return new DeckStart(LocalGameOptions.ImportedDeck, randomBot ? RandomBot(decks, seed) : BotChoice(decks, bot), null, null);
    }

    /// <summary>What Continue does for an online game: only your own deck is chosen here, before you
    /// host or join. The format is the one you would host (#219: a joined game is in the host's), so
    /// it blocks nothing here; hosting checks your deck, and the host checks a joiner's.</summary>
    public static DeckStart StartOnline(IReadOnlyList<DeckAvailability> decks, string? player)
    {
        ArgumentNullException.ThrowIfNull(decks);
        if (!decks.Any(d => d.IsAvailable)) return Blocked(NoneAvailable);
        if (decks.FirstOrDefault(d => d.IsAvailable && d.Deck == player) is not { } deck) return Blocked("Choose a deck that is available");
        var notice = deck.Illegal is { } illegal
            ? $"Not legal in {illegal.Format}, so you can't host with this deck. You can still join a game whose format allows it."
            : null;
        return new DeckStart(player, null, notice, null);
    }

    /// <summary>The line under the bot's deck while fewer than two decks are available; null
    /// with two or more.</summary>
    public static string? Notice(IReadOnlyList<DeckAvailability> decks, Func<string, string> label)
    {
        ArgumentNullException.ThrowIfNull(label);
        var available = Available(decks);
        return available.Count switch
        {
            0 => Nothing(decks),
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
        return Count(decks.Count(Dealable), decks.Count);
    }

    /// <summary><see cref="Count(IReadOnlyCollection{DeckAvailability})"/> on the online deck select
    /// (#219): the format is only the one you would host, so it takes no deck away.</summary>
    public static string CountOnline(IReadOnlyCollection<DeckAvailability> decks)
    {
        ArgumentNullException.ThrowIfNull(decks);
        return Count(decks.Count(d => d.IsAvailable), decks.Count);
    }

    private static string Count(int available, int listed) => available == listed ? "" : $"{available} of {listed} available";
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
