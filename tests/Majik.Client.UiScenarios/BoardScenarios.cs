using Majik.Client.Ui.Scenario;
using Majik.Client.UiScenarios.Driver;
using Xunit.Abstractions;

namespace Majik.Client.UiScenarios;

/// <summary>
/// Scripted boards (the gallery's hand-made states and prompts): deterministic, so these carry
/// the exact assertions and the pixel goldens. The scripted engine accepts every answer (or
/// refuses the next one after <c>refuse-next</c>); the assertions read what the screen sent.
/// </summary>
public sealed class BoardScenarios(ClientProcess client, ITestOutputHelper output) : ScenarioTest(client, output)
{
    private static ScenarioOptions On(string board) => new() { Board = board };

    private static ScreenNode Only(IEnumerable<ScreenNode> nodes, Func<ScreenNode, bool> where) => nodes.Single(where);

    [UiScenarioFact]
    public void Targets_ACreature_ThenThePlayer()
    {
        using var app = Launch(On(Boards.TargetWithStack));
        app.Prompt.Should().BeTargets().WithPrimary("Click a target");
        app.OpponentBoard.Card("Goblin Guide").Should().Glow(Glow.Target);
        app.Screen.ShouldMatchGolden("targets-fresh");

        app.OpponentBoard.Card("Goblin Guide").Click();
        // One target chosen: the big button names it; it still needs a confirm.
        app.OpponentBoard.Card("Goblin Guide").Should().Glow(Glow.Chosen);
        app.Prompt.Should().WithPrimary("Target Goblin Guide");
        app.State.Commands.Should().BeEmpty();
        app.Primary.Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("ChooseTargets", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void Refusal_IsShown_AndARetryIsAccepted()
    {
        using var app = Launch(On(Boards.TargetWithStack));
        app.Call("refuse-next", new System.Text.Json.Nodes.JsonObject { ["reason"] = "That target is not in the offered candidate pool (CR 601.2c)." });
        app.OpponentBoard.Card("Goblin Guide").Click();
        app.Primary.Click();
        app.WaitUntilIdle();
        app.Prompt.Should().BeTargets().ShowRejection("not in the offered candidate pool");
        app.Layout.ShouldBeClean();
        app.Screen.ShouldMatchGolden("targets-refused");

        // The scripted engine refuses only once: the same answer again is accepted.
        app.Primary.Click();
        app.State.Commands.Count(c => c.StartsWith("ChooseTargets", StringComparison.Ordinal)).Should().Be(2);
        app.State.Rejection.Should().BeNull();
    }

    [UiScenarioFact]
    public void Targets_EscClearsAPick_ThenTakesTheCastBack()
    {
        // CR 601.2: while a spell is being cast the engine offers to cancel it at each step.
        using var app = Launch(On(Boards.TargetCancel));
        app.Prompt.Should().BeTargets();
        app.Button("Cancel").Should().BeEnabled();
        app.OpponentBoard.Card("Goblin Guide").Click();
        app.Keyboard.Escape();
        // The first Esc only clears the pick (the pointer still rests on the card, so read the button).
        app.Prompt.Should().WithPrimary("Click a target");
        app.State.Commands.Should().BeEmpty();
        app.Layout.ShouldBeClean();
        app.Keyboard.Escape();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("CancelCast", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void CastTakenBack_ShowsWhy_OnTheSamePriorityPrompt()
    {
        // CR 732.1: a reversed cast comes back as the same priority prompt with a notice.
        using var app = Launch(On(Boards.CastTakenBack));
        app.Prompt.Should().BeKind("Priority").ShowRejection("Taken back: Cannot cast Lightning Bolt");
        app.Hand.Card("Lightning Bolt").Should().Glow(Glow.Playable);
        app.Layout.ShouldBeClean();
        app.Primary.Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("PassPriority", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void SacrificeCost_PicksTheArtifact()
    {
        // Arcbound Ravager's "Sacrifice an artifact" asks which artifact (CR 602.2b, 118.3).
        using var app = Launch(On(Boards.SacrificeCost));
        app.Prompt.Should().BeKind("Choice");
        var frogmite = app.Modal.Card("Frogmite").Node;
        app.Modal.Card("Frogmite").Click();
        app.Layout.ShouldBeClean();
        app.Screen.ShouldMatchGolden("sacrifice-cost");
        app.Modal.Button("Confirm").Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("Choice", StringComparison.Ordinal) && c.Contains(frogmite.Id.ToString()!, StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void Blockers_AssignOne()
    {
        using var app = Launch(On(Boards.DeclareBlockers));
        app.Prompt.Should().BeBlockers().WithPrimary("No blocks");
        app.Board.Card("Monastery Swiftspear").Should().Glow(Glow.Playable);
        app.OpponentBoard.Card("Goblin Guide").Should().Glow(Glow.Attacking);

        app.Board.Card("Monastery Swiftspear").Click();
        app.OpponentBoard.Card("Goblin Guide").Should().Glow(Glow.Target);
        app.OpponentBoard.Card("Goblin Guide").Click();
        app.Board.Card("Monastery Swiftspear").Should().Glow(Glow.Blocking);
        app.Prompt.Should().WithPrimary("Block with 1");
        app.Layout.ShouldBeClean();
        app.Screen.ShouldMatchGolden("blockers-one-assigned");

        app.Primary.Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("DeclareBlockers Block[", StringComparison.Ordinal) && c.Contains('>', StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void ModalSpell_UnavailableModeCannotBeChosen()
    {
        using var app = Launch(On(Boards.ModeUnavailable));
        app.Prompt.Should().BeKind("Mode");
        var rows = app.Nodes().Where(n => n.Kind == ScreenNodeKind.Row && n.Tag!.StartsWith("mode:", StringComparison.Ordinal)).ToList();
        rows.Should().Contain(r => !r.Enabled).And.Contain(r => r.Enabled);
        var off = rows.First(r => !r.Enabled);
        var on = rows.First(r => r.Enabled);
        app.Modal.Row(off.Tag!).Should().BeDisabled();
        app.Layout.ShouldBeClean();
        app.Screen.ShouldMatchGolden("mode-unavailable");

        app.Modal.Row(on.Tag!).Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("ChooseMode", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void Scry_MoveACardToTheBottom()
    {
        using var app = Launch(On(Boards.Scry));
        app.Prompt.Should().BeKind("Scry");
        var mountain = app.Modal.Card("Mountain").Node;
        app.Modal.Card("Mountain").Click();
        app.Layout.ShouldBeClean();
        app.Screen.ShouldMatchGolden("scry-mountain-moved");
        app.Modal.Button("Done").Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("ChooseScry", StringComparison.Ordinal) && c.Contains(mountain.Id.ToString()!, StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void Surveil_PutACardInTheGraveyard()
    {
        using var app = Launch(On(Boards.Surveil));
        app.Prompt.Should().BeKind("Surveil");
        var top = app.Nodes().First(n => n.Zone == "modal" && n.Kind == ScreenNodeKind.Card);
        app.Modal.Card(top.Name).Click();
        app.Modal.Button("Done").Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("ChooseSurveil", StringComparison.Ordinal) && c.Contains(top.Id.ToString()!, StringComparison.Ordinal));
        app.Layout.ShouldBeClean();
    }

    // Prompt kinds the via-UI games rarely reach, driven the same way (input events only).

    [UiScenarioFact]
    public void BottomCards_AfterAMulligan()
    {
        using var app = Launch(On(Boards.BottomCards));
        app.Prompt.Should().BeKind("BottomCards");
        app.Modal.Button("Put on bottom").Should().BeDisabled();
        var tiles = app.Nodes().Where(n => n.Zone == "modal" && n.Kind == ScreenNodeKind.Card).ToList();
        foreach (var tile in tiles)
        {
            if (app.Button("Put on bottom").Node.Enabled) break;
            app.Modal.Card(tile.Name).Click();
        }
        app.Modal.Button("Put on bottom").Should().BeEnabled();
        app.Layout.ShouldBeClean();
        app.Modal.Button("Put on bottom").Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("ChooseCardsToBottom Bottom[", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void ChooseX_StepUpAndConfirm()
    {
        using var app = Launch(On(Boards.ChooseX));
        app.Prompt.Should().BeKind("ChooseX");
        var before = app.Primary.Node.Name;
        app.Modal.Row("plus").Click();
        app.Primary.Node.Name.Should().NotBe(before);
        app.Layout.ShouldBeClean();
        app.Primary.Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("ChooseX", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void DamageDivision_AssignTheRest()
    {
        using var app = Launch(On(Boards.DamageDivision));
        app.Prompt.Should().BeKind("DamageDivision");
        var plus = app.Nodes().First(n => n.Kind == ScreenNodeKind.Row && n.Tag!.StartsWith("plus:", StringComparison.Ordinal)).Tag!;
        for (var i = 0; i < 10 && !app.Button("Deal damage").Node.Enabled; i++) app.Modal.Row(plus).Click();
        app.Modal.Button("Deal damage").Should().BeEnabled();
        app.Layout.ShouldBeClean();
        app.Modal.Button("Deal damage").Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("ChooseDamageDivision", StringComparison.Ordinal) || c.StartsWith("DivideDamage", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void OrderTwoTriggers()
    {
        using var app = Launch(On(Boards.OrderTriggers));
        app.Prompt.Should().BeKind("OrderTriggers");
        app.Modal.Row("up:1").Click();
        app.Layout.ShouldBeClean();
        app.Screen.ShouldMatchGolden("order-triggers-moved-up");
        app.Modal.Button("Confirm order").Click();
        app.State.Commands.Should().ContainSingle(c => c.StartsWith("OrderTriggers", StringComparison.Ordinal));
    }
}
