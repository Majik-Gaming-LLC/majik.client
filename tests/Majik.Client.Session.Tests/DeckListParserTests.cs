namespace Majik.Client.Session.Tests;

/// <summary>
/// The deck list text formats the import reads (#185): MTGO <c>.txt</c>, the Moxfield and Archidekt
/// text exports, and the Arena-style export all three sites also offer. The lists below are written
/// in each source's export layout. Parsing only: no card is looked up or judged here.
/// </summary>
public class DeckListParserTests
{
    private static (int, string)[] Lines(IEnumerable<DeckListLine> lines) => lines.Select(l => (l.Count, l.Name)).ToArray();

    [Fact]
    public void Mtgo_ABlankLineSeparatesTheSideboard()
    {
        var list = DeckListParser.Parse("4 Lightning Bolt\r\n20 Mountain\r\n\r\n3 Smash to Smithereens\r\n2 Pyroblast\r\n");

        Lines(list.Main).Should().Equal((4, "Lightning Bolt"), (20, "Mountain"));
        Lines(list.Sideboard).Should().Equal((3, "Smash to Smithereens"), (2, "Pyroblast"));
        list.Unreadable.Should().BeEmpty();
        list.Notes.Should().BeEmpty();
    }

    [Fact]
    public void Mtgo_ASideboardLineSeparatesTheSideboard()
    {
        var list = DeckListParser.Parse("4 Lightning Bolt\nSideboard\n2 Pyroblast");

        Lines(list.Main).Should().Equal((4, "Lightning Bolt"));
        Lines(list.Sideboard).Should().Equal((2, "Pyroblast"));
    }

    [Fact]
    public void Moxfield_SetCodesCollectorNumbersAndFoilMarkersAreIgnored()
    {
        var list = DeckListParser.Parse("""
            4 Lightning Bolt (2X2) 117
            1 Goblin Guide (ZEN) 126 *F*
            2 Eidolon of the Great Revel (PLST) BNG-94 *E*
            1 Mountain (UNF) 238★ *F*

            SIDEBOARD:
            1 Pyroblast (ICE) 213
            """);

        Lines(list.Main).Should().Equal((4, "Lightning Bolt"), (1, "Goblin Guide"), (2, "Eidolon of the Great Revel"), (1, "Mountain"));
        Lines(list.Sideboard).Should().Equal((1, "Pyroblast"));
        list.Unreadable.Should().BeEmpty();
    }

    [Fact]
    public void Archidekt_CountsWithAnX_CategoriesAndLabels_SideboardAndMaybeboardByCategory()
    {
        var list = DeckListParser.Parse("""
            4x Lightning Bolt (2x2) 117 [Burn] ^Have,#37d67a^
            1x Goblin Guide (zen) 126 *F* [Creatures{top}]
            2x Pyroblast (ice) 213 [Sideboard]
            3x Searing Blood (bng) 111 [Removal,Maybeboard{noDeck}{noPrice}]
            """);

        Lines(list.Main).Should().Equal((4, "Lightning Bolt"), (1, "Goblin Guide"));
        Lines(list.Sideboard).Should().Equal((2, "Pyroblast"));
        list.Notes.Should().ContainSingle().Which.Should().Contain("Maybeboard").And.Contain("3");
        list.Unreadable.Should().BeEmpty();
    }

    [Fact]
    public void Archidekt_ItsSideboardCategoryFlaggedNoDeck_IsTheSideboard_AnotherNoDeckCategoryIsLeftOut()
    {
        var list = DeckListParser.Parse("""
            4x Lightning Bolt (2x2) 117 [Burn]
            2x Pyroblast (ice) 213 [Sideboard{noDeck}{noPrice}]
            1x Smash to Smithereens (ala) 117 [Hate,Sideboard{noDeck}{noPrice}]
            3x Searing Blood (bng) 111 [Ideas{noDeck}]
            """);

        Lines(list.Main).Should().Equal((4, "Lightning Bolt"));
        Lines(list.Sideboard).Should().Equal((2, "Pyroblast"), (1, "Smash to Smithereens"));
        list.Notes.Should().ContainSingle().Which.Should().Contain("Maybeboard").And.Contain("3");
    }

    [Fact]
    public void Arena_TheAboutBlockNamesTheDeck_AndSectionsAreRead()
    {
        var list = DeckListParser.Parse("""
            About
            Name Mono-Red Burn

            Companion
            1 Lurrus of the Dream-Den (IKO) 226

            Deck
            4 Lightning Bolt (2X2) 117

            Sideboard
            2 Pyroblast (ICE) 213
            1 Lurrus of the Dream-Den (IKO) 226

            Maybeboard
            1 Skullcrack (M21) 164
            """);

        list.Name.Should().Be("Mono-Red Burn");
        Lines(list.Main).Should().Equal((4, "Lightning Bolt"));
        Lines(list.Sideboard).Should().Equal((2, "Pyroblast"), (1, "Lurrus of the Dream-Den"));
        list.Notes.Should().ContainSingle(n => n.Contains("Maybeboard"));
        list.HasCommander.Should().BeFalse();
    }

