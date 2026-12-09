using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Interaction;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>
/// The cleanup discard (CR 514.1, engine #3714) in a real game: the human starts with an eighth card
/// in hand and passes, so its hand is over seven at its cleanup. The engine asks with a PickN choice
/// over the hand ("Discard N card(s) (maximum hand size 7)"); the client picks it in the hand
/// (<see cref="HandPick"/>) and the picked card is discarded.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public sealed class CleanupDiscardTests
{
    [Fact]
    public async Task OverSeven_AtCleanup_IsAPickNOverTheHand_AnsweredInTheHand()
    {
        await using var game = PlacedGame.Start([("Mountain", ZoneType.Hand)]);

        var m = game.Next();
        while (m.Model is not ChoicePrompt)
        {
            await game.SubmitAsync(m.Model is PriorityPrompt ? Intents.Pass() : game.Passive(m));
            m = game.Next();
        }

        var p = m.Prompt;
        p.ExpectedKinds.Should().Equal("ChoiceCommand");
        p.ChoiceView!.Kind.Should().Be("PickN");
        (p.ChoiceView.Min, p.ChoiceView.Max).Should().Be((1, 1));
        p.Label.Should().Be("Discard 1 card (maximum hand size 7)");
        var model = (ChoicePrompt)m.Model;
        model.Options.Should().HaveCount(8).And.OnlyContain(o => o.Kind == "Card");
        HandPick.Applies(model, m.View.You.Hand.Select(c => c.InstanceId)).Should().BeTrue();
        HandPick.Verb(model).Should().Be("Discard");
        var mountain = m.View.You.Hand.Single(c => c.Name == "Mountain").InstanceId;
        await game.SubmitAsync(Intents.Choose(model, [mountain]));

        game.Next().View.You.Graveyard.Select(c => c.InstanceId).Should().Equal(mountain);
    }
}
