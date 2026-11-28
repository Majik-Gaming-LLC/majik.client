using Godot;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Paint;
using static Majik.Client.Game.Theme.Tokens;

namespace Majik.Client.Game.Theme;

/// <summary>
/// The Nightglass surfaces StyleBoxFlat cannot draw (gradients, inset rings, layered soft
/// shadows), painted once by <see cref="Painter"/> from <see cref="Tokens"/> and cached as
/// textures. Card surfaces are painted at twice the logical size so they stay crisp when
/// enlarged; 9-slice boxes (glows, buttons) at 1x, since a StyleBoxTexture draws its margins
/// at texture size.
/// </summary>
public static class Paints
{
    private const int Ss = 2; // texels per logical pixel
    private static readonly Dictionary<string, Texture2D> Cache = new();

    private static Rgba C(string hex, float a = 1f) => Rgba.Hex(hex, a);

    private static Rgba C(Color c) => new(c.R, c.G, c.B, c.A);

    private static Texture2D Make(string key, int w, int h, Func<IEnumerable<Layer>> layers)
    {
        if (Cache.TryGetValue(key, out var t)) return t;
        var img = Painter.Render(w, h, layers());
        var image = Image.CreateFromData(img.Width, img.Height, false, Image.Format.Rgba8, img.Pixels);
        image.GenerateMipmaps();
        t = ImageTexture.CreateFromImage(image);
        Cache[key] = t;
        return t;
    }

    // ── Painted card frame (board E) ─────────────────────────────────────

    /// <summary>The frame body of an imageless card: its colour gradient and a brass hairline.</summary>
    public static Texture2D FrameBody(FrameTint tint, Vector2 size)
    {
        var (w, h) = ((int)size.X * Ss, (int)size.Y * Ss);
        return Make($"body:{tint.Kind}:{tint.Colours}:{w}x{h}", w, h, () =>
        {
            var shape = new Shape(0, 0, w, h, FrameRadius * Ss);
            return
            [
                new Layer(shape, BodyFill(tint)),
                new Layer(shape, new SolidFill(C(FrameHairline)), LayerKind.InsetRing, Width: Ss),
            ];
        });
    }

    private static Fill BodyFill(FrameTint tint)
    {
        Stop[] Two(string a, string b) => [new(0, C(a)), new(1, C(b))];
        switch (tint.Kind)
        {
            case FrameKind.Mono:
                var p = PaintOf(tint.Colours[0]);
                return new LinearFill(160, Two(p.BodyLight, p.BodyDark));
            case FrameKind.Pair:
            case FrameKind.Land when tint.Colours.Length == 2:
                // Mockup .izz: the first colour to 48%, the second from 52% darkening to its deep tone.
                var a = PaintOf(tint.Colours[0]);
                var b = PaintOf(tint.Colours[1]);
                return new LinearFill(160, [new(0, C(a.BodyLight)), new(0.48f, C(a.BodyLight)), new(0.52f, C(b.BodyLight)), new(1, C(b.BodyDark))]);
            case FrameKind.Gold:
                return new LinearFill(160, Two(PaintGold.BodyLight, PaintGold.BodyDark));
            case FrameKind.Land:
                return new LinearFill(160, Two(LandLight, LandDark));
            default:
                return new LinearFill(160, Two(PaintColourless.BodyLight, PaintColourless.BodyDark));
        }
    }

    /// <summary>The art window: a painted gradient in the card's colours stands in for the art.</summary>
    public static Texture2D Art(FrameTint tint, Vector2 size)
    {
        var (w, h) = (Mathf.Max(2, (int)size.X) * Ss, Mathf.Max(2, (int)size.Y) * Ss);
        return Make($"art:{tint.Kind}:{tint.Colours}:{w}x{h}", w, h, () =>
        {
            var shape = new Shape(0, 0, w, h, 7 * Ss);
            return
            [
                new Layer(shape, ArtFill(tint)),
                new Layer(shape, new SolidFill(C("#000000", 0.45f)), LayerKind.InsetRing, Width: Ss),
            ];
        });
    }

