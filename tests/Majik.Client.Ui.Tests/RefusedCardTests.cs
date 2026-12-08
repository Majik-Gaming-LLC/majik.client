using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Decks;

namespace Majik.Client.Ui.Tests;

/// <summary>#52: a card the engine refuses is shown refused, with the engine's reason, in a match
/// and on the deck screen; a card that only can't be cast now is not.</summary>
public class RefusedCardTests
{
    private const string Dash = "Dash is not supported yet.";

    private static readonly Make.Cards Pool = new(
        new CardInfo("Ragavan, Nimble Pilferer", "{R}", "Legendary Creature — Monkey Pirate", "Dash {1}{R}", "2", "1") { Colors = "R" },
        new CardInfo("Goblin Guide", "{R}", "Creature — Goblin Scout", "Haste", "2", "2") { Colors = "R" },
        new CardInfo("Glasswing Grace // Age-Graced Chapel", "{W}", "Enchantment — Aura // Land", "", null, null) { IsDoubleFaced = true });

    private static CardView Refused(string name = "Ragavan, Nimble Pilferer", CardHighlight highlight = CardHighlight.None, string why = Dash) =>
        Make.Card(name, land: false, highlight: highlight) with { NotPlayable = why };

    [Fact]
    public void ARefusedHandCard_IsDrawnRefused_WithOrWithoutAPrompt()
    {
        var card = Refused();

        foreach (var prompt in new[] { null, Make.Priority() })
        {
            var look = CardVisuals.Default(card, BoardZone.Hand, prompt);
            look.Refused.Should().BeTrue("a refused card is never castable, whatever the prompt");
            look.Glow.Should().Be(CardGlow.None);
        }
    }

    [Fact]
    public void ACardThatOnlyCantBeCastNow_IsDimmedWhileAPromptIsUp_NeverRefused()
    {
        var card = Make.Card("Goblin Guide", land: false);

        var atPriority = CardVisuals.Default(card, BoardZone.Hand, Make.Priority());
        atPriority.Should().Be(new CardLook(CardGlow.None, Dim: true), "no mana or the wrong time: dimmed, with its colour");
        CardVisuals.Default(card, BoardZone.Hand, null).Should().Be(new CardLook(CardGlow.None, Dim: false));
        atPriority.Should().NotBe(CardVisuals.Default(Refused(), BoardZone.Hand, Make.Priority()),
            "the two states never look the same");
    }

    /// <summary>CR 712.3: the engine judges a two-faced card's front face; the prompt may still
    /// offer its back face (a land). What is offered stays usable and looks it.</summary>
    [Fact]
    public void ARefusedCardThePromptOffers_KeepsTheOfferedLook_AndStillSaysWhy()
    {
        var offered = Refused("Glasswing Grace // Age-Graced Chapel", CardHighlight.Playable, "This Aura is not supported yet.");

        CardVisuals.Default(offered, BoardZone.Hand, Make.Priority()).Should().Be(new CardLook(CardGlow.Playable, false));
        CardFace.From(offered, Pool).StateNote.Should().Be("Front face not playable: This Aura is not supported yet");

        var notOffered = offered with { Highlight = CardHighlight.None };
        CardVisuals.Default(notOffered, BoardZone.Hand, Make.Priority()).Refused.Should().BeTrue();
        RefusedCard.ModalTag(CardFace.From(notOffered, Pool)).Should().Be("Front not supported",
            "the verdict is about the front face only");
    }

    [Fact]
    public void ARefusedCardAPickPromptOffers_IsSelectable_NotGrey()
    {
        var card = Refused(highlight: CardHighlight.Selectable);

        CardVisuals.Default(card, BoardZone.Hand, null).Should().Be(new CardLook(CardGlow.Selectable, false),
            "a discard or a bottom pick may still take it");
    }

