using Majik.Core.Api;
using Majik.Core.CardData;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Importing a deck list (#185): names resolve against the embedded pool, the engine's deck check
/// and refusals decide what may be played, and only a list nothing refuses becomes a deck a game
/// can be dealt. No test names which cards are proved: that changes with the engine.
/// </summary>
public class DeckImportTests
{
    /// <summary>The first deck the engine offers, as pasted MTGO text (main deck only).</summary>
    internal static string PlayableText() => string.Join('\n',
        BuiltInDecks.GetCardNames(BuiltInDecks.Names[0]).GroupBy(n => n).Select(g => $"{g.Count()} {g.Key}"));

    /// <summary>A card of the pool the engine refuses today (any: which ones changes).</summary>
    private static RefusedDeckCard ARefusedCard() => BuiltInDecks.Availabilities().SelectMany(d => d.Refused).First();

    [Fact]
    public void AListTheEngineAccepts_BecomesADeck()
    {
        var result = DeckImport.Check(PlayableText());

        result.Unreadable.Should().BeEmpty();
        result.Unknown.Should().BeEmpty();
        result.Problems.Should().BeEmpty();
        result.Refused.Should().BeEmpty();
        result.Deck.Should().NotBeNull();
        result.Deck!.Main.Should().HaveCount(result.MainCount).And.HaveCountGreaterThanOrEqualTo(60);
        result.Deck.Sideboard.Should().BeEmpty();
    }

    [Fact]
    public void ARefusedCard_BlocksTheDeck_AndIsNamedWithTheEnginesWords()
    {
        var refused = ARefusedCard();

        var result = DeckImport.Check($"{PlayableText()}\n\n2 {refused.Name}");

        result.Deck.Should().BeNull("a refused card must never enter a game, from the sideboard either");
        var entry = result.Refused.Should().ContainSingle().Subject;
        entry.Copies.Should().Be(2);
        entry.Why.Should().Be(CardPlayability.RefusedIn([entry.Name], EmbeddedCardRepository.Shared).Single().Summary);
    }

    [Fact]
    public void AnUnknownName_IsListed_AndBlocksTheDeck()
    {
        var result = DeckImport.Check($"{PlayableText()}\n\n2 Definitely Not A Card");

        result.Unknown.Should().ContainSingle().Which.Should().Be(new DeckListLine(2, "Definitely Not A Card"));
        result.Refused.Should().BeEmpty("an unknown name is listed once, as unknown");
        result.Deck.Should().BeNull();
    }

    [Fact]
    public void TheEnginesDeckRules_AreReportedInItsWords()
    {
        var result = DeckImport.Check("4 Mountain");

        result.Problems.Should().Contain(p => p.Contains("60"));
        result.Deck.Should().BeNull();
    }

    [Fact]
    public void ABannedCard_IsReportedByTheEnginesFormatCheck()
    {
        var result = DeckImport.Check($"{PlayableText()}\n\nSideboard\n1 Ancestral Recall");

        result.Problems.Should().Contain(p => p.Contains("Ancestral Recall") && p.Contains("Modern"));
        result.Deck.Should().BeNull();
    }

    [Fact]
    public void ACommanderList_CannotBePlayedYet()
    {
        var result = DeckImport.Check($"Commander\n1 Krenko, Mob Boss\n\nDeck\n{PlayableText()}");

        result.Problems.Should().Contain(p => p.Contains("Commander"));
        result.Deck.Should().BeNull();
    }

    [Theory]
    [InlineData("lightning bolt", "Lightning Bolt")]
    [InlineData("Wear // Tear", "Wear // Tear")]
    [InlineData("Wear/Tear", "Wear // Tear")]
    [InlineData("Wear / Tear", "Wear // Tear")]
    [InlineData("Wear", "Wear // Tear")]
    [InlineData("Tear", "Wear // Tear")]
    [InlineData("Bonecrusher Giant", "Bonecrusher Giant // Stomp")]
    [InlineData("Stomp", "Bonecrusher Giant // Stomp")]
    [InlineData("sink into stupor", "Sink into Stupor // Soporific Springs")]
    [InlineData("Soporific Springs", "Sink into Stupor // Soporific Springs")]
    [InlineData("Delver of Secrets", "Delver of Secrets // Insectile Aberration")]
    [InlineData("Insectile Aberration", "Delver of Secrets // Insectile Aberration")]
    [InlineData("Lim-Dul's Vault", "Lim-Dûl's Vault")]
    public void ACardWrittenAnyUsualWay_ResolvesToThePoolsName(string written, string poolName)
    {
        var result = DeckImport.Check($"1 {written}");

        result.Unknown.Should().BeEmpty();
        result.Main.Should().ContainSingle().Which.Name.Should().Be(poolName);
    }

    [Fact]
    public void TheSameCardOnTwoLines_IsOneEntry()
    {
        var result = DeckImport.Check("2 Wear\n2 Wear // Tear");

        result.Main.Should().ContainSingle().Which.Should().Be(new DeckListLine(4, "Wear // Tear"));
        result.Problems.Should().NotContain(p => p.Contains("duplicate"));
    }

    [Fact]
    public void ACheckedDeck_CannotBeChangedAfterwards()
    {
        var deck = DeckImport.Check(PlayableText()).Deck!;

        var add = () => ((IList<string>)deck.Main).Add("Mountain");

        add.Should().Throw<NotSupportedException>("a card nothing checked must not get into the deck");
    }

    [Fact]
    public void TheDeckTakesTheListsName()
    {
        DeckImport.Check($"About\nName My Burn\n\nDeck\n{PlayableText()}").Deck!.Name.Should().Be("My Burn");
        DeckImport.Check(PlayableText()).Deck!.Name.Should().Be("Imported deck");
    }
}
