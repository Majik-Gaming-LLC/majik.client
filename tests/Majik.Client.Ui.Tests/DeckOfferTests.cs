using Majik.Client.Session;
using Majik.Client.Ui.Decks;

namespace Majik.Client.Ui.Tests;

/// <summary>#205: a deck the engine marks not available is listed with its reason and is never
/// chosen, remembered, picked for the bot or dealt.</summary>
public class DeckOfferTests
{
    private static readonly DeckAvailability Burn = DeckAvailability.Whole("Burn");
    private static readonly DeckAvailability Yawg = DeckAvailability.Whole("Yawg");
    private static readonly DeckAvailability Prowess = DeckAvailability.Short("Prowess", 25, 60,
        new RefusedDeckCard("Lava Dart", 3, "Lava Dart is not proved in a game yet: line 2 not proved.", true),
        new RefusedDeckCard("Slickshot Show-Off", 4, "Slickshot Show-Off is not proved in a game yet: line 1 not proved.", true));
    private static readonly DeckAvailability Tron = DeckAvailability.Short("EldraziTron", 48);

    private static readonly IReadOnlyList<DeckAvailability> Two = [Prowess, Burn, Tron, Yawg];
    private static readonly IReadOnlyList<DeckAvailability> One = [Prowess, Burn, Tron];
    private static readonly IReadOnlyList<DeckAvailability> None = [Prowess, Tron];

    private static string Label(string deck) => deck == "Yawg" ? "Yawgmoth" : deck;

    [Fact]
    public void AnUnavailableDeck_SaysWhy_WithTheEnginesCount()
    {
        DeckOffer.Reason(Prowess).Should().Be("Not available yet: 25 of 60 cards are playable");
        DeckOffer.Reason(Tron).Should().Be("Not available yet: 48 of 60 cards are playable");
    }

    [Fact]
    public void AnAvailableDeck_HasNoReason()
    {
        DeckOffer.Reason(Burn).Should().BeEmpty();
        DeckOffer.Detail(Burn).Should().BeEmpty();
    }

    [Fact]
    public void TheDetail_NamesTheCardsTheDeckWaitsOn_MostCopiesFirst()
    {
        DeckOffer.Detail(Prowess).Should().Be(
            "Not available yet: 25 of 60 cards are playable\nWaiting on:\n4  Slickshot Show-Off\n3  Lava Dart");
        // With nothing listed it is the reason alone.
        DeckOffer.Detail(Tron).Should().Be(DeckOffer.Reason(Tron));
    }

    [Fact]
    public void TheDetail_StopsAfterAFewCards_AndCountsTheRest()
    {
        var many = DeckAvailability.Short("Storm", 0, 60,
            Enumerable.Range(1, 11).Select(i => new RefusedDeckCard($"Card {i:00}", 4, "not proved", true)).ToArray());

        var lines = DeckOffer.Detail(many, most: 8).Split('\n');

        lines.Should().HaveCount(2 + 8 + 1);
        lines[^1].Should().Be("and 3 more");
    }

    [Fact]
    public void OnlyAvailableDecks_CanBeChosen_AndEveryDeckStaysListed()
    {
        DeckOffer.Available(Two).Should().Equal("Burn", "Yawg");
        DeckOffer.CanChoose(Two, "Burn").Should().BeTrue();
        DeckOffer.CanChoose(Two, "Prowess").Should().BeFalse();
        DeckOffer.CanChoose(Two, "NoSuchDeck").Should().BeFalse();
        DeckOffer.CanChoose(Two, null).Should().BeFalse();
        DeckOffer.Count(Two).Should().Be("2 of 4 available");
        DeckOffer.Count([Burn, Yawg]).Should().BeEmpty();
    }

    [Fact]
    public void ARememberedDeckThatIsNotAvailableAnyMore_FallsBackToOneThatIs()
    {
        DeckOffer.Choice(Two, remembered: "Prowess", preferred: "Yawg").Should().Be("Yawg");
        DeckOffer.Choice(Two, remembered: "Prowess", preferred: "Prowess").Should().Be("Burn", "the first available deck");
        DeckOffer.Choice(Two, remembered: "NoSuchDeck").Should().Be("Burn");
        DeckOffer.Choice(Two, remembered: null).Should().Be("Burn");
    }

    [Fact]
    public void ARememberedDeckThatIsAvailable_IsKept()
    {
        DeckOffer.Choice(Two, remembered: "Yawg", preferred: "Burn").Should().Be("Yawg");
    }

    [Fact]
    public void WithNoDeckAvailable_NothingIsChosen()
    {
        DeckOffer.Choice(None, remembered: "Prowess", preferred: "Burn").Should().BeNull();
        DeckOffer.RandomBot(None, seed: 1).Should().BeNull();
    }

    [Fact]
    public void TheRandomOpponent_IsOnlyEverAnAvailableDeck_AndEachOneComesUp()
    {
        var picked = Enumerable.Range(1, 200).Select(seed => DeckOffer.RandomBot(Two, seed)).ToList();

        picked.Should().OnlyContain(d => d == "Burn" || d == "Yawg");
        picked.Distinct().Should().HaveCount(2);
        // The same seed picks the same deck (a seed replays the game).
        DeckOffer.RandomBot(Two, 7).Should().Be(DeckOffer.RandomBot(Two, 7));
    }

