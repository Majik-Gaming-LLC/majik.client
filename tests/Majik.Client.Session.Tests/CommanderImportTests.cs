namespace Majik.Client.Session.Tests;

/// <summary>
/// A Commander list (#186): the commander section of the common exports is marked, a list with no
/// section is asked about, and every verdict is the engine's deck check over the real card pool.
/// Only <see cref="ALegalList_IsADeck_WithItsCommander"/> needs cards to be playable (Isamaru, a
/// creature with no rules text, and basic lands).
/// </summary>
public class CommanderImportTests
{
    private const string Isamaru = "Isamaru, Hound of Konda";
    private const string Rograkh = "Rograkh, Son of Rohgahh";
    private const string Prava = "Prava of the Steel Legion";
    private const string Krenko = "Krenko, Mob Boss";

    private static DeckImportResult Check(string text) => DeckImport.Check(text, MatchFormat.Commander);

    private static IEnumerable<string> Marked(DeckImportResult r) => r.Commanders.Select(c => c.Name);

    [Fact]
    public void ALegalList_IsADeck_WithItsCommander()
    {
        var result = DeckImport.Check($"Commander\n1 {Isamaru}\n\nDeck\n99 Plains");

        result.Format.Should().Be(MatchFormat.Commander, "a list with a commander is a Commander deck, whatever was chosen");
        result.Notes.Should().Contain(n => n.Contains("Commander deck"));
        result.Problems.Should().BeEmpty();
        result.Refused.Should().BeEmpty();
        result.Commanders.Should().Equal(new CommanderCard(Isamaru, "W"));
        result.CommanderColours.Should().Be("W");
        result.Deck!.Commanders.Should().Equal(Isamaru);
        result.Deck.Main.Should().HaveCount(100);
    }

    [Theory]
    [InlineData($"Commander\n1 {Rograkh} (CMR) 197 *F*\n\nDeck\n99 Mountain (MH3) 308")]  // Moxfield
    [InlineData($"99x Mountain (mh3) 308 [Land]\n1x {Rograkh} (cmr) 197 [Commander{{top}}]")] // Archidekt
    [InlineData($"99 Mountain\n\n1 {Rograkh}")]                                           // MTGO: in the sideboard
    [InlineData($"99 Mountain\nSideboard\n1 {Rograkh}")]
    public void EveryExportsCommander_IsMarked(string text)
    {
        var result = Check(text);

        Marked(result).Should().Equal(Rograkh);
        result.MainCount.Should().Be(100);
        result.Sideboard.Should().BeEmpty();
        result.Problems.Should().BeEmpty();
    }

    [Fact]
    public void AListWithNoSection_NamesNoCommander_AndOffersItsLegendaryCards()
    {
        var result = Check($"1 {Rograkh}\n1 {Prava}\n98 Mountain");

        result.Commanders.Should().BeEmpty();
        result.Candidates.Select(c => c.Name).Should().Equal(Prava, Rograkh);
        result.Problems.Should().ContainSingle().Which.Should().StartWith("no commander is named");
        result.Deck.Should().BeNull();
        result.CanKeep.Should().BeTrue("the commander can still be marked");
    }

    [Fact]
    public void MarkingTheCommander_ChecksTheDeckAgain()
    {
        var asked = Check($"1 {Rograkh}\n1 {Prava}\n98 Mountain");

        var one = DeckImport.Check(asked.Text, asked.Format, [Rograkh]);
        one.Problems.Should().ContainSingle().Which.Should().StartWith($"{Prava}: colour identity {{W}} is outside");

        var pair = DeckImport.Check(asked.Text, asked.Format, [Rograkh, Prava]);
        pair.Problems.Should().BeEmpty("partners may be commanders together and share their colours");
        Marked(pair).Should().Equal(Rograkh, Prava);
        pair.CommanderColours.Should().Be("WR");
        pair.Candidates.Take(2).Select(c => c.Name).Should().Equal(Rograkh, Prava);

        DeckImport.Check(asked.Text, asked.Format, []).Commanders.Should().BeEmpty("an unmarked deck stays unmarked");
    }

    [Fact]
    public void AMarkFromAnotherList_GivesWayToTheListsOwn() =>
        Marked(DeckImport.Check($"Commander\n1 {Rograkh}\n\nDeck\n99 Mountain", MatchFormat.Commander, [Krenko]))
            .Should().Equal(Rograkh);