    private static Fill ArtFill(FrameTint tint)
    {
        Fill Radial(ColourPaint p) => new RadialFill(p.ArtCx, p.ArtCy, [new(0, C(p.ArtHigh)), new(p.ArtMidAt, C(p.ArtMid)), new(1, C(p.ArtDeep))]);
        switch (tint.Kind)
        {
            case FrameKind.Mono:
                return Radial(PaintOf(tint.Colours[0]));
            case FrameKind.Gold:
                return Radial(PaintGold);
            case FrameKind.Pair:
            case FrameKind.Land when tint.Colours.Length == 2:
            {
                // Mockup .a4: the first colour's light falling into the second's deep tone.
                var a = PaintOf(tint.Colours[0]);
                var b = PaintOf(tint.Colours[1]);
                return new LinearFill(200, [new(0, C(a.LandHigh.Length > 0 ? a.LandHigh : a.ArtHigh)), new(0.45f, C(a.LandMid.Length > 0 ? a.LandMid : a.ArtMid)), new(1, C(b.ArtMid))]);
            }
            case FrameKind.Land:
            {
                // Mockup .a5: a sky in the colour of the mana the land makes, over dark ground.
                var p = tint.Colours.Length == 1 ? PaintOf(tint.Colours[0]) : PaintColourless;
                return new LinearFill(180, [new(0, C(p.LandHigh)), new(0.38f, C(p.LandMid)), new(0.7f, C(LandArtLow)), new(1, C(LandArtFloor))]);
            }
            default:
                return Radial(PaintColourless);
        }
    }

    /// <summary>A card back (hidden cards): deep navy glass with a brass hairline.</summary>
    public static Texture2D CardBack(Vector2 size, float radiusFraction)
    {
        var (w, h) = ((int)size.X * Ss, (int)size.Y * Ss);
        return Make($"back:{w}x{h}", w, h, () =>
        {
            var shape = new Shape(0, 0, w, h, size.X * radiusFraction * Ss);
            var inner = new Shape(7 * Ss, 7 * Ss, w - 14 * Ss, h - 14 * Ss, Mathf.Max(2, size.X * radiusFraction - 5) * Ss);
            return
            [
                new Layer(shape, new RadialFill(0.5f, 0.42f, [new(0, C("#1f3a4c")), new(0.6f, C("#0f1c2a")), new(1, C("#070b12"))])),
                new Layer(shape, new SolidFill(C(FrameHairline)), LayerKind.InsetRing, Width: Ss),
                new Layer(inner, new SolidFill(C(BrassLine)), LayerKind.InsetRing, Width: Ss),
            ];
        });
    }

    // ── Primary button: a lit object (gradient, pale inset ring, dark lip, coloured glow) ──

    /// <summary>Padding round the button's own rect that the glow and lip draw into.</summary>
    public const int ButtonPad = 30;

    /// <summary>A 9-slice style box for the big button: <paramref name="state"/> is normal / hover / pressed.</summary>
    public static StyleBoxTexture PrimaryButton(ButtonPaint paint, string state, int height)
    {
        var radius = height / 2;
        var w = radius * 2 + 40 + ButtonPad * 2;
        var h = (height + ButtonPad * 2);
        var tex = Make($"primary:{paint.Top}:{state}:{height}", w, h, () =>
        {
            var lift = state == "pressed" ? 2 : 4;
            var shape = new Shape(ButtonPad, ButtonPad, w - ButtonPad * 2, height, radius);
            var glow = paint.Glow with { A = paint.Glow.A * (state == "hover" ? 1.35f : state == "pressed" ? 0.6f : 1f) };
            var top = C(paint.Top);
            var mid = C(paint.Mid);
            var bottom = C(paint.Bottom);
            if (state == "hover") (top, mid) = (Lighten(top, 0.08f), Lighten(mid, 0.08f));
            if (state == "pressed") (top, mid, bottom) = (Lighten(top, -0.08f), Lighten(mid, -0.08f), Lighten(bottom, -0.08f));
            return
            [
                new Layer(shape, new SolidFill(C(glow)), LayerKind.Shadow, Blur: 28, Dy: 10),
                new Layer(shape, new SolidFill(C(paint.Lip)), LayerKind.Shadow, Dy: lift),
                new Layer(shape, new LinearFill(180, [new(0, top), new(0.55f, mid), new(1, bottom)])),
                new Layer(shape, new SolidFill(C(paint.Ring)), LayerKind.InsetRing, Width: 2),
            ];
        });
        var box = new StyleBoxTexture { Texture = tex };
        // The round ends keep their shape across; the band between glow edges stretches down,
        // so a button of another height keeps the gradient (its ends turn slightly oval).
        box.TextureMarginLeft = box.TextureMarginRight = (ButtonPad + radius);
        box.TextureMarginTop = box.TextureMarginBottom = (ButtonPad + 4);
        box.SetExpandMarginAll(ButtonPad);
        box.ContentMarginLeft = box.ContentMarginRight = 28;
        box.ContentMarginTop = box.ContentMarginBottom = 10;
        return box;
    }

