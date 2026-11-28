using System.Collections.Concurrent;
using Majik.Bot;
using Majik.Bot.Decks;
using Majik.Core.Api;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.CardData;
using Majik.Core.Events;
using Majik.Core.Players.Agents;

namespace Majik.Client.Session;

/// <summary>Test-only seams into <see cref="LocalGameSession"/>.</summary>
/// <param name="ConfigureFacade">Runs after the facade is built and subscribed, before the engine starts.</param>
/// <param name="OnEngineCallback">Runs at the top of every engine callback (prompt or event).</param>
/// <param name="PlayerDeckCards">Replaces the human's built-in deck with this card list (no sideboard).</param>
internal sealed record SessionTestHooks(
    Action<GameFacade>? ConfigureFacade = null,
    Action? OnEngineCallback = null,
    IReadOnlyList<string>? PlayerDeckCards = null);

/// <summary>
/// A game against <see cref="BotPlayerAgent"/> with the engine in-process.
/// <list type="bullet">
/// <item>The human is the Alice seat and keeps the facade's default <see cref="RemoteAgent"/>,
///   so prompts, commands, state and events are the same DTOs the server sends over SignalR.
///   The bot is installed on the Bob seat before the game starts.</item>
/// <item>The engine runs inside <see cref="Task.Run(Func{Task})"/>: <c>StartFullGameAsync</c> runs
///   synchronously to its first await and the engine blocks its thread on agent answers, so it
///   must never run on the UI thread. Engine callbacks only enqueue messages.</item>
/// <item>Event-handler faults are routed to this game's <see cref="EndedMessage"/> through
///   <see cref="EngineFaultRouter"/> instead of crashing the process (DEBUG engine default).</item>
/// </list>
/// </summary>
public sealed class LocalGameSession : IGameSession
{
    /// <summary>How long dispose / concede wait for the engine task to finish.</summary>
    internal static readonly TimeSpan EngineStopTimeout = TimeSpan.FromSeconds(10);

    // One card pool per process: loading the embedded seed is the slow part of a first start.
    private static readonly Lazy<EmbeddedCardRepository> CardPool = new(() => new EmbeddedCardRepository());

    private readonly GameFacade _facade;
    private readonly RemoteAgent _human;
    private readonly Guid _botId;
    private readonly LocalGameOptions _options;
    private readonly SessionTestHooks _hooks;
    private readonly ConcurrentQueue<SessionMessage> _queue = new();
    private readonly SemaphoreSlim _available = new(0); // one release per queued message
    private readonly CancellationTokenSource _cts = new();
    private readonly List<IDisposable> _subscriptions = new();
    private readonly object _gate = new();        // _ended + ordering of the final message
    private readonly object _submitGate = new();  // one RemoteAgent.Submit at a time
    private bool _ended;
    private int _disposed;
    private Task _engineTask = Task.CompletedTask;
    private GameStateDto? _lastGoodState;

    private LocalGameSession(GameFacade facade, RemoteAgent human, LocalGameOptions options, SessionTestHooks hooks)
    {
        _facade = facade;
        _human = human;
        _options = options;
        _hooks = hooks;
        ViewerId = facade.Alice.Id;
        _botId = facade.Bob.Id;
    }

    /// <inheritdoc />
    public Guid ViewerId { get; }

    /// <summary>The background task running the engine. Completes after the game ends, the
    /// session is conceded or disposed, or the engine faults; it never faults itself.</summary>
    internal Task EngineTask => _engineTask;

    /// <summary>Build both decks, create the game and start the engine on a background task.
    /// Returns once the engine task is scheduled; the first message is the human's mulligan
    /// prompt (possibly preceded by events).</summary>
    /// <exception cref="ArgumentException">Unknown deck name.</exception>
    /// <exception cref="InvalidOperationException">A deck card is missing from the pool or the deck is too small.</exception>
    public static LocalGameSession Start(LocalGameOptions o) => Start(o, new SessionTestHooks());

