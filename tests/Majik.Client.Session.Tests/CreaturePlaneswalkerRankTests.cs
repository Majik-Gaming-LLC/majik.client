using FluentAssertions;
using Majik.Client.Presentation.Match;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>
/// #35 in a real engine game (Majik-Gaming-LLC/majik#3636, #3645): Kaito, Bane of Nightmares is a creature
/// only on his controller's turn. The client places a permanent only from its current types
/// (<see cref="BattlefieldRank"/>), so on your turn he sits in the creature rank with his P/T and
/// loyalty, and on the bot's turn in the planeswalker spot. The human plays a deck of Islands,
/// Swamps and Kaitos against a slow bot deck and casts one Kaito as soon as it can.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public class CreaturePlaneswalkerRankTests
{
    private const string Kaito = "Kaito, Bane of Nightmares";

    private static readonly IReadOnlyList<string> Deck =
        Enumerable.Repeat("Island", 18).Concat(Enumerable.Repeat("Swamp", 18)).Concat(Enumerable.Repeat(Kaito, 24)).ToList();

    [Fact(Skip = "Engine Majik-Gaming-LLC/majik#3681: in a game against the bot Kaito stays a planeswalker on his controller's turn")]
    public async Task Kaito_IsInTheCreatureRankOnYourTurn_AndThePlaneswalkerSpotOnTheBots()
    {
        var seed = Enumerable.Range(1, 50).First(s => LocalGameSession.FirstPlayerSlot(s) == 0);
        await using var session = LocalGameSession.Start(
            new LocalGameOptions("Tester", "Burn", "AzoriusControl", seed),
            new SessionTestHooks(AliceDeckCards: Deck, AnyDeck: true));
        var probe = new SessionProbe(session);
        var landPlayedOnTurn = 0;
        var answerer = new Scripting.SimplePromptAnswerer(Scripting.AnswerPolicy.Active);
        bool seenAsCreature = false, seenAsWalker = false;

        for (var i = 0; i < 800 && !(seenAsCreature && seenAsWalker); i++)
        {
            var prompt = probe.NextPrompt().Prompt;
            var state = session.GetState()!;
            var me = state.Players.Single(p => p.Id == session.ViewerId);
            state.TurnNumber.Should().BeLessThan(20, "Kaito should have been seen on both players' turns by now");

            if (me.Battlefield.Cards.FirstOrDefault(c => c.Name == Kaito) is { } onField)
            {
                var view = MatchViewBuilder.Build(state, session.ViewerId, null);
                var card = view.You.Creatures.Concat(view.You.Attackables).Concat(view.You.Others)
                    .Single(c => c.InstanceId == onField.InstanceId);
                var yourTurn = state.ActivePlayerId == session.ViewerId;
                if (yourTurn)
                {
                    BattlefieldRank.Of(card).Should().Be(Rank.Creatures, "on his controller's turn Kaito is a creature (CR 205.2a, #3636)");
                    view.You.Creatures.Should().Contain(c => c.InstanceId == card.InstanceId);
                    card.Power.Should().NotBeNull();
                    onField.Counters.Should().ContainKey("Loyalty", "his loyalty shows with his P/T");
                    seenAsCreature = true;
                }
                else
                {
                    BattlefieldRank.Of(card).Should().Be(Rank.Attackable, "on the bot's turn he is only a planeswalker");
                    view.You.Attackables.Should().Contain(c => c.InstanceId == card.InstanceId);
                    seenAsWalker = true;
                }
            }

            GameCommand command = new PassPriorityCommand();
            if (prompt.ExpectedKinds.Contains(nameof(PassPriorityCommand)))
            {
                var land = me.Hand.Cards.FirstOrDefault(c => c.Name == (me.Battlefield.Cards.Count(b => b.Name == "Island") <= me.Battlefield.Cards.Count(b => b.Name == "Swamp") ? "Island" : "Swamp"))
                           ?? me.Hand.Cards.FirstOrDefault(c => c.Name is "Island" or "Swamp");
                var spell = me.Hand.Cards.FirstOrDefault(c => c.Name == Kaito);
                var lands = me.Battlefield.Cards.Where(c => c.Name is "Island" or "Swamp" && !c.Tapped).ToList();
                if (landPlayedOnTurn != state.TurnNumber && land != null && prompt.ExpectedKinds.Contains(nameof(PlayLandCommand)))
                {
                    command = new PlayLandCommand(land.InstanceId);
                    landPlayedOnTurn = state.TurnNumber;
                }
                else if (spell != null && state.Stack.Count == 0 && !me.Battlefield.Cards.Any(c => c.Name == Kaito) && lands.Count >= 4 && lands.Any(l => l.Name == "Island") && lands.Any(l => l.Name == "Swamp")
                         && state.Stack.Count == 0 && prompt.LegalActions?.CastableCardIds.Contains(spell.InstanceId) == true)
                {
                    command = new CastSpellCommand(spell.InstanceId, [], null, null);
                }
            }
            else
            {
                command = answerer.Answer(prompt, state);
            }
            (await session.SubmitAsync(command)).Accepted.Should().BeTrue();
        }

        seenAsCreature.Should().BeTrue();
        seenAsWalker.Should().BeTrue();
    }
}
