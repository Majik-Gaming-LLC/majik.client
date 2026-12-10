using System.Collections.Concurrent;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session;

/// <summary>
/// The <see cref="IGameSession"/> of one human seat of a <see cref="GameHost"/>: its own message
/// queue, its own viewer-masked state and events. Engine callbacks only enqueue here.
/// <para>Disposing a seat session detaches it (no more messages, submits are rejected); it does
/// not stop the game. The host's owner disposes the <see cref="GameHost"/>.</para>
/// </summary>
internal sealed class SeatSession : IGameSession
{
    private readonly GameHost _host;
    private readonly ConcurrentQueue<SessionMessage> _queue = new();
    private readonly SemaphoreSlim _available = new(0); // one release per queued message
    private readonly object _gate = new();               // _ended + ordering of the final message
    private bool _ended;
    private int _disposed;

    internal SeatSession(GameHost host, int seat, Guid viewerId)
    {
        _host = host;
        Seat = seat;
        ViewerId = viewerId;
    }

    /// <summary>The index of the seat this session plays.</summary>
    public int Seat { get; }

    /// <inheritdoc />
    public Guid ViewerId { get; }

    internal bool IsDetached => Volatile.Read(ref _disposed) != 0;

    internal bool HasEnded { get { lock (_gate) return _ended; } }

    /// <inheritdoc />
    /// <remarks>The engine publishes an immutable snapshot before every prompt and at game end;
    /// read off the engine's thread, this returns that snapshot (so at a prompt it is exact).
    /// Null once the host is disposed.</remarks>
    public GameStateDto? GetState() => _host.GetStateFor(ViewerId);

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

    /// <summary>Wait until a message may be available (instead of polling).</summary>
    internal bool WaitForMessage(TimeSpan timeout) => _available.Wait(timeout);

    /// <inheritdoc cref="WaitForMessage"/>
    internal Task<bool> WaitForMessageAsync(TimeSpan timeout) => _available.WaitAsync(timeout);

    /// <inheritdoc />
    /// <remarks>Returns as soon as the engine has taken (or refused) the command; it does not
    /// wait for the engine's next prompt. A refused answer leaves the same prompt pending (the
    /// engine raises no new prompt), so a corrected answer can follow.</remarks>
    public Task<SubmitResult> SubmitAsync(GameCommand command, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (ct.IsCancellationRequested) return Task.FromCanceled<SubmitResult>(ct);
        if (IsDetached) return Task.FromResult(SubmitResult.Rejected("The session has been disposed."));
        lock (_gate)
        {
            if (_ended) return Task.FromResult(SubmitResult.Rejected("The game has ended."));
        }

        if (command.PlayerId == Guid.Empty) command = command with { PlayerId = ViewerId };
        else if (command.PlayerId != ViewerId)
            return Task.FromResult(SubmitResult.Rejected(
                $"Command is for player {command.PlayerId}, not the local player {ViewerId}."));

        return Task.FromResult(_host.Submit(command));
    }

    /// <inheritdoc />
    public Task ConcedeAsync() => IsDetached ? Task.CompletedTask : _host.ConcedeAsync(ViewerId);

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Detach();
        return ValueTask.CompletedTask;
    }

    /// <summary>Stop delivering anything; later submits are rejected.</summary>
    internal void Detach()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        lock (_gate) _ended = true;
    }

    // Engine thread. Enqueue only.
    internal void Enqueue(SessionMessage message)
    {
        lock (_gate)
        {
            if (_ended) return;
            _queue.Enqueue(message);
        }
        _available.Release();
    }

    /// <summary>Report the end of the game once, from this seat's point of view.</summary>
    internal void End(Guid? winnerId, string? faultText)
    {
        var outcome = faultText != null ? GameOutcome.Faulted
            // No survivor = draw (CR 104.4a), including reaching the turn cap with both alive.
            : winnerId == null ? GameOutcome.Draw
            : winnerId == ViewerId ? GameOutcome.Won
            : GameOutcome.Lost;
        Report(new EndedMessage(outcome, faultText != null ? null : winnerId, faultText));
    }

    /// <summary>This seat lost and left while two or more others were still in: no winner yet.</summary>
    internal void Leave() => Report(new EndedMessage(GameOutcome.Lost, null, null));

    private void Report(EndedMessage ended)
    {
        lock (_gate)
        {
            if (_ended) return;
            _ended = true;
            _queue.Enqueue(ended);
        }
        _available.Release();
    }
}