    internal static LocalGameSession Start(LocalGameOptions o, SessionTestHooks hooks)
    {
        ArgumentNullException.ThrowIfNull(o);
        ArgumentNullException.ThrowIfNull(hooks);
        ArgumentException.ThrowIfNullOrWhiteSpace(o.PlayerName);
        if (o.MaxTurns < 1) throw new ArgumentOutOfRangeException(nameof(o), "MaxTurns must be at least 1.");

        var repo = CardPool.Value;
        var facade = GameFacade.Create(
            aliceName: o.PlayerName,
            bobName: BotDeckCatalog.DisplayName(o.BotDeck),
            aliceDeck: hooks.PlayerDeckCards is { } custom
                ? BuiltInDecks.BuildCards(repo, "(custom)", custom)
                : BuiltInDecks.BuildMain(repo, o.PlayerDeck),
            bobDeck: BuiltInDecks.BuildMain(repo, o.BotDeck),
            cardRepo: repo);
        if (hooks.PlayerDeckCards == null)
            facade.PopulateSideboard(facade.Alice, BuiltInDecks.BuildSideboard(repo, o.PlayerDeck));
        facade.PopulateSideboard(facade.Bob, BuiltInDecks.BuildSideboard(repo, o.BotDeck));

        // The facade registers each seat's default RemoteAgent in AgentRegistry at construction.
        // We keep Alice's to tell whether a rejected command left its prompt pending.
        var human = AgentRegistry.Get(facade.Alice) as RemoteAgent
            ?? throw new InvalidOperationException("Engine did not give the human seat a RemoteAgent.");
        facade.ReplaceBobAgent(new BotPlayerAgent(facade.Bob, new BotConfig(o.BotDeck, RandomSeed: o.Seed)));

        var session = new LocalGameSession(facade, human, o, hooks);
        session.Subscribe();
        hooks.ConfigureFacade?.Invoke(facade);
        session._engineTask = Task.Run(session.RunEngineAsync);
        return session;
    }

    /// <summary>Seat that plays first (0 = human, 1 = bot), derived from the seed.</summary>
    internal static int FirstPlayerSlot(int seed) => new Random(seed).Next(2);

