using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Decks;

namespace Majik.Client.Session.Tests;

/// <summary>#52 with the real engine: the deck check names the refused cards of a deck in plain
/// words, and in a game a refused card is shown refused from the first prompt to the last.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class RefusedCardsTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    public void TheDeckCheck_NamesWhatEachRefusedCardIsMissing_InPlainWords()
    {
        var refused = DeckSupport.Unsupported(["Ragavan, Nimble Pilferer", "Lightning Bolt", "Mountain", "Utopia Sprawl",
            "Ragavan, Nimble Pilferer", "No Such Card"]);

        refused.Should().Equal(
            new UnsupportedCard("No Such Card", "This card is not in the card data."),
            new UnsupportedCard("Ragavan, Nimble Pilferer", "Dash is not supported yet."),
            new UnsupportedCard("Utopia Sprawl", "This Aura is not supported yet."));
        DeckSupport.Unsupported(["Lightning Bolt", "Mountain"]).Should().BeEmpty();
        DeckSupport.Unsupported(["Mountain", "Ragavan, Nimble Pilferer"]).Should().ContainSingle("a second ask gives the same verdict")
            .Which.Why.Should().Be("Dash is not supported yet.");
    }

    /// <summary>A deck a player types or imports (#185) names a card as its list does: a two-faced
    /// card by its front face or by "Front // Back", a reprint by its own name. Each refused line is
    /// reported under the name the list gives it, so <see cref="DeckRefusals"/> counts every copy; a
    /// reprint of a playable card is not reported.</summary>
    [Fact]
    public void TheDeckCheck_ReportsACardUnderTheNameTheListGivesIt()
    {
        const string front = "Glasswing Grace";
        const string both = "Glasswing Grace // Age-Graced Chapel";
        string[] main = [front, front, both, "Assaultron Invader", "Plains"];

        var why = DeckSupport.Unsupported(main).ToDictionary(c => c.Name, c => c.Why, StringComparer.Ordinal);

        why.Should().Equal(new Dictionary<string, string>
        {
            [front] = "This Aura is not supported yet.",
            [both] = "This Aura is not supported yet.",
        });
        DeckRefusals.From(main, [], why).Copies.Should().Be(3, "no refused line of the list is missed");
    }

    /// <summary>Every refused card of every built-in deck has a reason a player can read: a sentence
    /// with no item number, no card name (it is shown beside the card) and no engine word. The
    /// deck screen's count is by copy, main deck and sideboard together. Every list is read, the decks
    /// a game is not dealt yet included (#205): the decks that are dealt may hold no refused card.</summary>
    [Fact]
    public void EveryBuiltInDecksRefusedCards_HaveAReasonAPlayerCanRead()
    {
        var why = DeckSupport.Unsupported(BuiltInDecks.AllNames.SelectMany(n => BuiltInDecks.GetCardNames(n).Concat(BuiltInDecks.GetSideboardNames(n))))
            .ToDictionary(c => c.Name, c => c.Why, StringComparer.Ordinal);

        why.Should().NotBeEmpty("today some built-in decks hold refused cards; when none does, drop this line");
        foreach (var (name, reason) in why)
        {
            reason.Should().NotBeNullOrWhiteSpace(name);
            reason.Should().NotContain("#", "{0}: an item number is not for a player", name);
            reason.Should().NotContain(name, "the reason is shown beside the card");
            reason.Should().NotContainAny(["engine", "template", "factory", "~"], name);
        }
        foreach (var deck in BuiltInDecks.AllNames)
        {
            var main = BuiltInDecks.GetCardNames(deck);
            var side = BuiltInDecks.GetSideboardNames(deck);
            var refused = DeckRefusals.From(main, side, why);
            refused.Copies.Should().Be(main.Concat(side).Count(why.ContainsKey), deck);
            refused.Any.Should().Be(main.Concat(side).Any(why.ContainsKey), deck);
        }
    }

    /// <summary>A real game with a hand of Ragavan (dash is never offered, so the engine refuses the
    /// card): at every prompt it is refused in the view, never lit, drawn grey and tagged, and its
    /// preview says why, while the Mountains beside it are played and never look refused.</summary>
    [Fact]
    [Trait("Category", "FullGame")]
    public async Task InAGame_ARefusedCardInHand_LooksRefusedAtEveryPrompt_AndALandBesideItDoesNot()
    {
        var deck = Enumerable.Repeat("Ragavan, Nimble Pilferer", 30).Concat(Enumerable.Repeat("Mountain", 30)).ToList();
        var seenRefused = 0;
        var seenAtPriorityWithMana = 0;
        var landsLit = 0;
        await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Burn", "Burn", 3, MaxTurns: 8),
            new SimplePromptAnswerer(AnswerPolicy.Active, seed: 3),
            answeredWithState: (dto, _, state) =>
            {
                var prompt = PromptClassifier.Classify(dto);
                var you = MatchViewBuilder.Build(state, dto.PlayerId, prompt).You;
                foreach (var card in you.Hand.Where(c => c.Name == "Ragavan, Nimble Pilferer"))
                {
                    seenRefused++;
                    card.NotPlayable.Should().Be("Dash is not supported yet.");
                    card.Highlight.Should().NotBe(CardHighlight.Playable, "the engine never offers it");
                    CardVisuals.Default(card, BoardZone.Hand, prompt).Refused.Should().BeTrue();
                    RefusedCard.ModalTag(CardFace.From(card, CardInfoService.Shared)).Should().Be(RefusedCard.TagText);
                    CardFace.From(card, CardInfoService.Shared).StateNote.Should().StartWith("Not playable: Dash is not supported yet");
                }
                if (prompt is PriorityPrompt && you.Lands.Any(l => !l.Tapped) && you.Hand.Any(c => c.IsRefused)) seenAtPriorityWithMana++;
                foreach (var land in you.Hand.Where(c => c.Name == "Mountain"))
                {
                    land.IsRefused.Should().BeFalse();
                    CardVisuals.Default(land, BoardZone.Hand, prompt).Refused.Should().BeFalse();
                    if (land.Highlight == CardHighlight.Playable) landsLit++;
                }
            },
            hooks: new SessionTestHooks(DeckCards: Seat.Cards(deck)));

        seenRefused.Should().BePositive("a deck of thirty Ragavans draws one");
        seenAtPriorityWithMana.Should().BePositive("it stayed refused with {R} available: not a question of mana or timing");
        landsLit.Should().BePositive("a Mountain beside it was offered as a land play");
    }

    /// <summary>CR 712.3 with the real engine: Glasswing Grace // Age-Graced Chapel has an Aura front
    /// (refused) and a land back. The engine's verdict is about the front face, and the client says
    /// so. Whenever a prompt lights the card it keeps the offered look; otherwise it is drawn refused,
    /// tagged for its front face. No card of today's pool has a refused front and a back face the
    /// engine offers (this one's land face is not offered either), so the offered branch is proved
    /// with hand-made snapshots in <c>RefusedCardTests</c> and <c>MatchViewBuilderTests</c>; when a
    /// game does offer one, this test checks it looks offered.</summary>
    [Fact]
    [Trait("Category", "FullGame")]
    public async Task InAGame_ATwoFacedCardWithARefusedFront_SaysItsFrontFaceIsRefused()
    {
        const string name = "Glasswing Grace // Age-Graced Chapel";
        var deck = Enumerable.Repeat(name, 40).Concat(Enumerable.Repeat("Plains", 20)).ToList();
        var offered = 0;
        var notOffered = 0;
        await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Burn", "Burn", 5, MaxTurns: 8),
            new SimplePromptAnswerer(AnswerPolicy.Passive, seed: 5),
            answeredWithState: (dto, _, state) =>
            {
                var prompt = PromptClassifier.Classify(dto);
                foreach (var card in MatchViewBuilder.Build(state, dto.PlayerId, prompt).You.Hand.Where(c => c.Name.StartsWith("Glasswing Grace", StringComparison.Ordinal)))
                {
                    card.NotPlayable.Should().Be("This Aura is not supported yet.");
                    var face = CardFace.From(card, CardInfoService.Shared);
                    face.IsDoubleFaced.Should().BeTrue();
                    face.StateNote.Should().StartWith("Front face not playable: This Aura is not supported yet");
                    var look = CardVisuals.Default(card, BoardZone.Hand, prompt);
                    if (card.Highlight == CardHighlight.Playable)
                    {
                        offered++;
                        look.Should().Be(new CardLook(CardGlow.Playable, false), "its back face can be played: it stays usable");
                    }
                    // A pick prompt (cards to put on the bottom, a discard) may offer it too: selectable, as any card.
                    else if (card.Highlight == CardHighlight.None)
                    {
                        notOffered++;
                        look.Refused.Should().BeTrue();
                        RefusedCard.ModalTag(face).Should().Be(RefusedCard.FrontTagText);
                    }
                }
            },
            hooks: new SessionTestHooks(DeckCards: Seat.Cards(deck)));

        notOffered.Should().BePositive("a deck of forty draws one, and it is not offered at every prompt");
        output.WriteLine($"prompts with the card offered: {offered}; not offered: {notOffered}");
    }
}
