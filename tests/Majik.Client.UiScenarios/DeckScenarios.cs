using Majik.Client.UiScenarios.Driver;
using Xunit.Abstractions;

namespace Majik.Client.UiScenarios;

/// <summary>
/// Commander decks on deck select (#186), by clicks and typing: import a legal list, import a
/// list with a card outside the colour identity, mark a pair. The checks are the real engine's.
/// </summary>
public sealed class DeckScenarios(ClientProcess client, ITestOutputHelper output) : ScenarioTest(client, output)
{
    private const string Isamaru = "Isamaru, Hound of Konda";
    private const string Rograkh = "Rograkh, Son of Rohgahh";
    private const string Prava = "Prava of the Steel Legion";

    private ClientApp Import(string list, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        var app = Launch(new ScenarioOptions { DeckSelect = true }, test);
        app.Button("Import a deck list").Click();
        app.WaitUntilIdle();
        app.Type(list);
        app.WaitUntilIdle(60); // the typed list is checked by itself
        return app;
    }

    private static string Screen(ClientApp app) => string.Join('\n', app.Texts);

    [UiScenarioFact]
    public void ImportALegalCommanderList_ChoosesCommander_AndStartsAGameWithIt()
    {
        using var app = Import($"Commander\n1 {Isamaru}\n\nDeck\n99 Plains");

        Screen(app).Should().Contain("A legal Commander deck, and every card can be played.");
        app.Layout.ShouldBeClean();
        app.Button("Use this deck").Click();
        app.WaitUntilIdle();

        // The deck is a Commander deck, so the format follows it (#188).
        Screen(app).Should().Contain(Isamaru).And.Contain("Players");
        app.Button("Format: Commander").Should().Exist();
        app.Button("View deck list").Click();
        app.WaitUntilIdle();

        var view = app.Texts.ToList();
        view.IndexOf("Commander").Should().BeGreaterThan(-1);
        view.Should().Contain("Colour identity");
        view.Last(t => t.Contains("99  Plains", StringComparison.Ordinal)).Should().StartWith($"1  {Isamaru}", "the commander is listed first");
        app.Layout.ShouldBeClean();

        app.Keyboard.Escape();
        app.WaitUntilIdle();
        app.Button("3").Click();
        app.Button("Me").Click();
        app.Button("Start game").Click();
        app.WaitForScreen("Match", 90);
        app.Mulligan.Keep();
        var game = app.WaitUntilIdle(60);
        game.Players.Should().Be(3);
        game.You.Life.Should().Be(40); // CR 903.7
    }

    [UiScenarioFact]
    public void ImportACardOutsideTheColourIdentity_NamesTheCard()
    {
        using var app = Import($"Commander\n1 {Isamaru}\n\nDeck\n98 Plains\n1 Lightning Helix");

        Screen(app).Should().Contain("Not a legal Commander deck yet.")
            .And.Contain($"Lightning Helix: colour identity {{W}}{{R}} is outside {Isamaru}'s colour identity ({{W}})");
        app.Layout.ShouldBeClean();
        app.Button("Use this deck").Click();
        app.WaitUntilIdle();

        Screen(app).Should().Contain("Not legal in Commander");
        app.Button("Start game").Should().BeDisabled();
    }

    [UiScenarioFact]
    public void AListWithNoCommanderSection_Asks_AndTwoClicksMarkAPair()
    {
        using var app = Launch(new ScenarioOptions { DeckSelect = true });
        app.Button("Format: Modern").Click();
        app.Button("Commander").Click();
        app.WaitUntilIdle();
        app.Button("Import a deck list").Click();
        app.WaitUntilIdle();
        app.Type($"98 Mountain\n1 {Rograkh}\n1 {Prava}");
        app.WaitUntilIdle(60);
        Screen(app).Should().Contain("Which legendary card is the commander?").And.Contain("no commander is named");
        app.Layout.ShouldBeClean();

        app.Modal.Row($"commander:{Rograkh}").Click();
        app.WaitUntilIdle(60);
        Screen(app).Should().Contain($"{Prava}: colour identity {{W}} is outside {Rograkh}'s colour identity");
        app.Modal.Row($"commander:{Prava}").Click();
        app.WaitUntilIdle(60);
        Screen(app).Should().Contain($"{Rograkh} + {Prava}")
            .And.NotContain("is outside").And.NotContain("cannot both be commanders");
        app.Layout.ShouldBeClean();

        app.Button("Use this deck").Click();
        app.WaitUntilIdle();
        app.Button("View deck list").Click();
        app.WaitUntilIdle();
        Screen(app).Should().Contain($"{Rograkh} + {Prava}");
        app.Layout.ShouldBeClean();

        // A mark taken off in the deck view is checked at once.
        app.Modal.Row($"commander:{Prava}").Click();
        app.WaitUntilIdle(60);
        Screen(app).Should().Contain($"{Prava}: colour identity {{W}} is outside {Rograkh}'s colour identity");
    }
}
