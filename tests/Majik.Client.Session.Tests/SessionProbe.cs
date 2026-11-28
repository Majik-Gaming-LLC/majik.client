using System.Diagnostics;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Blocking reader over a seat session's queue for tests. Records everything it
/// dequeues in <see cref="Seen"/>. Blocks the calling thread (on the session's message signal),
/// so it never lets the caller's thread run engine work.
/// </summary>
internal sealed class SessionProbe
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(60);

    private readonly SeatSession _session;

    public SessionProbe(SeatSession session) => _session = session;

    public SessionProbe(LocalGameSession session) : this(session.HumanSeat) { }

    /// <summary>For a session from <see cref="GameHost.SessionFor"/>.</summary>
    public SessionProbe(IGameSession session) : this((SeatSession)session) { }

    public List<SessionMessage> Seen { get; } = new();

    /// <summary>Dequeue until a message of type <typeparamref name="T"/> matching
    /// <paramref name="match"/> arrives. Throws <see cref="TimeoutException"/> after
    /// <paramref name="timeout"/>, and <see cref="InvalidOperationException"/> if the game ends
    /// first (unless <typeparamref name="T"/> accepts the <see cref="EndedMessage"/>).</summary>
    public T WaitFor<T>(Func<T, bool>? match = null, TimeSpan? timeout = null) where T : SessionMessage
    {
        var limit = timeout ?? DefaultTimeout;
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < limit)
        {
            if (_session.TryDequeue(out var message))
            {
                Seen.Add(message);
                if (message is T t && (match == null || match(t))) return t;
                if (message is EndedMessage ended)
                    throw new InvalidOperationException(
                        $"Game ended ({ended.Outcome}) while waiting for {typeof(T).Name}: {ended.FaultText}");
                continue;
            }
            _session.WaitForMessage(TimeSpan.FromMilliseconds(100));
        }
        throw new TimeoutException(
            $"No {typeof(T).Name} within {limit.TotalSeconds:F0}s. Last messages: " +
            string.Join(", ", Seen.TakeLast(5).Select(Describe)));
    }

    public PromptMessage NextPrompt(TimeSpan? timeout = null) => WaitFor<PromptMessage>(null, timeout);

    /// <summary>Drain whatever is queued right now without waiting.</summary>
    public void Drain()
    {
        while (_session.TryDequeue(out var m)) Seen.Add(m);
    }

    public static string Describe(SessionMessage m) => m switch
    {
        PromptMessage p => $"Prompt[{string.Join("/", p.Prompt.ExpectedKinds)}]",
        EventMessage e => $"Event[{e.Event.Seq}:{e.Event.Type}]",
        EndedMessage x => $"Ended[{x.Outcome}]",
        _ => m.GetType().Name,
    };
}
