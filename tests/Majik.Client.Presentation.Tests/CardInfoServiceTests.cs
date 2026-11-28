using Majik.Client.Presentation.Cards;

namespace Majik.Client.Presentation.Tests;

public class CardInfoServiceTests
{
    private readonly ICardInfoService _cards = CardInfoService.Shared;

    [Fact]
    public void KnownName_ReturnsPrintedText()
    {
        var bolt = _cards.Get("Lightning Bolt");

        bolt.Should().NotBeNull();
        bolt!.Name.Should().Be("Lightning Bolt");
        bolt.ManaCost.Should().Be("{R}");
        bolt.TypeLine.Should().Be("Instant");
        bolt.OracleText.Should().Contain("3 damage");
        bolt.Power.Should().BeNull();
    }

    [Fact]
    public void Creature_HasPrintedPowerAndToughness()
    {
        var goyf = _cards.Get("Tarmogoyf")!;
        goyf.TypeLine.Should().StartWith("Creature");
        goyf.Power.Should().Be("*");
        goyf.Toughness.Should().Be("1+*");
    }

    [Fact]
    public void UnknownName_IsNull()
    {
        _cards.Get("Definitely Not A Magic Card").Should().BeNull();
        _cards.Get("(hidden)").Should().BeNull();
        _cards.Get("").Should().BeNull();
    }

    [Fact]
    public void DoubleFacedCard_ResolvesByFrontName()
    {
        var delver = _cards.Get("Delver of Secrets");

        delver.Should().NotBeNull();
        delver!.Name.Should().StartWith("Delver of Secrets");
        delver.TypeLine.Should().Contain("Creature");
    }
}