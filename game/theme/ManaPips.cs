using Godot;
using Majik.Client.Ui.Board;

namespace Majik.Client.Game.Theme;

/// <summary>Mana symbols drawn as coloured pips from theme tokens (no image assets): a circle in
/// the symbol's colour (split for a hybrid) with its number or letter. Display only.</summary>
public partial class ManaPips : Control
{
    private IReadOnlyList<ManaSymbol> _symbols = [];
    private float _size = 14;

    public ManaPips()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>The pip letters' font instead of <see cref="NightglassTheme.PipFont"/> (the preview's MSDF copy, #77).</summary>
    public Font? PipFont { get; set; }

    /// <summary>Pip diameter in pixels.</summary>
    public float PipSize
    {
        get => _size;
        set { _size = value; Refresh(); }
    }

    /// <summary>The cost in mana notation ("{1}{U}{R}"); empty shows nothing.</summary>
    public void SetCost(string? cost)
    {
        _symbols = ManaSymbols.Parse(cost);
        Refresh();
    }

    private void Refresh()
    {
        CustomMinimumSize = _symbols.Count == 0 ? Vector2.Zero : new Vector2(WidthOf(_symbols, _size), _size);
        QueueRedraw();
    }

    private static float SlotOf(ManaSymbol s, float size) => (s.IsSeparator ? size * 0.9f : size) + 2;

    private static float WidthOf(IReadOnlyList<ManaSymbol> symbols, float size) => symbols.Sum(s => SlotOf(s, size)) - 2;

    public override void _Draw()
    {
        var font = GetThemeDefaultFont();
        var y = (Size.Y - _size) / 2;
        var x = 0f;
        foreach (var s in _symbols)
        {
            var slot = SlotOf(s, _size);
            if (s.IsSeparator)
            {
                // The split card's "//" between halves: plain text, not a pip.
                var f = PipFont ?? NightglassTheme.PipFont ?? font;
                var fontSize = Mathf.RoundToInt(_size * 0.8f);
                var w = f.GetStringSize("//", HorizontalAlignment.Left, -1, fontSize);
                var baseline = y + _size / 2 + (f.GetAscent(fontSize) - f.GetDescent(fontSize)) / 2;
                DrawString(f, new Vector2(x + (slot - 2 - w.X) / 2, baseline), "//", HorizontalAlignment.Left, -1, fontSize, Tokens.ManaGeneric);
            }
            else DrawPip(this, font, s, new Vector2(x + _size / 2, y + _size / 2), _size, PipFont);
            x += slot;
        }
    }

    public static Color ColourOf(char c) => c switch
    {
        'W' => Tokens.ManaW,
        'U' => Tokens.ManaU,
        'B' => Tokens.ManaB,
        'R' => Tokens.ManaR,
        'G' => Tokens.ManaG,
        _ => Tokens.ManaGeneric,
    };

    /// <summary>One pip centred at <paramref name="c"/>.</summary>
    public static void DrawPip(CanvasItem on, Font font, ManaSymbol s, Vector2 c, float size, Font? pipFont = null)
    {
        font = pipFont ?? NightglassTheme.PipFont ?? font;
        var r = size / 2;
        on.DrawCircle(c, r + 0.8f, Tokens.ManaRim, true, -1, true);
        if (s.Colours.Length >= 2)
        {
            // Hybrid: the two colours split along the diagonal.
            on.DrawColoredPolygon(HalfDisc(c, r, Mathf.Pi * 0.75f), ColourOf(s.Colours[0]));
            on.DrawColoredPolygon(HalfDisc(c, r, -Mathf.Pi * 0.25f), ColourOf(s.Colours[1]));
        }
        else on.DrawCircle(c, r, s.Colours.Length == 1 ? ColourOf(s.Colours[0]) : Tokens.ManaGeneric, true, -1, true);
        // A coloured pip carries its letter, as in the mockup (.pip: 10 px bold on a 16 px disc).
        var label = s.Label.Length > 0 ? s.Label : s.Colours.Length == 1 ? s.Colours[0].ToString() : "";
        if (label.Length == 0) return;
        var fontSize = Mathf.RoundToInt(size * (label.Length > 1 ? 0.62f : 0.66f));
        var w = font.GetStringSize(label, HorizontalAlignment.Left, -1, fontSize);
        var baseline = c.Y + (font.GetAscent(fontSize) - font.GetDescent(fontSize)) / 2;
        on.DrawString(font, new Vector2(c.X - w.X / 2, baseline), label, HorizontalAlignment.Left, -1, fontSize, Tokens.ManaInk);
    }