    // The player swaps commanders in a deck builder and pastes the export again: the old commander
    // is still in the 99, and the old mark must not win over what the new text says.
    [Theory]
    [InlineData($"Commander\n1 {Rograkh}\n\nDeck\n98 Mountain\n1 {Krenko}", $"Commander\n1 {Krenko}\n\nDeck\n98 Mountain\n1 {Rograkh}")]
    [InlineData($"98 Mountain\n1 {Krenko}\n\n1 {Rograkh}", $"98 Mountain\n1 {Rograkh}\n\n1 {Krenko}")]
    public void AMark_DoesNotOutliveTheListsOwnCommander(string markedOn, string pasted) =>
        DeckImport.MarksStand(markedOn, pasted).Should().BeFalse();

    [Fact]
    public void AMark_StandsThroughAnEditOfTheOtherCards() =>
        DeckImport.MarksStand($"1 {Rograkh}\n99 Mountain", $"1 {Rograkh}\n98 Mountain\n1 Shock").Should().BeTrue();

    [Fact]
    public void ASectionWithMoreCardsThanAPair_MarksNone_AndSaysSo()
    {
        var result = Check($"Commander\n1 {Rograkh}\n1 {Prava}\n98 Mountain");

        result.Commanders.Should().BeEmpty("a list with no end to its commander section is asked about");
        result.Candidates.Select(c => c.Name).Should().Equal(Prava, Rograkh);
        result.Notes.Should().ContainSingle(n => n.StartsWith("The commander section holds 3 cards", StringComparison.Ordinal));
    }

    [Fact]
    public void TheSideboardNote_GoesWhenAnotherCardIsMarked()
    {
        var text = $"98 Mountain\n1 {Prava}\n\n1 {Rograkh}";

        Check(text).Notes.Should().Contain(n => n.Contains("read from the sideboard"));
        DeckImport.Check(text, MatchFormat.Commander, [Prava]).Notes.Should().NotContain(n => n.Contains("read from the sideboard"));
    }

    [Fact]
    public void AMarkedSideboardCard_JoinsTheDeck()
    {
        var result = DeckImport.Check($"99 Mountain\n\nSideboard\n1 {Rograkh}\n1 Lightning Bolt\n1 Shock", MatchFormat.Commander, [Rograkh]);

        result.MainCount.Should().Be(100);
        result.SideboardCount.Should().Be(2);
        result.Problems.Should().ContainSingle().Which.Should().Contain("outside the deck");
    }

    [Theory]
    [InlineData($"Commander\n1 {Rograkh}\n\nDeck\n98 Mountain", "deck has 99 cards")]
    [InlineData($"Commander\n1 {Rograkh}\n\nDeck\n97 Mountain\n2 Lightning Bolt", "Lightning Bolt: 2 copies")]
    [InlineData($"Commander\n1 {Rograkh}\n\nDeck\n98 Mountain\n1 Lightning Helix", "Lightning Helix: colour identity {W}{R} is outside")]
    [InlineData($"Commander\n1 {Rograkh}\n\nDeck\n98 Mountain\n1 Mana Crypt", "Mana Crypt: banned in Commander")]
    [InlineData($"Commander\n1 {Rograkh}\n\nDeck\n99 Mountain\n\nSideboard\n2 Shock", "cards are outside the deck")]
    [InlineData("Commander\n1 Lightning Bolt\n\nDeck\n99 Mountain", "Lightning Bolt: cannot be a commander")]
    [InlineData($"Commander\n1 {Rograkh}\n1 {Krenko}\n\nDeck\n98 Mountain", "cannot both be commanders")]
    public void EachProblem_IsTheEnginesAndNamesItsCard(string text, string problem)
    {
        var result = Check(text);

        result.Problems.Should().Contain(p => p.Contains(problem));
        result.Deck.Should().BeNull();
        result.CanKeep.Should().BeTrue();
    }

    [Fact]
    public void ACardTheEngineCannotPlay_IsListed_AndMakesNoDeck()
    {
        var refused = BuiltInDecks.Availabilities().SelectMany(d => d.Refused).First().Name;

        var result = Check($"Commander\n1 {Rograkh}\n\nDeck\n98 Mountain\n1 {refused}");

        result.Refused.Should().Contain(r => r.Name == refused);
        result.Deck.Should().BeNull("a refused card must never enter a game");
    }

    [Fact]
    public void AnUnreadableLine_KeepsTheListFromBeingHeld() =>
        Check($"Commander\n1 {Rograkh}\n\nDeck\n99 Mountain\nand some more").CanKeep.Should().BeFalse();

    [Fact]
    public void AListOfAnotherFormat_HasNoCommander()
    {
        var result = DeckImport.Check($"59 Mountain\n1 {Rograkh}");

        result.Format.Should().Be(MatchFormat.Modern);
        result.Commanders.Should().BeEmpty();
        result.Candidates.Should().BeEmpty();
    }
}
