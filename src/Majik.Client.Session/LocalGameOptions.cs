namespace Majik.Client.Session;

/// <summary>
/// Options for a local game against the bot. The human is the Alice seat and the bot the Bob
/// seat (a <see cref="GameHost"/> can seat them any way; this is just the M1 local game).
/// <paramref name="Seed"/> drives the engine shuffle, the bot's randomness and who plays first,
/// so a (decks, seed) pair replays the same opening. The screens read the match from these
/// options whoever the opponent is: for an online game they hold the person's deck and the
/// friend's (the seed, auto-pass, bot policy and first seat are then unused; the host decides).
/// </summary>
/// <param name="PlayerName">Display name of the human seat.</param>
/// <param name="PlayerDeck">A name from <see cref="BuiltInDecks.Names"/>.</param>
/// <param name="OpponentDeck">A name from <see cref="BuiltInDecks.Names"/>: the bot's deck (and
/// its archetype), or the friend's in an online game.</param>
/// <param name="Seed">Game seed.</param>
/// <param name="AutoPass">Skip priority windows where passing is the only action.</param>
/// <param name="MaxTurns">Turn cap; reaching it ends the game as a draw.</param>
/// <param name="BotPolicy">How the bot decides; heuristic by default (see <see cref="Session.BotPolicy"/>).</param>
/// <param name="FirstSeat">Who plays first when chosen (<see cref="Seat.Alice"/> = the human,
/// <see cref="Seat.Bob"/> = the bot); null = the seed's coin flip (CR 103.1).</param>
public sealed record LocalGameOptions(string PlayerName, string PlayerDeck, string OpponentDeck,
                                      int Seed, bool AutoPass = true, int MaxTurns = 200,
                                      BotPolicy BotPolicy = BotPolicy.Heuristic,
                                      Seat? FirstSeat = null)
{
    /// <summary>The game's format (#183). For an online game, the host's.</summary>
    public MatchFormat Format { get; init; } = MatchFormat.Modern;

    /// <summary><see cref="PlayerDeck"/> of a game dealt from an imported list (#185).</summary>
    public const string ImportedDeck = "Imported";

    /// <summary>The imported list the human is dealt; null for a built-in deck.</summary>
    public PlayableDeck? PlayerList { get; private init; }

    /// <summary>A game against the bot with an imported deck (#185). Only a list nothing refuses
    /// can be one (<see cref="PlayableDeck"/>).</summary>
    public static LocalGameOptions With(PlayableDeck deck, string playerName, string botDeck, int seed)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return new LocalGameOptions(playerName, ImportedDeck, botDeck, seed) { PlayerList = deck };
    }

    /// <summary>The human's deck as the screens name it.</summary>
    public string PlayerDeckLabel => PlayerList?.Name ?? BuiltInDecks.Label(PlayerDeck);

    /// <summary>The human's main deck, one entry per copy.</summary>
    public IReadOnlyList<string> PlayerCardNames => PlayerList?.Main ?? BuiltInDecks.GetCardNames(PlayerDeck);
}
