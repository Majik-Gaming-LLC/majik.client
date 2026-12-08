namespace Majik.Client.Session;

/// <summary>
/// Options for a local game against 1 to 4 bots. The human is seat 0 and the bots are seats 1
/// upward, in the order of <paramref name="OtherDecks"/> (a <see cref="GameHost"/> can seat them
/// any way; this is just the local game). <paramref name="Seed"/> drives the engine shuffle, the
/// bots' randomness and who plays first, so a (decks, seed) pair replays the same opening. The
/// screens read the match from these options whoever sits at the table: for an online game they
/// hold the person's deck and the friend's (the seed, auto-pass, bot policy and first seat are
/// then unused; the host decides).
/// </summary>
/// <param name="PlayerName">Display name of the human seat.</param>
/// <param name="PlayerDeck">A built-in deck of the format's kind (<see cref="BuiltInDecks.Names"/>,
/// <see cref="BuiltInDecks.CommanderNames"/>).</param>
/// <param name="OtherDecks">The decks of the other seats, in turn order from yours: each bot's deck
/// (and its archetype), or the friend's in an online game.</param>
/// <param name="Seed">Game seed.</param>
/// <param name="AutoPass">Skip priority windows where passing is the only action.</param>
/// <param name="MaxTurns">Turn cap; reaching it ends the game as a draw.</param>
/// <param name="BotPolicy">How the bots decide; heuristic by default (see <see cref="Session.BotPolicy"/>).</param>
/// <param name="FirstSeat">The index of the seat that plays first when chosen (0 = the human,
/// 1 upward = the bots); null = drawn from the seed (CR 103.1).</param>
public sealed record LocalGameOptions(string PlayerName, string PlayerDeck, IReadOnlyList<string> OtherDecks,
                                      int Seed, bool AutoPass = true, int MaxTurns = 200,
                                      BotPolicy BotPolicy = BotPolicy.Heuristic,
                                      int? FirstSeat = null)
{
    /// <summary>A table of two: you and one bot playing <paramref name="BotDeck"/>.</summary>
    public LocalGameOptions(string PlayerName, string PlayerDeck, string BotDeck,
                            int Seed, bool AutoPass = true, int MaxTurns = 200,
                            BotPolicy BotPolicy = BotPolicy.Heuristic,
                            int? FirstSeat = null)
        : this(PlayerName, PlayerDeck, [BotDeck], Seed, AutoPass, MaxTurns, BotPolicy, FirstSeat)
    {
    }

    /// <summary>The game's format (#183). For an online game, the host's.</summary>
    public MatchFormat Format { get; init; } = MatchFormat.Modern;

    /// <summary><see cref="PlayerDeck"/> of a game dealt from an imported list (#185).</summary>
    public const string ImportedDeck = "Imported";

    /// <summary>The imported list the human is dealt; null for a built-in deck.</summary>
    public PlayableDeck? PlayerList { get; private init; }

    /// <summary>A game against one bot with an imported deck (#185). Only a list nothing refuses
    /// can be one (<see cref="PlayableDeck"/>).</summary>
    public static LocalGameOptions With(PlayableDeck deck, string playerName, string botDeck, int seed) =>
        With(deck, playerName, [botDeck], seed);

    /// <summary>A game against a table of bots with an imported deck (#185).</summary>
    public static LocalGameOptions With(PlayableDeck deck, string playerName, IReadOnlyList<string> botDecks, int seed)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return new LocalGameOptions(playerName, ImportedDeck, botDecks, seed) { PlayerList = deck };
    }

    /// <summary>The human's deck as the screens name it.</summary>
    public string PlayerDeckLabel => PlayerList?.Name ?? BuiltInDecks.Label(PlayerDeck);

    /// <summary>The human's main deck, one entry per copy.</summary>
    public IReadOnlyList<string> PlayerCardNames => PlayerList?.Main ?? BuiltInDecks.GetCardNames(PlayerDeck);

    /// <summary>Who you play, for one line of text: the other deck as <paramref name="name"/> writes
    /// it, or "3 bots" at a larger table.</summary>
    public string Against(Func<string, string> name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return OtherDecks is [var one] ? name(one) : $"{OtherDecks.Count} bots";
    }

    /// <summary>The other decks' names, joined: for logs and file names.</summary>
    public string OtherDecksKey => string.Join('+', OtherDecks);
}
