namespace Majik.Client.Ui.Paint;

/// <summary>A button state the skin paints (keyboard focus is a separate ring drawn over it).</summary>
public enum ButtonState { Rest, Hover, Pressed, Disabled, On }

/// <summary>
/// One button variant's look (#28). Every layer derives from one outline: the button's rect and
/// <see cref="Radius"/> (<see cref="Pill"/>: half the height). Sizes are logical pixels.
/// </summary>
/// <param name="Face">The face's fill (a gradient for a lit primary, glass for the others).</param>
/// <param name="Ring">The outline: a band <paramref name="RingWidth"/> wide just inside the edge.</param>
/// <param name="Lip">The base under the face: a band <paramref name="LipHeight"/> tall at the bottom, inside the outline.</param>
/// <param name="Highlight">A 1 px inner highlight along the face's top, fading down.</param>
/// <param name="Glow">A soft halo round the outline (never offset).</param>
public sealed record ButtonLook(
    Fill Face, Rgba Ring, float RingWidth, float Radius,
    Rgba Lip = default, float LipHeight = 0, Rgba Highlight = default,
    Rgba Glow = default, float GlowBlur = 0)
{
    public const float Pill = -1;

    /// <summary>The drawn shape's height when the hit area is taller (centred in it); 0 = the whole rect.</summary>
    public float VisualHeight { get; init; }

    /// <summary>Hover: the ring (default: the ring, brighter).</summary>
    public Rgba? HoverRing { get; init; }

    /// <summary>Selected / on (a toggle that is on, the current phase): the ring and an optional glow.</summary>
    public Rgba? OnRing { get; init; }
    public float OnRingWidth { get; init; }
    public Rgba? OnGlow { get; init; }
    public Fill? OnFace { get; init; }
}

/// <summary>Where a button's parts are, in device pixels, from the control rect's top left. The
/// face is the outline moved down (pressed: 1 px) and cut to the outline and to the outline lifted
/// by the lip, so its corners never leave the outline and the lip shows as a crescent at the bottom.</summary>
public sealed record ButtonGeometry(Shape Outer, Shape Face, float LipHeight)
{
    public IReadOnlyList<Shape> FaceClips => [Outer, Outer with { Y = Outer.Y - LipHeight }];
}

/// <summary>Paints a <see cref="ButtonLook"/> in a state at an exact device size (no 9-slice
/// stretching), so the corner radius, the ring width and the lip are the same at every size.</summary>
public static class ButtonSkin
{
    /// <summary>The keyboard focus ring: this gap outside the outline, this wide (logical px).</summary>
    public const float FocusGap = 2, FocusWidth = 2;

    /// <summary>A clickable button's hit area is at least this tall (logical px at 1440x900).</summary>
    public const float HitMin = 44;

    /// <summary>The most a hit area may extend past the drawn shape on any side (a small chip in a 44 px row).</summary>
    public const float HitSlop = 10;

    /// <summary>The least space between a label's caps and the inside of the ring.</summary>
    public const float TextClearance = 6;

    public static ButtonGeometry Geometry(ButtonLook look, ButtonState state, float width, float height, float scale)
    {
        ArgumentNullException.ThrowIfNull(look);
        var w = width * scale;
        var h = (look.VisualHeight > 0 ? Math.Min(look.VisualHeight, height) : height) * scale;
        var y = (height * scale - h) / 2;
        var r = look.Radius == ButtonLook.Pill ? h / 2 : Math.Min(look.Radius * scale, Math.Min(w, h) / 2);
        var outer = new Shape(0, y, w, h, r);
        var lip = state switch
        {
            ButtonState.Disabled => 0,
            ButtonState.Pressed => Math.Min(1, look.LipHeight) * scale,
            _ => look.LipHeight * scale,
        };
        var down = state == ButtonState.Pressed && look.LipHeight > 0 ? scale : 0;
        return new ButtonGeometry(outer, outer with { Y = y + down }, lip);
    }

