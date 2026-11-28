using Majik.Core.Api;
using Majik.Core.Events;

namespace Majik.Client.Session;

/// <summary>
/// Routes <see cref="GameFacade.OnEventHandlerError"/> (a process-wide static) to the session
/// whose engine raised it. Each <see cref="LocalGameSession"/> runs its engine inside
/// <see cref="Enter"/>, which marks that async flow; the engine's continuations inherit the
/// mark (ExecutionContext flows across awaits), so a handler fault on any thread-pool thread
/// reaches the right game even when several games run at once.
/// <para>Without a sink, DEBUG engine builds rethrow handler faults on a thread-pool thread and
/// kill the process. A fault outside any session flow goes to the sink that was installed
/// before ours, or to stderr.</para>
/// </summary>
internal static class EngineFaultRouter
{
    private static readonly AsyncLocal<Action<Exception, GameEvent>?> Current = new();
    private static readonly object Gate = new();
    private static readonly Action<Exception, GameEvent> Sink = Dispatch;
    private static Action<Exception, GameEvent>? _previous;

    /// <summary>Mark the calling async flow as belonging to <paramref name="onFault"/>.</summary>
    public static IDisposable Enter(Action<Exception, GameEvent> onFault)
    {
        EnsureInstalled();
        var prior = Current.Value;
        Current.Value = onFault;
        return new Scope(prior);
    }

    private static void EnsureInstalled()
    {
        lock (Gate)
        {
            var existing = GameFacade.OnEventHandlerError;
            if (existing == Sink) return;
            // Someone (re)assigned the static since we last looked: keep theirs for faults that
            // belong to no session, and put ours back in front.
            _previous = existing;
            GameFacade.OnEventHandlerError = Sink;
        }
    }

    private static void Dispatch(Exception ex, GameEvent @event)
    {
        var target = Current.Value;
        if (target != null)
        {
            target(ex, @event);
            return;
        }
        var previous = _previous;
        if (previous != null)
        {
            previous(ex, @event);
            return;
        }
        Console.Error.WriteLine($"[majik.client] engine event-handler fault outside any session ({@event.GetType().Name}): {ex}");
    }

    private sealed class Scope(Action<Exception, GameEvent>? prior) : IDisposable
    {
        public void Dispose() => Current.Value = prior;
    }
}
