using Majik.Bot.Decks;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session;

/// <summary>
/// A local game against the bot: a <see cref="GameHost"/> with the human on the Alice seat and
/// <see cref="Majik.Bot.BotPlayerAgent"/> on the Bob seat. Everything else (threading, faults,
/// masking) is the host's; this wrapper only owns the host, so disposing it ends the game.
/// </summary>
public sealed class LocalGameSession : IGameSession
{
    private readonly GameHost _host;
    private readonly SeatSession _seat;

    private LocalGameSession(GameHost host)
    {
        _host = host;
        _seat = host.Seated(Seat.Alice);
    }

    /// <inheritdoc />
    public Guid ViewerId => _seat.ViewerId;

    /// <summary>The host running this game.</summary>
    internal GameHost Host => _host;

    /// <summary>The human seat's session.</summary>
    internal SeatSession HumanSeat => _seat;

    /// <inheritdoc cref="GameHost.EngineTask"/>
    internal Task EngineTask => _host.EngineTask;

    /// <summary>Build both decks, create the game and start the engine on a background task.
    /// Returns once the engine task is scheduled; the first message is the human's mulligan
    /// prompt (possibly preceded by events).</summary>
    /// <exception cref="ArgumentException">Unknown deck name.</exception>
    /// <exception cref="IllegalDeckException">A deck is illegal in the game's format (#183).</exception>
    /// <exception cref="InvalidOperationException">A deck card is missing from the pool or the deck is too small.</exception>
    public static LocalGameSession Start(LocalGameOptions o) => Start(o, new SessionTestHooks());

    internal static LocalGameSession Start(LocalGameOptions o, SessionTestHooks hooks)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentException.ThrowIfNullOrWhiteSpace(o.PlayerName);
        var host = GameHost.Start(new GameHostOptions(
            Alice: new SeatOptions(o.PlayerName, o.PlayerDeck, SeatController.Human, o.PlayerList),
            Bob: new SeatOptions(BotDeckCatalog.DisplayName(o.OpponentDeck), o.OpponentDeck, SeatController.Bot),
            Seed: o.Seed, AutoPass: o.AutoPass, MaxTurns: o.MaxTurns, BotPolicy: o.BotPolicy,
            FirstSeat: o.FirstSeat) { Format = o.Format }, hooks);
        return new LocalGameSession(host);
    }

    /// <summary>Seat that plays first (0 = human, 1 = bot), derived from the seed.</summary>
    internal static int FirstPlayerSlot(int seed) => GameHost.FirstPlayerSlot(seed);

    /// <inheritdoc />
    public GameStateDto? GetState() => _seat.GetState();

    /// <inheritdoc />
    public bool TryDequeue(out SessionMessage message) => _seat.TryDequeue(out message);

    /// <inheritdoc cref="SeatSession.WaitForMessage"/>
    internal bool WaitForMessage(TimeSpan timeout) => _seat.WaitForMessage(timeout);

    /// <inheritdoc cref="SeatSession.WaitForMessage"/>
    internal Task<bool> WaitForMessageAsync(TimeSpan timeout) => _seat.WaitForMessageAsync(timeout);

    /// <inheritdoc />
    public Task<SubmitResult> SubmitAsync(GameCommand command, CancellationToken ct = default) =>
        _seat.SubmitAsync(command, ct);

    /// <inheritdoc />
    /// <remarks>Engine concede (CR 104.3a): the human loses, the bot wins.</remarks>
    public Task ConcedeAsync() => _seat.ConcedeAsync();

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _host.DisposeAsync();
}
