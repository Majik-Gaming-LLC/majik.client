using Godot;
using FileAccess = Godot.FileAccess;
using static Majik.Client.Game.Theme.Tokens;
using GTheme = Godot.Theme;

namespace Majik.Client.Game.Theme;

/// <summary>
/// Builds the one <see cref="Godot.Theme"/> resource the whole client uses, from
/// <see cref="Tokens"/>. Controls pick a look with <see cref="Control.ThemeTypeVariation"/>
/// (the names in <see cref="V"/>), never with per-node overrides.
/// <para>Fonts: drop the SIL OFL files listed in <see cref="FontFiles"/> into
/// <c>game/assets/fonts/</c> and they are used; until then Godot's default font is used.</para>
/// </summary>
public static class NightglassTheme
{
    /// <summary>Theme type variation names.</summary>
    public static class V
    {
        public const string Eyebrow = "Eyebrow";
        public const string Hero = "HeroLabel";
        public const string Title = "TitleLabel";
        public const string ResultTitle = "ResultLabel";
        public const string ResultDefeat = "ResultDefeatLabel";
        public const string ResultDraw = "ResultDrawLabel";
        public const string Line = "LineLabel";
        public const string DamageNumber = "DamageNumberLabel";
        public const string Heading = "HeadingLabel";
        public const string ModalTitle = "ModalTitleLabel";
        public const string Sub = "SubLabel";
        public const string Muted = "MutedLabel";
        public const string Small = "SmallLabel";
        public const string Warning = "WarningLabel";
        public const string Life = "LifeLabel";
        public const string Badge = "BadgeLabel";
        public const string CardName = "CardNameLabel";
        public const string CardText = "CardTextLabel";
        public const string CardCost = "CardCostLabel";
        public const string CardType = "CardTypeLabel";
        public const string CardBig = "CardBigLabel";
        public const string Tag = "TagLabel";
        public const string DeckName = "DeckNameLabel";

        public const string Primary = "PrimaryButton";
        public const string Attack = "AttackButton";
        public const string Block = "BlockButton";
        public const string Secondary = "SecondaryButton";
        public const string Off = "OffButton";
        public const string Stop = "StopToggle";
        public const string Zone = "ZoneButton";
        public const string Row = "RowButton";
        public const string Tile = "TileButton";
        public const string Chip = "ChipButton";
        public const string LifeRing = "LifeRingButton";

        public const string Glass = "GlassPanel";
        public const string Log = "LogPanel";
        public const string Info = "InfoPanel";
        public const string Well = "WellPanel";
        public const string BadgePanel = "BadgePanel";
        public const string TextFrame = "TextFramePanel";
        public const string Pill = "PillPanel";
        public const string FrameBar = "FrameBarPanel";
        public const string FrameText = "FrameTextPanel";
    }

    /// <summary>Optional font files (SIL OFL) looked for under <c>res://assets/fonts/</c>.</summary>
    public static readonly string[] FontFiles =
        ["Inter-Regular.ttf", "Inter-SemiBold.ttf", "Marcellus-Regular.ttf", "MarcellusSC-Regular.ttf"];

    /// <summary>The pip letters' font (mockup: font 700 10px Inter); null before the theme is built.</summary>
    public static Font? PipFont { get; private set; }

