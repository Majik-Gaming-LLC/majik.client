using Godot;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Layout;
using Majik.Client.Game.Theme;

namespace Majik.Client.Game.Table;

/// <summary>What the active prompt controller adds to the board's default look.</summary>
public interface IBoardOverlay
{
    CardLook Look(CardView card, BoardZone zone, CardLook fallback) => fallback;

    /// <summary>A pill under the card ("Attacking", "Blocking", "Target").</summary>
    (string? Text, CardGlow Colour) Tag(CardView card, BoardZone zone) => (null, CardGlow.None);

    CardLook StackLook(StackItemView item, CardLook fallback) => fallback;
}

/// <summary>No additions.</summary>
public sealed class NoOverlay : IBoardOverlay
{
    public static readonly NoOverlay Instance = new();
}

/// <summary>
/// The card layer of the match screen. Every visible card is one <see cref="CardNode"/> keyed
/// by its instance id (stack objects by their stack id), so a card persists across view
/// changes and glides between zones. Positions come from region controls laid out by
/// containers in the match screen and the pure layouts in <c>Majik.Client.Ui.Layout</c>.
/// The view model is the truth: a change that arrives mid-animation snaps to the new state.
/// </summary>
public partial class BoardView : Control
{
    private enum Pass { None, Glide, Animate, Snap }

    private readonly Dictionary<Guid, CardNode> _nodes = new();
    private MatchView? _view;
    private PromptModel? _prompt;
    private IBoardOverlay _overlay = NoOverlay.Instance;
    private Pass _pending;
    private bool _first = true;
    private Guid? _hoverKey;

    public BoardView()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public required ICardInfoService Cards { get; init; }
    public required Control OppLands { get; init; }
    public required Control OppFront { get; init; }
    public required Control YourFront { get; init; }
    public required Control YourLands { get; init; }
    public required Control HandBand { get; init; }
    public required Control StackColumn { get; init; }

    /// <summary>Where a card that left the board went (a plate's grave / exile button), or null.</summary>
    public Func<Guid, MatchView, Vector2?> Destination { get; set; } = (_, _) => null;

    /// <summary>Where a newly drawn card comes from (your library), or null.</summary>
    public Func<Vector2?> DrawOrigin { get; set; } = () => null;

    public event Action<CardNode, MouseButton>? CardClicked;

    /// <summary>The pointer entered (node) or left (null) a card.</summary>
    public event Action<CardNode?>? HoverChanged;

    /// <summary>Cards were placed (arrows follow).</summary>
    public event Action? LaidOut;

    public override void _Ready()
    {
        GetViewport().SizeChanged += () => Request(Pass.Snap);
        Resized += () => Request(Pass.Snap);
        // A region the containers move or resize after the first layout (the stack column once
        // its caption appears, the hand band) re-places its cards.
        foreach (var region in new[] { OppLands, OppFront, YourFront, YourLands, HandBand, StackColumn })
            region.ItemRectChanged += () => Request(Pass.Glide);
    }

    /// <summary>A spell left the stack because it was countered: flash and fade it there.</summary>
    public void MarkCountered(Guid stackId)
    {
        if (_nodes.TryGetValue(stackId, out var n)) n.Countered = true;
    }

    /// <summary>A short pulse on a card (a triggered ability's source).</summary>
    public void Pulse(Guid key) => NodeOf(key)?.PulseOnce();

    /// <summary>Show <paramref name="view"/>; positions settle next frame, after containers sort.</summary>
    public void Render(MatchView view, PromptModel? prompt, IBoardOverlay overlay)
    {
        _view = view;
        _prompt = prompt;
        _overlay = overlay;
        Request(_first ? Pass.Snap : Pass.Animate);
        _first = false;
    }

    /// <summary>Overlay changed (selection, hover): restyle without moving.</summary>
    public void Restyle(IBoardOverlay overlay)
    {
        _overlay = overlay;
        Request(Pass.Glide);
    }

    private void Request(Pass pass)
    {
        if (pass > _pending) _pending = pass;
    }

    public override void _Process(double delta)
    {
        if (_pending == Pass.None || _view == null) return;
        var pass = _pending;
        _pending = Pass.None;
        Layout(pass);
    }

    public CardNode? NodeOf(Guid key) => _nodes.TryGetValue(key, out var n) && !n.Leaving ? n : null;

    /// <summary>Centre of a card's resting place in this control's coordinates.</summary>
    public Vector2? CentreOf(Guid key) => NodeOf(key) is { } n ? n.RestCentre ?? n.Position + n.PivotOffset : null;

    private Box BoxOf(Control region)
    {
        var r = region.GetGlobalRect();
        var o = GetGlobalRect().Position;
        return new Box(r.Position.X - o.X, r.Position.Y - o.Y, r.Size.X, r.Size.Y);
    }

