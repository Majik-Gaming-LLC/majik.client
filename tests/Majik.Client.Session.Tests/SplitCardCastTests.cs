using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Interaction;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Split cards in a real game (CR 709.3, engine #3732): Wear // Tear is offered as cast options of
/// kind <c>SplitHalf</c> ("Cast Wear", "Cast Tear") and no <c>Normal</c> one. The client asks which
/// (<see cref="CastChoice"/>, rows tagged by option id) and casts by the option's id.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public sealed class SplitCardCastTests
{
    private const string WearTear = "Wear // Tear";

    [Fact]
    public async Task ASplitCard_IsOfferedByHalf_AndCastByTheOptionsId()
    {
        await using var game = PlacedGame.Start(
            [(WearTear, ZoneType.Hand), ("Mountain", ZoneType.Battlefield), ("Mountain", ZoneType.Battlefield), ("Plains", ZoneType.Battlefield)],
            [("Agatha's Soul Cauldron", ZoneType.Battlefield), ("Ghostly Prison", ZoneType.Battlefield)]);
        var cast = false;

        while (true)
        {
            var m = game.Next();
            if (cast && m.Model is PriorityPrompt && m.View.Stack.Count == 0) break;
            var command = game.Passive(m);
            switch (m.Model)
            {
                case PriorityPrompt p when !cast:
                    var card = m.View.You.Hand.Single(c => c.Name == WearTear).InstanceId;
                    var options = p.OptionsFor(card);
                    options.Should().NotContain(o => o.Kind == "Normal", "a split card is cast by half");
                    options.Where(o => o.Kind == "SplitHalf").Select(o => o.Id).Should().Equal("split-left", "split-right");
                    options.Where(o => o.Kind == "SplitHalf").Select(o => o.Label).Should()
                        .SatisfyRespectively(l => l.Should().StartWith("Cast Wear"), l => l.Should().StartWith("Cast Tear"));
                    CastChoice.For(p, card).Should().BeOfType<CastChoice.Ask>().Which.Options.Select(o => o.Id)
                        .Should().Equal(options.Select(o => o.Id));
                    command = Intents.Cast(card, "split-left");
                    cast = true;
                    break;
                case TargetsPrompt:
                    command = Intents.Targets([m.View.Others.Single().Battlefield.Single(c => c.Name == "Agatha's Soul Cauldron").InstanceId]);
                    break;
            }
            await game.SubmitAsync(command);
        }

        var cards = game.Session.GetState()!.Players;
        cards.SelectMany(p => p.Graveyard.Cards).Select(c => c.Name).Should()
            .BeEquivalentTo([WearTear, "Agatha's Soul Cauldron"], "Wear destroys the artifact");
        cards.SelectMany(p => p.Battlefield.Cards).Select(c => c.Name).Should().Contain("Ghostly Prison", "Tear was not cast");
    }
}
