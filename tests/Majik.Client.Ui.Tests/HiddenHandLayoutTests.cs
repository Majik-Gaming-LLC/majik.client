using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

public sealed class HiddenHandLayoutTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 1, 0)]
    [InlineData(7, 7, 0)]
    [InlineData(8, 7, 1)]
    [InlineData(15, 7, 8)]
    public void DrawsAtMostSeven_TheRestIsPlusN(int count, int drawn, int overflow)
    {
        var r = HiddenHandLayout.Layout(count, 300, 40, 56, 30);
        r.Backs.Should().HaveCount(drawn);
        r.Overflow.Should().Be(overflow);
    }

    [Fact]
    public void StaysInsideTheWidth_RightAligned_AndOnlyTheBottomShows()
    {
        var r = HiddenHandLayout.Layout(7, 200, 40, 56, 30);
        r.Backs[0].X.Should().BeGreaterThanOrEqualTo(0);
        r.Backs[^1].Right.Should().BeLessThanOrEqualTo(200.01f);
        r.Backs[^1].Right.Should().BeApproximately(200, 0.01f, "right-aligned, clear of the lands that fill from the left");
        r.Backs.Should().OnlyContain(b => b.Bottom == 30, "only the bottom 30 px of each back is below the top edge");
    }
}
