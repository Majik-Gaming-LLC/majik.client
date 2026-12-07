using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Layout;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>
/// A graveyard or exile on the table (#153): the top cards as a small fanned stack, the zone's name
/// and its count. It is a button: a click opens the pile into the zone fan. Lit gold when a card in
/// it can be cast, cyan when the prompt can pick from it, with the number on its corner. Cards are
/// painted frames or images from the runtime cache, never bundled art.
/// </summary>
public partial class ZonePile : Button
{
    private const int Shown = 3;
    private readonly Control _stack = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _caption = Label("", V.Muted, HorizontalAlignment.Center);
    private readonly Label _badge;
    private string _cards = "";

    public ZonePile(string title)
    {
        Title = title;
        ThemeTypeVariation = V.Zone;
        CustomMinimumSize = new Vector2(0, Tokens.PileHeight);
        FocusMode = FocusModeEnum.All;
        _stack.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_stack);
        _caption.MouseFilter = MouseFilterEnum.Ignore;
        _caption.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomWide);
        _caption.OffsetTop = -Tokens.PileCaption;
        _caption.OffsetBottom = -3;
        AddChild(_caption);
        _badge = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new Vector2(Tokens.ZoneBadge, Tokens.ZoneBadge), MouseFilter = MouseFilterEnum.Ignore, Visible = false,
        };
        _badge.AddThemeColorOverride("font_color", Tokens.TextOnGold);
        _badge.AddThemeFontSizeOverride("font_size", Tokens.FontBodyMin);
        _badge.SetAnchorsPreset(LayoutPreset.TopRight);
        _badge.Position = new Vector2(-Tokens.ZoneBadge + 4, -6);
        AddChild(_badge);
        Resized += Arrange;
    }

    /// <summary>"Grave" or "Exile".</summary>
    public string Title { get; }

    public int Count { get; private set; }

    /// <summary>Lit for a cast or a pick, and so in the Tab ring.</summary>
    public bool IsLit => !Disabled && ThemeTypeVariation != V.Zone;

    /// <summary>Show the pile (zone order, the newest last: it lies on top). <paramref name="lit"/>
    /// cards of it can be cast (gold) or, with <paramref name="choose"/>, picked (cyan).</summary>
    public void Render(IReadOnlyList<CardView> cards, ICardInfoService? info, int lit, bool choose)
    {
        Count = cards.Count;
        Disabled = cards.Count == 0;
        _caption.Text = $"{Title} {cards.Count}";
        var top = cards.Skip(Math.Max(0, cards.Count - Shown)).ToList();
        var key = string.Join(",", top.Select(c => $"{c.InstanceId}:{c.Name}:{c.IsFaceDown}"));
        if (key != _cards && info != null)
        {
            _cards = key;
            Rebuild(top, info);
        }
        ThemeTypeVariation = lit == 0 ? V.Zone : choose ? V.ZoneTarget : V.ZoneLit;
        _caption.AddThemeColorOverride("font_color", lit == 0 ? Tokens.Text : choose ? Tokens.CyanBright : Tokens.Gold);
        _badge.Text = lit.ToString();
        _badge.Visible = lit > 0;
        var colour = choose ? Tokens.Cyan : Tokens.Gold;
        _badge.AddThemeStyleboxOverride("normal", NightglassTheme.Box(colour, colour, 0, Tokens.ZoneBadge / 2));
        TooltipText = lit == 0 ? (cards.Count == 0 ? "" : "Click to look through it")
            : choose ? $"{lit} card{(lit == 1 ? "" : "s")} you can choose from here"
            : $"{lit} card{(lit == 1 ? "" : "s")} you can cast from here";
    }

    private void Rebuild(IReadOnlyList<CardView> top, ICardInfoService info)
    {
        foreach (var old in _stack.GetChildren())
        {
            _stack.RemoveChild(old);
            old.QueueFree();
        }
        foreach (var card in top)
        {
            var face = CardFace.From(card, info);
            if (face.IsHidden || face.IsFaceDown)
            {
                _stack.AddChild(new TextureRect
                {
                    Texture = Paints.CardBack(Tokens.PileCard, Tokens.FrameRadius / Tokens.CardHand.X),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
                    Size = Tokens.PileCard, PivotOffset = Tokens.PileCard / 2, MouseFilter = MouseFilterEnum.Ignore,
                });
                continue;
            }
            var node = new CardNode { Zone = BoardZone.Fan, KeyboardFocusable = false };
            node.MouseFilter = MouseFilterEnum.Ignore;
            // No plaque or counters: at this size they only crowd the stack.
            node.SetFace(face with { PowerToughness = null, Loyalty = null, Counters = null });
            _stack.AddChild(node);
        }
        Arrange();
    }

    // The newest card straight in the middle of the stack's right, older ones peeking out to the left.
    private void Arrange()
    {
        var cards = _stack.GetChildren().OfType<Control>().ToList();
        if (cards.Count == 0 || Size.X < 1) return;
        var size = Tokens.PileCard;
        var step = Tokens.PileStep;
        var left = (Size.X - size.X - step * (cards.Count - 1)) / 2;
        for (var i = 0; i < cards.Count; i++)
        {
            var tilt = (i - (cards.Count - 1) / 2f) * Tokens.PileTilt;
            var at = new Vector2(left + i * step, Tokens.PileCardTop);
            if (cards[i] is CardNode node) node.MoveTo(new Placement(new Box(at.X, at.Y, size.X, size.Y), tilt, 0), false);
            else
            {
                cards[i].Position = at;
                cards[i].RotationDegrees = tilt;
            }
        }
    }
}
