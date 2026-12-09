using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>#169 with the real engine (engine #4400): Karn, the Great Creator's −2 asks "you may"
/// (minimum 0) for an artifact card from outside the game or face-up in exile. The scripted player
/// (<see cref="SimplePromptAnswerer"/>, whose pick this is about) takes one, the engine accepts it
/// and that card arrives in hand.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class KarnWishPickTests
{
    private const string Karn = "Karn, the Great Creator";
    private const string Bridge = "Ensnaring Bridge";

    [Fact]
    public async Task KarnMinusTwo_TakesASideboardCard_WhichArrivesInHand()
    {
        await using var game = PlacedGame.Start(
            [(Karn, ZoneType.Battlefield)],
            also: f => f.PopulateSideboard(f.SeatsAsSetUp[Seat.Alice], BuiltInDecks.BuildCards(CardPool.Value, "(custom)", [Bridge])));
        // An odd seed takes at the first optional pick (an even one declines it first).
        var wisher = new SimplePromptAnswerer(AnswerPolicy.Thorough, seed: 1);
        Guid? picked = null;

        while (true)
        {
            var m = game.Next();
            if (picked != null && m.Model is PriorityPrompt && m.View.Stack.Count == 0) break;
            var command = game.Passive(m);
            switch (m.Model)
            {
                case PriorityPrompt p when picked == null:
                    var karn = m.View.You.Battlefield.Single(c => c.Name == Karn);
                    command = AbilityMenu.For(p, karn, CardInfoService.Shared.Get(Karn)?.OracleText).Single(r => r.Cost == "−2").Command!;
                    break;
                case ChoicePrompt c when m.Prompt.Candidates?.Any(x => x.Zone == "Sideboard") == true:
                    c.Min.Should().Be(0, "\"you may\"");
                    var bridge = m.Prompt.Candidates!.Single(x => x.Zone == "Sideboard").InstanceId;
                    command = wisher.Answer(m.Prompt, m.State);
                    command.Should().BeOfType<ChoiceCommand>().Which.SelectedInstanceIds.Should().Equal(bridge);
                    picked = bridge;
                    break;
            }
            await game.SubmitAsync(command);
        }

        game.Session.GetState()!.Players.SelectMany(p => p.Hand.Cards)
            .Should().ContainSingle(x => x.InstanceId == picked!.Value, "the chosen card moves from outside the game to hand")
            .Which.Name.Should().Be(Bridge);
    }
}
