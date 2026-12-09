using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Interaction;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>#150 with the real engine: F6 is armed at the first priority window of turn 1, and the
/// yield (<see cref="TurnYield"/>, the same decision the screen takes) passes plain priority windows
/// only: every prompt that is not a priority pass (declare blockers above all) is shown, and the
/// first priority of the human's next turn ends the yield. The bot's Juggernaut attacks each combat
/// (CR 508.1d), so the human is asked to block on the bot's turn.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class TurnYieldInAGameTests
{
    [Fact]
    public async Task ABlockersPrompt_StillStopsTheYield_AndTheNextTurnEndsIt()
    {
        await using var game = PlacedGame.Start(
            [("Young Wolf", ZoneType.Battlefield)], [("Juggernaut", ZoneType.Battlefield)], maxTurns: 4);
        var yield = new TurnYield();
        var armedTurn = -1;
        var blockerStops = new List<int>();
        int? endedAtTurn = null;
        var passedWindows = new HashSet<int>();

        while (endedAtTurn == null)
        {
            var m = game.Next();
            var command = game.Passive(m);
            if (armedTurn < 0 && m.Model is PriorityPrompt)
            {
                yield.Toggle(m.View);
                armedTurn = m.View.TurnNumber;
            }
            if (yield.On)
            {
                var decision = yield.Decide(m.Model, m.View);
                if (m.Model is not PriorityPrompt)
                {
                    decision.Should().Be(YieldDecision.Stop, $"{m.Model.GetType().Name} is not a plain priority pass");
                    yield.On.Should().BeTrue("answering a prompt does not cancel the yield");
                    if (m.Model is BlockersPrompt) blockerStops.Add(m.View.TurnNumber);
                }
                else if (decision == YieldDecision.Pass)
                {
                    command = Intents.Pass();
                    passedWindows.Add(m.View.TurnNumber);
                }
                else
                {
                    decision.Should().Be(YieldDecision.Stop);
                    m.View.IsYourTurn.Should().BeTrue();
                    endedAtTurn = m.View.TurnNumber;
                }
            }
            if (endedAtTurn == null) await game.SubmitAsync(command);
        }

        armedTurn.Should().Be(1);
        blockerStops.Should().Equal([2], "the blockers prompt of the bot's turn is shown while the yield is on");
        passedWindows.Should().BeEquivalentTo([1, 2], "priority was passed on both turns before the next one of yours");
        endedAtTurn.Should().Be(3, "the yield ends at your next turn's first priority");
        yield.On.Should().BeFalse();
    }
}
