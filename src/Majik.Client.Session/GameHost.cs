using Majik.Bot;
using Majik.Core.Api;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.Events;

namespace Majik.Client.Session;

/// <summary>Test-only seams into <see cref="GameHost"/>.</summary>
/// <param name="ConfigureFacade">Runs after the facade is built and subscribed, before the engine starts.</param>
/// <param name="OnEngineCallback">Runs at the top of every engine callback (prompt or event).</param>
/// <param name="AliceDeckCards">Replaces the Alice seat's built-in deck with this card list (no sideboard).</param>
/// <param name="BobDeckCards">Replaces the Bob seat's built-in deck with this card list (no sideboard);
/// a bot seat keeps its deck name for its strategy.</param>
/// <param name="AnyDeck">Deals the built-in lists as they are, without the format's deck check: some
/// lists that no game is offered yet break it (more than four copies with the sideboard).</param>
internal sealed record SessionTestHooks(
    Action<GameFacade>? ConfigureFacade = null,
    Action? OnEngineCallback = null,
    IReadOnlyList<string>? AliceDeckCards = null,
    IReadOnlyList<string>? BobDeckCards = null,
    bool AnyDeck = false);

/// <summary>
/// Owns one engine game: the <see cref="GameFacade"/>, the background task running it, fault
/// routing and disposal. Seat-agnostic: each seat is a human (driven through the
/// <see cref="IGameSession"/> from <see cref="SessionFor"/>) or a bot. The local M1 game is one
/// human and one bot (<see cref="LocalGameSession"/>); a player-hosted online game (M2) is two
/// human seats, one of them forwarded to the guest.
/// <list type="bullet">
/// <item>Human seats keep the facade's default <c>RemoteAgent</c>, so prompts, commands, state and
///   events are the same DTOs the server sends over SignalR. Bot seats get a
///   <see cref="BotPlayerAgent"/> before the game starts.</item>
/// <item>The engine runs inside <see cref="Task.Run(Func{Task})"/>: <c>StartFullGameAsync</c> runs
///   synchronously to its first await and the engine blocks its thread on agent answers, so it
///   must never run on the UI thread. Engine callbacks only enqueue messages.</item>
/// <item>Event-handler faults are routed to this game's sessions as <see cref="EndedMessage"/>
///   (Faulted) through <see cref="EngineFaultRouter"/> instead of crashing the process.</item>
/// </list>
/// </summary>
public sealed class GameHost : IAsyncDisposable
{
    /// <summary>How long dispose / concede wait for the engine task to finish.</summary>
    internal static readonly TimeSpan EngineStopTimeout = TimeSpan.FromSeconds(10);


    private readonly GameFacade _facade;
    private readonly GameHostOptions _options;
    private readonly SessionTestHooks _hooks;
    private readonly SeatSession?[] _sessions = new SeatSession?[2];  // by Seat; null = bot seat
    private readonly BotPlayerAgent?[] _bots = new BotPlayerAgent?[2];
    private readonly CancellationTokenSource _cts = new();
    private readonly List<IDisposable> _subscriptions = new();
    private readonly object _submitGate = new();  // one facade submit at a time
    private int _disposed;
    private Task _engineTask = Task.CompletedTask;

    private GameHost(GameFacade facade, GameHostOptions options, SessionTestHooks hooks)
    {
        _facade = facade;
        _options = options;
        _hooks = hooks;
    }

    /// <summary>The background task running the engine. Completes after the game ends, is
    /// conceded, the host is disposed, or the engine faults; it never faults itself.</summary>
    internal Task EngineTask => _engineTask;

    /// <summary>Engine player id of <paramref name="seat"/>.</summary>
    public Guid PlayerId(Seat seat) => seat == Seat.Alice ? _facade.Alice.Id : _facade.Bob.Id;

    /// <summary>The session of a human seat. Every call for the same seat returns the same session.</summary>
    /// <exception cref="ArgumentException"><paramref name="seat"/> is a bot seat.</exception>
    public IGameSession SessionFor(Seat seat) => Seated(seat);

    internal SeatSession Seated(Seat seat) =>
        _sessions[(int)seat] ?? throw new ArgumentException($"Seat {seat} is played by the bot; it has no session.", nameof(seat));