    private static Rgba Lighten(Rgba c, float k) => k >= 0
        ? new Rgba(c.R + (1 - c.R) * k, c.G + (1 - c.G) * k, c.B + (1 - c.B) * k, c.A)
        : new Rgba(c.R * (1 + k), c.G * (1 + k), c.B * (1 + k), c.A);

    // ── Life sphere ──────────────────────────────────────────────────────

    public const int SpherePad = 30;

    /// <summary>The life total's lit sphere: a radial highlight, a ring, and an outer ring or glow.</summary>
    /// <param name="glow">A soft halo (a prompt's colour); null draws the quiet brass outer ring.</param>
    public static StyleBoxTexture Sphere(bool you, Color ring, int ringWidth, Color? glow, int diameter = 64, bool hover = false)
    {
        var d = diameter * Ss;
        var size = (diameter + SpherePad * 2) * Ss;
        var key = $"sphere:{you}:{ring.ToHtml()}:{ringWidth}:{glow?.ToHtml()}:{diameter}:{hover}";
        var tex = Make(key, size, size, () =>
        {
            var o = SpherePad * Ss;
            var circle = new Shape(o, o, d, d, d / 2f);
            var light = C(you ? SphereYouLight : SphereBotLight);
            var dark = C(you ? SphereYouDark : SphereBotDark);
            if (hover) light = Lighten(light, 0.12f);
            var layers = new List<Layer>();
            if (glow is { } g)
                layers.Add(new Layer(circle, new SolidFill(C(g)), LayerKind.Shadow, Blur: 22 * Ss, Spread: 4 * Ss));
            else
                layers.Add(new Layer(circle, new SolidFill(C(SphereOuterRing)), LayerKind.Shadow, Spread: 5 * Ss));
            layers.Add(new Layer(circle, new SolidFill(C(ring)), LayerKind.Shadow, Spread: ringWidth * Ss));
            layers.Add(new Layer(circle, new RadialFill(0.35f, 0.3f, [new(0, light), new(1, dark)])));
            return layers;
        });
        var box = new StyleBoxTexture { Texture = tex };
        box.SetExpandMarginAll(SpherePad);
        return box;
    }

    // ── Card glow: a crisp ring and a wide soft halo (mockup: 0 0 0 3px ring, 0 0 34px 8px halo) ──

    public const int GlowPad = 48;

    /// <summary>A 9-slice glow round a card of corner <paramref name="radius"/> (canonical pixels).</summary>
    public static StyleBoxTexture Glow(Color ring, Color halo, float radius, int ringWidth, int blur, int spread)
    {
        var r = Mathf.RoundToInt(radius);
        var core = r * 2 + 8;
        var size = (core + GlowPad * 2);
        var tex = Make($"glow:{ring.ToHtml()}:{halo.ToHtml()}:{r}:{ringWidth}:{blur}:{spread}", size, size, () =>
        {
            var shape = new Shape(GlowPad, GlowPad, core, core, r);
            return
            [
                new Layer(shape, new SolidFill(C(halo)), LayerKind.Shadow, Blur: blur, Spread: spread),
                new Layer(shape, new SolidFill(C(ring)), LayerKind.Shadow, Spread: ringWidth),
            ];
        });
        var box = new StyleBoxTexture { Texture = tex, DrawCenter = false };
        box.TextureMarginLeft = box.TextureMarginRight = box.TextureMarginTop = box.TextureMarginBottom = (GlowPad + r);
        box.SetExpandMarginAll(GlowPad);
        return box;
    }
}