    public static GTheme Build()
    {
        var t = new GTheme { DefaultFontSize = FontUi };
        var ui = LoadFont("Inter-Regular.ttf");
        var uiBold = LoadFont("Inter-SemiBold.ttf") ?? ui;
        PipFont = uiBold;
        var serif = LoadFont("Marcellus-Regular.ttf");
        var serifSc = LoadFont("MarcellusSC-Regular.ttf") ?? serif;
        if (ui != null) t.DefaultFont = ui;
        Font? caps = serifSc == null ? null : new FontVariation { BaseFont = serifSc, SpacingGlyph = 1 };

        // ── Labels ───────────────────────────────────────────────────────
        t.SetColor("font_color", "Label", Text);
        t.SetColor("font_shadow_color", "Label", new Color(0, 0, 0, 0));
        Label(t, V.Eyebrow, Brass, 14, caps);
        Label(t, V.Hero, Text, FontHero, serif);
        Label(t, V.Title, Text, FontTitle, serif);
        // The glow behind the word is a soft halo the screen paints (a label shadow cannot blur).
        foreach (var (name, ink) in new[] { (V.ResultTitle, VictoryInk), (V.ResultDefeat, DefeatInk), (V.ResultDraw, DrawInk) })
            Label(t, name, ink, FontResult, caps);
        Label(t, V.Line, Text, 15, null);
        Label(t, V.Heading, Text, FontHeading, serif);
        t.SetColor("font_shadow_color", V.Heading, new Color(0, 0, 0, 0.7f));
        t.SetConstant("shadow_offset_y", V.Heading, 2);
        Label(t, V.ModalTitle, Text, FontModalTitle, serif);
        Label(t, V.Sub, TextSub, FontUi, null);
        Label(t, V.Muted, TextFaint, FontBodyMin, null);
        Label(t, V.Small, TextSoft, FontBodyMin, null);
        Label(t, V.Warning, Danger, FontUi, uiBold);
        Label(t, V.Life, Text, FontLife, serif);
        Label(t, V.Badge, Rgb(0xfff6e6), 16, serif);
        // The painted frame (mockup .nm): Marcellus name, Inter type line and rules text.
        Label(t, V.CardName, FrameInk, 13, serif);
        Label(t, V.CardCost, Brass, 12, uiBold);
        Label(t, V.CardType, TextSoft, 12, null);
        Label(t, V.CardText, FrameInk, 11, null);
        Label(t, V.CardBig, Text, 22, serif);
        Label(t, V.Tag, Rgb(0x2a0f06), 13, caps);
        Label(t, V.DeckName, Text, DeckNameSize, serif);
        Label(t, V.DamageNumber, DamageNumberInk, DamageNumberSize, serif);
        t.SetColor("font_outline_color", V.DamageNumber, DamageNumberOutlineInk);
        t.SetConstant("outline_size", V.DamageNumber, DamageNumberOutline);

        t.SetColor("default_color", "RichTextLabel", TextSoft);
        t.SetFontSize("normal_font_size", "RichTextLabel", FontBodyMin);
        t.SetFontSize("bold_font_size", "RichTextLabel", FontBodyMin);
        if (uiBold != null) t.SetFont("bold_font", "RichTextLabel", uiBold);

        // ── Buttons ──────────────────────────────────────────────────────
        // Default Button = the secondary pill.
        Pill(t, "Button", ButtonSurface, BrassLine, TextSoft, 12, PillHeight / 2, null);
        t.SetTypeVariation(V.Secondary, "Button");
        Pill(t, V.Secondary, ButtonSurface, BrassLineStrong, Text, 15, 26, null);
        Pill(t, V.Off, new Color(0, 0, 0, 0), new Color(1f, 0.886f, 0.667f, 0.18f), TextFaint, 15, 26, null);
        Pill(t, V.Stop, ButtonSurface, BrassLine, TextMuted, 11, 22, null);
        Pill(t, V.Zone, ButtonSurface, BrassLine, TextSoft, 11, 8, null);
        Pill(t, V.Row, ButtonSurface, BrassLine, Text, 14, 14, null, align: true);
        Pill(t, V.Tile, new Color(0.03f, 0.055f, 0.094f, 0.7f), new Color(1f, 0.886f, 0.667f, 0.25f), Text, 20, 14, serif, align: true);
        Pill(t, V.Chip, ButtonSurface, BrassLine, TextSoft, 13, 22, null);
        Pill(t, V.LifeRing, TableMid, Brass, Text, FontLife, 32, serif);
        t.SetColor("font_hover_color", V.LifeRing, Text);
        t.SetColor("font_pressed_color", V.LifeRing, Text);
        t.SetColor("font_disabled_color", V.LifeRing, Text);
        // Toggled-on stop / chip / tile: bright border.
        foreach (var type in new[] { V.Stop, V.Chip })
        {
            var on = Box(ButtonSurface, Text, 1, 22);
            // The same padding as the chip at rest, so pressing it never narrows it.
            on.ContentMarginLeft = on.ContentMarginRight = 16;
            on.ContentMarginTop = on.ContentMarginBottom = 6;
            on.ContentMarginLeft = on.ContentMarginRight = 16;
            on.ContentMarginTop = on.ContentMarginBottom = 6;
            t.SetStylebox("pressed", type, on);
            t.SetStylebox("hover_pressed", type, on);
            t.SetColor("font_pressed_color", type, Text);
            t.SetColor("font_hover_pressed_color", type, Text);
        }
        var tileOn = Box(new Color(0.118f, 0.102f, 0.055f, 0.75f), Gold, 2, 14, GoldGlow with { A = 0.4f }, 24);
        tileOn.SetContentMarginAll(16);
        t.SetStylebox("pressed", V.Tile, tileOn);
        t.SetStylebox("hover_pressed", V.Tile, tileOn);
        t.SetColor("font_pressed_color", V.Tile, Text);
        t.SetColor("font_hover_pressed_color", V.Tile, Text);

        Font? buttonCaps = serifSc == null ? null : new FontVariation { BaseFont = serifSc, SpacingGlyph = 2 };
        Primary(t, V.Primary, PrimaryGold, TextOnGold, buttonCaps);
        Primary(t, V.Attack, PrimaryEmber, TextOnEmber, buttonCaps);
        Primary(t, V.Block, PrimaryGreen, TextOnGreen, buttonCaps);

        // ── Panels ───────────────────────────────────────────────────────
        t.SetStylebox("panel", "PanelContainer", new StyleBoxEmpty());
        Panel(t, V.Glass, Box(SurfaceStrong, new Color(1f, 0.886f, 0.667f, 0.3f), 1, 20, new Color(0, 0, 0, 0.7f), 40), 28);
        Panel(t, V.Log, Box(Surface, new Color(1f, 0.886f, 0.667f, 0.22f), 1, 12), LogMargin);
        Panel(t, V.Info, Box(new Color(0.024f, 0.039f, 0.071f, 0.7f), new Color(1f, 0.886f, 0.667f, 0.25f), 1, 12), 12);
        Panel(t, V.Well, Box(new Color(0, 0, 0, 0.18f), new Color(1f, 0.886f, 0.667f, 0.35f), 1, 14), 12);
        Panel(t, V.BadgePanel, Box(CardBack, new Color(1f, 0.886f, 0.667f, 0.7f), 1, 8, new Color(0, 0, 0, 0.6f), 6), 1, 8);
        Panel(t, V.TextFrame, Box(Rgb(0x111925), new Color(1f, 0.886f, 0.667f, 0.55f), 2, 7), 7);
        Panel(t, V.Pill, Box(Brass, Brass, 0, 99), 1, 8);
        var bar = Box(FrameBar, FrameBar, 0, 7);
        Panel(t, V.FrameBar, bar, 4, 8);
        Panel(t, V.FrameText, Box(FrameBar with { A = 0.62f }, FrameBar, 0, 6), 5, 7);

        // ── Inputs ───────────────────────────────────────────────────────
        var field = Box(ButtonSurface, BrassLine, 1, 22);
        field.ContentMarginLeft = field.ContentMarginRight = 18;
        field.ContentMarginTop = field.ContentMarginBottom = 10;
        t.SetStylebox("normal", "LineEdit", field);
        t.SetStylebox("read_only", "LineEdit", field);
        t.SetStylebox("focus", "LineEdit", FocusRing(22));
        t.SetColor("font_color", "LineEdit", Text);
        t.SetColor("font_placeholder_color", "LineEdit", TextMuted);
        t.SetColor("caret_color", "LineEdit", Brass);
        t.SetFontSize("font_size", "LineEdit", 14);

        t.SetStylebox("panel", "PopupMenu", Box(SurfaceStrong, BrassLineStrong, 1, 10));
        t.SetStylebox("hover", "PopupMenu", Box(ButtonSurfaceHover, Gold, 1, 6));
        t.SetColor("font_color", "PopupMenu", Text);
        t.SetColor("font_hover_color", "PopupMenu", Gold);
        t.SetFontSize("font_size", "PopupMenu", 14);
        t.SetConstant("v_separation", "PopupMenu", 10);

        t.SetStylebox("panel", "TooltipPanel", Box(SurfaceStrong, BrassLineStrong, 1, 8));
        t.SetColor("font_color", "TooltipLabel", Text);

        t.SetStylebox("panel", "ScrollContainer", new StyleBoxEmpty());
        // Mana chips are [bgcolor] runs: no highlight padding, or a chip covers the commas and
        // spaces beside it.
        t.SetConstant("text_highlight_h_padding", "RichTextLabel", 0);
        t.SetConstant("text_highlight_v_padding", "RichTextLabel", 1);
        t.SetStylebox("scroll", "VScrollBar", Box(new Color(0, 0, 0, 0.2f), new Color(0, 0, 0, 0), 0, 4));
        t.SetStylebox("grabber", "VScrollBar", Box(BrassLine, BrassLine, 0, 4));
        t.SetStylebox("grabber_highlight", "VScrollBar", Box(BrassLineStrong, BrassLineStrong, 0, 4));
        t.SetStylebox("grabber_pressed", "VScrollBar", Box(Brass, Brass, 0, 4));
        t.SetStylebox("scroll", "HScrollBar", Box(new Color(0, 0, 0, 0.2f), new Color(0, 0, 0, 0), 0, 4));
        t.SetStylebox("grabber", "HScrollBar", Box(BrassLine, BrassLine, 0, 4));
        t.SetStylebox("grabber_highlight", "HScrollBar", Box(BrassLineStrong, BrassLineStrong, 0, 4));
        t.SetStylebox("grabber_pressed", "HScrollBar", Box(Brass, Brass, 0, 4));

        t.SetColor("font_color", "CheckButton", Text);
        t.SetColor("font_hover_color", "CheckButton", Text);
        t.SetColor("font_pressed_color", "CheckButton", Text);
        t.SetColor("font_hover_pressed_color", "CheckButton", Text);
        t.SetColor("font_focus_color", "CheckButton", Text);
        t.SetFontSize("font_size", "CheckButton", 15);
        t.SetStylebox("focus", "CheckButton", FocusRing(8));
        foreach (var s in new[] { "normal", "hover", "pressed", "hover_pressed" })
            t.SetStylebox(s, "CheckButton", new StyleBoxEmpty());
        return t;
    }

