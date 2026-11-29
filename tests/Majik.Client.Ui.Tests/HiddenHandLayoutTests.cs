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

    [Fact]
    public void ARevealedCard_KeepsItsHandPosition_AmongTheBacks()
    {
        // CR 701.20: the third card of five is revealed to the viewer.
        var r = HiddenHandLayout.Layout([false, false, true, false, false], 300, 40, 56, 30);
        r.Backs.Should().HaveCount(5);
        r.Indices.Should().Equal(0, 1, 2, 3, 4);
        r.Revealed.Should().Equal(false, false, true, false, false);
        r.Backs.Select(b => b.X).Should().BeInAscendingOrder();
        (r.Backs[1].X - r.Backs[0].X).Should().BeApproximately(44, 0.01f, "the cards sit side by side when there is room");
    }

    [Fact]
    public void RevealedCards_AreAlwaysDrawn_BacksFillTheRestUpToSeven()
    {
        // Ten cards, the ninth revealed: it is drawn in hand order; six backs; three counted.
        var revealed = Enumerable.Range(0, 10).Select(i => i == 8).ToList();
        var r = HiddenHandLayout.Layout(revealed, 300, 40, 56, 30);
        r.Indices.Should().Equal(0, 1, 2, 3, 4, 5, 8);
        r.Revealed.Should().Equal(false, false, false, false, false, false, true);
        r.Overflow.Should().Be(3);
    }

    [Fact]
    public void AWholeRevealedHand_IsDrawnInFull_EvenPastSeven()
    {
        var r = HiddenHandLayout.Layout(Enumerable.Repeat(true, 9).ToList(), 600, 40, 56, 30);
        r.Indices.Should().Equal(Enumerable.Range(0, 9));
        r.Overflow.Should().Be(0);
        r.Backs[^1].Right.Should().BeLessThanOrEqualTo(600.01f);
    }

    [Fact]
    public void TheCountOverload_IsAllBacks()
    {
        var r = HiddenHandLayout.Layout(4, 300, 40, 56, 30);
        r.Revealed.Should().OnlyContain(x => !x);
        r.Indices.Should().Equal(0, 1, 2, 3);
    }
}