    [Theory]
    [InlineData(BoardZone.Battlefield)]
    [InlineData(BoardZone.Stack)]
    [InlineData(BoardZone.Fan)]
    [InlineData(BoardZone.ShownHand)]
    public void OnlyTheViewersHandDrawsACardRefused(BoardZone zone)
    {
        var card = Refused();

        CardVisuals.Default(card, zone, null).Refused.Should().BeFalse();
        RefusedCard.LooksRefused(card, zone).Should().BeFalse();
    }

    [Fact]
    public void ThePreviewNote_SaysWhyInTheEnginesWords_AheadOfTheOtherNotes()
    {
        var face = CardFace.From(Refused() with { Power = 3, Toughness = 2 }, Pool);

        face.NotPlayable.Should().Be(Dash);
        RefusedCard.Note(face).Should().Be("Not playable: Dash is not supported yet.");
        face.StateNote.Should().Be("Not playable: Dash is not supported yet. Now 3/2 (printed 2/1)");
        RefusedCard.ModalTag(face).Should().Be("Not supported", "the opening hand marks it too");
    }

    [Fact]
    public void APlayableCard_HasNoNoteAndNoTag()
    {
        var face = CardFace.From(Make.Card("Goblin Guide", land: false), Pool);

        face.NotPlayable.Should().BeNull();
        RefusedCard.Note(face).Should().BeNull();
        RefusedCard.ModalTag(face).Should().BeNull();
        face.StateNote.Should().BeNull();
    }

    [Fact]
    public void ADecksRefusedCards_AreCountedByCopy_AndListedWithTheirReasons()
    {
        var main = Enumerable.Repeat("Ragavan, Nimble Pilferer", 4).Concat(Enumerable.Repeat("Goblin Guide", 4))
            .Concat(Enumerable.Repeat("Mountain", 20)).Append("Utopia Sprawl").ToList();
        var side = new[] { "Consign to Memory", "Consign to Memory", "Utopia Sprawl", "Goblin Guide" };
        var why = new Dictionary<string, string>
        {
            ["Ragavan, Nimble Pilferer"] = Dash,
            ["Utopia Sprawl"] = "This Aura is not supported yet.",
            ["Consign to Memory"] = "Replicate is not supported yet.",
            ["Some Other Card"] = "Not in this deck.",
        };

        var refused = DeckRefusals.From(main, side, why);

        refused.Any.Should().BeTrue();
        refused.Copies.Should().Be(8, "four Ragavan, two Utopia Sprawl and two Consign to Memory, main deck and sideboard together");
        refused.Entries.Should().Equal(
            new RefusedEntry(4, "Ragavan, Nimble Pilferer", Dash),
            new RefusedEntry(2, "Consign to Memory", "Replicate is not supported yet."),
            new RefusedEntry(2, "Utopia Sprawl", "This Aura is not supported yet."));
        refused.Entries[0].Line.Should().Be("4  Ragavan, Nimble Pilferer");
        refused.Badge.Should().Be("8 not supported");
        refused.Line.Should().Be("8 cards are not supported yet and can't be cast or played.");
        refused.Heading.Should().Be("Not supported yet · 8 cards");
    }

    [Fact]
    public void ADeckWithOneRefusedCard_SaysOneCard_AndADeckWithNone_IsNotMarked()
    {
        var one = DeckRefusals.From(["Ragavan, Nimble Pilferer", "Mountain"], [], new Dictionary<string, string> { ["Ragavan, Nimble Pilferer"] = Dash });
        one.Line.Should().Be("1 card is not supported yet and can't be cast or played.");
        one.Heading.Should().Be("Not supported yet · 1 card");
        one.Badge.Should().Be("1 not supported");

        var none = DeckRefusals.From(["Mountain", "Goblin Guide"], [], new Dictionary<string, string> { ["Ragavan, Nimble Pilferer"] = Dash });
        none.Should().BeSameAs(DeckRefusals.None);
        none.Any.Should().BeFalse();
        none.Badge.Should().BeNull();
        none.Line.Should().BeNull();
    }
}