    /// <summary>The focus ring's shape: concentric with <paramref name="outer"/>, grown by the gap and the width.</summary>
    public static Shape FocusShape(Shape outer, float gap, float width)
    {
        ArgumentNullException.ThrowIfNull(outer);
        var g = gap + width;
        return new Shape(outer.X - g, outer.Y - g, outer.W + 2 * g, outer.H + 2 * g, Math.Min(outer.Radius, Math.Min(outer.W, outer.H) / 2) + g);
    }

    /// <summary>The layers for a texture whose button rect starts <paramref name="pad"/> device px in.</summary>
    public static IReadOnlyList<Layer> Layers(ButtonLook look, ButtonState state, float width, float height, float scale, float pad,
        float offsetX = 0, float offsetY = 0)
    {
        var parts = Parts(look, state, width, height, scale, pad, offsetX, offsetY);
        var all = new List<Layer>();
        if (parts.Glow != null) all.Add(parts.Glow);
        all.AddRange(parts.Body);
        if (parts.Highlight != null) all.Add(parts.Highlight);
        all.Add(parts.Ring);
        return all;
    }

    /// <summary>The focus ring's one layer, for a texture padded as in <see cref="Layers"/>.</summary>
    public static Layer FocusLayer(ButtonLook look, float width, float height, float scale, float pad, Rgba colour)
    {
        var g = Geometry(look, ButtonState.Rest, width, height, scale);
        var outer = Offset(g.Outer, pad, pad);
        var ringPx = Math.Max(1, MathF.Round(FocusWidth * scale));
        return new Layer(FocusShape(outer, FocusGap * scale, ringPx), new SolidFill(colour), LayerKind.InsetRing, Width: ringPx);
    }

    internal sealed record SkinParts(Layer? Glow, IReadOnlyList<Layer> Body, Layer? Highlight, Layer Ring);

    internal static SkinParts Parts(ButtonLook look, ButtonState state, float width, float height, float scale, float pad, float ox, float oy)
    {
        var g = Geometry(look, state, width, height, scale);
        var outer = Offset(g.Outer, pad + ox, pad + oy);
        var face = Offset(g.Face, pad + ox, pad + oy);
        var clips = g.FaceClips.Select(s => Offset(s, pad + ox, pad + oy)).ToList();
        var disabled = state == ButtonState.Disabled;
        var on = state == ButtonState.On;

        Layer? glow = null;
        var glowColour = on && look.OnGlow is { } og ? og : look.Glow;
        if (!disabled && glowColour.A > 0 && look.GlowBlur > 0)
        {
            var k = state switch { ButtonState.Hover => 1.35f, ButtonState.Pressed => 0.6f, _ => 1f };
            glow = new Layer(outer, new SolidFill(glowColour.WithAlpha(Math.Min(1, glowColour.A * k))), LayerKind.Shadow, Blur: look.GlowBlur * scale);
        }

        var faceFill = on && look.OnFace != null ? look.OnFace : look.Face;
        faceFill = state switch
        {
            ButtonState.Hover => Shade(faceFill, 0.08f),
            ButtonState.Pressed => Shade(faceFill, -0.08f),
            // Disabled is flat and hatched (not only paler): no lip, no glow, no highlight.
            ButtonState.Disabled => Hatch(faceFill),
            _ => faceFill,
        };
        var body = new List<Layer>();
        if (g.LipHeight > 0 && look.Lip.A > 0) body.Add(new Layer(outer, new SolidFill(look.Lip)));
        body.Add(new Layer(face, faceFill) { Clips = clips });

        Layer? highlight = !disabled && look.Highlight.A > 0
            ? new Layer(face, new LinearFill(180, [new(0, look.Highlight), new(0.5f, look.Highlight.WithAlpha(0))]), LayerKind.InsetRing, Width: scale) { Clips = clips }
            : null;

        var ring = state switch
        {
            ButtonState.Hover => look.HoverRing ?? Brighter(look.Ring),
            ButtonState.Pressed => look.HoverRing ?? Brighter(look.Ring),
            ButtonState.On => look.OnRing ?? Brighter(look.Ring),
            ButtonState.Disabled => look.Ring.WithAlpha(look.Ring.A * 0.55f),
            _ => look.Ring,
        };
        // Whole device pixels: a ring that straddles pixels reads as two faint lines.
        var ringWidth = Math.Max(1, MathF.Round((on && look.OnRingWidth > 0 ? look.OnRingWidth : look.RingWidth) * scale));
        return new SkinParts(glow, body, highlight, new Layer(outer, new SolidFill(ring), LayerKind.InsetRing, Width: ringWidth));
    }

