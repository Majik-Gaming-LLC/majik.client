using FluentAssertions;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

public class HiddenHandTightTests
{
    [Fact]
    public void ATightRow_IsNarrower_AndStaysRightAligned()
    {
        var hidden = Enumerable.Repeat(false, 5).ToList();
        var loose = HiddenHandLayout.Layout(hidden, 400, 72, 100, 58);
        var tight = HiddenHandLayout.Layout(hidden, 400, 72, 100, 58, tight: true);
        tight.Backs[0].X.Should().BeGreaterThan(loose.Backs[0].X, "the backs leave the lands more room");
        tight.Backs[^1].Right.Should().BeApproximately(loose.Backs[^1].Right, 0.01f);
        (tight.Backs[1].X - tight.Backs[0].X).Should().BeApproximately(72 * HiddenHandLayout.TightStep, 0.01f);
    }
}