    private readonly record struct Want(Guid Key, CardView? Card, StackItemView? Item, BoardZone Zone,
        Placement Place, int Z, bool Visible, int Pile);

    private void Layout(Pass pass)
    {
        var view = _view!;
        var wants = new List<Want>();

        void Row(IReadOnlyList<CardView> cards, Control region, Vector2 size, float gap, RowAlign align, int zBase)
        {
            var piles = LandOrSingle(cards, region == OppLands || region == YourLands);
            var slots = piles.Select(p => new RowSlot(p.Top.Tapped, p.Count)).ToList();
            var row = RowLayout.Arrange(slots, BoxOf(region), size.X, size.Y, gap, 0.55f, align);
            for (var i = 0; i < piles.Count; i++)
            {
                var slot = row.Slots[i];
                var pile = piles[i];
                for (var m = 0; m < pile.Count; m++)
                {
                    var rect = m == 0 ? slot.Top : slot.Behind ?? slot.Top;
                    wants.Add(new Want(pile.Members[m].InstanceId, pile.Members[m], null, BoardZone.Battlefield,
                        new Placement(rect, slot.RotationDegrees, 0), zBase + i * 4 + (m == 0 ? 2 : 1), m <= 1, m == 0 ? pile.Count : 0));
                }
            }
        }

        Row(view.Opponent.Lands, OppLands, Tokens.CardLand, 18, RowAlign.Start, 1000);
        Row(view.Opponent.NonLands, OppFront, Tokens.CardBattlefield, 18, RowAlign.Centre, 2000);
        Row(view.You.NonLands, YourFront, Tokens.CardBattlefield, 18, RowAlign.Centre, 3000);
        Row(view.You.Lands, YourLands, Tokens.CardLand, 18, RowAlign.Start, 4000);

        // Hand: playable cards sit higher; the hovered one rises fully into view.
        var hand = view.You.Hand.Where(c => !c.IsHidden).ToList();
        var lifted = hand.Select(c => c.Highlight is CardHighlight.Playable or CardHighlight.Selectable).ToList();
        var hover = _hoverKey is Guid hk ? hand.FindIndex(c => c.InstanceId == hk) : -1;
        var fan = HandFanLayout.Arrange(hand.Count, BoxOf(HandBand), Tokens.CardHand.X, Tokens.CardHand.Y, lifted, hover);
        for (var i = 0; i < hand.Count; i++)
            wants.Add(new Want(hand[i].InstanceId, hand[i], null, BoardZone.Hand, fan[i], 6000 + fan[i].Z, true, 0));
        // How much of each covered hand card's left edge stays in view (canonical pixels).
        var strips = new Dictionary<Guid, float>();
        for (var i = 0; i + 1 < hand.Count; i++)
            if (i != hover)
                strips[hand[i].InstanceId] = (fan[i + 1].Rect.X - fan[i].Rect.X) / (fan[i].Rect.Width / CardNode.Canonical.X);

        var stack = StackLayout.Arrange(view.Stack.Count, BoxOf(StackColumn), Tokens.CardStack.X, Tokens.CardStack.Y);
        for (var i = 0; i < view.Stack.Count; i++)
            wants.Add(new Want(view.Stack[i].Id, null, view.Stack[i], BoardZone.Stack, stack[i], 5000 + stack[i].Z, true, 0));

        Continue(wants);
        var keep = new HashSet<Guid>();
        foreach (var w in wants)
        {
            keep.Add(w.Key);
            var fresh = !_nodes.TryGetValue(w.Key, out var node) || node.Leaving;
            if (fresh)
            {
                node = new CardNode { Key = w.Key };
                node.Clicked += (n, b) => CardClicked?.Invoke(n, b);
                node.Hovered += OnHovered;
                _nodes[w.Key] = node;
                AddChild(node);
            }
            var zoneChanged = node!.Zone != w.Zone;
            node.Card = w.Card;
            node.Zone = w.Zone;
            node.Visible = w.Visible;
            node.ZIndex = 0;
            Style(node, w);
            if (w.Zone == BoardZone.Stack)
                // Every entry below the top shows only its bottom edge: name it there (two
                // firings of one trigger are two entries, each labelled and hoverable).
                node.SetBottomStrip(w.Item != null && view.Stack.Count > 1 && view.Stack[0].Id != w.Key && _hoverKey != w.Key
                    ? w.Item.Description : null);
            else
                node.SetStrip(w.Zone == BoardZone.Hand && strips.TryGetValue(w.Key, out var strip) ? strip : null);
            if (fresh)
            {
                var origin = w.Zone == BoardZone.Hand && pass != Pass.Snap ? DrawOrigin() : null;
                if (origin is { } o)
                {
                    node.MoveTo(new Placement(new Box(o.X - w.Place.Rect.Width / 4, o.Y - w.Place.Rect.Height / 4,
                        w.Place.Rect.Width / 2, w.Place.Rect.Height / 2), 0, 0), false);
                    node.MoveTo(w.Place, true);
                }
                else
                {
                    node.MoveTo(w.Place, false);
                    if (pass != Pass.Snap) node.FadeIn();
                }
            }
            else
            {
                node.MoveTo(w.Place, animate: pass != Pass.Snap, glide: pass == Pass.Glide && !zoneChanged);
            }
        }

        foreach (var (key, node) in _nodes.ToList())
        {
            if (keep.Contains(key)) continue;
            _nodes.Remove(key);
            if (_hoverKey == key) _hoverKey = null;
            node.LeaveTo(Destination(key, view));
        }

        // Draw order = desired z (child order also decides which card gets the click).
        var order = wants.OrderBy(w => w.Z).Select(w => _nodes[w.Key]).ToList();
        for (var i = 0; i < order.Count; i++) MoveChild(order[i], i);
        LaidOut?.Invoke();
    }

