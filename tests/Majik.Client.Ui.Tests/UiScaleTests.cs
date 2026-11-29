using FluentAssertions;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

/// <summary>#39: the sizing rule (owner-approved 2026-11-28). The design size is 1920x1080 logical.</summary>
public class UiScaleTests
{
    [Theory]
    // window        factor     logical         play area (left, width)
    [InlineData(1280, 720, 0.9f, 1422.2f, 800f, 0f, 1422.2f)]       // below 800 tall: h/800, not below 0.9
    [InlineData(1366, 768, 0.96f, 1422.9f, 800f, 0f, 1422.9f)]
    [InlineData(1440, 900, 1f, 1440f, 900f, 0f, 1440f)]
    [InlineData(1600, 900, 1f, 1600f, 900f, 0f, 1600f)]
    [InlineData(1920, 1080, 1f, 1920f, 1080f, 0f, 1920f)]           // the design size
    [InlineData(1920, 1200, 1f, 1920f, 1200f, 0f, 1920f)]           // 16:10 expands vertically
    [InlineData(2560, 1080, 1f, 2560f, 1080f, 320f, 1920f)]         // ultrawide: 16:9 play area, centred
    [InlineData(2560, 1440, 4f / 3, 1920f, 1080f, 0f, 1920f)]       // the owner's 1440p: exactly 4/3
    [InlineData(3440, 1440, 4f / 3, 2580f, 1080f, 330f, 1920f)]
    [InlineData(3840, 2160, 2f, 1920f, 1080f, 0f, 1920f)]
    [InlineData(2880, 1620, 1.5f, 1920f, 1080f, 0f, 1920f)]
    [InlineData(2400, 1350, 1f, 2400f, 1350f, 0f, 2400f)] // 1.25 snaps down to 1
    public void For_GivesTheFactor_TheLogicalCanvas_AndThePlayArea(int w, int h, float factor, float lw, float lh, float left, float width)
    {
        var s = UiScale.For(w, h);
        s.Factor.Should().BeApproximately(factor, 0.001f);
        s.LogicalWidth.Should().BeApproximately(lw, 0.2f);
        s.LogicalHeight.Should().BeApproximately(lh, 0.2f);
        s.PlayLeft.Should().BeApproximately(left, 0.2f);
        s.PlayWidth.Should().BeApproximately(width, 0.2f);
    }

    [Fact]
    public void TheFactor_IsOneOfTheCleanSteps_AtOrAboveTheDesignSize()
    {
        for (var w = 1920; w <= 5120; w += 37)
        {
            var f = UiScale.For(w, w * 9 / 16).Factor;
            new[] { 1f, 4f / 3, 1.5f, 2f }.Should().Contain(x => Math.Abs(x - f) < 0.0001f);
        }
    }

    [Theory]
    [InlineData(1f, 2f)]
    [InlineData(4f / 3, 3f)]
    [InlineData(1.5f, 3f)]
    [InlineData(2f, 4f)]
    [InlineData(0.9f, 2f)]
    public void BakeScale_FollowsTheFactor_NeverBelowTwo(float factor, float bake) =>
        UiScale.BakeScale(factor).Should().Be(bake);

    [Fact]
    public void Sizes_AtTheDesignSize_AreTheDesignValues()
    {
        var s = BoardSizes.For(1920, 1080);
        s.Should().Be(BoardSizes.Design);
        s.LogWideByDefault.Should().BeTrue("the log is wide by default at 1080p");
        // The wide log (252) and the column gap (14) leave the stack column at least today's width.
        (s.RightColumn - 14 - 252).Should().BeGreaterThanOrEqualTo(BoardSizes.StackColumnMin);
    }

    [Theory]
    [InlineData(1422.2f, 800f)]  // 1280x720
    [InlineData(1440f, 900f)]
    [InlineData(1280f, 1024f)]
    public void Sizes_BelowTheDesignSize_AreNeverSmallerThanToday(float w, float h)
    {
        var s = BoardSizes.For(w, h);
        var m = BoardSizes.Minimum;
        s.FrontRowMax.Should().BeGreaterThanOrEqualTo(m.FrontRowMax);
        s.CardHandWidth.Should().BeGreaterThanOrEqualTo(m.CardHandWidth);
        s.CardPreviewWidth.Should().BeGreaterThanOrEqualTo(m.CardPreviewWidth);
        s.CardModalWidth.Should().BeGreaterThanOrEqualTo(m.CardModalWidth);
        s.RightColumn.Should().BeGreaterThanOrEqualTo(m.RightColumn);
        s.HandRoom.Should().BeGreaterThanOrEqualTo(m.HandRoom);
        s.LogWideByDefault.Should().BeFalse();
    }

    [Fact]
    public void Sizes_GrowSmoothly_BetweenTodayAndTheDesignSize()
    {
        var a = BoardSizes.For(1440, 900);
        var b = BoardSizes.For(1600, 900);
        var c = BoardSizes.For(1920, 1080);
        b.FrontRowMax.Should().BeGreaterThan(a.FrontRowMax).And.BeLessThan(c.FrontRowMax);
        b.CardHandWidth.Should().BeGreaterThan(a.CardHandWidth).And.BeLessThan(c.CardHandWidth);
        BoardSizes.For(2560, 1080).Should().Be(c, "an ultrawide play area is 16:9; the rest is table");
    }
}
