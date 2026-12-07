using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Board;

namespace Majik.Client.Session.Tests;

/// <summary>#176 with the real engine (engine #4417): a transformed Delver of Secrets is on screen
/// as Insectile Aberration, and as Delver of Secrets again once it has left the battlefield.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class TransformedFaceInAGameTests
{
    [Fact]
    public async Task TransformedDelver_ShowsItsBackFace_AndItsFrontAgainWhenItLeaves()
    {
        var deck = Enumerable.Repeat("Delver of Secrets", 20).Concat(Enumerable.Repeat("Island", 20))
            .Concat(Enumerable.Repeat("Opt", 20)).ToList();
        var removal = Enumerable.Repeat("Swamp", 30).Concat(Enumerable.Repeat("Fatal Push", 30)).ToList();
        var transformed = new HashSet<Guid>();
        CardFace? back = null;
        CardFace? gone = null;
        for (var seed = 1; seed <= 12 && gone is null; seed++)
        {
            transformed.Clear();
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Burn", "Burn", seed, MaxTurns: 20),
                new SimplePromptAnswerer(AnswerPolicy.Active, seed: seed),
                answeredWithState: (prompt, _, state) =>
                {
                    var you = MatchViewBuilder.Build(state, prompt.PlayerId, null).You;
                    foreach (var card in you.Battlefield.Where(c => c.Name == "Insectile Aberration"))
                    {
                        transformed.Add(card.InstanceId);
                        back = CardFace.From(card, CardInfoService.Shared);
                    }
                    if (you.Graveyard.FirstOrDefault(c => transformed.Contains(c.InstanceId)) is { } dead)
                        gone = CardFace.From(dead, CardInfoService.Shared);
                },
                hooks: new SessionTestHooks(AliceDeckCards: deck, BobDeckCards: removal));
        }

        back.Should().NotBeNull("a deck of Delvers and Opts transforms one");
        back!.ImageName.Should().Be("Insectile Aberration");
        back.TypeLine.Should().Be("Creature — Human Insect");
        back.ManaCost.Should().BeEmpty();
        back.PowerToughness.Should().Be("3/2");
        back.PrintedPowerToughness.Should().BeNull();
        back.Tint.Should().Be(FrameTint.For("U", false), "the engine says what colour the face is");
        gone.Should().NotBeNull("the bot's Fatal Pushes kill a transformed Delver within twelve games");
        gone!.ImageName.Should().Be("Delver of Secrets");
        gone.TypeLine.Should().Be("Creature — Human Wizard");
        gone.ManaCost.Should().Be("{U}");
    }
}
