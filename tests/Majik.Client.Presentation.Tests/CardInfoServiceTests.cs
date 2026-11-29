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
    public void PrintedColours_AndColourIdentity_AsLetters()
    {
        _cards.Get("Lightning Bolt")!.Colors.Should().Be("R");
        _cards.Get("Expressive Iteration")!.Colors.Should().Be("UR");
        _cards.Get("Steam Vents")!.Colors.Should().BeEmpty();
        _cards.Get("Steam Vents")!.ColorIdentity.Should().Be("UR");
        _cards.Get("Mishra's Bauble")!.Colors.Should().BeEmpty();
    }

    [Fact]
    public void Planeswalker_HasPrintedLoyalty()
    {
        _cards.Get("Karn, the Great Creator")!.Loyalty.Should().Be(5);
        _cards.Get("Lightning Bolt")!.Loyalty.Should().BeNull();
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

    [Fact]
    public void Face_OfASplitCardOrAnAdventure_HasThatFacesCostAndType()
    {
        // Engine #3813: on the stack a split half or an adventure is named as that face.
        var tear = _cards.GetFace("Tear")!;
        tear.Name.Should().Be("Tear");
        tear.ManaCost.Should().Be("{W}");
        tear.TypeLine.Should().Be("Instant");
        _cards.GetFace("Wear")!.ManaCost.Should().Be("{1}{R}");
        var stomp = _cards.GetFace("Stomp")!;
        stomp.ManaCost.Should().Be("{1}{R}");
        stomp.TypeLine.Should().Contain("Adventure");
        stomp.Power.Should().BeNull("the adventure is an instant");
        _cards.GetFace("Not A Card Name").Should().BeNull();
    }
}