    /// <summary>The 3 px outside ring and soft glow that marks a card.</summary>
    public static StyleBoxFlat Glow(Color ring, Color glow, float cardWidth, int ringWidth = RingWidth, int glowSize = GlowSize)
    {
        var radius = (int)Mathf.Round(cardWidth * CardCornerFraction) + ringWidth;
        var box = Box(new Color(0, 0, 0, 0), ring, ringWidth, radius, glow, glowSize);
        box.DrawCenter = false;
        box.SetExpandMarginAll(ringWidth);
        return box;
    }

    public static StyleBoxFlat Box(Color bg, Color border, int borderWidth, int radius, Color? shadow = null, int shadowSize = 0)
    {
        var b = new StyleBoxFlat { BgColor = bg, BorderColor = border, AntiAliasing = true };
        b.SetBorderWidthAll(borderWidth);
        b.SetCornerRadiusAll(radius);
        if (shadow is { } s && shadowSize > 0)
        {
            b.ShadowColor = s;
            b.ShadowSize = shadowSize;
        }
        return b;
    }

    /// <summary>The keyboard focus ring (pale, never a gameplay colour).</summary>
    public static StyleBoxFlat FocusRing(int radius, int width = 2, Color? colour = null)
    {
        var f = Box(new Color(0, 0, 0, 0), colour ?? Focus, width, radius + 3);
        f.DrawCenter = false;
        f.SetExpandMarginAll(3);
        return f;
    }