    /// <summary>The bot agent on <paramref name="seat"/>, or null for a human seat (test seam).</summary>
    internal BotPlayerAgent? BotOn(Seat seat) => _bots[(int)seat];

    /// <summary>The engine's strategy name for <paramref name="policy"/> (<c>BotConfig.Strategy</c>).</summary>
    internal static string StrategyFor(BotPolicy policy) => policy switch
    {
        BotPolicy.Heuristic => BotSeat.DefaultStrategy,
        BotPolicy.Mcts => "mcts",
        _ => throw new ArgumentOutOfRangeException(nameof(policy), policy, "Unknown bot policy."),
    };

    /// <summary>Bot configuration for a bot seat playing <paramref name="deck"/>: the engine's
    /// (<c>BotSeat.ConfigFor</c>, engine #3906). Its combat search is bounded by work, not time,
    /// so a seed plays the same game on any machine and under any load.</summary>
    internal static BotConfig BotConfigFor(string deck, int seed, BotPolicy policy) =>
        BotSeat.ConfigFor(deck, seed, StrategyFor(policy));

    /// <summary>The one place a bot seat's agent is built: the engine's <c>BotSeat.Create</c>, the
    /// same construction as the engine's full-game gate (engine #3849 / #3906, majik.client#45).</summary>
    private static BotPlayerAgent CreateBot(Majik.Core.Players.Player player, GameHostOptions o, Seat seat) =>
        BotSeat.Create(player, o.For(seat).Deck, o.Seed, StrategyFor(o.BotPolicy));

    /// <summary>Seat that plays first (0 = Alice, 1 = Bob) when no one chose: the engine's coin flip
    /// for the seed (<c>BotSeat.FirstPlayerSlot</c>), so a seed starts the same game as in the
    /// engine's gate.</summary>
    internal static int FirstPlayerSlot(int seed) => BotSeat.FirstPlayerSlot(seed);

    /// <summary>Seat that plays first: the chosen one, else the seed's coin flip (CR 103.1).</summary>
    internal static int StartingSlot(Seat? chosen, int seed) => chosen is { } seat ? (int)seat : FirstPlayerSlot(seed);

    private static IReadOnlyList<Majik.Core.Cards.ICard> MainDeckFor(Majik.Core.CardData.ICardRepository repo, SeatOptions seat) =>
        seat.List is { } list ? BuiltInDecks.BuildCards(repo, list.Name, list.Main) : BuiltInDecks.BuildMain(repo, seat.Deck);

    private static IReadOnlyList<Majik.Core.Cards.ICard> SideboardFor(Majik.Core.CardData.ICardRepository repo, SeatOptions seat) =>
        seat.List is { } list ? BuiltInDecks.BuildCards(repo, list.Name, list.Sideboard) : BuiltInDecks.BuildSideboard(repo, seat.Deck);

    /// <summary>Build both decks, create the game and start the engine on a background task.
    /// Returns once the engine task is scheduled; each human seat's first message is its
    /// mulligan prompt (possibly preceded by events).</summary>
    /// <exception cref="ArgumentException">Unknown deck name.</exception>
    /// <exception cref="IllegalDeckException">A seat's deck or sideboard is illegal in the format.</exception>
    /// <exception cref="InvalidOperationException">A deck card is missing from the pool or the deck is too small.</exception>
    public static GameHost Start(GameHostOptions options) => Start(options, new SessionTestHooks());

    internal static GameHost Start(GameHostOptions o, SessionTestHooks hooks)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(hooks);
        ArgumentNullException.ThrowIfNull(o.Alice);
        ArgumentNullException.ThrowIfNull(o.Bob);
        ArgumentException.ThrowIfNullOrWhiteSpace(o.Alice.Name);
        ArgumentException.ThrowIfNullOrWhiteSpace(o.Bob.Name);
        if (o.MaxTurns < 1) throw new ArgumentOutOfRangeException(nameof(o), "MaxTurns must be at least 1.");
        if (!Enum.IsDefined(o.BotPolicy)) throw new ArgumentOutOfRangeException(nameof(o), o.BotPolicy, "Unknown bot policy.");
        if (new[] { o.Alice, o.Bob }.Any(s => s is { Controller: SeatController.Bot, List: not null }))
            throw new ArgumentException("A bot plays a built-in deck: its deck name is its archetype.", nameof(o));

