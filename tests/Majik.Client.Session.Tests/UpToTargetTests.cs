using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>#116 with the real engine (engine #4356): Yawgmoth, Thran Physician's "Pay 1 life,
/// Sacrifice another creature: Put a -1/-1 counter on up to one target creature and draw a card"
/// asks for its target with a minimum of 0 (CR 115.1b). The screen confirms it with "No target"
/// (<see cref="TargetPick"/>), the engine accepts that answer, and the rest of the ability resolves:
/// the player draws, and no -1/-1 counter is put.
/// The game starts with Yawgmoth and Young Wolf on the battlefield against a deck of Wastes, so
/// what happens does not depend on what a seed or the bot does (#209). Young Wolf is the creature
/// sacrificed: undying returns it with a +1/+1 counter (CR 702.93a) while Yawgmoth's ability is
/// still on the stack, so a counter is put in the same stretch of the game and only its kind tells
/// the two apart.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class UpToTargetTests
{
    private const string Yawgmoth = "Yawgmoth, Thran Physician";
    private const string Wolf = "Young Wolf";

    [Fact]
    public async Task YawgmothsAbility_AnsweredWithNoTarget_IsAccepted_AndStillDraws()
    {
        var wastes = Enumerable.Repeat("Wastes", 60).ToList();
        var hooks = new SessionTestHooks(
            ConfigureFacade: f =>
            {
                var alice = f.SeatsAsSetUp[Seat.Alice];
                foreach (var name in new[] { Yawgmoth, Wolf })
                    f.Place(alice, alice.Zones.Library.GetCards().First(c => c.Name == name), ZoneType.Battlefield);
            },
            DeckCards: Seat.Cards([Yawgmoth, Wolf, .. wastes.Take(58)], wastes));
        await using var session = LocalGameSession.Start(
            new LocalGameOptions("Scripted human", "Yawg", "Burn", 1, MaxTurns: 2, FirstSeat: Seat.Alice), hooks);
        var probe = new SessionProbe(session);
        var passive = new SimplePromptAnswerer(AnswerPolicy.Passive);
        int? handAtActivation = null;
        string? confirmButton = null;
        GameStateDto? resolved = null;

        while (resolved == null)
        {
            var prompt = probe.NextPrompt().Prompt;
            var state = session.GetState()!;
            var me = state.Players.Single(p => p.Id == prompt.PlayerId);
            GameCommand command;
            switch (PromptClassifier.Classify(prompt))
            {
                case PriorityPrompt p when handAtActivation == null:
                    var yawgmoth = me.Battlefield.Cards.Single(c => c.Name == Yawgmoth);
                    // Its other ability costs mana, and there is none.
                    command = Intents.Activate(p.AbilitiesOf(yawgmoth.InstanceId).Single());
                    handAtActivation = me.Hand.Cards.Count;
                    break;
                case PriorityPrompt when state.Stack.Count == 0:
                    resolved = state;
                    continue;
                case PriorityPrompt:
                    command = Intents.Pass();
                    break;
                case TargetsPrompt { MinTargets: 0 } t:
                    confirmButton = new TargetPick(t).PrimaryLabel(_ => "?");
                    command = Intents.Targets([]);
                    break;
                default:
                    command = passive.Answer(prompt, state);
                    break;
            }
            var result = await session.SubmitAsync(command);
            result.Accepted.Should().BeTrue($"{command.GetType().Name}: {result.RejectionReason}");
        }

        confirmButton.Should().Be(TargetPick.NoTarget, "the screen offers \"No target\" for it");
        var human = resolved.Players.Single(p => p.Battlefield.Cards.Any(c => c.Name == Yawgmoth));
        human.Hand.Cards.Should().HaveCount(handAtActivation!.Value + 1, "the rest of the ability resolves: draw a card");
        var counters = probe.Seen.OfType<EventMessage>().Where(e => e.Event.Type == "CounterAddedEvent")
            .Select(e => e.Event.Payload.GetProperty("counterType").GetString());
        counters.Should().Equal(["+1/+1"], "no target, so no -1/-1 counter; the one counter put is undying's");
    }
}
