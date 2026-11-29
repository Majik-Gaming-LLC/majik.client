using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Same seed, same game, twice in a row in the client with the default options (engine 4229372a:
/// random rules choices come from the game's seeded RNG; #3906: the bot is <c>BotSeat.Create</c>
/// and its combat search is bounded by work, not time). Two runs make the same decisions in the
/// same order, produce the same events (types and card names, the bot's casts and attacks
/// included) and end the same way.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public class SameSeedTests
{
    [Theory]
    [InlineData("Prowess", "Burn", 1, AnswerPolicy.Active)]
    [InlineData("EldraziRamp", "Affinity", 2, AnswerPolicy.Active)]
    [InlineData("Yawg", "Burn", 3, AnswerPolicy.Active)]
    [InlineData("Burn", "Yawg", 4, AnswerPolicy.Active)]
    public async Task ASeededGame_ReplaysTheSame(string deck, string botDeck, int seed, AnswerPolicy policy)
    {
        async Task<(EndedMessage Ended, List<string> Trace, List<string> Events)> Play()
        {
            var trace = new List<string>();
            var events = new List<string>();
            var ended = await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", deck, botDeck, seed),
                new SimplePromptAnswerer(policy),
                (prompt, command) => trace.Add($"{string.Join("|", prompt.ExpectedKinds)} -> {Describe(command)}"),
                onEvent: e => events.Add($"{e.Type} {Name(e)}"));
            return (ended, trace, events);
        }

        var first = await Play();
        var second = await Play();

        first.Trace.Should().HaveCountGreaterThan(20, "a whole game was played");
        second.Trace.Should().Equal(first.Trace);
        second.Events.Should().Equal(first.Events, "the bot plays the same game too");
        second.Ended.Outcome.Should().Be(first.Ended.Outcome);
    }

    private static string Name(EventDto e) =>
        e.Payload.ValueKind == System.Text.Json.JsonValueKind.Object
        && (e.Payload.TryGetProperty("cardName", out var n) || e.Payload.TryGetProperty("attackerName", out n) || e.Payload.TryGetProperty("sourceName", out n))
        && n.ValueKind == System.Text.Json.JsonValueKind.String ? n.GetString() ?? "" : "";

    // The command's kind and shape, without instance ids (a fresh game may mint fresh ids).
    private static string Describe(GameCommand command) => command switch
    {
        CastSpellCommand c => $"Cast {c.CastOptionId?.Split(':').LastOrDefault()}",
        DeclareAttackersCommand a => $"Attack {a.Attackers.Count}",
        _ => command.GetType().Name,
    };
}
