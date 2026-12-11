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
    private readonly Dictionary<(Guid Id, int MaskedSlot), Control> _top = new();
    private readonly List<Control> _ordered = [];
    private (int Lit, bool Choose)? _look;
    private IReadOnlyList<CardView> _cards = [];
    private ICardInfoService? _info;

    internal static int Layouts { get; private set; }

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
        VisibilityChanged += RefreshVisibleCards;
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
        var countChanged = Count != cards.Count || _look == null;
        if (countChanged)
        {
            Count = cards.Count;
            Disabled = Count == 0;
            _caption.Text = $"{Title} {Count}";
        }
        _cards = cards;
        _info = info;
        RefreshVisibleCards();
        if (_look == (lit, choose) && !countChanged) return;
        _look = (lit, choose);
        ThemeTypeVariation = lit == 0 ? V.Zone : choose ? V.ZoneTarget : V.ZoneLit;
        _caption.AddThemeColorOverride("font_color", lit == 0 ? Tokens.Text : choose ? Tokens.CyanBright : Tokens.Gold);
        _badge.Text = lit.ToString();
        _badge.Visible = lit > 0;
        var colour = choose ? Tokens.Cyan : Tokens.Gold;
        _badge.AddThemeStyleboxOverride("normal", NightglassTheme.Box(colour, colour, 0, Tokens.ZoneBadge / 2));
        TooltipText = lit == 0 ? (Count == 0 ? "" : "Click to look through it")
            : choose ? $"{lit} card{(lit == 1 ? "" : "s")} you can choose from here"
            : $"{lit} card{(lit == 1 ? "" : "s")} you can cast from here";
    }

    public override void _Ready() => RefreshVisibleCards();

    // A compact seat hides its unlit piles. Keep the latest projection, and reconcile
    // its three display tiles synchronously when the pile becomes visible again.
    private void RefreshVisibleCards()
    {
        if (IsVisibleInTree()) UpdateCards(_cards, _info);
    }

    private void UpdateCards(IReadOnlyList<CardView> cards, ICardInfoService? info)
    {
        var first = Math.Max(0, cards.Count - Shown);
        var keep = new HashSet<(Guid, int)>();
        var order = new List<Control>(Shown);
        for (var i = first; i < cards.Count; i++)
        {
            var card = cards[i];
            var key = (card.InstanceId, card.InstanceId == Guid.Empty ? i : 0);
            keep.Add(key);
            var hidden = info == null || card.IsHidden || card.IsFaceDown;
            _top.TryGetValue(key, out var control);
            if (control == null || hidden != (control is TextureRect))
            {
                if (control != null) Retire(control);
                control = hidden ? Back() : new CardNode
                {
                    Key = card.InstanceId, Zone = BoardZone.Fan, KeyboardFocusable = false, MouseFilter = MouseFilterEnum.Ignore,
                };
                _top[key] = control;
                _stack.AddChild(control);
            }
            if (control is CardNode node)
            {
                // No plaque or counters: at this size they only crowd the stack.
                var face = CardFace.From(card, info!);
                node.SetFace(face with { PowerToughness = null, Loyalty = null, Counters = null });
            }
            order.Add(control);
        }

        foreach (var key in _top.Keys.Where(key => !keep.Contains(key)).ToArray())
        {
            Retire(_top[key]);
            _top.Remove(key);
        }
        if (order.SequenceEqual(_ordered)) return;
        _ordered.Clear();
        _ordered.AddRange(order);
        for (var i = 0; i < _ordered.Count; i++)
            if (_ordered[i].GetIndex() != i) _stack.MoveChild(_ordered[i], i);
        Arrange();
    }

    private static TextureRect Back() => new()
    {
        Texture = Paints.CardBack(Tokens.PileCard, Tokens.FrameRadius / Tokens.CardHand.X),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
        Size = Tokens.PileCard, PivotOffset = Tokens.PileCard / 2, MouseFilter = MouseFilterEnum.Ignore,
    };

    private void Retire(Control control)
    {
        if (control is CardNode card) card.Retire();
        else
        {
            _stack.RemoveChild(control);
            control.QueueFree();
        }
    }

    // The newest card straight in the middle of the stack's right, older ones peeking out to the left.
    private void Arrange()
    {
        var cards = _ordered;
        if (cards.Count == 0 || Size.X < 1) return;
        Layouts++;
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
