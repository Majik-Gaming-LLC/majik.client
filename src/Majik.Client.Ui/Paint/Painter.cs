using Majik.Client.Ui.Imaging;

namespace Majik.Client.Ui.Paint;

/// <summary>A colour with straight (not premultiplied) alpha, components 0..1.</summary>
public readonly record struct Rgba(float R, float G, float B, float A = 1f)
{
    /// <summary>"#rrggbb" with an optional alpha.</summary>
    public static Rgba Hex(string hex, float alpha = 1f)
    {
        ArgumentNullException.ThrowIfNull(hex);
        var s = hex.TrimStart('#');
        if (s.Length != 6) throw new FormatException($"expected #rrggbb, got {hex}");
        var v = Convert.ToInt32(s, 16);
        return new Rgba(((v >> 16) & 0xff) / 255f, ((v >> 8) & 0xff) / 255f, (v & 0xff) / 255f, alpha);
    }

    public Rgba WithAlpha(float alpha) => this with { A = alpha };
}

/// <summary>A gradient stop: position 0..1 along the gradient, and its colour.</summary>
public readonly record struct Stop(float At, Rgba Colour);

/// <summary>How a layer's shape is coloured. Gradient positions are relative to the shape's box.</summary>
public abstract record Fill
{
    internal abstract Rgba At(float x, float y, Shape box);

    internal static Rgba Sample(IReadOnlyList<Stop> stops, float t)
    {
        if (stops.Count == 0) return default;
        if (t <= stops[0].At) return stops[0].Colour;
        for (var i = 1; i < stops.Count; i++)
        {
            if (t > stops[i].At) continue;
            var a = stops[i - 1];
            var b = stops[i];
            var span = b.At - a.At;
            var k = span <= 1e-6f ? 1f : (t - a.At) / span;
            // Premultiplied interpolation, as CSS does.
            var pa = a.Colour.A * (1 - k);
            var pb = b.Colour.A * k;
            var alpha = pa + pb;
            if (alpha <= 1e-6f) return new Rgba(0, 0, 0, 0);
            return new Rgba(
                (a.Colour.R * pa + b.Colour.R * pb) / alpha,
                (a.Colour.G * pa + b.Colour.G * pb) / alpha,
                (a.Colour.B * pa + b.Colour.B * pb) / alpha,
                alpha);
        }
        return stops[^1].Colour;
    }
}

public sealed record SolidFill(Rgba Colour) : Fill
{
    internal override Rgba At(float x, float y, Shape box) => Colour;
}

/// <summary>CSS <c>linear-gradient(&lt;angle&gt;deg, ...)</c>: 180 runs top to bottom, 90 left to right.</summary>
public sealed record LinearFill(float AngleDegrees, IReadOnlyList<Stop> Stops) : Fill
{
    internal override Rgba At(float x, float y, Shape box)
    {
        var a = AngleDegrees * MathF.PI / 180f;
        var dx = MathF.Sin(a);
        var dy = -MathF.Cos(a);
        var length = MathF.Abs(box.W * dx) + MathF.Abs(box.H * dy);
        var cx = box.X + box.W / 2;
        var cy = box.Y + box.H / 2;
        var t = length <= 0 ? 0 : ((x - cx) * dx + (y - cy) * dy) / length + 0.5f;
        return Sample(Stops, t);
    }
}

/// <summary>CSS <c>radial-gradient(circle at cx cy, ...)</c> (farthest-corner) or, with radii,
/// <c>radial-gradient(ellipse rx ry at cx cy, ...)</c>. Centre as fractions of the box.</summary>
public sealed record RadialFill(float Cx, float Cy, IReadOnlyList<Stop> Stops, float Rx = 0, float Ry = 0) : Fill
{
    internal override Rgba At(float x, float y, Shape box)
    {
        var cx = box.X + box.W * Cx;
        var cy = box.Y + box.H * Cy;
        float rx = Rx, ry = Ry;
        if (rx <= 0 || ry <= 0)
        {
            var fx = MathF.Max(cx - box.X, box.X + box.W - cx);
            var fy = MathF.Max(cy - box.Y, box.Y + box.H - cy);
            rx = ry = MathF.Sqrt(fx * fx + fy * fy);
        }
        var u = (x - cx) / rx;
        var v = (y - cy) / ry;
        return Sample(Stops, MathF.Sqrt(u * u + v * v));
    }
}

