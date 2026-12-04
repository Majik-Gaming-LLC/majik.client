using Majik.Client.Ui.Interaction;

namespace Majik.Client.Ui.Tests;

public sealed class PhyrexianChoiceTests
{
    [Fact]
    public void StartsOnMana_TogglesToLife_AndNamesThePipsByIndex()
    {
        var c = new PhyrexianChoice(["{B/P}", "{B/P}"], lifeFirst: false);
        c.LifePips.Should().BeNull();
        c.Label(0).Should().Be("Black: mana");
        c.Line(20).Should().Be("Phyrexian pips paid with mana");

        c.Toggle(1);
        c.LifePips.Should().Equal(1);
        c.Label(1).Should().Be("Black: 2 life");
        PhyrexianChoice.Colour("{G/P}").Should().Be("Green");
        c.LifeCost.Should().Be(2);
        c.Line(20).Should().Be("Paying 2 life (you have 20)");
    }

    [Fact]
    public void LifeFirst_PutsEveryPipOnLife()
    {
        var c = new PhyrexianChoice(["{G/P}"], lifeFirst: true);
        c.LifePips.Should().Equal(0);
        c.Line(null).Should().Be("Paying 2 life");
    }

    [Fact]
    public void LifeCanBePaid_OnlyUpToTheLifeTotal() // CR 119.4
    {
        var c = new PhyrexianChoice(["{B/P}", "{B/P}"], lifeFirst: true);
        c.CanPay(4).Should().BeTrue();
        c.CanPay(3).Should().BeFalse();
        c.Line(3).Should().Be("You have 3 life: not enough to pay 4");
        c.CanPay(null).Should().BeTrue("unknown life: the engine decides");
    }
}
