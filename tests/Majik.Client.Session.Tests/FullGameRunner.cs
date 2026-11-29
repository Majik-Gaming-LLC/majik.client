using System.Diagnostics;
using System.Text.Json;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>Plays one complete game: the scripted human (<see cref="SimplePromptAnswerer"/>) against the bot.</summary>
internal static class FullGameRunner
{
    /// <summary>A game fails if no message arrives for this long.</summary>
    public static readonly TimeSpan Silence = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    /// <summary>Plays to the end. Throws <see cref="FullGameFailure"/> on an unanswerable prompt,
    /// a rejected command, a fault or <see cref="Silence"/> without progress.</summary>
    public static async Task<EndedMessage> PlayAsync(LocalGameOptions options, SimplePromptAnswerer answerer,
        Action<PromptDto, GameCommand>? answered = null,
        Action<PromptDto, GameCommand, GameStateDto>? answeredWithState = null)
    {
        await using var session = LocalGameSession.Start(options);
        var silence = Stopwatch.StartNew();
        PromptDto? lastPrompt = null;
        var turn = 0;
        var prompts = 0;

        FullGameFailure Fail(string what, PromptDto? prompt = null) => new(
            $"{options.PlayerDeck} vs {options.BotDeck} seed {options.Seed}, turn {turn}, after {prompts} prompts: {what}" +
            ((prompt ?? lastPrompt) is { } p ? $"\nprompt: {JsonSerializer.Serialize(p, Json)}" : ""));

        while (true)
        {
            if (!session.TryDequeue(out var message))
            {
                if (silence.Elapsed > Silence) throw Fail($"no new message for {Silence.TotalSeconds:F0} s");
                await session.WaitForMessageAsync(TimeSpan.FromMilliseconds(250));
                continue;
            }
            silence.Restart();

            switch (message)
            {
                case EventMessage { Event.Type: "TurnStartedEvent" } e
                    when e.Event.Payload.TryGetProperty("turn", out var t) && t.TryGetInt32(out var n):
                    turn = n;
                    break;

                case PromptMessage { Prompt: var prompt }:
                    lastPrompt = prompt;
                    prompts++;
                    var state = session.GetState() ?? throw Fail("no state at a prompt", prompt);
                    GameCommand command;
                    try
                    {
                        command = answerer.Answer(prompt, state);
                    }
                    catch (UnanswerablePromptException ex)
                    {
                        throw Fail($"unanswerable prompt: {ex.Reason}", prompt);
                    }
                    var result = await session.SubmitAsync(command);
                    if (!result.Accepted)
                        throw Fail($"{command.GetType().Name} rejected: {result.RejectionReason}\ncommand: " +
                                   JsonSerializer.Serialize<GameCommand>(command, Json) +
                                   $"\nnames: {CardNames(state, JsonSerializer.Serialize<GameCommand>(command, Json))}", prompt);
                    answered?.Invoke(prompt, command);
                    answeredWithState?.Invoke(prompt, command, state);
                    break;

                case EndedMessage { Outcome: GameOutcome.Faulted } ended:
                    throw Fail($"faulted: {ended.FaultText}");

                case EndedMessage ended:
                    return ended;
            }
        }
    }

    /// <summary>Names of the visible cards whose instance ids appear in <paramref name="json"/>, for diagnosis.</summary>
    private static string CardNames(GameStateDto state, string json) => string.Join(", ",
        state.Players
            .SelectMany(p => new[] { p.Hand, p.Battlefield, p.Graveyard, p.Exile }.SelectMany(z => z.Cards))
            .Where(c => c.InstanceId != Guid.Empty && json.Contains(c.InstanceId.ToString(), StringComparison.OrdinalIgnoreCase))
            .Select(c => $"{c.InstanceId}={c.Name} [{string.Join(" ", c.Types)}]")
            .Distinct());
}

/// <summary>A scripted-human game that did not complete. The message carries deck, seed, turn and prompt JSON.</summary>
public sealed class FullGameFailure(string message) : Exception(message);
