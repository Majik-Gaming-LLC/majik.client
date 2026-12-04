using Majik.Client.Session.Online;
using Majik.Client.Session.Scripting;
using Majik.Client.Session.Tests.Online;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Multiplayer is a property of the architecture, not of one mode: a person may sit in either
/// seat, and the other seat may be the bot or a person over the wire. Bot games always put the
/// person first (Alice) and the bot second, so the engine's person-in-the-second-seat path
/// (RemoteAgent on Bob) and the wire are exercised only here, for every built-in deck:
/// <list type="bullet">
/// <item>the person plays each deck from the second seat against the bot;</item>
/// <item>each deck is the online guest against a person hosting with the next deck, through
/// <see cref="HostForwarder"/> and <see cref="RemoteGameSession"/> (the real protocol).</item>
/// </list>
/// Every game must end (not fault), every answer must be accepted, and over the wire both ends
/// must agree on the result.
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class SeatAgnosticGameTests(ITestOutputHelper output)
{
    public static IEnumerable<object[]> Decks() =>
        BuiltInDecks.Names.Select((d, i) => new object[] { d, BuiltInDecks.Names[(i + 1) % BuiltInDecks.Names.Count] });

    [Theory]
    [MemberData(nameof(Decks))]
    public async Task APersonInTheSecondSeat_PlaysEveryDeck(string deck, string botDeck)
    {
        await using var host = GameHost.Start(new GameHostOptions(
            new SeatOptions("Bot", botDeck, SeatController.Bot), new SeatOptions("Person", deck), Seed: 1, MaxTurns: 60));
        var log = await TwoSeatGame.PlaySeatAsync(host.SessionFor(Seat.Bob), new SimplePromptAnswerer(AnswerPolicy.Active));
        output.WriteLine($"{deck} (second seat) v bot {botDeck}: {log.Ended?.Outcome} after {log.Commands.Count} answers");
        log.Problems.Should().BeEmpty();
        log.Ended.Should().NotBeNull();
        log.Ended!.Outcome.Should().NotBe(GameOutcome.Faulted, log.Ended.FaultText);
    }

    [Theory]
    [MemberData(nameof(Decks))]
    public async Task EveryDeck_PlaysOnlineAsTheGuest(string guestDeck, string hostDeck)
    {
        await using var host = TwoSeatGame.StartHost(hostDeck, guestDeck, seed: 1, maxTurns: 60);
        var (forwarder, guest, _) = TwoSeatGame.Remote(host, TimeProvider.System);
        await using var f = forwarder;
        await using var g = guest;
        var hostSide = TwoSeatGame.PlaySeatAsync(host.SessionFor(Seat.Alice), new SimplePromptAnswerer(AnswerPolicy.Active));
        var guestSide = TwoSeatGame.PlaySeatAsync(guest, new SimplePromptAnswerer(AnswerPolicy.Active));
        var (h, gl) = (await hostSide, await guestSide);
        output.WriteLine($"host {hostDeck}: {h.Ended?.Outcome}; guest {guestDeck}: {gl.Ended?.Outcome}; {gl.Commands.Count} guest answers");
        h.Problems.Should().BeEmpty("the host's seat");
        gl.Problems.Should().BeEmpty("the guest's seat");
        h.Ended!.Outcome.Should().NotBe(GameOutcome.Faulted, h.Ended.FaultText);
        gl.Ended!.Outcome.Should().Be(h.Ended.Outcome switch
        {
            GameOutcome.Won => GameOutcome.Lost,
            GameOutcome.Lost => GameOutcome.Won,
            var same => same,
        }, "both ends agree on the result");
    }
}
