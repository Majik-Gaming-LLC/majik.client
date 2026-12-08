using Godot;
using Majik.Client.Ui.Paint;

namespace Majik.Client.Game.Theme;

/// <summary>
/// The one button component (#28): a style box that paints a <see cref="ButtonLook"/> in one
/// state at the button's exact size in device pixels (no 9-slice stretching), so the fill, the
/// lip and the ring come from one outline and the ring's outer edge is the button's edge at any
/// size, window scale or sub-pixel position. <see cref="Focus"/> paints only the keyboard focus
/// ring: the same shape, <see cref="ButtonSkin.FocusGap"/> outside it.
/// </summary>
public partial class ButtonBox : StyleBox
{
    private static readonly Dictionary<string, ImageTexture> Cache = new();

    public ButtonBox() : this(Tokens.Buttons.Secondary, ButtonState.Rest, "button") { }

    public ButtonBox(ButtonLook look, ButtonState state, string name, bool focus = false)
    {
        Look = look;
        State = state;
        Name = name;
        Focus = focus;
    }

    public ButtonLook Look { get; }
    public ButtonState State { get; }

    /// <summary>The variant's name (cache key, audit).</summary>
    public string Name { get; }

    public bool Focus { get; }

    /// <summary>Device pixels per logical pixel: the window's stretch (and UI scale).</summary>
    public static float DeviceScale =>
        Engine.GetMainLoop() is SceneTree tree ? Math.Max(0.1f, tree.Root.GetFinalTransform().Scale.X) : 1f;

    private float Pad(float k) => MathF.Ceiling(Math.Max(Look.GlowBlur * 1.6f, ButtonSkin.FocusGap + ButtonSkin.FocusWidth + 2) * k) + 2;

    public override Rect2 _GetDrawRect(Rect2 rect)
    {
        var p = Pad(DeviceScale) / DeviceScale;
        return rect.Grow(p);
    }

    public override void _Draw(Rid toCanvasItem, Rect2 rect)
    {
        if (rect.Size.X <= 0 || rect.Size.Y <= 0) return;
        var k = DeviceScale;
        var pad = Pad(k);
        var w = rect.Size.X;
        var h = rect.Size.Y;
        var tw = (int)MathF.Ceiling(w * k + pad * 2);
        var th = (int)MathF.Ceiling(h * k + pad * 2);
        var key = $"{Name}:{State}:{Focus}:{w * k:0.00}x{h * k:0.00}";
        if (!Cache.TryGetValue(key, out var tex))
        {
            IEnumerable<Layer> layers = Focus
                ? [ButtonSkin.FocusLayer(Look, w, h, k, pad, ToRgba(Tokens.Focus))]
                : ButtonSkin.Layers(Look, State, w, h, k, pad);
            var img = Painter.Render(tw, th, layers);
            using var image = Image.CreateFromData(img.Width, img.Height, false, Image.Format.Rgba8, img.Pixels);
            tex = ImageTexture.CreateFromImage(image);
            if (Cache.Count > 600) Cache.Clear();
            Cache[key] = tex;
        }
        // The texture's pixels map one-to-one to device pixels; its button rect starts pad in.
        var dest = new Rect2(rect.Position - new Vector2(pad, pad) / k, new Vector2(tw, th) / k);
        RenderingServer.CanvasItemAddTextureRect(toCanvasItem, dest, tex.GetRid());
    }

    /// <summary>The drawn shape inside <paramref name="rect"/> (logical px): the visual height may be less than the hit area.</summary>
    public Rect2 ShapeRect(Rect2 rect)
    {
        var g = ButtonSkin.Geometry(Look, ButtonState.Rest, rect.Size.X, rect.Size.Y, 1);
        return new Rect2(rect.Position + new Vector2(g.Outer.X, g.Outer.Y), new Vector2(g.Outer.W, g.Outer.H));
    }

    public static Rgba ToRgba(Color c) => new(c.R, c.G, c.B, c.A);
}
