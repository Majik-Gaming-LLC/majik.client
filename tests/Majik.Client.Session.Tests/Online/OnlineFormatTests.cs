using Majik.Client.Session.Online;

namespace Majik.Client.Session.Tests.Online;

/// <summary>#183: the host's game has a format; it tells the guest, checks the guest's deck
/// against it and refuses with the engine's reason.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class OnlineFormatTests
{
    private static MatchFormat Legacy => MatchFormat.Find("legacy")!;

    private static Invite Loopback(OnlineHost host) => new(host.TcpAddress().ToString(), host.TcpPort(), host.Code);

    private static Refused? Check(string deck, MatchFormat format, string code = "K7FQ2M") => Handshake.Check(
        new Hello(WireConstants.ProtocolVersion, BuildIdentity.BuildId, BuildIdentity.CardPool, code, "Sam", deck),
        "K7FQ2M", full: false, BuildIdentity.BuildId, BuildIdentity.CardPool, BuiltInDecks.AllNames, format);

    [Fact]
    public void TheWireChanged_SoTheProtocolVersionDid() => WireConstants.ProtocolVersion.Should().Be(2);

    [Fact]
    public void AGuestDeckIllegalInTheHostsFormat_IsRefusedWithTheReasons()
    {
        var refused = Check("Prowess", Legacy)!;
        refused.Reason.Should().Be(RefusalReason.IllegalDeck);
        refused.Text.Should().Be("The host's game is Legacy, and your Prowess deck can't be played in it:\nExpressive Iteration: banned in Legacy");
        Check("Prowess", MatchFormat.Modern).Should().BeNull();
        Check("Burn", Legacy).Should().BeNull();
    }

    [Fact]
    public void TheCode_IsStillCheckedFirst() =>
        Check("Prowess", Legacy, code: "AAAAAA")!.Reason.Should().Be(RefusalReason.WrongCode);

    [Fact]
    public async Task TheGuestIsToldTheHostsFormat()
    {
        await using var host = TestHost.Listen(new HostSettings("Brett", "Burn", Seed: 1) { Format = Legacy });
        var guest = await TestHost.Join(Loopback(host), "Sam", "Yawg");
        guest.Format.Should().Be(Legacy);
        var game = await host.GameStarted.WaitAsync(TimeSpan.FromSeconds(10));
        game.Format.Should().Be(Legacy);
        await guest.DisposeAsync();
    }

    [Fact]
    public async Task OverTheWire_TheGuestWithAnIllegalDeckReadsWhy_AndTheHostKeepsWaiting()
    {
        // Prowess is not dealt today (engine #4886), so the test lets the host take any list.
        await using var host = TestHost.Listen(new HostSettings("Brett", "Burn", Seed: 1) { Format = Legacy, Decks = BuiltInDecks.AllNames });

        var join = () => TestHost.Join(Loopback(host), "Sam", "Prowess");

        var refused = (await join.Should().ThrowAsync<OnlineRefusedException>()).Which;
        refused.Reason.Should().Be(RefusalReason.IllegalDeck);
        refused.Message.Should().Contain("Expressive Iteration: banned in Legacy");
        host.GameStarted.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public void AHostWhoseOwnDeckIsIllegal_DoesNotHost()
    {
        var host = () => TestHost.Listen(new HostSettings("Brett", "Burn") { Format = MatchFormat.Find("standard")! });
        host.Should().Throw<IllegalDeckException>().WithMessage("The Burn deck can't be played in Standard:*");
    }
}