    /// <inheritdoc />
    /// <remarks>While the engine waits on the human the board is still and the snapshot is
    /// exact. While the engine or bot is running, the snapshot is read concurrently with the
    /// engine thread: a read that collides with a mutation is retried, and if it keeps failing
    /// the last good snapshot is returned. Re-snapshot at the next prompt for an exact view.</remarks>
    public GameStateDto? GetState()
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var state = _facade.GetStateFor(ViewerId);
                if (state != null) Volatile.Write(ref _lastGoodState, state);
                return state;
            }
            catch (InvalidOperationException) { /* collection modified by the engine thread */ }
            catch (ArgumentException) { /* torn read inside a collection */ }
            catch (NullReferenceException) { /* torn read of a half-moved card */ }
        }
        return Volatile.Read(ref _lastGoodState);
    }

    /// <inheritdoc />
    public bool TryDequeue(out SessionMessage message)
    {
        if (_queue.TryDequeue(out var m))
        {
            message = m;
            return true;
        }
        message = null!;
        return false;
    }

    /// <summary>Test seam: wait until a message may be available (instead of polling).</summary>
    internal bool WaitForMessage(TimeSpan timeout) => _available.Wait(timeout);

    /// <inheritdoc cref="WaitForMessage"/>
    internal Task<bool> WaitForMessageAsync(TimeSpan timeout) => _available.WaitAsync(timeout);

    /// <inheritdoc />
    /// <remarks>Returns as soon as the engine has taken (or refused) the command; it does not
    /// wait for the engine's next prompt. The effects arrive as messages.</remarks>
    public Task<SubmitResult> SubmitAsync(GameCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (ct.IsCancellationRequested) return Task.FromCanceled<SubmitResult>(ct);
        if (Volatile.Read(ref _disposed) != 0)
            return Task.FromResult(SubmitResult.Rejected("The session has been disposed."));
        lock (_gate)
        {
            if (_ended) return Task.FromResult(SubmitResult.Rejected("The game has ended."));
        }

        if (command.PlayerId == Guid.Empty) command = command with { PlayerId = ViewerId };
        else if (command.PlayerId != ViewerId)
            return Task.FromResult(SubmitResult.Rejected(
                $"Command is for player {command.PlayerId}, not the local player {ViewerId}."));

        lock (_submitGate)
        {
            var hadPrompt = _human.HasPending;
            // GameFacade.SubmitAsync hands the command to the RemoteAgent synchronously, then
            // awaits the engine's next prompt. A refusal therefore surfaces as an already-faulted
            // task; anything that faults later is the game loop and reaches RunEngineAsync.
            var submitted = _facade.SubmitAsync(command, CancellationToken.None);
            if (submitted.IsFaulted)
            {
                var error = submitted.Exception!.GetBaseException();
                if (hadPrompt && !_human.HasPending)
                {
                    // The RemoteAgent clears its pending prompt before validating some commands
                    // (e.g. a bad instance id, wrong bottom count); after such a refusal nothing can
                    // ever answer the engine. Report it instead of hanging.
                    Fault($"The engine refused {command.GetType().Name} after consuming its pending prompt, so the game " +
                          $"cannot continue (engine defect). Refusal: {error.Message}");
                }
                return Task.FromResult(SubmitResult.Rejected(error.Message));
            }
            _ = submitted.ContinueWith(
                static t => _ = t.Exception, CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        return Task.FromResult(SubmitResult.Ok);
    }

    /// <inheritdoc />
    /// <remarks>Until the engine offers a concede (plan Task 3), this ends the session's game by
    /// cancelling the engine run and reporting the human as the loser (CR 104.3a).</remarks>
    public async Task ConcedeAsync()
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        End(GameOutcome.Lost, _botId, null);
        await StopEngineAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        lock (_gate) _ended = true; // nothing more is reported after dispose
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
            // (it still holds them) and say so; a new session is unaffected.
            Console.Error.WriteLine(
                $"[majik.client] engine task for game {_facade.GameId} did not stop within {EngineStopTimeout.TotalSeconds:F0}s of dispose.");
        }
    }

    private void Subscribe()
    {
        _subscriptions.Add(_facade.SubscribePrompts(OnPrompt));
        _subscriptions.Add(_facade.SubscribeEnvelopes(OnEnvelope));
    }

    // Engine thread. Enqueue only.
    private void OnPrompt(PromptDto prompt)
    {
        _hooks.OnEngineCallback?.Invoke();
        if (prompt.PlayerId != ViewerId) return; // the bot seat never prompts; defensive
        Enqueue(new PromptMessage(prompt));
    }

    // Engine thread. Enqueue only.
    private void OnEnvelope(EventEnvelope envelope)
    {
        _hooks.OnEngineCallback?.Invoke();
        var dto = envelope.PerPlayer is { } perPlayer && perPlayer.TryGetValue(ViewerId, out var mine)
            ? mine
            : envelope.Public;
        Enqueue(new EventMessage(dto));
    }

    private void Enqueue(SessionMessage message)
    {
        lock (_gate)
        {
            if (_ended) return;
            _queue.Enqueue(message);
        }
        _available.Release();
    }

    /// <summary>Report the end of the game once. Returns false if it was already reported.</summary>
    private bool End(GameOutcome outcome, Guid? winnerId, string? faultText)
    {
        lock (_gate)
        {
            if (_ended) return false;
            _ended = true;
            _queue.Enqueue(new EndedMessage(outcome, winnerId, faultText));
        }
        _available.Release();
        return true;
    }

    private void Fault(string text)
    {
        if (End(GameOutcome.Faulted, null, text)) RequestStop();
    }

    private async Task RunEngineAsync()
    {
        // Everything the engine does from here on (including continuations resumed by
        // SubmitAsync on other threads) carries this flow's fault route.
        using var faultScope = EngineFaultRouter.Enter(OnEngineFault);
        try
        {
            await _facade.StartFullGameAsync(
                firstPlayerSlot: FirstPlayerSlot(_options.Seed),
                maxTurns: _options.MaxTurns,
                ct: _cts.Token,
                rng: new Majik.Core.Random.GameRandom(_options.Seed),
                autoPassPrefsProvider: _options.AutoPass ? _ => AutoPassPrefs.Default : null).ConfigureAwait(false);
            var result = await _facade.FullGameTask!.ConfigureAwait(false);

            // No survivor = draw (CR 104.4a), including reaching the turn cap with both alive.
            var outcome = result.Winner == null ? GameOutcome.Draw
                : result.Winner.Id == ViewerId ? GameOutcome.Won
                : GameOutcome.Lost;
            End(outcome, result.Winner?.Id, null);
        }
        catch (Exception) when (_cts.IsCancellationRequested)
        {
            // We stopped it (concede, dispose or an earlier fault); the end is already reported.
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