        // CR 100.2 — the engine's deck check, before any game is built (the facade checks no deck).
        // A card the engine cannot play yet is not a matter of format and does not stop a game here.
        if (!hooks.AnyDeck)
        {
            if (hooks.AliceDeckCards == null) IllegalDeckException.ThrowIfIllegal(o.Alice, o.Format);
            if (hooks.BobDeckCards == null) IllegalDeckException.ThrowIfIllegal(o.Bob, o.Format);
        }

        var repo = CardPool.Value;
        var facade = GameFacade.Create(
            aliceName: o.Alice.Name,
            bobName: o.Bob.Name,
            aliceDeck: hooks.AliceDeckCards is { } custom
                ? BuiltInDecks.BuildCards(repo, "(custom)", custom)
                : MainDeckFor(repo, o.Alice),
            bobDeck: hooks.BobDeckCards is { } customBob
                ? BuiltInDecks.BuildCards(repo, "(custom)", customBob)
                : MainDeckFor(repo, o.Bob),
            cardRepo: repo,
            format: o.Format.Engine);
        if (hooks.AliceDeckCards == null)
            facade.PopulateSideboard(facade.Alice, SideboardFor(repo, o.Alice));
        if (hooks.BobDeckCards == null)
            facade.PopulateSideboard(facade.Bob, SideboardFor(repo, o.Bob));

        var host = new GameHost(facade, o, hooks);
        foreach (var seat in new[] { Seat.Alice, Seat.Bob })
        {
            var player = seat == Seat.Alice ? facade.Alice : facade.Bob;
            if (o.For(seat).Controller == SeatController.Bot)
            {
                var bot = CreateBot(player, o, seat);
                if (seat == Seat.Alice) facade.ReplaceAliceAgent(bot);
                else facade.ReplaceBobAgent(bot);
                host._bots[(int)seat] = bot;
            }
            else
            {
                host._sessions[(int)seat] = new SeatSession(host, seat, player.Id);
            }
        }

