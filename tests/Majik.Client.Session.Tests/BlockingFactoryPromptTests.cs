using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>
/// About 90 card factories block the engine thread on an agent answer (sync-over-async). For the
/// human seat that answer comes from the UI through the session, so the engine thread must be
/// parked off the UI thread while it waits, and resume when the answer is submitted.
/// <para>Satyr Wayfinder is one ({1}{G} creature): its enters trigger reveals the top four cards
/// of your library and you may put a land card from among them into your hand, the rest going to
/// your graveyard; the resolution waits for that pick. (Until engine #4886 this test used
/// Plaguecrafter; a player's game now refuses a card until every printed line is proved in a real
/// game, and Satyr Wayfinder is proved.)</para>
/// <para>Tried first and dropped: Duress never prompts the caster (it resolves through the v1
/// <c>RevealHandThenDiscardTemplate</c> stub, which discards the first nonland card itself), and a
/// <c>CastSpellCommand</c> for Smallpox is accepted but nothing is cast. Both reported as engine
/// defects.</para>
/// </summary>
[Collection(EngineSessionCollection.Name)]
public class BlockingFactoryPromptTests
{
    private const string CardName = "Satyr Wayfinder";
    private const string Land = "Forest";
    private const int ManaValue = 2;

    private static readonly IReadOnlyList<string> Deck =
        Enumerable.Repeat(Land, 36).Concat(Enumerable.Repeat(CardName, 24)).ToList();

    [Fact]
    public async Task BlockingFactoryPrompt_ReachesTheHumanSeat()
    {
        // Human on the play; the bot plays a slow deck so the human lives to its third land.
        var seed = Enumerable.Range(1, 50).First(s => LocalGameSession.FirstPlayerSlot(s) == 0);
        await using var session = LocalGameSession.Start(
            new LocalGameOptions("Tester", "Burn", "Yawg", seed),
            new SessionTestHooks(DeckCards: Seat.Cards(Deck)));
        var probe = new SessionProbe(session);
        var answerer = new SimplePromptAnswerer();
        var landPlayedOnTurn = 0;
        var castOnTurn = 0;

        for (var i = 0; i < 500; i++)
        {
            var prompt = probe.NextPrompt().Prompt;
            var state = session.GetState()!;
            var me = state.Players.Single(p => p.Id == session.ViewerId);
            state.TurnNumber.Should().BeLessThan(12, $"{CardName} should have been cast and resolved by now");

            GameCommand command;
            if (prompt.ExpectedKinds.Contains(nameof(PassPriorityCommand)))
            {
                var land = me.Hand.Cards.FirstOrDefault(c => c.Name == Land);
                var spell = me.Hand.Cards.FirstOrDefault(c => c.Name == CardName);
                var untapped = me.Battlefield.Cards.Count(c => c.Name == Land && !c.Tapped);
                if (landPlayedOnTurn != state.TurnNumber && land != null && prompt.ExpectedKinds.Contains(nameof(PlayLandCommand)))
                {
                    command = new PlayLandCommand(land.InstanceId);
                    landPlayedOnTurn = state.TurnNumber;
                }
                else if (castOnTurn != state.TurnNumber && spell != null && untapped >= ManaValue && state.Stack.Count == 0
                         && prompt.ExpectedKinds.Contains(nameof(CastSpellCommand)))
                {
                    command = new CastSpellCommand(spell.InstanceId, [], null, null);
                    castOnTurn = state.TurnNumber;
                }
                else
                {
                    command = new PassPriorityCommand();
                }
            }
            else if (castOnTurn != 0 && prompt.ExpectedKinds.Contains(nameof(ChooseFromRevealedCommand)))
            {
                // The blocking prompt: the engine thread is parked inside the trigger's resolution.
                prompt.PlayerId.Should().Be(session.ViewerId);
                prompt.RevealView.Should().NotBeNull();
                prompt.RevealView!.EligibleInstanceIds.Should().NotBeEmpty("36 of the deck's 60 cards are lands");
                var library = me.Library.Cards.Count;

                (await session.SubmitAsync(answerer.Answer(prompt, state))).Accepted.Should().BeTrue();

                // The blocked call returned and the resolution carried on to the next prompt:
                // the four revealed cards have left the library.
                probe.NextPrompt();
                var after = session.GetState()!.Players.Single(p => p.Id == session.ViewerId);
                after.Battlefield.Cards.Should().Contain(c => c.Name == CardName);
                after.Library.Cards.Count.Should().Be(library - 4);
                after.Graveyard.Cards.Count.Should().BeGreaterThanOrEqualTo(3, "the cards not taken go to the graveyard");
                return;
            }
            else
            {
                command = answerer.Answer(prompt, state);
            }

            var result = await session.SubmitAsync(command);
            result.Accepted.Should().BeTrue(result.RejectionReason);
        }
        throw new Xunit.Sdk.XunitException($"{CardName} never reached its blocking choice.");
    }
}