    /// <summary>The face's colour behind the label (its fill at the middle), for the contrast audit.</summary>
    public static Rgba FaceColour(ButtonLook look, ButtonState state)
    {
        ArgumentNullException.ThrowIfNull(look);
        var parts = Parts(look, state, 100, 40, 1, 0, 0, 0);
        return parts.Body[^1].Fill switch
        {
            SolidFill s => s.Colour,
            LinearFill l => Fill.Sample(l.Stops, 0.5f),
            RadialFill r => Fill.Sample(r.Stops, 0.5f),
            HatchFill h => h.A,
            _ => default,
        };
    }

    private static Shape Offset(Shape s, float dx, float dy) => s with { X = s.X + dx, Y = s.Y + dy };

    private static Rgba Brighter(Rgba c) => new(c.R + (1 - c.R) * 0.25f, c.G + (1 - c.G) * 0.25f, c.B + (1 - c.B) * 0.25f, Math.Min(1, c.A * 1.6f));

    private static Rgba Shade(Rgba c, float k) => k >= 0
        ? new Rgba(c.R + (1 - c.R) * k, c.G + (1 - c.G) * k, c.B + (1 - c.B) * k, c.A)
        : new Rgba(c.R * (1 + k), c.G * (1 + k), c.B * (1 + k), c.A);

    internal static Fill Shade(Fill f, float k) => f switch
    {
        SolidFill s => new SolidFill(Shade(s.Colour, k)),
        LinearFill l => l with { Stops = l.Stops.Select(x => x with { Colour = Shade(x.Colour, k) }).ToList() },
        RadialFill r => r with { Stops = r.Stops.Select(x => x with { Colour = Shade(x.Colour, k) }).ToList() },
        _ => f,
    };

    // A disabled face: the face's middle colour, desaturated and dimmed, with diagonal hatching.
    private static Fill Hatch(Fill f)
    {
        var c = f switch
        {
            SolidFill s => s.Colour,
            LinearFill l => Fill.Sample(l.Stops, 0.5f),
            RadialFill r => Fill.Sample(r.Stops, 0.5f),
            _ => new Rgba(0.1f, 0.12f, 0.16f),
        };
        var grey = (c.R + c.G + c.B) / 3;
        var flat = new Rgba(0.04f + grey * 0.12f, 0.06f + grey * 0.12f, 0.09f + grey * 0.12f, Math.Max(0.72f, c.A));
        return new HatchFill(flat, Shade(flat, 0.07f), 6);
    }
}

/// <summary>Diagonal stripes of two colours, <c>Period</c> pixels apart (a disabled face).</summary>
public sealed record HatchFill(Rgba A, Rgba B, float Period) : Fill
{
    internal override Rgba At(float x, float y, Shape box)
    {
        var t = (x + y) / Period;
        var f = t - MathF.Floor(t);
        // A soft one-pixel edge between the bands.
        var edge = 1f / Period;
        var k = f < 0.5f ? Math.Clamp((f - 0) / edge, 0, 1) * Math.Clamp((0.5f - f) / edge, 0, 1) : 0;
        return new Rgba(A.R + (B.R - A.R) * k, A.G + (B.G - A.G) * k, A.B + (B.B - A.B) * k, A.A + (B.A - A.A) * k);
    }
}

