using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>#150 with the real engine: F6 is armed at the first priority window from turn 2 on, and the yield
/// (<see cref="TurnYield"/>, the same decision the screen takes) passes plain priority windows only: every prompt
/// that is not a priority pass (declare blockers above all) is shown, and the first priority of the human's next
/// turn ends the yield.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class TurnYieldInAGameTests(ITestOutputHelper output)
{
    [Fact]
    public async Task ABlockersPrompt_StillStopsTheYield_AndTheNextTurnEndsIt()
    {
        var stoppedAtBlockers = 0;
        var endedAtNextTurn = 0;
        var passedWindows = 0;
        for (var seed = 1; seed <= 6 && stoppedAtBlockers == 0; seed++)
        {
            var yield = new TurnYield();
            var armedTurn = -1;
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Burn", "Yawg", seed, MaxTurns: 14),
                new SimplePromptAnswerer(AnswerPolicy.Active),
                answeredWithState: (prompt, _, state) =>
                {
                    var model = PromptClassifier.Classify(prompt);
                    var view = MatchViewBuilder.Build(state, prompt.PlayerId, model);
                    if (!yield.On && armedTurn < 0 && model is PriorityPrompt && view.TurnNumber >= 2)
                    {
                        yield.Toggle(view);
                        armedTurn = view.TurnNumber;
                    }
                    if (!yield.On) return;
                    var decision = yield.Decide(model, view);
                    if (model is not PriorityPrompt)
                    {
                        decision.Should().Be(YieldDecision.Stop, $"{model.GetType().Name} is not a plain priority pass");
                        yield.On.Should().BeTrue("answering a prompt does not cancel the yield");
                        if (model is BlockersPrompt) stoppedAtBlockers++;
                    }
                    else if (decision == YieldDecision.Pass)
                    {
                        view.TurnNumber.Should().BeGreaterThanOrEqualTo(armedTurn);
                        passedWindows++;
                    }
                    else
                    {
                        view.IsYourTurn.Should().BeTrue();
                        view.TurnNumber.Should().BeGreaterThan(armedTurn, "the yield ends at your next turn's first priority");
                        endedAtNextTurn++;
                    }
                });
        }

        output.WriteLine($"passed windows {passedWindows}, stopped at blockers {stoppedAtBlockers}, ended at next turn {endedAtNextTurn}");
        passedWindows.Should().BeGreaterThan(0);
        stoppedAtBlockers.Should().BeGreaterThan(0, "the bot attacks within 6 seeds, and the blockers prompt is shown while the yield is on");
    }
}