    [Fact]
    public void Start_DealsTheChosenDecks_WhenBothAreAvailable()
    {
        var plan = DeckOffer.Start(Two, "Yawg", "Burn", randomBot: false, seed: 1, Label);

        plan.Should().BeEquivalentTo(new DeckStart("Yawg", ["Burn"], null, null));
        plan.CanStart.Should().BeTrue();
    }

    [Fact]
    public void Start_NeverDealsABotDeckThatIsNotAvailable()
    {
        // A stale bot choice (the deck stopped being available) is replaced, never dealt.
        var plan = DeckOffer.Start(Two, "Yawg", "Prowess", randomBot: false, seed: 1, Label);

        plan.CanStart.Should().BeTrue();
        plan.BotDeck.Should().Be("Burn");
    }

    [Fact]
    public void Start_IsBlocked_WhenThePlayersDeckIsNotAvailable()
    {
        var plan = DeckOffer.Start(Two, "Prowess", "Burn", randomBot: false, seed: 1, Label);

        plan.CanStart.Should().BeFalse();
        plan.PlayerDeck.Should().BeNull();
        plan.BotDeck.Should().BeNull();
        plan.Blocked.Should().Be("Choose a deck that is available");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithOneDeckAvailable_BothSeatsPlayIt_AndTheScreenSaysSo(bool randomBot)
    {
        var plan = DeckOffer.Start(One, "Burn", randomBot ? null : "Burn", randomBot, seed: 3, Label);

        plan.CanStart.Should().BeTrue();
        plan.PlayerDeck.Should().Be("Burn");
        plan.BotDeck.Should().Be("Burn");
        plan.Notice.Should().Be("Only Burn is available, so the bot plays it too");
    }

    [Fact]
    public void TheNotice_UsesTheDecksNameForPeople()
    {
        DeckOffer.Notice([Yawg, Prowess], Label).Should().Be("Only Yawgmoth is available, so the bot plays it too");
        DeckOffer.Notice(Two, Label).Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithNoDeckAvailable_ThereIsNoGame_AndTheScreenSaysWhy(bool randomBot)
    {
        var plan = DeckOffer.Start(None, "Prowess", "EldraziTron", randomBot, seed: 1, Label);

        plan.CanStart.Should().BeFalse();
        plan.PlayerDeck.Should().BeNull();
        plan.BotDeck.Should().BeNull();
        plan.Blocked.Should().Be(DeckOffer.NoneAvailable);
        DeckOffer.Notice(None, Label).Should().Be(DeckOffer.NoneAvailable);
    }

    [Fact]
    public void AnEmptyList_IsNoGame_NotACrash()
    {
        DeckOffer.Start([], null, null, randomBot: true, seed: 1, Label).CanStart.Should().BeFalse();
        DeckOffer.StartOnline([], null).CanStart.Should().BeFalse();
        DeckOffer.Choice([], "Burn").Should().BeNull();
    }

    [Fact]
    public void RandomBots_TakeTheAvailableDecksInTurn_SharingOnlyWhenTheyMust()
    {
        for (var seed = 1; seed <= 50; seed++)
        {
            var decks = DeckOffer.BotDecks(Two, null, random: true, seed, bots: 3);

            decks.Should().HaveCount(3).And.OnlyContain(d => d == "Burn" || d == "Yawg");
            decks.Take(2).Should().OnlyHaveUniqueItems();
            // One bot gets the deck it always got for the seed.
            DeckOffer.BotDecks(Two, null, random: true, seed, bots: 1).Should().Equal(DeckOffer.RandomBot(Two, seed));
        }
    }

    [Fact]
    public void AChosenBotDeck_IsEveryBotsDeck_AndOneAvailableDeckSaysSo()
    {
        DeckOffer.Start(Two, "Yawg", "Burn", randomBot: false, seed: 1, Label, bots: 4).BotDecks
            .Should().Equal("Burn", "Burn", "Burn", "Burn");
        DeckOffer.Start(One, "Burn", null, randomBot: true, seed: 1, Label, bots: 2).Notice
            .Should().Be("Only Burn is available, so the bots play it too");
        DeckOffer.BotDecks(None, "Burn", random: false, seed: 1, bots: 2).Should().BeEmpty();
    }

    [Fact]
    public void Online_OnlyAnAvailableDeckContinues()
    {
        DeckOffer.StartOnline(Two, "Yawg").Should().BeEquivalentTo(new DeckStart("Yawg", [], null, null));
        DeckOffer.StartOnline(Two, "Prowess").CanStart.Should().BeFalse();
        DeckOffer.StartOnline(None, null).Blocked.Should().Be(DeckOffer.NoneAvailable);
        // One deck is enough online: the other player brings their own.
        DeckOffer.StartOnline(One, "Burn").CanStart.Should().BeTrue();
    }
}
