using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Board;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>#176 with the real engine (engine #4417): a transformed Delver of Secrets is on screen
/// as Insectile Aberration, and as Delver of Secrets again once it has left the battlefield. The
/// Delver starts on the battlefield over a library of Opts, so its first upkeep transforms it, and
/// the human kills it with Fatal Push.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class TransformedFaceInAGameTests
{
    [Fact]
    public async Task TransformedDelver_ShowsItsBackFace_AndItsFrontAgainWhenItLeaves()
    {
        await using var game = PlacedGame.Start(
            [("Delver of Secrets", ZoneType.Battlefield), ("Fatal Push", ZoneType.Hand), ("Swamp", ZoneType.Battlefield)],
            myFiller: "Opt");
        Guid? delver = null;
        CardFace? back = null;
        CardFace? gone = null;

        while (gone == null)
        {
            var m = game.Next();
            var command = game.Passive(m);
            if (m.View.You.Battlefield.FirstOrDefault(c => c.Name == "Insectile Aberration") is { } flipped)
            {
                delver = flipped.InstanceId;
                back = CardFace.From(flipped, CardInfoService.Shared);
            }
            if (m.View.You.Graveyard.FirstOrDefault(c => c.InstanceId == delver) is { } dead)
                gone = CardFace.From(dead, CardInfoService.Shared);
            switch (m.Model)
            {
                case YesNoPrompt:
                    command = Intents.YesNo(true); // reveal the instant
                    break;
                case ChoicePrompt { Kind: "YesNo" } c:
                    command = Intents.ChooseYesNo(c, true);
                    break;
                case PriorityPrompt p when delver != null && m.View.You.Hand.FirstOrDefault(c => c.Name == "Fatal Push") is { } push
                                           && p.CastableCardIds.Contains(push.InstanceId):
                    command = Intents.Cast(push.InstanceId, p.OptionsFor(push.InstanceId).FirstOrDefault()?.Id);
                    break;
                case TargetsPrompt:
                    command = Intents.Targets([delver!.Value]);
                    break;
            }
            if (gone == null) await game.SubmitAsync(command);
        }

        back.Should().NotBeNull();
        back!.ImageName.Should().Be("Insectile Aberration");
        back.TypeLine.Should().Be("Creature — Human Insect");
        back.ManaCost.Should().BeEmpty();
        back.PowerToughness.Should().Be("3/2");
        back.PrintedPowerToughness.Should().BeNull();
        back.Tint.Should().Be(FrameTint.For("U", false), "the engine says what colour the face is");
        gone.ImageName.Should().Be("Delver of Secrets");
        gone.TypeLine.Should().Be("Creature — Human Wizard");
        gone.ManaCost.Should().Be("{U}");
    }
}
