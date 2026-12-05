using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;

namespace Majik.Client.Ui.Tests;

/// <summary>#150: F6 yields (passes every plain priority window) until your next turn's first priority.</summary>
public class TurnYieldTests
{
    private static Majik.Client.Presentation.Match.MatchView At(int turn, bool yourTurn) =>
        Make.View(yourTurn) with { TurnNumber = turn };

    private static readonly PromptModel Blockers = PromptClassifier.Classify(Make.Dto(nameof(DeclareBlockersCommand)));

    [Fact]
    public void Off_DecidesNothing()
    {
        var y = new TurnYield();
        y.Decide(Make.Priority(casts: [Guid.NewGuid()]), At(3, false)).Should().Be(YieldDecision.NotYielding);
        y.On.Should().BeFalse();
    }

    [Fact]
    public void On_PassesEveryPlainPriorityWindow_EvenWithSomethingToCast_UntilYourNextTurn()
    {
        var y = new TurnYield();
        y.Toggle(At(3, false));   // armed on the bot's turn 3

        y.On.Should().BeTrue();
        y.Decide(Make.Priority(casts: [Guid.NewGuid()]), At(3, false)).Should().Be(YieldDecision.Pass, "something castable still passes");
        y.Decide(Make.Priority(), At(3, false) with { Phase = "End" }).Should().Be(YieldDecision.Pass, "phase stops do not stop it");
        y.Decide(Make.Priority(), At(4, true)).Should().Be(YieldDecision.Stop, "your next turn's first priority");
        y.On.Should().BeFalse("it ends there");
        y.Decide(Make.Priority(), At(4, true)).Should().Be(YieldDecision.NotYielding);
    }

    [Fact]
    public void ArmedOnYourOwnTurn_StaysOn_ForTheRestOfIt()
    {
        var y = new TurnYield();
        y.Toggle(At(5, true));

        y.Decide(Make.Priority(), At(5, true)).Should().Be(YieldDecision.Pass);
        y.Decide(Make.Priority(), At(6, false)).Should().Be(YieldDecision.Pass);
        y.Decide(Make.Priority(), At(7, true)).Should().Be(YieldDecision.Stop);
    }

    [Fact]
    public void AnyPromptThatIsNotAPriorityPass_Stops_AndTheYieldStaysOn()
    {
        var y = new TurnYield();
        y.Toggle(At(3, false));

        Blockers.Should().NotBeOfType<PriorityPrompt>();
        y.Decide(Blockers, At(3, false)).Should().Be(YieldDecision.Stop, "declare blockers is shown");
        y.On.Should().BeTrue("answering it does not cancel the yield");
        y.Decide(Make.Priority(), At(3, false)).Should().Be(YieldDecision.Pass);
    }

    [Fact]
    public void Toggle_TurnsItOff()
    {
        var y = new TurnYield();
        y.Toggle(At(3, false));
        y.Toggle(At(3, false));
        y.On.Should().BeFalse();
        y.Decide(Make.Priority(), At(3, false)).Should().Be(YieldDecision.NotYielding);
    }
}
