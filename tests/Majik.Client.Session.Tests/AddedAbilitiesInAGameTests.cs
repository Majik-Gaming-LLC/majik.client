using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Board;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>#267 with the real engine (engine #5351): Swiftfoot Boots equipped to Grizzly Bears give it Haste
/// and Hexproof. The snapshot says both are added by the Boots; the client turns that into the blue lines
/// (<see cref="AddedText"/>). The Bears print neither, and the Boots' own keywords are native to the Boots.
/// The game starts with the Boots, the Bears and a land on the battlefield (placed, #241).</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class AddedAbilitiesInAGameTests
{
    private const string Boots = "Swiftfoot Boots";
    private const string Bears = "Grizzly Bears";

    [Fact]
    public async Task EquippedBoots_AddHasteAndHexproof_ByName_AndTheBearsPrintNeither()
    {
        var wastes = Enumerable.Repeat("Wastes", 60).ToList();
        var hooks = new SessionTestHooks(
            ConfigureFacade: f =>
            {
                var alice = f.SeatsAsSetUp[Seat.Alice];
                foreach (var name in new[] { Boots, Bears, "Wastes" })
                    f.Place(alice, alice.Zones.Library.GetCards().First(c => c.Name == name), ZoneType.Battlefield);
            },
            DeckCards: Seat.Cards([Boots, Bears, .. wastes.Take(58)], wastes));
        await using var session = LocalGameSession.Start(
            new LocalGameOptions("Scripted human", "Yawg", "Burn", 1, MaxTurns: 2, FirstSeat: Seat.Alice), hooks);
        var probe = new SessionProbe(session);
        var passive = new SimplePromptAnswerer(AnswerPolicy.Passive);
        var equipped = false;
        CardView? before = null, after = null;

        while (after == null)
        {
            var prompt = probe.NextPrompt().Prompt;
            var state = session.GetState()!;
            var view = MatchViewBuilder.Build(state, prompt.PlayerId, PromptClassifier.Classify(prompt));
            GameCommand command;
            switch (PromptClassifier.Classify(prompt))
            {
                case PriorityPrompt p when !equipped && p.AbilitiesOf(view.You.Battlefield.Single(c => c.Name == Boots).InstanceId).Any(a => a.Kind != "Mana"):
                    before = view.You.Battlefield.Single(c => c.Name == Bears);
                    var boots = view.You.Battlefield.Single(c => c.Name == Boots);
                    command = Intents.Activate(p.AbilitiesOf(boots.InstanceId).First(a => a.Kind != "Mana"));
                    equipped = true;
                    break;
                case PriorityPrompt when equipped && view.Stack.Count == 0:
                    after = view.You.Battlefield.Single(c => c.Name == Bears);
                    continue;
                case PriorityPrompt:
                    command = Intents.Pass();
                    break;
                case TargetsPrompt:
                    command = Intents.Targets([view.You.Battlefield.Single(c => c.Name == Bears).InstanceId]);
                    break;
                default:
                    command = passive.Answer(prompt, state);
                    break;
            }
            var result = await session.SubmitAsync(command);
            result.Accepted.Should().BeTrue($"{command.GetType().Name}: {result.RejectionReason}");
        }

        AddedText.For(before!).Should().BeEmpty("nothing has been added to the Bears yet");
        var lines = AddedText.For(after!);
        lines.Select(l => l.Display).Should().BeEquivalentTo(
            ["+ Haste — from Swiftfoot Boots", "+ Hexproof — from Swiftfoot Boots"], "the engine names the Boots as the source");
        CardFace.From(after!, CardInfoService.Shared).Added.Should().Equal(lines);
    }

    /// <summary>The other half of the engine's data: an added ability (AbilityDto), not a keyword. Kataki, War's
    /// Wage gives every artifact an upkeep trigger; Mind Stone prints none. The client names Kataki and does not
    /// colour Mind Stone's own printed abilities, and Kataki's own row is not added. The engine gives that trigger no
    /// rules text yet, so the line reads "Triggered ability" (Majik-Gaming/majik#5366).</summary>
    [Fact]
    public async Task KatakisGroupGrant_IsABlueTriggeredAbilityOnMindStone_AndNothingIsAddedToKataki()
    {
        var wastes = Enumerable.Repeat("Wastes", 60).ToList();
        var hooks = new SessionTestHooks(
            ConfigureFacade: f =>
            {
                var alice = f.SeatsAsSetUp[Seat.Alice];
                foreach (var name in new[] { "Kataki, War's Wage", "Mind Stone" })
                    f.Place(alice, alice.Zones.Library.GetCards().First(c => c.Name == name), ZoneType.Battlefield);
            },
            DeckCards: Seat.Cards(["Kataki, War's Wage", "Mind Stone", .. wastes.Take(58)], wastes));
        await using var session = LocalGameSession.Start(
            new LocalGameOptions("Scripted human", "Yawg", "Burn", 1, MaxTurns: 2, FirstSeat: Seat.Alice), hooks);
        var probe = new SessionProbe(session);

        // The opening prompt (the mulligan): before the first upkeep, where Kataki's trigger would make an unpaying
        // player sacrifice the Mind Stone.
        var prompt = probe.NextPrompt().Prompt;
        var view = MatchViewBuilder.Build(session.GetState()!, prompt.PlayerId, PromptClassifier.Classify(prompt));
        var stone = view.You.Battlefield.Single(c => c.Name == "Mind Stone");
        var kataki = view.You.Battlefield.Single(c => c.Name == "Kataki, War's Wage");

        AddedText.For(stone).Select(l => l.Display).Should().Equal(
            ["+ Triggered ability — from Kataki, War's Wage"], "an ability Kataki gives, named by the engine");
        AddedText.For(kataki).Should().BeEmpty("what a card prints is its own");
        CardFace.From(stone, CardInfoService.Shared).Added.Should().ContainSingle();
    }
}
