using System.Net.Sockets;
using Majik.Client.Session.Online;
using Majik.Client.Session.Scripting;

namespace Majik.Client.Session.Tests.Online;

[Collection(EngineSessionCollection.Name)]
public sealed class OnlineHostTests
{
    private static Invite Loopback(OnlineHost host, string? code = null) => new("127.0.0.1", host.Port, code ?? host.Code);

    [Fact]
    public async Task HostAndGuest_OverLoopback_PlayAWholeGame()
    {
        await using var host = OnlineHost.Listen(new HostSettings("Brett", "Burn", Port: 0, Seed: 1));
        var guest = await OnlineGuest.JoinAsync(Loopback(host), "Sam", "Prowess");
        var game = await host.GameStarted.WaitAsync(TimeSpan.FromSeconds(10));
        game.GuestName.Should().Be("Sam");
        game.GuestDeck.Should().Be("Prowess");
        guest.OpponentName.Should().Be("Brett");
        guest.HostDeck.Should().Be("Burn");

        var a = TwoSeatGame.PlaySeatAsync(game.HostSession, new SimplePromptAnswerer(AnswerPolicy.Active));
        var b = await TwoSeatGame.PlaySeatAsync(guest, new SimplePromptAnswerer(AnswerPolicy.Active));
        var alice = await a;
        alice.Problems.Concat(b.Problems).Should().BeEmpty();
        new[] { alice.Ended!.Outcome, b.Ended!.Outcome }.Should().BeEquivalentTo([GameOutcome.Won, GameOutcome.Lost]);
        await guest.DisposeAsync();
    }

    [Fact]
    public async Task WrongCode_IsRefused_AndTheFriendCanStillJoin()
    {
        await using var host = OnlineHost.Listen(new HostSettings("Brett", "Burn", Port: 0));
        var act = async () => await OnlineGuest.JoinAsync(Loopback(host, "AAAAAA"), "Stranger", "Burn");
        (await act.Should().ThrowAsync<OnlineRefusedException>()).Which.Reason.Should().Be(RefusalReason.WrongCode);
        var guest = await OnlineGuest.JoinAsync(Loopback(host), "Sam", "Prowess");
        await host.GameStarted.WaitAsync(TimeSpan.FromSeconds(10));
        await guest.DisposeAsync();
    }

    [Fact]
    public async Task SecondGuest_IsGameFull()
    {
        await using var host = OnlineHost.Listen(new HostSettings("Brett", "Burn", Port: 0));
        var guest = await OnlineGuest.JoinAsync(Loopback(host), "Sam", "Prowess");
        var act = async () => await OnlineGuest.JoinAsync(Loopback(host), "Eve", "Burn");
        (await act.Should().ThrowAsync<OnlineRefusedException>()).Which.Message.Should().Be("That game already has two players.");
        await guest.DisposeAsync();
    }

    [Fact]
    public async Task JoinAsync_ToAClosedPort_FailsWithReadableText()
    {
        int port;
        using (var probe = new TcpListener(System.Net.IPAddress.Loopback, 0)) { probe.Start(); port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port; }
        var invite = new Invite("127.0.0.1", port, "K7FQ2M");
        var act = async () => await OnlineGuest.JoinAsync(invite, "Sam", "Burn").WaitAsync(TimeSpan.FromSeconds(15));
        (await act.Should().ThrowAsync<OnlineConnectException>()).Which.Message.Should().Be(OnlineGuest.CannotReach(invite));
    }

    [Fact]
    public async Task Dispose_BeforeAnyoneJoins_FreesThePort()
    {
        var host = OnlineHost.Listen(new HostSettings("Brett", "Burn", Port: 0));
        var port = host.Port;
        await host.DisposeAsync();
        await using var again = OnlineHost.Listen(new HostSettings("Brett", "Burn", Port: port));
        again.Port.Should().Be(port);
    }

    [Fact]
    public async Task HostDispose_MidGame_GuestGetsHostQuit()
    {
        var host = OnlineHost.Listen(new HostSettings("Brett", "Burn", Port: 0));
        var guest = await OnlineGuest.JoinAsync(Loopback(host), "Sam", "Prowess");
        var game = await host.GameStarted.WaitAsync(TimeSpan.FromSeconds(10));
        await Eventually.True(() => guest.GetState() != null);
        await game.HostSession.DisposeAsync();
        (await HostForwarderTests.EndOf(guest)).FaultText.Should().Be("The host left the game.");
        await guest.DisposeAsync();
    }
}
