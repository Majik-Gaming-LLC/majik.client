using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Interaction;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>#92 with the real engine: Agatha's Soul Cauldron ("{T}: Exile target card from a
/// graveyard") with a card in the bot's graveyard. The engine's targets prompt offers it, it has a
/// clickable home (the bot's lit Grave pile, <see cref="PickHomes"/>), as does every candidate of
/// every prompt on the way, and the engine takes it as the target.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class GraveyardTargetHomeTests
{
    private const string Cauldron = "Agatha's Soul Cauldron";

    [Fact]
    public async Task CauldronTargetInTheBotsGraveyard_HasALitPileHome()
    {
        await using var game = PlacedGame.Start(
            [(Cauldron, ZoneType.Battlefield)], [("Lightning Bolt", ZoneType.Graveyard)]);
        Guid? target = null;

        while (true)
        {
            var m = game.Next();
            PickHomes.Unhomed(m.Model, m.View).Should().BeEmpty("every legal candidate needs a clickable home on screen");
            if (target != null && m.Model is PriorityPrompt && m.View.Stack.Count == 0) break;
            var command = game.Passive(m);
            switch (m.Model)
            {
                case PriorityPrompt p when target == null:
                    command = Intents.Activate(p.AbilitiesOf(m.View.You.Battlefield.Single(c => c.Name == Cauldron).InstanceId).Single());
                    break;
                case TargetsPrompt t:
                    var bot = m.View.Others.Single();
                    var bolt = bot.Graveyard.Single().InstanceId;
                    t.CandidateIds.Should().Equal(bolt);
                    PickHomes.HomeOf(bolt, t, m.View).Should().Be(new PickHome(bolt, PickHomeKind.Pile, bot.Id, PickHomes.Graveyard));
                    target = bolt;
                    command = Intents.Targets([bolt]);
                    break;
            }
            await game.SubmitAsync(command);
        }

        game.Session.GetState()!.Players.SelectMany(p => p.Exile.Cards).Select(c => c.InstanceId)
            .Should().Equal([target!.Value], "the targeted card was exiled");
    }
}