    /// <summary>
    /// One continuous object from hand to stack and back: a spell being cast appears on the stack
    /// under its stack id while its card leaves your hand under the card id (CR 601.2a), so the
    /// hand node is re-keyed to the stack entry and glides there instead of one fading out and
    /// another fading in; a cancelled cast (CR 732) does the reverse. Matched by name between
    /// the card that just left your hand and the entry that just appeared: a purely visual
    /// pairing (the stack DTO carries no card id), never used for any game decision.
    /// </summary>
    private void Continue(List<Want> wants)
    {
        var wanted = wants.Select(w => w.Key).ToHashSet();
        foreach (var w in wants)
        {
            if (_nodes.TryGetValue(w.Key, out var existing) && !existing.Leaving) continue;
            CardNode? from = null;
            Guid fromKey = default;
            foreach (var (key, node) in _nodes)
            {
                if (wanted.Contains(key) || node.Leaving) continue;
                var toStack = w.Item is { IsBeingCast: true } item && item.ControllerId == _view!.ViewerId
                    && node.Zone == BoardZone.Hand && node.Face.Name == item.Description;
                var backToHand = w.Zone == BoardZone.Hand && w.Card is { } card
                    && node.Zone == BoardZone.Stack && node.WasBeingCast && node.Face.Name == card.Name;
                if (!toStack && !backToHand) continue;
                (from, fromKey) = (node, key);
                break;
            }
            if (from == null) continue;
            _nodes.Remove(fromKey);
            if (_hoverKey == fromKey) _hoverKey = null;
            from.Key = w.Key;
            _nodes[w.Key] = from;
        }
    }

    private static IReadOnlyList<LandGroup> LandOrSingle(IReadOnlyList<CardView> cards, bool group) =>
        group ? LandGroups.Group(cards) : cards.Select(c => new LandGroup([c])).ToList();

    private void Style(CardNode node, Want w)
    {
        if (w.Item is { } item)
        {
            node.SetFace(CardFace.ForStackItem(item, Cards));
            var fallback = new CardLook(item.IsSelectable ? CardGlow.Selectable : CardGlow.Attacking, false);
            var look = _overlay.StackLook(item, fallback);
            node.SetLook(look.Glow, look.Dim);
            node.SetCasting(item.IsBeingCast);
            node.WasBeingCast = item.IsBeingCast;
            node.SetBadges(item.IsBeingCast ? "Casting…" : null, CardGlow.Attacking, 0);
            return;
        }
        var card = w.Card!;
        node.SetCasting(false);
        node.WasBeingCast = false;
        node.SetFace(CardFace.From(card, Cards));
        var l = _overlay.Look(card, w.Zone, CardVisuals.Default(card, w.Zone, _prompt));
        node.SetLook(l.Glow, l.Dim);
        var (tag, colour) = _overlay.Tag(card, w.Zone);
        if (tag == null && card.SummoningSick && card.IsCreature && w.Zone == BoardZone.Battlefield && _prompt is AttackersPrompt
            && _view!.You.NonLands.Contains(card))
        {
            tag = "Came in this turn";
            colour = CardGlow.None;
        }
        node.SetBadges(tag, colour, w.Pile);
    }

    private void OnHovered(CardNode node, bool inside)
    {
        if (node.Leaving) return;
        if (inside)
        {
            HoverChanged?.Invoke(node);
            if (node.Zone == BoardZone.Hand && _hoverKey != node.Key)
            {
                _hoverKey = node.Key;
                Request(Pass.Glide);
            }
        }
        else
        {
            HoverChanged?.Invoke(null);
            if (_hoverKey == node.Key)
            {
                _hoverKey = null;
                Request(Pass.Glide);
            }
        }
    }
}