/// <summary>A rounded rectangle in pixels (a circle when the radius is half a square's side).</summary>
public sealed record Shape(float X, float Y, float W, float H, float Radius)
{
    /// <summary>Signed distance from the edge: negative inside.</summary>
    internal float Distance(float px, float py)
    {
        var r = MathF.Min(Radius, MathF.Min(W, H) / 2);
        var qx = MathF.Abs(px - (X + W / 2)) - (W / 2 - r);
        var qy = MathF.Abs(py - (Y + H / 2)) - (H / 2 - r);
        var ox = MathF.Max(qx, 0);
        var oy = MathF.Max(qy, 0);
        return MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(qx, qy), 0) - r;
    }
}

public enum LayerKind
{
    /// <summary>The inside of the shape.</summary>
    Fill,

    /// <summary>A band <c>Width</c> pixels wide just inside the edge (CSS <c>inset 0 0 0 Wpx</c>).</summary>
    InsetRing,

    /// <summary>The shape moved by (Dx, Dy), grown by Spread and blurred by Blur (CSS box-shadow).</summary>
    Shadow,
}

/// <summary>One painted layer, composited over the ones before it.</summary>
public sealed record Layer(Shape Shape, Fill Fill, LayerKind Kind = LayerKind.Fill, float Width = 0, float Blur = 0,
    float Spread = 0, float Dx = 0, float Dy = 0)
{
    /// <summary>Shapes the layer is cut to (it shows only inside all of them).</summary>
    public IReadOnlyList<Shape>? Clips { get; init; }
}

/// <summary>
/// A tiny CPU painter for the Nightglass surfaces CSS draws and Godot's StyleBoxFlat cannot
/// (gradients, inset rings, soft multi-layer shadows). Godot-free so it is tested; the game turns
/// the result into cached textures.
/// </summary>
public static class Painter
{
    public static RgbaImage Render(int width, int height, IEnumerable<Layer> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        var list = layers.ToList();
        var buf = new float[width * height * 4]; // premultiplied
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var px = x + 0.5f;
            var py = y + 0.5f;
            float r = 0, g = 0, b = 0, a = 0;
            foreach (var l in list)
            {
                var cover = Coverage(l, px, py);
                if (cover <= 0) continue;
                var c = l.Fill.At(px - l.Dx, py - l.Dy, l.Shape);
                var sa = c.A * cover;
                r = c.R * sa + r * (1 - sa);
                g = c.G * sa + g * (1 - sa);
                b = c.B * sa + b * (1 - sa);
                a = sa + a * (1 - sa);
            }
            var i = (y * width + x) * 4;
            buf[i] = r; buf[i + 1] = g; buf[i + 2] = b; buf[i + 3] = a;
        }
        var img = new RgbaImage(width, height);
        for (var i = 0; i < width * height; i++)
        {
            var a = buf[i * 4 + 3];
            img.Pixels[i * 4 + 3] = Byte(a);
            if (a <= 0) continue;
            img.Pixels[i * 4] = Byte(buf[i * 4] / a);
            img.Pixels[i * 4 + 1] = Byte(buf[i * 4 + 1] / a);
            img.Pixels[i * 4 + 2] = Byte(buf[i * 4 + 2] / a);
        }
        return img;
    }

    private static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);

    internal static float Coverage(Layer l, float px, float py)
    {
        var c = Unclipped(l, px, py);
        if (l.Clips is { } clips && c > 0)
            foreach (var s in clips) c = Math.Min(c, Clamp01(0.5f - s.Distance(px, py)));
        return c;
    }

    private static float Unclipped(Layer l, float px, float py)
    {
        switch (l.Kind)
        {
            case LayerKind.InsetRing:
            {
                var d = l.Shape.Distance(px, py);
                return Clamp01(0.5f - d) * Clamp01(d + l.Width + 0.5f);
            }
            case LayerKind.Shadow:
            {
                var d = l.Shape.Distance(px - l.Dx, py - l.Dy) - l.Spread;
                return l.Blur <= 0 ? Clamp01(0.5f - d) : Gaussian(d, l.Blur / 2);
            }
            default:
            {
                var d = l.Shape.Distance(px, py) - l.Spread;
                return l.Blur <= 0 ? Clamp01(0.5f - d) : Gaussian(d, l.Blur / 2);
            }
        }
    }

    private static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

    // Coverage of an edge blurred by a Gaussian of deviation sigma, d pixels outside it.
    private static float Gaussian(float d, float sigma) => 0.5f * (1 - Erf(d / (sigma * MathF.Sqrt(2))));

    private static float Erf(float x)
    {
        // Abramowitz and Stegun 7.1.26 (|error| < 1.5e-7).
        var s = MathF.Sign(x);
        x = MathF.Abs(x);
        var t = 1 / (1 + 0.3275911f * x);
        var y = 1 - (((((1.061405429f * t - 1.453152027f) * t) + 1.421413741f) * t - 0.284496736f) * t + 0.254829592f) * t * MathF.Exp(-x * x);
        return s * y;
    }
}
