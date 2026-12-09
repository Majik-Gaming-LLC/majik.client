using Majik.Client.Session.Scripting;

namespace Majik.Client.Session.Tests.Online;

/// <summary>A game with Bob played through the wire is the same game as with Bob local.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
[Trait("WholeBotGames", "Compares whole games played locally and over the wire.")]
public sealed class OnlineGameTests
{
    public static TheoryData<string, string, int> Games() => new()
    {
        { "Burn", "Prowess", 1 }, { "Burn", "Prowess", 2 },
        { "Yawg", "Burn", 1 }, { "Yawg", "Burn", 3 },
        { "Affinity", "EldraziTron", 2 }, { "Prowess", "Burn", 3 },
        { "LivingEnd", "DimirMidrange", 1 }, // #66: its cast options name card instances
    };

    [Theory]
    [MemberData(nameof(Games))]
    public async Task RemoteGame_IsTheSameGameAsLocal(string aliceDeck, string bobDeck, int seed)
    {
        SeatLog localAlice, localBob;
        await using (var host = TwoSeatGame.StartHost(aliceDeck, bobDeck, seed))
        {
            var a = TwoSeatGame.PlaySeatAsync(host.SessionFor(Seat.Alice), new SimplePromptAnswerer(AnswerPolicy.Active));
            localBob = await TwoSeatGame.PlaySeatAsync(host.SessionFor(Seat.Bob), new SimplePromptAnswerer(AnswerPolicy.Active));
            localAlice = await a;
        }

        SeatLog remoteAlice, remoteBob;
        await using (var host = TwoSeatGame.StartHost(aliceDeck, bobDeck, seed))
        {
            var (forwarder, guest, _) = TwoSeatGame.Remote(host, TimeProvider.System);
            var a = TwoSeatGame.PlaySeatAsync(host.SessionFor(Seat.Alice), new SimplePromptAnswerer(AnswerPolicy.Active));
            remoteBob = await TwoSeatGame.PlaySeatAsync(guest, new SimplePromptAnswerer(AnswerPolicy.Active));
            remoteAlice = await a;
            await guest.DisposeAsync();
            await forwarder.DisposeAsync();
        }

        localAlice.Problems.Concat(localBob.Problems).Should().BeEmpty();
        remoteAlice.Problems.Concat(remoteBob.Problems).Should().BeEmpty();
        localBob.Commands.Should().HaveCountGreaterThan(10, "a whole game was played");
        TwoSeatGame.Plays(remoteBob).Should().Equal(TwoSeatGame.Plays(localBob));
        TwoSeatGame.Plays(remoteAlice).Should().Equal(TwoSeatGame.Plays(localAlice));
        remoteBob.Events.Should().Equal(localBob.Events);
        remoteBob.Ended!.Outcome.Should().Be(localBob.Ended!.Outcome);
    }
}