    [Fact]
    public void ACompanionListedOnlyInItsSection_IsPartOfTheSideboard()
    {
        var list = DeckListParser.Parse("Companion\n1 Lurrus of the Dream-Den\n\nDeck\n4 Lightning Bolt");

        Lines(list.Sideboard).Should().Equal((1, "Lurrus of the Dream-Den"));
        list.Notes.Should().ContainSingle(n => n.Contains("Lurrus of the Dream-Den") && n.Contains("sideboard"));
    }

    [Theory]
    [InlineData("Commander\n1 Krenko, Mob Boss\n\nDeck\n99 Mountain")]
    [InlineData("99x Mountain\n1x Krenko, Mob Boss [Commander{top}]")]
    public void ACommanderSection_IsReported(string text)
    {
        var list = DeckListParser.Parse(text);

        list.HasCommander.Should().BeTrue();
        list.Commanders.Should().Equal("Krenko, Mob Boss");
        list.Main.Sum(l => l.Count).Should().Be(100, "the commander is one of the deck's cards");
    }

    [Theory]
    // Moxfield and Arena head the section; Archidekt may group the cards under it with no blank line.
    [InlineData("Commander\n1 Krenko, Mob Boss (2X2) 117 *F*\n\nDeck\n99 Mountain")]
    [InlineData("Commander (1)\n1 Krenko, Mob Boss\nLands (99)\n99 Mountain")]
    [InlineData("Commander\n\n1 Krenko, Mob Boss\n\n99 Mountain")]
    public void TheCommanderSection_EndsWhereTheDeckGoesOn(string text) =>
        DeckListParser.Parse(text).Commanders.Should().Equal("Krenko, Mob Boss");

    [Fact]
    public void SeveralBlankLines_GroupCardsAndAreNotASideboard()
    {
        var list = DeckListParser.Parse("4 Goblin Guide\n\n4 Lightning Bolt\n\n20 Mountain");

        Lines(list.Main).Should().Equal((4, "Goblin Guide"), (4, "Lightning Bolt"), (20, "Mountain"));
        list.Sideboard.Should().BeEmpty();
        list.Notes.Should().ContainSingle(n => n.Contains("Sideboard"));
    }

    [Fact]
    public void ASecondBlockTooLargeForASideboard_IsPartOfTheDeck()
    {
        var list = DeckListParser.Parse("40 Mountain\n\n20 Lightning Bolt");

        list.Main.Sum(l => l.Count).Should().Be(60);
        list.Sideboard.Should().BeEmpty();
        list.Notes.Should().ContainSingle();
    }

    [Fact]
    public void GroupHeadingsCommentsAndSbPrefixesAreRead()
    {
        var list = DeckListParser.Parse("""
            // Burn
            # from my notes
            Creatures (4)
            4 Goblin Guide
            Instants and Sorceries
            4 Lightning Bolt
            LANDS:
            20 Mountain
            SB: 2 Pyroblast
            //Sideboard
            1 Smash to Smithereens
            """);

        Lines(list.Main).Should().Equal((4, "Goblin Guide"), (4, "Lightning Bolt"), (20, "Mountain"));
        Lines(list.Sideboard).Should().Equal((2, "Pyroblast"), (1, "Smash to Smithereens"));
        list.Unreadable.Should().BeEmpty();
    }

    [Fact]
    public void ALineThatIsNotUnderstood_IsListedNotDropped()
    {
        var list = DeckListParser.Parse("4 Lightning Bolt\nGoblin Guide x4\nhttps://example.test/deck\n0 Mountain\n9999999999 Mountain");

        Lines(list.Main).Should().Equal((4, "Lightning Bolt"));
        list.Unreadable.Should().Equal("Goblin Guide x4", "https://example.test/deck", "0 Mountain", "9999999999 Mountain");
    }

    [Fact]
    public void TypographicApostrophesTabsAndAByteOrderMarkAreRead()
    {
        var list = DeckListParser.Parse("﻿4\tMishra’s Bauble\n 2x  Urza’s Saga ");

        Lines(list.Main).Should().Equal((4, "Mishra's Bauble"), (2, "Urza's Saga"));
    }

    [Fact]
    public void AHugePaste_IsRefusedAsAWhole_WithoutReadingIt()
    {
        var list = DeckListParser.Parse(new string('x', DeckListParser.MaxLength + 1));

        list.Main.Should().BeEmpty();
        list.Unreadable.Should().ContainSingle(l => l.Contains("too long"));
    }

    [Fact]
    public void MoreCardsThanAnyDeckHolds_AreNotExpanded()
    {
        var list = DeckListParser.Parse(string.Join('\n', Enumerable.Repeat("250 Mountain", 20)));

        list.Main.Concat(list.Sideboard).Sum(l => l.Count).Should().BeLessThanOrEqualTo(DeckListParser.MaxCards);
        list.Unreadable.Should().NotBeEmpty();
    }
}
