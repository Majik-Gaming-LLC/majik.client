using Majik.Client.UiScenarios.Driver;
using Xunit.Abstractions;

namespace Majik.Client.UiScenarios;

/// <summary>Keyboard only: Tab / Shift+Tab move focus, Enter acts, Space is the big button, Esc cancels.</summary>
public sealed class KeyboardScenarios(ClientProcess client, ITestOutputHelper output) : ScenarioTest(client, output)
{
    [UiScenarioFact]
    public void CastAndTarget_ByKeyboard()
    {
        using var app = Launch(new ScenarioOptions { Deck = "Prowess", BotDeck = "Burn", Seed = 1 });
        app.Mulligan.KeepByKeyboard();
        var bolt = PlayUntilPlayable(app, c => c.Name is "Lightning Bolt" or "Lava Dart", maxPrompts: 160);
        var life = app.State.Opponent.Life;

        app.Hand.Card(bolt.Id).Focus();
        app.Hand.Card(bolt.Id).Should().HaveFocus();
        app.Keyboard.Enter();
        app.WaitForPrompt("Targets");
        app.Plate("opponent").Focus();
        app.Keyboard.Enter();
        app.Keyboard.Space(); // confirm the chosen target with the primary key
        app.WaitUntilStackEmpty();

        app.State.Opponent.Life.Should().Be(life - Damage(bolt));
        app.Layout.ShouldBeClean();
    }

    [UiScenarioFact]
    public void Attack_ByKeyboard()
    {
        using var app = Launch(new ScenarioOptions { Deck = "Prowess", BotDeck = "Burn", Seed = 1 });
        app.Mulligan.KeepByKeyboard();
        var creature = PlayUntilPlayable(app, c => c.IsCreature, maxPrompts: 160);
        app.Hand.Card(creature.Id).Focus();
        app.Keyboard.Enter();
        app.WaitUntilStackEmpty();
        GameState s;
        for (var i = 0; ; i++)
        {
            s = app.WaitUntilIdle(60);
            if ((s.PromptKind == "Attackers" && s.You.Battlefield.Any(c => c.Id == creature.Id && c.IsPlayable)) || i > 80) break;
            app.Keyboard.Space();
            app.WaitForPrompt(timeoutS: 60);
        }
        app.Prompt.Should().BeAttackers();

        app.Board.Card(creature.Id).Focus();
        app.Keyboard.Enter();
        app.Board.Card(creature.Id).Should().Glow(Glow.Attacking);
        app.Layout.ShouldBeClean();
        app.Keyboard.Space();
        app.WaitForPrompt(timeoutS: 60);
        app.State.Commands.Last(c => c.StartsWith("DeclareAttackers", StringComparison.Ordinal)).Should().Contain(creature.Id.ToString());
    }
}