    private static void Label(GTheme t, string name, Color colour, int size, Font? font)
    {
        t.SetTypeVariation(name, "Label");
        t.SetColor("font_color", name, colour);
        t.SetFontSize("font_size", name, size);
        if (font != null) t.SetFont("font", name, font);
    }

    private static void Panel(GTheme t, string name, StyleBoxFlat box, int marginV, int? marginH = null)
    {
        box.ContentMarginTop = box.ContentMarginBottom = marginV;
        box.ContentMarginLeft = box.ContentMarginRight = marginH ?? marginV;
        t.SetTypeVariation(name, "PanelContainer");
        t.SetStylebox("panel", name, box);
    }

    private static void Pill(GTheme t, string type, Color bg, Color border, Color fg, int size, int radius, Font? font, bool align = false)
    {
        if (type != "Button") t.SetTypeVariation(type, "Button");
        StyleBoxFlat Make(Color b, Color edge)
        {
            var s = Box(b, edge, 1, radius);
            s.ContentMarginLeft = s.ContentMarginRight = align ? 18 : 16;
            s.ContentMarginTop = s.ContentMarginBottom = align ? 12 : 6;
            return s;
        }
        t.SetStylebox("normal", type, Make(bg, border));
        t.SetStylebox("hover", type, Make(ButtonSurfaceHover, Brass));
        t.SetStylebox("pressed", type, Make(ButtonSurfaceHover, Gold));
        t.SetStylebox("hover_pressed", type, Make(ButtonSurfaceHover, Gold));
        t.SetStylebox("disabled", type, Make(new Color(bg, bg.A * 0.5f), new Color(border, border.A * 0.6f)));
        t.SetStylebox("focus", type, FocusRing(radius));
        t.SetColor("font_color", type, fg);
        t.SetColor("font_hover_color", type, Text);
        t.SetColor("font_pressed_color", type, Gold);
        t.SetColor("font_hover_pressed_color", type, Gold);
        t.SetColor("font_focus_color", type, Text);
        t.SetColor("font_disabled_color", type, TextFaint);
        t.SetFontSize("font_size", type, size);
        if (font != null) t.SetFont("font", type, font);
    }

