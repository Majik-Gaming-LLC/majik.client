using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>CR 107.4f, engine #4042: auto-pay never spends life, so a Phyrexian pip the player's
/// mana cannot pay (Mutagenic Growth, {G/P}, with only a Mountain) is paid only when the client names
/// it. The scripted player (<see cref="SimplePromptAnswerer"/>) pays a cost of Phyrexian pips only
/// with life, and the engine accepts it.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class PhyrexianPaymentTests
{
    private const string Growth = "Mutagenic Growth";

    [Fact]
    public async Task MutagenicGrowth_IsPaidWithLife_AndTheEngineAcceptsIt()
    {
        await using var game = PlacedGame.Start(
            [(Growth, ZoneType.Hand), ("Young Wolf", ZoneType.Battlefield), ("Mountain", ZoneType.Battlefield)]);
        var payer = new SimplePromptAnswerer(AnswerPolicy.Active);
        var cast = false;
        var paid = false;

        while (true)
        {
            var m = game.Next();
            if (paid && m.Model is PriorityPrompt && m.View.Stack.Count == 0) break;
            var command = game.Passive(m);
            switch (m.Model)
            {
                case PriorityPrompt p when !cast:
                    var growth = m.View.You.Hand.Single(c => c.Name == Growth).InstanceId;
                    command = Intents.Cast(growth, p.OptionsFor(growth).FirstOrDefault()?.Id);
                    cast = true;
                    break;
                case TargetsPrompt:
                    command = Intents.Targets([m.View.You.Battlefield.Single(c => c.Name == "Young Wolf").InstanceId]);
                    break;
                case PayManaPrompt:
                    m.Prompt.ManaPayment!.PhyrexianPips.Should().Equal("{G/P}");
                    m.Prompt.ManaPayment.AutoPayAvailable.Should().BeFalse("a Mountain cannot pay {G/P}");
                    command = payer.Answer(m.Prompt, m.State);
                    var mana = command.Should().BeOfType<ChooseManaCommand>().Subject;
                    mana.PhyrexianLifePips.Should().Equal(0);
                    mana.SourceInstanceIds.Should().BeEmpty();
                    paid = true;
                    break;
            }
            await game.SubmitAsync(command);
        }

        var you = game.Session.GetState()!.Players.Single(p => p.Id == game.Session.ViewerId);
        you.Life.Should().Be(18, "{G/P} cost 2 life");
        you.Graveyard.Cards.Select(c => c.Name).Should().Equal([Growth], "it was cast and resolved");
    }
}
