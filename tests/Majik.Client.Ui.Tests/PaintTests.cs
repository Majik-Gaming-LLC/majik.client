using FluentAssertions;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Paint;

namespace Majik.Client.Ui.Tests;

public class PaintTests
{
    private static readonly Rgba Red = Rgba.Hex("#ff0000");
    private static readonly Rgba Blue = Rgba.Hex("#0000ff");

    private static (byte R, byte G, byte B, byte A) At(Majik.Client.Ui.Imaging.RgbaImage img, int x, int y) => img[x, y];

    [Fact]
    public void Hex_ParsesSixDigitsAndAlpha()
    {
        var c = Rgba.Hex("#ffe2aa", 0.28f);
        c.R.Should().BeApproximately(1f, 0.001f);
        c.G.Should().BeApproximately(0xe2 / 255f, 0.001f);
        c.B.Should().BeApproximately(0xaa / 255f, 0.001f);
        c.A.Should().BeApproximately(0.28f, 0.001f);
    }

    [Fact]
    public void SolidRoundedRect_FillsTheMiddle_LeavesTheCornerClear()
    {
        var img = Painter.Render(40, 30, [new Layer(new Shape(0, 0, 40, 30, 10), new SolidFill(Red))]);
        At(img, 20, 15).Should().Be(((byte)255, (byte)0, (byte)0, (byte)255));
        At(img, 0, 0).A.Should().Be(0);
        At(img, 39, 29).A.Should().Be(0);
        At(img, 20, 0).A.Should().BeGreaterThan(100, "the straight top edge is covered (anti-aliased half pixel)");
    }

    [Fact]
    public void LinearGradient_180deg_RunsTopToBottom()
    {
        var img = Painter.Render(10, 100, [new Layer(new Shape(0, 0, 10, 100, 0),
            new LinearFill(180, [new Stop(0, Red), new Stop(1, Blue)]))]);
        At(img, 5, 0).R.Should().BeGreaterThan(245);
        At(img, 5, 99).B.Should().BeGreaterThan(245);
        var mid = At(img, 5, 50);
        mid.R.Should().BeInRange(115, 140);
        mid.B.Should().BeInRange(115, 140);
    }

    [Fact]
    public void LinearGradient_HonoursAStopPosition()
    {
        // linear-gradient(180deg, red, blue 55%, ...): at 55% it is pure blue.
        var img = Painter.Render(4, 100, [new Layer(new Shape(0, 0, 4, 100, 0),
            new LinearFill(180, [new Stop(0, Red), new Stop(0.55f, Blue), new Stop(1, Red)]))]);
        At(img, 2, 55).B.Should().BeGreaterThan(245);
        At(img, 2, 55).R.Should().BeLessThan(12);
    }

    [Fact]
    public void LinearGradient_160deg_StartsAtTheTopLeft()
    {
        var img = Painter.Render(60, 80, [new Layer(new Shape(0, 0, 60, 80, 0),
            new LinearFill(160, [new Stop(0, Red), new Stop(1, Blue)]))]);
        At(img, 2, 2).R.Should().BeGreaterThan(At(img, 57, 77).R);
        At(img, 57, 77).B.Should().BeGreaterThan(230);
    }

    [Fact]
    public void RadialGradient_IsTheFirstStopAtItsCentre()
    {
        var img = Painter.Render(50, 50, [new Layer(new Shape(0, 0, 50, 50, 25),
            new RadialFill(0.35f, 0.3f, [new Stop(0, Red), new Stop(1, Blue)]))]);
        At(img, 17, 15).R.Should().BeGreaterThan(235);
        At(img, 40, 40).B.Should().BeGreaterThan(At(img, 17, 15).B);
    }

    [Fact]
    public void InsetRing_PaintsABandInsideTheEdgeOnly()
    {
        var img = Painter.Render(40, 40, [new Layer(new Shape(0, 0, 40, 40, 0), new SolidFill(Red), LayerKind.InsetRing, Width: 2)]);
        At(img, 0, 20).R.Should().Be(255);
        At(img, 1, 20).A.Should().Be(255);
        At(img, 20, 20).A.Should().Be(0);
        At(img, 4, 20).A.Should().Be(0);
    }

    [Fact]
    public void Shadow_IsSoftAndOffset()
    {
        var img = Painter.Render(80, 80, [new Layer(new Shape(20, 20, 40, 40, 0), new SolidFill(Rgba.Hex("#000000", 0.6f)),
            LayerKind.Shadow, Blur: 12, Dy: 8)]);
        At(img, 40, 66).A.Should().BeGreaterThan(At(img, 40, 14).A, "the shadow falls below the shape");
        At(img, 40, 40).A.Should().BeInRange(140, 155, "full strength inside, 60% black");
        At(img, 40, 75).A.Should().BeGreaterThan(0).And.BeLessThan(At(img, 40, 66).A);
    }

    [Fact]
    public void Layers_CompositeInOrder()
    {
        var img = Painter.Render(20, 20,
        [
            new Layer(new Shape(0, 0, 20, 20, 0), new SolidFill(Red)),
            new Layer(new Shape(5, 5, 10, 10, 0), new SolidFill(Blue with { A = 0.5f })),
        ]);
        var p = At(img, 10, 10);
        p.R.Should().BeInRange(125, 130);
        p.B.Should().BeInRange(125, 130);
        p.A.Should().Be(255);
        At(img, 1, 1).Should().Be(((byte)255, (byte)0, (byte)0, (byte)255));
    }

    [Theory]
    [InlineData("R", false, FrameKind.Mono, "R")]
    [InlineData("UR", false, FrameKind.Pair, "UR")]
    [InlineData("RU", false, FrameKind.Pair, "UR")]
    [InlineData("WUB", false, FrameKind.Gold, "WUB")]
    [InlineData("", false, FrameKind.Colourless, "")]
    [InlineData("UR", true, FrameKind.Land, "UR")]
    [InlineData("", true, FrameKind.Land, "")]
    public void FrameTint_FromPrintedColours(string colours, bool land, FrameKind kind, string ordered)
    {
        var t = FrameTint.For(colours, land);
        t.Kind.Should().Be(kind);
        t.Colours.Should().Be(ordered);
    }

    [Fact]
    public void FrameTint_IgnoresAnythingButTheFiveColours()
    {
        FrameTint.For("[\"G\", \"x\"]", false).Should().Be(new FrameTint(FrameKind.Mono, "G"));
    }
}
