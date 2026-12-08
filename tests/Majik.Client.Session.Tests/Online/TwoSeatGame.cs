using System.Diagnostics;
using Majik.Client.Session.Online;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Microsoft.Extensions.Time.Testing;

namespace Majik.Client.Session.Tests.Online;

/// <summary>What one seat saw and did in a game.</summary>
internal sealed class SeatLog
{
    public readonly List<string> Commands = new();
    public readonly List<string> Events = new();
    public readonly List<string> Problems = new();
    public EndedMessage? Ended;
}

/// <summary>Plays both seats of a two-human game with scripted players, each seat through any
/// <see cref="IGameSession"/>.</summary>
internal static class TwoSeatGame
{
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(60);

    // The built-in lists as they are: some of these pairs are lists no game is offered yet, and
    // some of those break the Modern copy limit (#183), which is not what these games are about.
    public static GameHost StartHost(string aliceDeck, string bobDeck, int seed, int maxTurns = 30) =>
        GameHost.Start(new GameHostOptions(new SeatOptions("Alice", aliceDeck), new SeatOptions("Bob", bobDeck), seed, MaxTurns: maxTurns),
            new SessionTestHooks(AnyDeck: true));

    /// <summary>Plays one seat to the end. <paramref name="onPrompt"/> sees each prompt with the
    /// state at that moment, before it is answered.</summary>
    public static async Task<SeatLog> PlaySeatAsync(IGameSession session, SimplePromptAnswerer answerer,
        Action<PromptDto, GameStateDto?>? onPrompt = null, Func<int, Task>? afterAnswer = null, TimeSpan? silenceLimit = null)
    {
        var Silence = silenceLimit ?? TwoSeatGame.Silence;
        var log = new SeatLog();
        var silence = Stopwatch.StartNew();
        var answers = 0;
        SessionMessage? last = null;
        while (silence.Elapsed < Silence)
        {
            if (!session.TryDequeue(out var message))
            {
                await Task.Delay(2);
                continue;
            }
            silence.Restart();
            last = message;
            switch (message)
            {
                case EventMessage e:
                    log.Events.Add($"{e.Event.Type}|{Name(e.Event)}");
                    break;
                case PromptMessage p:
                    var state = session.GetState();
                    onPrompt?.Invoke(p.Prompt, state);
                    if (state == null) { log.Problems.Add("no state at a prompt"); return log; }
                    GameCommand command;
                    try { command = answerer.Answer(p.Prompt, state); }
                    catch (UnanswerablePromptException ex) { log.Problems.Add($"unanswerable: {ex.Reason}"); return log; }
                    SubmitResult result;
                    try { result = await session.SubmitAsync(command).WaitAsync(Silence); }
                    catch (TimeoutException)
                    {
                        log.Problems.Add($"{command.GetType().Name} not accepted or rejected within {Silence.TotalSeconds:F0} s; prompt {SessionProbe.Describe(p)}");
                        return log;
                    }
                    if (!result.Accepted)
                    {
                        if (result.RejectionReason == "The game has ended.") break;
                        log.Problems.Add($"{command.GetType().Name} rejected: {result.RejectionReason}");
                        return log;
                    }
                    log.Commands.Add(Describe(command));
                    answers++;
                    if (afterAnswer != null) await afterAnswer(answers);
                    break;
                case EndedMessage x:
                    log.Ended = x;
                    return log;
            }
        }
        // The engine is waiting on something this seat never saw or answered: name the last thing it said.
        log.Problems.Add($"silence for {Silence.TotalSeconds:F0} s after {(last == null ? "nothing" : SessionProbe.Describe(last))} ({answers} answers)");
        return log;
    }

    public static string Name(EventDto e) =>
        e.Payload.ValueKind == System.Text.Json.JsonValueKind.Object
        && (e.Payload.TryGetProperty("cardName", out var n) || e.Payload.TryGetProperty("attackerName", out n) || e.Payload.TryGetProperty("sourceName", out n))
        && n.ValueKind == System.Text.Json.JsonValueKind.String ? n.GetString() ?? "" : "";

    /// <summary>The seat's plays, comparable across games: a cast option naming a card instance
    /// (ids are minted per game, #66) reads "Cast &lt;card&gt;".</summary>
    public static List<string> Plays(SeatLog log) =>
        log.Commands.Select(c => Guid.TryParse(c.Split(' ').Last(), out _) ? c.Split(' ')[0] + " <card>" : c).ToList();

    public static string Describe(GameCommand command) => command switch
    {
        CastSpellCommand c => $"Cast {c.CastOptionId?.Split(':').LastOrDefault()}",
        DeclareAttackersCommand a => $"Attack {a.Attackers.Count}",
        _ => command.GetType().Name,
    };

    /// <summary>A host forwarder for Bob and a remote session for the guest, over an in-memory link.</summary>
    public static (HostForwarder Forwarder, RemoteGameSession Guest, TestDuplex Link) Remote(GameHost host, TimeProvider time,
        Reconnector? reconnect = null, TimeSpan? grace = null)
    {
        var link = TestDuplex.Create();
        var hostEnd = new Connection(link.A, time, guardFloods: true);
        var forwarder = new HostForwarder(host, Seat.Bob, "Bob", "token", time, grace ?? TimeSpan.Zero);
        forwarder.Attach(hostEnd, hostEnd.StartInbox());
        var guestEnd = new Connection(link.B, time, guardFloods: false);
        var guest = new RemoteGameSession(guestEnd, guestEnd.StartInbox(),
            new Welcome(host.PlayerId(Seat.Bob), "Alice", "Burn", "token", "modern"), time, reconnect, grace);
        return (forwarder, guest, link);
    }
}
