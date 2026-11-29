using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Same seed, same game (engine 4229372a: random rules choices come from the game's seeded RNG;
/// e92ff1d4: the bot's combat search no longer depends on machine load). Two runs of one seeded
/// game make the same decisions in the same order and end the same way. The bot's deep combat
/// pass is still time-bounded (its answer is used only when it finished), so a replay is exact
/// only when that pass is never cut short: these games give it a budget it never exhausts, as the
/// scenario host does.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public class SameSeedTests
{
    [Theory]
    [InlineData("Prowess", "Burn", 1, AnswerPolicy.Active)]
    [InlineData("EldraziRamp", "Affinity", 2, AnswerPolicy.Active)]
    public async Task ASeededGame_ReplaysTheSame(string deck, string botDeck, int seed, AnswerPolicy policy)
    {
        async Task<(EndedMessage Ended, List<string> Trace)> Play()
        {
            var trace = new List<string>();
            var ended = await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", deck, botDeck, seed, BotCombatBudgetMs: 120_000),
                new SimplePromptAnswerer(policy),
                (prompt, command) => trace.Add($"{string.Join("|", prompt.ExpectedKinds)} -> {Describe(command)}"));
            return (ended, trace);
        }

        var first = await Play();
        var second = await Play();

        first.Trace.Should().HaveCountGreaterThan(20, "a whole game was played");
        second.Trace.Should().Equal(first.Trace);
        second.Ended.Outcome.Should().Be(first.Ended.Outcome);
    }

    // The command's kind and shape, without instance ids (a fresh game may mint fresh ids).
    private static string Describe(GameCommand command) => command switch
    {
        CastSpellCommand c => $"Cast {c.CastOptionId?.Split(':').LastOrDefault()}",
        DeclareAttackersCommand a => $"Attack {a.Attackers.Count}",
        _ => command.GetType().Name,
    };
}