        host.Subscribe();
        hooks.ConfigureFacade?.Invoke(facade);
        host._engineTask = Task.Run(host.RunEngineAsync);
        return host;
    }

    /// <inheritdoc />
    /// <remarks>Detaches every seat session, stops the engine and releases the game.</remarks>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        foreach (var s in _sessions) s?.Detach(); // nothing more is reported after dispose
        foreach (var s in _subscriptions) s.Dispose();
        _subscriptions.Clear();

        if (await StopEngineAsync().ConfigureAwait(false))
        {
            _facade.Dispose();
            _cts.Dispose();
        }
        else
        {
            // The engine is blocked somewhere that ignores cancellation. Leave its objects alone
            // (it still holds them) and say so; a new game is unaffected.
            Console.Error.WriteLine(
                $"[majik.client] engine task for game {_facade.GameId} did not stop within {EngineStopTimeout.TotalSeconds:F0}s of dispose.");
        }
    }

    internal GameStateDto? GetStateFor(Guid viewerId) =>
        Volatile.Read(ref _disposed) != 0 ? null : _facade.GetStateFor(viewerId);

    internal SubmitResult Submit(GameCommand command)
    {
        lock (_submitGate)
        {
            // GameFacade.SubmitAsync hands the command to the seat's RemoteAgent synchronously,
            // then awaits the engine's next prompt. A refusal therefore surfaces as an
            // already-faulted task, with the same prompt still pending; anything that faults later
            // is the game loop and reaches RunEngineAsync.
            var submitted = _facade.SubmitAsync(command, CancellationToken.None);
            if (submitted.IsFaulted) return SubmitResult.Rejected(submitted.Exception!.GetBaseException().Message);
            _ = submitted.ContinueWith(
                static t => _ = t.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        return SubmitResult.Ok;
    }

    /// <summary>CR 104.3a — <paramref name="playerId"/> concedes through the engine: they lose,
    /// the other seat wins, a <c>PlayerLostEvent</c> is published and the engine runs to its end,
    /// which every session then reports. Waits (bounded) for the engine to finish.</summary>
    internal async Task ConcedeAsync(Guid playerId)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        var concede = _facade.ConcedeAsync(playerId);
        if (await Task.WhenAny(concede, Task.Delay(EngineStopTimeout)).ConfigureAwait(false) != concede)
        {
            Fault($"The engine did not finish player {playerId}'s concession within {EngineStopTimeout.TotalSeconds:F0}s.");
            return;
        }
        try
        {
            await concede.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Fault($"The engine failed while conceding: {ex}");
            return;
        }
        await Task.WhenAny(_engineTask, Task.Delay(EngineStopTimeout)).ConfigureAwait(false);
    }

    private void Subscribe()
    {
        _subscriptions.Add(_facade.SubscribePrompts(OnPrompt));
        _subscriptions.Add(_facade.SubscribeEnvelopes(OnEnvelope));
    }

    private SeatSession? SessionOf(Guid playerId) =>
        playerId == _facade.Alice.Id ? _sessions[(int)Seat.Alice]
        : playerId == _facade.Bob.Id ? _sessions[(int)Seat.Bob]
        : null;

    // Engine thread. Enqueue only.
    private void OnPrompt(PromptDto prompt)
    {
        _hooks.OnEngineCallback?.Invoke();
        // A bot seat's RemoteAgent never prompts once replaced; ignore defensively.
        SessionOf(prompt.PlayerId)?.Enqueue(new PromptMessage(prompt));
    }

    // Engine thread. Enqueue only. Each seat gets its own CR 706 masked variant.
    private void OnEnvelope(EventEnvelope envelope)
    {
        _hooks.OnEngineCallback?.Invoke();
        foreach (var session in _sessions)
        {
            if (session == null) continue;
            var dto = envelope.PerPlayer is { } perPlayer && perPlayer.TryGetValue(session.ViewerId, out var mine)
                ? mine
                : envelope.Public;
            session.Enqueue(new EventMessage(dto));
        }
    }

    private void EndAll(Guid? winnerId, string? faultText)
    {
        foreach (var s in _sessions) s?.End(winnerId, faultText);
    }

    private void Fault(string text)
    {
        EndAll(null, text);
        RequestStop();
    }

    private async Task RunEngineAsync()
    {
        // Everything the engine does from here on (including continuations resumed by
        // SubmitAsync on other threads) carries this flow's fault route.
        using var faultScope = EngineFaultRouter.Enter(OnEngineFault);
        try
        {
            await _facade.StartFullGameAsync(
                firstPlayerSlot: StartingSlot(_options.FirstSeat, _options.Seed),
                maxTurns: _options.MaxTurns,
                ct: _cts.Token,
                rng: new Majik.Core.Random.GameRandom(_options.Seed),
                // The facade never applies these to a bot seat.
                autoPassPrefsProvider: _options.AutoPass ? _ => AutoPassPrefs.Default : null).ConfigureAwait(false);
            var result = await _facade.FullGameTask!.ConfigureAwait(false);
            EndAll(result.Winner?.Id, null);
        }
        catch (Exception) when (_cts.IsCancellationRequested)
        {
            // We stopped it (dispose or an earlier fault); the end is already reported.
        }
        catch (Exception ex)
        {
            Fault($"The engine stopped with an error: {ex}");
        }
    }

    // Engine thread (inside the event bus). Must not throw and must not block.
    private void OnEngineFault(Exception ex, GameEvent @event)
    {
        if (_cts.IsCancellationRequested) return; // collateral of a stop we asked for
        Fault($"An engine event handler failed while handling {@event.GetType().Name}: {ex}");
    }

    private void RequestStop()
    {
        try
        {
            // Callbacks run on the thread pool, not on the caller (UI or engine) thread.
            _ = _cts.CancelAsync();
        }
        catch (ObjectDisposedException) { }
    }

    private async Task<bool> StopEngineAsync()
    {
        RequestStop();
        var finished = await Task.WhenAny(_engineTask, Task.Delay(EngineStopTimeout)).ConfigureAwait(false);
        return finished == _engineTask;
    }
}