/// <summary>How far a button's ring sits from its shape's edge.</summary>
public sealed record OutlineReport(float Top, float Bottom, float Left, float Right, float Corners)
{
    public float MaxError => new[] { Top, Bottom, Left, Right, Corners }.Max();

    public override string ToString() => $"top {Top:0.##}, bottom {Bottom:0.##}, left {Left:0.##}, right {Right:0.##}, corners {Corners:0.##} px";
}

/// <summary>
/// The outline check (#28): renders a button's body (everything but the glow and the highlight)
/// and its ring as coverage masks, and measures, along each side and each corner's diagonal, how
/// far the ring's outer boundary is from the body's (device pixels). A ring inside the edge, a lip
/// or face drawn past it, or two layers with different radii all show as a gap or overhang.
/// </summary>
public static class OutlineCheck
{
    public const float Tolerance = 0.5f;

    public static OutlineReport Measure(ButtonLook look, ButtonState state, float width, float height, float scale, float offsetX = 0, float offsetY = 0)
    {
        const float pad = 8;
        var p = ButtonSkin.Parts(look, state, width, height, scale, pad, offsetX, offsetY);
        return Compare(p.Body, p.Ring, width * scale + pad * 2, height * scale + pad * 2);
    }

    /// <summary>Any layer list (the last inset ring is the outline; unblurred non-ring layers are the body).</summary>
    public static OutlineReport MeasureLayers(float width, float height, float pad, float offsetX, float offsetY, Func<float, IEnumerable<Layer>> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        var list = layers(pad).Select(l => l with { Shape = l.Shape with { X = l.Shape.X + offsetX, Y = l.Shape.Y + offsetY } }).ToList();
        var ring = list.Last(l => l.Kind == LayerKind.InsetRing);
        var body = list.Where(l => l.Kind != LayerKind.InsetRing && l.Blur <= 0).ToList();
        return Compare(body, ring, width + pad * 2, height + pad * 2);
    }

    private static OutlineReport Compare(IReadOnlyList<Layer> body, Layer ring, float w, float h)
    {
        float Body(float x, float y)
        {
            // The body's silhouette: the most any layer covers (layers share edges; a product
            // would count one anti-aliased edge twice).
            var most = 0f;
            foreach (var l in body) most = Math.Max(most, Painter.Coverage(l, x, y));
            return most;
        }
        float Ring(float x, float y) => Painter.Coverage(ring, x, y);

        var box = ring.Shape;
        var cx = box.X + box.W / 2;
        var cy = box.Y + box.H / 2;
        // Distance along a ray from outside to the first point at half coverage.
        float Edge(Func<float, float, float> mask, float x0, float y0, float dx, float dy, float length)
        {
            const float step = 0.05f;
            var prev = mask(x0, y0);
            for (var t = step; t <= length; t += step)
            {
                var v = mask(x0 + dx * t, y0 + dy * t);
                if (v >= 0.5f && prev < 0.5f) return t - step + step * (0.5f - prev) / Math.Max(1e-6f, v - prev);
                prev = v;
            }
            return length;
        }
        float Gap(float x0, float y0, float dx, float dy, float length) =>
            Math.Abs(Edge(Body, x0, y0, dx, dy, length) - Edge(Ring, x0, y0, dx, dy, length));

        var top = Gap(cx, 0, 0, 1, cy);
        var bottom = Gap(cx, h, 0, -1, h - cy);
        var left = Gap(0, cy, 1, 0, cx);
        var right = Gap(w, cy, -1, 0, w - cx);
        var d = 1 / MathF.Sqrt(2);
        var reach = Math.Min(box.W, box.H) / 2 + 8;
        var corners = new[]
        {
            Gap(box.X - 4, box.Y - 4, d, d, reach), Gap(box.X + box.W + 4, box.Y - 4, -d, d, reach),
            Gap(box.X - 4, box.Y + box.H + 4, d, -d, reach), Gap(box.X + box.W + 4, box.Y + box.H + 4, -d, -d, reach),
        }.Max();
        return new OutlineReport(top, bottom, left, right, corners);
    }
}
