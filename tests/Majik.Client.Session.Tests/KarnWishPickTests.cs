using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>#169 with the real engine (engine #4400): Karn, the Great Creator's −2 asks "you may"
/// (minimum 0) for an artifact card from outside the game or face-up in exile. The scripted player
/// takes one, the engine accepts it and the card arrives in hand.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class KarnWishPickTests(ITestOutputHelper output)
{
    [Fact]
    public async Task KarnMinusTwo_TakesASideboardCard_WhichArrivesInHand()
    {
        var deck = Enumerable.Repeat("Karn, the Great Creator", 16).Concat(Enumerable.Repeat("Wastes", 44)).ToList();
        var sideboard = Enumerable.Repeat("Ensnaring Bridge", 15).ToList();
        Guid? picked = null;
        var inHand = false;
        // Odd seeds: the first optional pick takes a card (an even seed declines it first).
        for (var seed = 1; seed <= 11 && picked is null; seed += 2)
        {
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Eldrazi Tron", "Burn", seed, MaxTurns: 20),
                new SimplePromptAnswerer(AnswerPolicy.Thorough, seed: seed),
                answeredWithState: (prompt, command, state) =>
                {
                    if (picked is { } id)
                        inHand |= state.Players.Single(p => p.Id == prompt.PlayerId).Hand.Cards.Any(c => c.InstanceId == id);
                    else if (command is ChoiceCommand { SelectedInstanceIds.Count: 1 } choice
                             && prompt.Candidates?.Any(c => c.InstanceId == choice.SelectedInstanceIds[0] && c.Zone == "Sideboard") == true)
                    {
                        picked = choice.SelectedInstanceIds[0];
                        output.WriteLine($"seed {seed}: took a card with Karn −2");
                    }
                },
                hooks: new SessionTestHooks(DeckCards: Seat.Cards(deck),
                    ConfigureFacade: f => f.PopulateSideboard(f.SeatsAsSetUp[Seat.Alice], BuiltInDecks.BuildCards(CardPool.Value, "(custom)", sideboard))));
        }

        picked.Should().NotBeNull("a deck of Karns activates the −2 within six games, and an odd seed takes at the first pick");
        inHand.Should().BeTrue("the chosen card moves from outside the game to hand");
    }
}
