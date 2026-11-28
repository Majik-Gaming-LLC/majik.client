using Majik.Client.Ui.Paint;

namespace Majik.Client.Ui.Tests;

/// <summary>The button system (#28): one outline that the fill, the lip and the ring all derive
/// from, so the ring's outer edge is the button's edge in every state, at any size and offset.</summary>
public class ButtonSkinTests
{
    private static readonly Rgba Gold = Rgba.Hex("#f0a13c");

    private static readonly ButtonLook Primary = new(
        Face: new LinearFill(180, [new(0, Rgba.Hex("#ffe09a")), new(1, Rgba.Hex("#c9731c"))]),
        Ring: Rgba.Hex("#fff0c8"), RingWidth: 2, Radius: ButtonLook.Pill,
        Lip: Rgba.Hex("#7a4410"), LipHeight: 4, Highlight: new Rgba(1, 1, 1, 0.5f),
        Glow: Gold.WithAlpha(0.45f), GlowBlur: 24);

    private static readonly ButtonLook Glass = new(
        Face: new SolidFill(Rgba.Hex("#0a101a")), Ring: Rgba.Hex("#ffe2aa").WithAlpha(0.45f), RingWidth: 1, Radius: 14,
        Lip: Rgba.Hex("#000000").WithAlpha(0.5f), LipHeight: 2);

    [Theory]
    [InlineData(300, 76, 0, 0, 1f)]
    [InlineData(260, 64, 0.3f, 0.7f, 0.8f)]      // 1280x720 (0.8) at a fractional position
    [InlineData(200, 56, 0.5f, 0.25f, 0.889f)]
    [InlineData(44, 24, 0.1f, 0.9f, 1.018f)]     // an odd window size
    public void RingOuterEdge_IsTheShapesEdge_OnEverySideAndCorner(float w, float h, float fx, float fy, float scale)
    {
        foreach (var state in Enum.GetValues<ButtonState>())
        {
            var r = OutlineCheck.Measure(Primary, state, w, h, scale, fx, fy);
            r.MaxError.Should().BeLessThanOrEqualTo(OutlineCheck.Tolerance, $"{state} at {w}x{h} x{scale}: {r}");
        }
        OutlineCheck.Measure(Glass, ButtonState.Rest, w, h, scale, fx, fy).MaxError.Should().BeLessThanOrEqualTo(OutlineCheck.Tolerance);
    }

    [Fact]
    public void ALipDrawnAsAShadowBelowTheShape_IsCaught()
    {
        // The old primary: the lip was a shadow 4 px below the shape, outside the ring.
        var r = OutlineCheck.MeasureLayers(100, 40, 30, 0, 0, pad =>
        [
            new Layer(new Shape(pad, pad, 100, 40, 20), new SolidFill(Gold), LayerKind.Shadow, Dy: 4),
            new Layer(new Shape(pad, pad, 100, 40, 20), new SolidFill(Gold)),
            new Layer(new Shape(pad, pad, 100, 40, 20), new SolidFill(Rgba.Hex("#ffffff")), LayerKind.InsetRing, Width: 2),
        ]);
        r.Bottom.Should().BeGreaterThan(3);
        r.MaxError.Should().BeGreaterThan(OutlineCheck.Tolerance);
    }

    [Fact]
    public void Pressed_CollapsesTheLip_AndMovesTheFaceDown()
    {
        var rest = ButtonSkin.Geometry(Primary, ButtonState.Rest, 200, 60, 1);
        var pressed = ButtonSkin.Geometry(Primary, ButtonState.Pressed, 200, 60, 1);

        rest.LipHeight.Should().Be(4);
        pressed.LipHeight.Should().Be(1);
        (pressed.Face.Y - rest.Face.Y).Should().Be(1);
        pressed.Outer.Should().Be(rest.Outer, "the outline never moves");
    }

    [Fact]
    public void PillRadius_ClampsToHalfTheHeight_ForEveryLayer()
    {
        var g = ButtonSkin.Geometry(Primary, ButtonState.Rest, 200, 40, 1);
        g.Outer.Radius.Should().Be(20);
        g.Face.Radius.Should().BeLessThanOrEqualTo(g.Face.H / 2);
    }

    [Fact]
    public void FocusRing_IsConcentric_WithAGapOutside()
    {
        var g = ButtonSkin.Geometry(Glass, ButtonState.Rest, 120, 44, 1);
        var f = ButtonSkin.FocusShape(g.Outer, ButtonSkin.FocusGap, ButtonSkin.FocusWidth);

        (g.Outer.X - f.X).Should().Be(ButtonSkin.FocusGap + ButtonSkin.FocusWidth);
        (f.Radius - g.Outer.Radius).Should().Be(ButtonSkin.FocusGap + ButtonSkin.FocusWidth);
    }

    [Fact]
    public void VisualHeight_CentresASmallerShape_InTheHitArea()
    {
        var look = Glass with { VisualHeight = 28 };
        var g = ButtonSkin.Geometry(look, ButtonState.Rest, 60, 44, 1);
        g.Outer.H.Should().Be(28);
        g.Outer.Y.Should().Be(8);
    }

    [Fact]
    public void Disabled_HasNoGlowNoLip_AndAHatchedFace()
    {
        var layers = ButtonSkin.Layers(Primary, ButtonState.Disabled, 200, 60, 1, 0);
        layers.Should().NotContain(l => l.Kind == LayerKind.Shadow);
        layers.Should().Contain(l => l.Fill is HatchFill);
        ButtonSkin.Geometry(Primary, ButtonState.Disabled, 200, 60, 1).LipHeight.Should().Be(0);
    }
}
