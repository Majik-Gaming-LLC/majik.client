using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Decks;
using Majik.Client.Session;

namespace Majik.Client.Presentation.Tests;

/// <summary>The hand-written deck table stays true to the deck lists it describes.</summary>
public class DeckProfilesTests
{
    [Fact]
    public void EveryBuiltInDeck_HasExactlyOneProfile()
    {
        DeckProfiles.All.Select(p => p.Deck).Should().BeEquivalentTo(BuiltInDecks.AllNames.Concat(BuiltInDecks.AllCommanderNames));
        DeckProfiles.All.Select(p => p.Deck).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void KeyCards_AreThreeDistinctCardsFromTheDecksOwnList_AndInThePool()
    {
        foreach (var p in DeckProfiles.All)
        {
            var list = BuiltInDecks.GetCardNames(p.Deck);
            p.KeyCards.Should().HaveCount(3, p.Deck).And.OnlyHaveUniqueItems(p.Deck);
            foreach (var card in p.KeyCards)
            {
                list.Should().Contain(card, $"{p.Deck}'s key card {card} must be in its main list");
                CardInfoService.Shared.Get(card).Should().NotBeNull($"{card} must be in the embedded pool");
            }
        }
    }

    [Fact]
    public void Descriptions_AreOneShortSentence()
    {
        foreach (var p in DeckProfiles.All)
        {
            p.Description.Should().EndWith(".", p.Deck);
            p.Description.Length.Should().BeInRange(30, 95, $"{p.Deck}'s line must fit two lines of a deck tile");
        }
    }

    [Fact]
    public void EveryFilterChip_HasDecks() =>
        Enum.GetValues<DeckArchetype>().Should().OnlyContain(a => DeckProfiles.All.Any(p => p.Archetype == a));

    [Fact]
    public void UnknownDeck_HasNoProfile() => DeckProfiles.For("NoSuchDeck").Should().BeNull();
}
