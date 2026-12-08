namespace Majik.Client.Session;

/// <summary>One of the two seats of an engine game. The engine names them Alice and Bob; which
/// one a person or bot sits in is the host's choice, so nothing should assume a viewer is
/// <see cref="Alice"/>.</summary>
public enum Seat { Alice = 0, Bob = 1 }

/// <summary>Who answers a seat's decisions.</summary>
public enum SeatController
{
    /// <summary>A person (local UI, a scripted test player, or later a remote guest): the seat
    /// keeps the engine's default <c>RemoteAgent</c> and is driven through an <see cref="IGameSession"/>.</summary>
    Human,

    /// <summary>The built-in bot (<c>BotPlayerAgent</c>), using <see cref="GameHostOptions.BotPolicy"/>.</summary>
    Bot,
}

/// <summary>How a bot seat decides.</summary>
public enum BotPolicy
{
    /// <summary>The pure-heuristic strategy (<c>BotConfig.Strategy = "heuristic"</c>). The M1
    /// default: a whole game in milliseconds, and it never runs a search over the live game.</summary>
    Heuristic,

    /// <summary>MCTS-backed search (<c>BotConfig.Strategy = "mcts"</c>). Not for M1 play: the
    /// engine review (2026-11-27) found the search mutates the live game through shared ability
    /// objects, allocates tens of GB per game and thinks 0.7-1.6 s per decision.</summary>
    Mcts,
}

/// <summary>One seat of a hosted game.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Deck">A name from <see cref="BuiltInDecks.Names"/>; for a bot seat also its archetype.</param>
/// <param name="Controller">Human (answered through a session) or bot.</param>
/// <param name="List">An imported list a human seat is dealt instead of <paramref name="Deck"/>
/// (#185); null for a built-in deck.</param>
public sealed record SeatOptions(string Name, string Deck, SeatController Controller = SeatController.Human,
                                 PlayableDeck? List = null);

/// <summary>Options for <see cref="GameHost.Start(GameHostOptions)"/>.</summary>
/// <param name="Alice">The Alice seat.</param>
/// <param name="Bob">The Bob seat.</param>
/// <param name="Seed">Drives the shuffle, the bots' randomness and who plays first.</param>
/// <param name="AutoPass">Skip priority windows where passing is a human seat's only action.</param>
/// <param name="MaxTurns">Turn cap; reaching it ends the game as a draw.</param>
/// <param name="BotPolicy">Strategy for every bot seat.</param>
/// <param name="FirstSeat">The seat that plays first, when the players chose one (CR 103.1);
/// null = decided by the seed.</param>
public sealed record GameHostOptions(SeatOptions Alice, SeatOptions Bob, int Seed,
                                     bool AutoPass = true, int MaxTurns = 200,
                                     BotPolicy BotPolicy = BotPolicy.Heuristic,
                                     Seat? FirstSeat = null)
{
    /// <summary>The game's format (#183): each seat's deck is checked against it.</summary>
    public MatchFormat Format { get; init; } = MatchFormat.Modern;

    /// <summary>The options of <paramref name="seat"/>.</summary>
    public SeatOptions For(Seat seat) => seat == Seat.Alice ? Alice : Bob;
}
