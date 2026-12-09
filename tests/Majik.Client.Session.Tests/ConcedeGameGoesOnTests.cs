using Majik.Client.Session.Scripting;
using Microsoft.Extensions.Time.Testing;

namespace Majik.Client.Session.Tests;

/// <summary>#256: a concession in a game that goes on (3 or more seats, CR 800.4) is held up by
/// another player's open prompt (GameFacade.ConcedeAsync), which is that player's wait and not the
/// engine's fault. Real engine game, fake clock: no wall-clock wait.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class ConcedeGameGoesOnTests
{
    private static GameHostOptions ThreeSeatsTwoHumans() => new(
        [new SeatOptions("Ann", "Burn"), new SeatOptions("Ben", "Prowess"), new SeatOptions("Bot", "Burn", SeatController.Bot)],
        Seed: 1, FirstSeat: Seat.Alice);

    [Fact]
    public async Task ThreeSeats_OneHumanConcedesWhileTheOthersPromptIsOpen_NothingFaultsAndTheGameGoesOn()
    {
        var clock = new FakeTimeProvider();
        await using var host = GameHost.Start(ThreeSeatsTwoHumans(), new SessionTestHooks(Time: clock));
        var alice = host.SessionFor(Seat.Alice);
        var bob = host.SessionFor(Seat.Bob);
        var aliceProbe = new SessionProbe(alice);
        var bobProbe = new SessionProbe(bob);

        // Alice has a prompt open and leaves it unanswered.
        var open = aliceProbe.NextPrompt();

        var conceded = bob.ConcedeAsync();
        clock.Advance(GameHost.EngineStopTimeout * 6); // far past the bound
        await conceded.WaitAsync(TimeSpan.FromSeconds(30)); // returns without waiting for Alice

        var bobEnd = bobProbe.WaitFor<EndedMessage>();
        bobEnd.Outcome.Should().Be(GameOutcome.Lost);
        bobEnd.FaultText.Should().BeNull("Alice taking her time is not an engine fault");
        aliceProbe.Drain();
        aliceProbe.Seen.OfType<EndedMessage>().Should().BeEmpty("the game goes on for Alice and the bot");

        // She answers; the game goes on past her answer.
        var answerer = new SimplePromptAnswerer();
        var prompt = open.Prompt;
        for (var i = 0; i < 6; i++)
        {
            (await alice.SubmitAsync(answerer.Answer(prompt, alice.GetState()!))).Accepted.Should().BeTrue();
            prompt = aliceProbe.NextPrompt().Prompt; // throws if the game ended or faulted instead
        }
        aliceProbe.Seen.OfType<EndedMessage>().Should().BeEmpty();

        // Once taken up, Bob has left (CR 800.4a): Alice saw his concession and her view shows it.
        aliceProbe.Drain();
        aliceProbe.Seen.OfType<EventMessage>().Where(e => e.Event.Type == "PlayerLostEvent")
            .Should().ContainSingle()
            .Which.Event.Payload.Should().Match<System.Text.Json.JsonElement>(p =>
                p.GetProperty("playerId").GetGuid() == bob.ViewerId && p.GetProperty("reason").GetString() == "Conceded");
        alice.GetState()!.Players.Single(p => p.Id == bob.ViewerId).HasLost.Should().BeTrue();
    }
}
