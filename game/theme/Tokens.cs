using Godot;

namespace Majik.Client.Game.Theme;

/// <summary>
/// Every colour and size of the Nightglass look, in one place. The <see cref="NightglassTheme"/>
/// resource and the few nodes that draw for themselves (glows, arrows, the table) read only
/// from here. Values come from the owner-approved mockups (docs/superpowers/specs/nightglass-mockups).
/// </summary>
public static class Tokens
{
    // ── Table ────────────────────────────────────────────────────────────
    public static readonly Color TableCentre = Rgb(0x23566b);
    public static readonly Color TableMid = Rgb(0x143246);
    public static readonly Color TableOuter = Rgb(0x0a1826);
    public static readonly Color TableEdge = Rgb(0x05090f);
    public static readonly Color VictoryCentre = Rgb(0x5a4a1c);
    public static readonly Color DefeatCentre = Rgb(0x1d3a5a);
    public static readonly Color DrawCentre = Rgb(0x3a3f46);

    // ── Text ─────────────────────────────────────────────────────────────
    public static readonly Color Text = Rgb(0xeef3f8);
    public static readonly Color TextSoft = Rgb(0xcfd8e3);
    public static readonly Color TextSub = Rgb(0xaebccd);
    public static readonly Color TextMuted = Rgb(0x9fb0c4);
    public static readonly Color TextFaint = Rgb(0x8496ab);
    public static readonly Color TextOnGold = Rgb(0x1e1204);
    public static readonly Color TextOnEmber = Rgb(0x240a02);
    public static readonly Color TextOnGreen = Rgb(0x04200f);
    public static readonly Color YouName = Rgb(0x8fd0e6);
    public static readonly Color BotName = Rgb(0xf39a6b);
    public static readonly Color Danger = Rgb(0xffb999);

    // ── Brass inlay and surfaces ─────────────────────────────────────────
    public static readonly Color Brass = Rgb(0xffe2aa);
    public static readonly Color BrassLine = new(1f, 0.886f, 0.667f, 0.28f);
    public static readonly Color BrassLineStrong = new(1f, 0.886f, 0.667f, 0.45f);
    public static readonly Color Surface = new(0.039f, 0.063f, 0.102f, 0.62f);
    public static readonly Color SurfaceStrong = new(0.024f, 0.039f, 0.071f, 0.88f);
    public static readonly Color ButtonSurface = new(0.039f, 0.063f, 0.102f, 0.72f);
    public static readonly Color ButtonSurfaceHover = new(0.08f, 0.13f, 0.19f, 0.85f);
    public static readonly Color Scrim = new(0.01f, 0.02f, 0.04f, 0.62f);
    public static readonly Color CardBack = Rgb(0x0b0e15);

    // ── Meaning (fixed): gold = playable now, cyan = selectable / targeted,
    //    ember = attacking / on the stack, green = assigned blocker ─────────
    public static readonly Color Gold = Rgb(0xffd27a);
    public static readonly Color GoldGlow = new(1f, 0.745f, 0.353f, 0.65f);
    public static readonly Color GoldDeep = Rgb(0xf0a13c);
    public static readonly Color GoldLight = Rgb(0xffe09a);
    public static readonly Color Cyan = Rgb(0x7fe3ff);
    public static readonly Color CyanBright = Rgb(0xc9f4ff);
    public static readonly Color CyanGlow = new(0.498f, 0.89f, 1f, 0.6f);
    public static readonly Color Ember = Rgb(0xff9a6b);
    public static readonly Color EmberGlow = new(1f, 0.47f, 0.275f, 0.6f);
    public static readonly Color EmberDeep = Rgb(0xf0703c);
    public static readonly Color Green = Rgb(0x8fdba6);
    public static readonly Color GreenGlow = new(0.47f, 0.863f, 0.627f, 0.55f);
    public static readonly Color GreenDeep = Rgb(0x5fbf85);
    public static readonly Color Focus = Rgb(0xc9f4ff);

    // ── Mana pips (CR 105.1, CR 107.4): the five colours, generic / colourless, the ink on a pip ─
    public static readonly Color ManaW = Rgb(0xf7f0cf);
    public static readonly Color ManaU = Rgb(0x8cc4ec);
    public static readonly Color ManaB = Rgb(0xb3a7a3);
    public static readonly Color ManaR = Rgb(0xf19676);
    public static readonly Color ManaG = Rgb(0x8fcf9c);
    public static readonly Color ManaGeneric = Rgb(0xcdc8c2);
    public static readonly Color ManaInk = Rgb(0x17130f);
    public static readonly Color ManaRim = new(0f, 0f, 0f, 0.55f);

    /// <summary>Brightness of a card that is not actionable right now.</summary>
    public const float DimBrightness = 0.6f;

    /// <summary>Saturation of a card that is not actionable right now.</summary>
    public const float DimSaturation = 0.5f;

    // ── Mana pips (W U B R G C) ──────────────────────────────────────────
    public static Color Pip(char colour) => char.ToUpperInvariant(colour) switch
    {
        'W' => Rgb(0xf5e9c4),
        'U' => Rgb(0x8fc2ff),
        'B' => Rgb(0xb9a7c9),
        'R' => Rgb(0xf39a6b),
        'G' => Rgb(0x8fdba6),
        _ => Rgb(0xcfd8e3),
    };

    // ── Sizes (logical pixels at the 1440x900 base) ──────────────────────
    public static readonly Vector2 CardBattlefield = new(116, 162);
    public static readonly Vector2 CardLand = new(72, 100);
    public static readonly Vector2 CardHand = new(140, 195);
    public static readonly Vector2 CardStack = new(120, 167);
    public static readonly Vector2 CardPreview = new(220, 307);
    public static readonly Vector2 CardModal = new(150, 209);
    public static readonly Vector2 CardModalSmall = new(104, 145);

    /// <summary>Card corner radius as a fraction of the card width (4.75% in the mockups).</summary>
    public const float CardCornerFraction = 0.0475f;

    public const int FontUi = 13;
    public const int FontSmall = 13;

    /// <summary>Smallest body text at the base size. With <see cref="MinUiScale"/> it stays at
    /// least 11.7 physical pixels on a 1280x720 window.</summary>
    public const int FontBodyMin = 13;

    /// <summary>Base logical sizes: the full one, and a smaller one used when the window would
    /// otherwise scale the UI below <see cref="MinUiScale"/>.</summary>
    public static readonly Vector2I BaseSize = new(1440, 900);
    public static readonly Vector2I CompactBaseSize = new(1280, 800);
    public const float MinUiScale = 0.9f;
    public const int FontHeading = 22;
    public const int FontModalTitle = 26;
    public const int FontTitle = 44;
    public const int FontHero = 84;
    public const int FontResult = 92;
    public const int FontPrimary = 26;
    public const int FontLife = 28;

    public const int PillHeight = 44;
    public const int PrimaryHeight = 72;
    public const int GlowSize = 28;
    public const int RingWidth = 3;

    /// <summary>Card move between zones (seconds).</summary>
    public const double MoveSeconds = 0.2;

    /// <summary>One gentle glow pulse (seconds, there and back).</summary>
    public const double PulseSeconds = 1.6;

    public static Color Rgb(int rgb) => new(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f);
}
