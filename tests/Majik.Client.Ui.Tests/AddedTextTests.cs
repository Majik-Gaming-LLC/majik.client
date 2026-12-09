using FluentAssertions;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Audit;
using Majik.Client.Ui.Board;
using Majik.Core.Api.Dtos;
using Xunit;

namespace Majik.Client.Ui.Tests;

/// <summary>#267: what a card has that is not native to it, from the snapshot's origin fields (engine #5351).</summary>
public sealed class AddedTextTests
{
    private static CardView Creature(IReadOnlyList<KeywordDto>? keywords = null, params AbilityDto[] abilities) =>
        Make.Card("Goblin Guide", land: false) with { KeywordDetails = keywords, Abilities = abilities };

    [Fact]
    public void NativeKeywordsAndAbilities_AreNotAdded()
    {
        var card = Creature([new KeywordDto("Haste"), new KeywordDto("Flying", Unproven: true)], new AbilityDto("Triggered", "triggered ability"));
        AddedText.For(card).Should().BeEmpty();
    }

    [Fact]
    public void AnAddedKeyword_NamesTheCardThatAddedIt()
    {
        var card = Creature([new KeywordDto("Haste"), new KeywordDto("Hexproof", true, Guid.NewGuid(), "Swiftfoot Boots")]);
        var lines = AddedText.For(card);
        lines.Should().ContainSingle().Which.Should().Be(new AddedLine("Hexproof", "Swiftfoot Boots"));
        lines[0].Display.Should().Be("+ Hexproof — from Swiftfoot Boots", "the plus sign is the cue that does not rely on colour");
    }

    [Fact]
    public void AnAddedKeywordWithNoKnownSource_SaysAnEffectAddedIt()
    {
        var card = Creature([new KeywordDto("Trample", true)]);
        AddedText.For(card).Single().Display.Should().Be("+ Trample — added by an effect");
    }

    [Fact]
    public void AnAbilityALendingPermanentGives_ReadsAsItsOwnText()
    {
        var lent = new AbilityDto("Activated", "{2}: Draw a card. (from Walking Ballista)", Guid.NewGuid(),
            Text: "{2}: Draw a card.", GrantedFromCardName: "Walking Ballista", Added: true, AddedByCardName: "Agatha's Soul Cauldron");
        var own = new AbilityDto("Activated", "ActivatedAbility", Guid.NewGuid());
        AddedText.For(Creature(null, own, lent)).Should().Equal(new AddedLine("{2}: Draw a card.", "Agatha's Soul Cauldron"));
    }

    [Theory]
    [InlineData("Triggered", "triggered ability", "Triggered ability")]
    [InlineData("Static", "static ability", "Static ability")]
    [InlineData("Activated", "ActivatedAbility", "Activated ability")]
    [InlineData("Activated", "{1}: Scry 1.", "{1}: Scry 1.")]
    [InlineData("Loyalty", "-2", "Loyalty ability (-2)")]
    public void AnAddedAbilityWithNoText_IsNamedByItsKind(string kind, string description, string words) =>
        AddedText.AbilityWords(new AbilityDto(kind, description, Added: true)).Should().Be(words);

    [Fact]
    public void TheSameAbilityFromTheSameCardTwice_IsOneLineWithACount()
    {
        var twice = new AbilityDto("Triggered", "triggered ability", Added: true, AddedByCardName: "Kataki, War's Wage");
        var lines = AddedText.For(Creature(null, twice, twice));
        lines.Should().ContainSingle().Which.Display.Should().Be("+ Triggered ability ×2 — from Kataki, War's Wage");
    }

    [Fact]
    public void AHiddenOrFaceDownCard_ShowsNothing()
    {
        var added = new[] { new KeywordDto("Flying", true, null, "X") };
        AddedText.For(Creature(added) with { InstanceId = Guid.Empty }).Should().BeEmpty();
        AddedText.For(Creature(added) with { IsFaceDown = true }).Should().BeEmpty();
    }

    [Fact]
    public void AnOlderEngineWithNoDetails_ShowsNothingRatherThanGuessing()
    {
        AddedText.For(Creature(null) with { Keywords = ["Flying"] }).Should().BeEmpty();
    }

    [Fact]
    public void CardFace_CarriesTheAddedLines()
    {
        var card = Creature([new KeywordDto("Flying", true, Guid.NewGuid(), "Rancor")]);
        CardFace.From(card, CardInfoService.Shared).Added.Should().ContainSingle().Which.From.Should().Be("Rancor");
    }

    // The blue is drawn on dark glass, never on a card frame: the hover note (Tokens.Surface-style info
    // panel, translucent .7), the ability menu (SurfaceStrong, .88) and the board mark's disc (TapMarkFill,
    // .92). Each is checked over the worst backdrop there is, pure white, in the one theme the client has.
    [Theory]
    [InlineData(0.024f, 0.039f, 0.071f, 0.70f)] // V.Info
    [InlineData(0.024f, 0.039f, 0.071f, 0.88f)] // Tokens.SurfaceStrong (V.MenuPanel)
    [InlineData(0.05f, 0.07f, 0.11f, 0.92f)]    // Tokens.TapMarkFill (the board mark)
    public void TheAddedInk_ReadsOnEverySurfaceItIsDrawnOn(float r, float g, float b, float a)
    {
        var white = new Rgba(1, 1, 1);
        var surface = Contrast.Composite(white, [new Rgba(r, g, b, a)]);
        Contrast.Ratio(Rgba.FromHex(AddedText.InkRgb), surface).Should().BeGreaterThanOrEqualTo(Contrast.Body);
    }
}
