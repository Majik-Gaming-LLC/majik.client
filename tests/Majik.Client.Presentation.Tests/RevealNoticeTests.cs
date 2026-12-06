using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using static Majik.Client.Presentation.Tests.Fixtures;

namespace Majik.Client.Presentation.Tests;

/// <summary>#164: a reveal or look the viewer is shown waits for an acknowledgement; it never times out.</summary>
public class RevealNoticeTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Bot = Guid.NewGuid();

    private readonly FakeSession _session = new(Me);
    private readonly MatchViewModel _vm;

    public RevealNoticeTests()
    {
        _session.State = State(Me, Player(Me, "Alice"), Player(Bot, "Bot — Burn"));
        _vm = new MatchViewModel(_session, CardInfoService.Shared);
    }

    private void Reveal(Guid owner, string name, string from = "Hand", Guid[]? viewers = null, bool hidden = false) =>
        _session.Event("CardRevealedEvent", hidden
            ? new { cardId = Guid.Empty, cardName = "(hidden)", playerId = owner, from, reason = "x", viewerIds = viewers, hidden = true }
            : new { cardId = Guid.NewGuid(), cardName = name, playerId = owner, from, reason = "x", viewerIds = viewers });

    [Fact]
    public void ARevealOfTheOpponentsCard_WaitsForAnAcknowledgement()
    {
        Reveal(Bot, "Lightning Bolt");
        _vm.Pump();

        var notice = _vm.Reveals.Current!;
        notice.Kind.Should().Be(RevealKind.Reveal);
        notice.PlayerId.Should().Be(Bot);
        notice.From.Should().Be("Hand");
        notice.Cards.Select(c => c.Name).Should().Equal("Lightning Bolt");
    }

    [Fact]
    public void ItStaysThroughLaterPumpsUntilAcknowledged()
    {
        Reveal(Bot, "Lightning Bolt");
        _vm.Pump();
        for (var i = 0; i < 100; i++) _vm.Pump();

        _vm.Reveals.Current.Should().NotBeNull();
        _vm.AcknowledgeReveal();
        _vm.Reveals.Current.Should().BeNull();
    }

    [Fact]
    public void ARevealedHand_IsOneNotice_WithEveryCard()
    {
        Reveal(Bot, "Lightning Bolt");
        Reveal(Bot, "Goblin Guide");
        Reveal(Bot, "Mountain");
        _vm.Pump();

        _vm.Reveals.Count.Should().Be(1);
        _vm.Reveals.Current!.Cards.Select(c => c.Name).Should().Equal("Lightning Bolt", "Goblin Guide", "Mountain");
    }

    [Fact]
    public void CardsOfAnotherPileOrPlayer_AreAnotherNotice_ShownOneAfterTheOther()
    {
        Reveal(Bot, "Lightning Bolt");
        Reveal(Me, "Mountain", "Library");
        _vm.Pump();

        _vm.Reveals.Count.Should().Be(2);
        _vm.Reveals.Current!.PlayerId.Should().Be(Bot);
        _vm.AcknowledgeReveal();
        _vm.Reveals.Current!.PlayerId.Should().Be(Me);
        _vm.AcknowledgeReveal();
        _vm.Reveals.Current.Should().BeNull();
    }

    [Fact]
    public void ALookAtYourLibrary_IsALookNotice()
    {
        Reveal(Me, "Island", "Library", viewers: [Me]);
        _vm.Pump();

        _vm.Reveals.Current!.Kind.Should().Be(RevealKind.Look);
        _vm.Reveals.Current.Cards.Single().Name.Should().Be("Island");
    }

    [Fact]
    public void AReveal_TheViewerCannotSee_ShowsNothing()
    {
        Reveal(Bot, "", "Library", viewers: [Bot], hidden: true);
        _vm.Pump();

        _vm.Reveals.Current.Should().BeNull();
    }

    [Fact]
    public void ALookOnlyTheOpponentMaySee_ShowsNothing_EvenWhenSentUnmasked()
    {
        Reveal(Bot, "Secret Card", "Library", viewers: [Bot]);
        _vm.Pump();

        _vm.Reveals.Current.Should().BeNull();
    }

    [Fact]
    public void Acknowledging_WithNothingShown_DoesNothing()
    {
        _vm.AcknowledgeReveal();
        _vm.Reveals.Current.Should().BeNull();
    }

    [Fact]
    public void AMoreCardInTheSameRevealLaterWhileShown_JoinsTheShownNotice_AndChangesItsVersion()
    {
        Reveal(Bot, "Lightning Bolt");
        _vm.Pump();
        var before = _vm.Reveals.Version;
        Reveal(Bot, "Goblin Guide");
        _vm.Pump();

        _vm.Reveals.Count.Should().Be(1);
        _vm.Reveals.Version.Should().NotBe(before);
        _vm.Reveals.Current!.Cards.Should().HaveCount(2);
    }
}
