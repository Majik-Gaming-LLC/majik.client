using Majik.Client.Session.Scripting;
using Majik.Client.UiScenarios.Driver;
using Xunit.Abstractions;

namespace Majik.Client.UiScenarios;

/// <summary>
/// Commander on the match screen (#187), played by clicks and keys only. The real game starts from
/// <see cref="CommanderPosition"/>; the keyboard answers are on the gallery's scripted question.
/// </summary>
public sealed class CommanderScenarios(ClientProcess client, ITestOutputHelper output) : ScenarioTest(client, output)
{
    private const string Akroma = CommanderPosition.Commander;

    [UiScenarioFact]
    public void CastCommander_ItDiesAndReturns_CastItAgainWithTheTax_WinOnCommanderDamage()
    {
        using var app = Launch(new ScenarioOptions { Position = "commander" });
        app.State.You.Life.Should().Be(40, "a Commander game starts at 40 (CR 903.7)");
        app.Mulligan.Keep();

        // Cast it from the command zone, like a card in hand.
        var s = Advance(app, x => OwnMain(x) && x.You.Command.Any(c => c.IsPlayable));
        s.You.Command.Single().Name.Should().Be(Akroma);
        app.CommandZone.Card(Akroma).Should().Glow(Glow.Playable);
        app.Layout.ShouldBeClean();
        app.CommandZone.Card(Akroma).Click();
        app.WaitUntilStackEmpty(60);
        s = app.WaitUntilIdle(60);
        s.You.Battlefield.Should().Contain(c => c.Name == Akroma);
        s.You.Command.Should().BeEmpty();
        s.You.CommanderTax.Should().Equal("{2}");

        // It dies, and its owner is asked (CR 903.9a): answered by clicking.
        app.Hand.Card(CommanderPosition.Removal).Click();
        app.WaitForPrompt("Targets");
        app.Board.Card(Akroma).Click();
        app.Primary.Click();
        app.WaitForPrompt("YesNo", 60);
        app.Texts.Should().Contain(t => t.Contains($"Put {Akroma} into the command zone from your graveyard?", StringComparison.Ordinal));
        app.Button("Leave it in graveyard").Should().BeEnabled();
        app.Layout.ShouldBeClean();
        app.Button("To the command zone").Click();
        s = app.WaitUntilIdle(60);
        s.You.Command.Select(c => c.Name).Should().Equal(Akroma);
        s.You.Graveyard.Should().NotContain(Akroma);
        app.Texts.Should().Contain("Tax 2", "the tax is readable without hovering");

        // Next turn: cast it again. The cost the screen shows is the engine's total with the tax.
        var first = s.Turn;
        s = Advance(app, x => x.Turn > first && OwnMain(x) && x.You.Command.Any(c => c.IsPlayable));
        app.CommandZone.Card(Akroma).Hover();
        app.Texts.Should().Contain(t => t.Contains("Commander tax {2}. Costs {7}{W}{W}{W} to cast now", StringComparison.Ordinal));
        app.CommandZone.Card(Akroma).Click();
        app.WaitUntilStackEmpty(60);
        s = app.WaitUntilIdle(60);
        s.You.Battlefield.Should().Contain(c => c.Name == Akroma);
        s.You.CommanderTax.Should().Equal("{4}");
        s.You.Battlefield.Count(c => c.IsLand && c.Tapped).Should().Be(10, "eight for the card and two for the tax");

        // Four hits of 6: the plate counts them, and the fourth passes 21 (CR 903.10a).
        for (var hit = 1; hit <= 4; hit++)
        {
            Advance(app, x => x.PromptKind == "Attackers");
            app.Board.Card(Akroma).Click();
            app.Primary.Click();
            if (hit == 4) break;
            s = Advance(app, x => x.Opponent.CommanderDamage.Contains(6 * hit));
            app.Texts.Should().Contain($"Commander damage: Akroma {6 * hit}/21");
            app.Layout.ShouldBeClean();
        }
        app.WaitUntilEnded(90);
        app.WaitFor("screen:GameOver", 60);
        app.WaitUntilIdle(30);
        app.Texts.Should().Contain("Commander damage")
            .And.Contain(t => t.Contains($"took 24 commander damage from {Akroma}: 21 loses the game.", StringComparison.Ordinal));
        app.Button("Review the game log").Click();
        app.Texts.Should().Contain(t => t.Contains($"24 commander damage from {Akroma}", StringComparison.Ordinal));
    }

    [UiScenarioFact]
    public void TheReturnQuestion_IsAnsweredByKeyboard()
    {
        // Enter on the focused answer is the first one: to the command zone.
        using (var app = Launch(new ScenarioOptions { Board = Boards.CommanderReturnFromGraveyard }))
        {
            app.Button("To the command zone").Should().BeEnabled();
            app.Keyboard.Enter();
            app.Commands.Should().ContainSingle().Which.Should().StartWith("ChooseYesNo").And.Contain("True");
        }
        // Tab to the other answer, then Enter.
        using (var app = Launch(new ScenarioOptions { Board = Boards.CommanderReturnFromGraveyard }))
        {
            app.Keyboard.Tab().Enter();
            app.Commands.Should().ContainSingle().Which.Should().StartWith("ChooseYesNo").And.Contain("False");
        }
    }

    [UiScenarioFact]
    public void ACommanderInTheCommandZone_IsReachedByKeyboard_AndCastWithEnter()
    {
        using var app = Launch(new ScenarioOptions { Board = Boards.CommanderCast });
        // Tab goes round the cards: the commander is one of them.
        for (var i = 0; i < 20 && !app.CommandZone.Card("Isamaru, Hound of Konda").Node.Focused; i++)
            app.Keyboard.Tab();
        app.CommandZone.Card("Isamaru, Hound of Konda").Node.Focused.Should().BeTrue();
        app.Keyboard.Enter();
        app.Commands.Should().ContainSingle().Which.Should().StartWith("CastSpell");
    }

    private static bool OwnMain(GameState s) => s.PromptKind == "Priority" && s.YourTurn && s.Stack.Count == 0 && IsMain(s.Phase);

    // Play forward by clicking until the wanted moment: one land each own turn (so the hand never
    // has to be discarded down), otherwise pass and attack with nothing.
    private static GameState Advance(ClientApp app, Func<GameState, bool> until, int maxPrompts = 120)
    {
        var landTurn = -1;
        for (var i = 0; i < maxPrompts; i++)
        {
            var s = app.WaitUntilIdle(60);
            if (until(s)) return s;
            if (s.Ended != null) throw app.Failed($"the game ended ({s.Ended}) first");
            if (OwnMain(s) && landTurn != s.Turn && s.You.Hand.FirstOrDefault(c => c.IsLand && c.IsPlayable) is { } land)
            {
                landTurn = s.Turn;
                app.Hand.Card(land.Id).Click();
            }
            else if (s.PromptKind is "Priority" or "Attackers") app.Primary.Click();
            else throw app.Failed($"unexpected {s.PromptKind} prompt: {s.PromptText}");
            app.WaitForPrompt(timeoutS: 60);
        }
        throw app.Failed($"the wanted moment did not come within {maxPrompts} prompts");
    }
}