    private static void Primary(GTheme t, string type, ButtonPaint paint, Color fg, Font? font)
    {
        t.SetTypeVariation(type, "Button");
        // A lit object (mockup): vertical gradient, pale inset ring, dark lip, coloured glow.
        t.SetStylebox("normal", type, Paints.PrimaryButton(paint, "normal", PrimaryHeight));
        t.SetStylebox("hover", type, Paints.PrimaryButton(paint, "hover", PrimaryHeight));
        t.SetStylebox("pressed", type, Paints.PrimaryButton(paint, "pressed", PrimaryHeight));
        t.SetStylebox("hover_pressed", type, Paints.PrimaryButton(paint, "pressed", PrimaryHeight));
        var disabled = Box(ButtonSurface, BrassLine, 1, PrimaryHeight / 2);
        disabled.ContentMarginLeft = disabled.ContentMarginRight = 28;
        t.SetStylebox("disabled", type, disabled);
        t.SetStylebox("focus", type, FocusRing(PrimaryHeight / 2));
        foreach (var c in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_hover_pressed_color", "font_focus_color" })
            t.SetColor(c, type, fg);
        t.SetColor("font_disabled_color", type, TextMuted);
        t.SetFontSize("font_size", type, FontPrimary);
        if (font != null) t.SetFont("font", type, font);
    }

    private static Font? LoadFont(string file)
    {
        var path = $"res://assets/fonts/{file}";
        if (!FileAccess.FileExists(path)) return null;
        var bytes = FileAccess.GetFileAsBytes(path);
        if (bytes.Length == 0) return null;
        // Mipmaps: card text is drawn at the canonical size and scaled down with the card; without
        // them thin strokes (Marcellus arms, the bar of a small "R") drop out.
        return new FontFile { Data = bytes, GenerateMipmaps = true };
    }
}