    private static Vector2[] HalfDisc(Vector2 c, float r, float from)
    {
        const int n = 16;
        var points = new Vector2[n + 1];
        for (var i = 0; i <= n; i++)
        {
            var a = from + Mathf.Pi * i / n;
            points[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        return points;
    }
}

/// <summary>Mana symbols inside BBCode text (the log): each symbol becomes a small coloured chip
/// with its letter or number, from the same tokens as <see cref="ManaPips"/>.</summary>
public static class ManaBbcode
{
    /// <summary>Replace every "{X}" in already-escaped BBCode text with a chip.</summary>
    public static string Pips(string bbcode) => Pips(bbcode, Tokens.LogPip);

    /// <summary>As <see cref="Pips(string)"/>, with round pips <paramref name="size"/> px across.</summary>
    public static string Pips(string bbcode, int size)
    {
        var segments = ManaSymbols.Segments(bbcode);
        if (segments.All(s => s.Symbol == null)) return bbcode;
        var sb = new System.Text.StringBuilder();
        foreach (var seg in segments)
        {
            if (seg.Text != null) { sb.Append(seg.Text); continue; }
            var s = seg.Symbol!;
            // The same round pip as on cards, as an inline image (a bgcolor chip is square).
            if (PipTextures.PathFor(s) is { } path)
            {
                sb.Append($"[img={size}x{size}]{path}[/img]");
                continue;
            }
            var fill = s.Colours.Length >= 1 ? ManaPips.ColourOf(s.Colours[0]) : Tokens.ManaGeneric;
            var label = s.Label.Length > 0 ? s.Label : s.Text.ToUpperInvariant().Replace("/", "");
            sb.Append($"[bgcolor=#{fill.ToHtml(false)}][color=#{Tokens.ManaInk.ToHtml(false)}] {label} [/color][/bgcolor]");
        }
        return sb.ToString();
    }
}

/// <summary>One rendered pip texture per mana symbol, for inline images in BBCode (the log). Each is
/// a small SubViewport drawing a <see cref="ManaPips"/>, registered under a resource path so
/// RichTextLabel's [img] finds it in the resource cache.</summary>
public static class PipTextures
{
    private const int Px = 32; // rendered at 2x the log size, drawn smaller
    private static readonly Dictionary<string, string> Paths = new();

    public static string? PathFor(ManaSymbol symbol)
    {
        ArgumentNullException.ThrowIfNull(symbol);
        if (Paths.TryGetValue(symbol.Text, out var known)) return known;
        if (Engine.GetMainLoop() is not SceneTree { Root: { } root }) return null;
        var vp = new SubViewport { Size = new Vector2I(Px, Px), TransparentBg = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        var pips = new ManaPips { PipSize = Px - 2, Position = new Vector2(1, 1), Size = new Vector2(Px - 2, Px - 2) };
        pips.SetCost("{" + symbol.Text + "}");
        vp.AddChild(pips);
        root.CallDeferred(Node.MethodName.AddChild, vp);
        var texture = vp.GetTexture();
        var path = $"res://__generated/pip_{Paths.Count}.tres";
        texture.TakeOverPath(path);
        Paths[symbol.Text] = path;
        return path;
    }
}
