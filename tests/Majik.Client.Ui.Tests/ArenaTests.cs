using Majik.Client.Ui.Board;

namespace Majik.Client.Ui.Tests;

/// <summary>The arena's territories take each deck's colours (display only, from card data).</summary>
public class ArenaTests
{
    private static (string? Identity, bool IsLand) Spell(string identity) => (identity, false);
    private static (string? Identity, bool IsLand) Land(string identity) => (identity, true);

    [Fact]
    public void MonoDeck_IsItsColour_LandsDoNotCount()
    {
        var burn = Enumerable.Repeat(Spell("R"), 30).Append(Land("RW")).Append(Land("RW"));
        DeckIdentity.Of(burn).Should().Be(new FrameTint(FrameKind.Mono, "R"));
    }

    [Fact]
    public void TwoColourDeck_IsAPair_InWubrgOrder()
    {
        var prowess = Enumerable.Repeat(Spell("R"), 20).Concat(Enumerable.Repeat(Spell("UR"), 8)).Concat(Enumerable.Repeat(Spell("U"), 6));
        DeckIdentity.Of(prowess).Should().Be(new FrameTint(FrameKind.Pair, "UR"));
    }

    [Fact]
    public void ALightSplash_DoesNotChangeTheDeck()
    {
        // Two Lightning Helix in thirty red spells: still a red deck.
        var deck = Enumerable.Repeat(Spell("R"), 30).Concat(Enumerable.Repeat(Spell("RW"), 2));
        DeckIdentity.Of(deck).Should().Be(new FrameTint(FrameKind.Mono, "R"));
    }

    [Fact]
    public void FiveColours_IsGold_AndColourless_IsColourless()
    {
        var domain = new[] { "W", "U", "B", "R", "G" }.SelectMany(c => Enumerable.Repeat(Spell(c), 6));
        DeckIdentity.Of(domain).Kind.Should().Be(FrameKind.Gold);
        DeckIdentity.Of(Enumerable.Repeat(Spell(""), 30)).Should().Be(new FrameTint(FrameKind.Colourless, ""));
        DeckIdentity.Of([]).Kind.Should().Be(FrameKind.Colourless);
    }

    [Fact]
    public void ColourlessCards_DoNotDiluteTheColours()
    {
        // Eldrazi: mostly colourless spells with some green ramp; the deck reads green.
        var deck = Enumerable.Repeat(Spell(""), 24).Concat(Enumerable.Repeat(Spell("G"), 8));
        DeckIdentity.Of(deck).Should().Be(new FrameTint(FrameKind.Mono, "G"));
    }
}
