namespace Majik.Client.Ui.Audit;

/// <summary>A colour with straight (non-premultiplied) alpha, channels 0-1 (Godot-free stand-in for <c>Color</c>).</summary>
public readonly record struct Rgba(float R, float G, float B, float A = 1f)
{
    public static Rgba FromHex(int rgb, float a = 1f) =>
        new(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, a);

    /// <summary>This colour drawn over <paramref name="below"/> (source-over); the result is opaque
    /// when <paramref name="below"/> is.</summary>
    public Rgba Over(Rgba below)
    {
        var a = A + below.A * (1 - A);
        if (a <= 0) return new Rgba(0, 0, 0, 0);
        var ta = A;
        float Mix(float top, float bottom) => (top * ta + bottom * below.A * (1 - ta)) / a;
        return new Rgba(Mix(R, below.R), Mix(G, below.G), Mix(B, below.B), a);
    }

    public override string ToString() =>
        $"#{(int)MathF.Round(R * 255):x2}{(int)MathF.Round(G * 255):x2}{(int)MathF.Round(B * 255):x2}{(A < 1 ? $"@{A:0.##}" : "")}";
}

/// <summary>WCAG 2.x contrast (relative luminance of sRGB colours).</summary>
public static class Contrast
{
    /// <summary>Body text needs 4.5:1, large text 3:1 (WCAG 2.x 1.4.3).</summary>
    public const double Body = 4.5, Large = 3.0;

    /// <summary>Large text: at least 24 px (18 pt) at the base size.</summary>
    public const float LargeFontPx = 24f;

    public static double Luminance(Rgba c)
    {
        static double Lin(float v) => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>Contrast of <paramref name="text"/> drawn over an opaque <paramref name="background"/>
    /// (a translucent text colour is first composited over it).</summary>
    public static double Ratio(Rgba text, Rgba background)
    {
        var fg = text.A < 1 ? text.Over(background) : text;
        var a = Luminance(fg);
        var b = Luminance(background);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Layers drawn bottom first, composited into one opaque colour.</summary>
    public static Rgba Composite(Rgba opaqueBase, IEnumerable<Rgba> layersBottomFirst)
    {
        var c = opaqueBase with { A = 1 };
        foreach (var layer in layersBottomFirst) c = layer.Over(c);
        return c;
    }

    public static double Required(float fontPx) => fontPx >= LargeFontPx ? Large : Body;
}
