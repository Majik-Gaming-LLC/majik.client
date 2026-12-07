using Godot;
using Majik.Client.Game.Debug;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Ui;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Interaction;
using Majik.Client.Ui.Layout;
using Majik.Core.Api.Dtos;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>What a fan shows: the words over it and the zone's cards in their order.</summary>
public sealed record FanData(string Eyebrow, string Title, string Sub, string? Note, bool Warning,
    IReadOnlyList<CardSnapshotDto> Cards, IReadOnlySet<Guid> Choosable);

/// <summary>
/// The zone fan (#166): no window; the board blurs and dims, the zone's cards fly out of their pile
/// into an arc in their true order, and fly back when it closes. Geometry, the magnifier, hit tests
/// and the pick state are <see cref="FanLayout"/> and <see cref="FanPick"/>; this draws them and
/// turns input into them. The screen owns it (not the prompt's controller), so several picks in a row
/// keep one fan open.
/// </summary>
public partial class FanView : Control
{
    // The board behind: blurred a little, darkened and drained of colour.
    private static readonly Shader BehindShader = new()
    {
        Code = """
            shader_type canvas_item;
            uniform sampler2D screen : hint_screen_texture, filter_linear;
            uniform float amount = 1.0;
            void fragment() {
                vec2 px = SCREEN_PIXEL_SIZE * 2.5;
                vec3 c = texture(screen, SCREEN_UV).rgb * 4.0;
                for (int x = -1; x <= 1; x++) {
                    for (int y = -1; y <= 1; y++) {
                        if (x == 0 && y == 0) continue;
                        float w = (x == 0 || y == 0) ? 2.0 : 1.0;
                        c += texture(screen, SCREEN_UV + vec2(float(x), float(y)) * px).rgb * w;
                    }
                }
                c /= 16.0;
                float g = dot(c, vec3(0.299, 0.587, 0.114));
                vec3 dim = mix(vec3(g), c, 0.6) * 0.34;
                COLOR = vec4(mix(texture(screen, SCREEN_UV).rgb, dim, amount), 1.0);
            }
            """,
    };

    private sealed class Slot
    {
        public required Guid Id;
        public required Control Node;
        public required CardNode Card;
        public required CardFace Face;
        // Centre, rotation (degrees) and width: where it is, where it flies from and to.
        public Vector4 Now, From, To;
        public double Elapsed, Duration, Delay;
        public int Z;
    }

    private readonly ColorRect _behind;
    private readonly ShaderMaterial _behindMaterial = new() { Shader = BehindShader };
    private readonly Control _cards = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly CardNode _preview = new() { MouseFilter = MouseFilterEnum.Ignore, Preview = true, Visible = false, PreviewArtMin = Tokens.FanPreviewArtMin };
    private readonly Label _eyebrow = Label("", V.Eyebrow, HorizontalAlignment.Center);
    private readonly Label _title = Label("", V.ModalTitle, HorizontalAlignment.Center, wrap: true);
    private readonly Label _sub = Label("", V.Sub, HorizontalAlignment.Center, wrap: true);
    private readonly Label _note = Label("", V.Muted, HorizontalAlignment.Center, wrap: true);
    private readonly Label _hint = Label("", V.Muted, HorizontalAlignment.Center);
    private readonly VBoxContainer _header;
    private readonly HBoxContainer _buttons = HBox(12);
    private readonly List<Slot> _slots = new();
    private readonly List<Slot> _leaving = new();
    private ICardInfoService _info = null!;
    private FanData? _data;
    private FanLayout? _layout;
    private FanPick? _pick;
    private bool _pointerOnArc;
    private bool _closing;
    private double _closingFor;

    /// <summary>Where the fan's cards come from and go back to (global): the zone's pile.</summary>
    public Func<Rect2> Origin { get; init; } = () => default;

    /// <summary>Where a card that left the zone is now (global), or null: where it flies to.</summary>
    public Func<Guid, Rect2?> Destination { get; init; } = _ => null;

    /// <summary>The selection changed (the buttons follow it).</summary>
    public event Action? SelectionChanged;

    /// <summary>Whether another modal or a reveal is over the fan: it takes no input then.</summary>
    public Func<bool> Covered { get; init; } = () => false;

    /// <summary>The prompt the fan was last opened for.</summary>
    public PromptModel? Prompt { get; private set; }

    /// <summary>Held open with its prompt answered, waiting for a next pick: takes no input.</summary>
    public bool Held { get; private set; }

    public double HeldFor { get; private set; }

    public Guid? Selected => _pick?.Selected;

    public FanView()
    {
        this.Full();
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        // The cards show their own focus (the magnifier); no ring round the whole screen.
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        _behind = new ColorRect { Material = _behindMaterial, MouseFilter = MouseFilterEnum.Ignore }.Full();
        AddChild(_behind);
        _cards.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_cards);
        AddChild(_preview);
        _preview.FrameHeightChanged += () => Callable.From(PlacePreview).CallDeferred();
        _header = VBox(2, _eyebrow, _title, _sub, _note);
        _header.MouseFilter = MouseFilterEnum.Ignore;
        foreach (var l in new[] { _eyebrow, _title, _sub, _note, _hint }) l.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_header);
        _buttons.Alignment = BoxContainer.AlignmentMode.Center;
        _buttons.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_buttons);
        AddChild(_hint);
        Resized += Relayout;
    }

    public override void _Ready()
    {
        if (_closing) return;
        MotionTrace.Mark("modal-open", _header, _title.Text);
        Motion.FadeIn(_header, Tokens.FanFlightSeconds);
        Motion.FadeIn(_buttons, Tokens.FanFlightSeconds);
        Motion.FadeIn(_hint, Tokens.FanFlightSeconds);
        if (!Motion.Reduced)
        {
            _behindMaterial.SetShaderParameter("amount", 0f);
            CreateTween().TweenMethod(Callable.From<float>(a => _behindMaterial.SetShaderParameter("amount", a)), 0f, 1f, Tokens.FanFlightSeconds);
        }
    }

    /// <summary>Show <paramref name="data"/> for <paramref name="prompt"/>. A fan already showing
    /// keeps the cards still in the zone, closes the gaps and lets the others fly off.</summary>
    public void Show(PromptModel prompt, FanData data, ICardInfoService info)
    {
        var samePrompt = ReferenceEquals(prompt, Prompt);
        Prompt = prompt;
        _info = info;
        _data = data;
        Held = false;
        _eyebrow.Text = data.Eyebrow;
        _title.Text = data.Title;
        _sub.Text = data.Sub;
        _note.Text = data.Note ?? "";
        _note.Visible = data.Note != null;
        _note.ThemeTypeVariation = data.Warning ? V.Warning : V.Muted;
        // A refusal keeps the same prompt: the selection stays for another try.
        if (samePrompt) return;
        var focused = _pick?.FocusedIndex is int f && f < _slots.Count ? _slots[f].Id : (Guid?)null;
        _pick = new FanPick(data.Cards.Select(c => c.InstanceId).ToList(), data.Choosable);
        _hint.Text = FanCopy.Hint(data.Cards.Count(c => data.Choosable.Contains(c.InstanceId)), data.Cards.Count);
        var kept = _slots.ToDictionary(s => s.Id);
        _slots.Clear();
        foreach (var card in data.Cards)
        {
            if (!kept.Remove(card.InstanceId, out var slot)) slot = NewSlot(card);
            _slots.Add(slot);
        }
        foreach (var gone in kept.Values) FlyOff(gone, Destination(gone.Id));
        if (focused is Guid id && _slots.FindIndex(s => s.Id == id) is var at and >= 0) _pick.PointAt(at);
        Relayout();
    }

    private Slot NewSlot(CardSnapshotDto card)
    {
        var node = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        var face = CardFace.FromName(card.Name, _info, card.Power, card.Toughness);
        var view = new CardNode { Key = card.InstanceId, Zone = BoardZone.Fan, KeyboardFocusable = false };
        node.AddChild(view);
        view.MouseFilter = MouseFilterEnum.Ignore;
        view.SetFace(face);
        _cards.AddChild(node);
        return new Slot { Id = card.InstanceId, Node = node, Card = view, Face = face };
    }

    // New canvas size or new cards: rebuild the geometry and send every card to its place.
    private void Relayout()
    {
        if (_data == null || _closing || Size.X < 1) return;
        var geometry = FanGeometry.For(Size.X, Size.Y);
        _layout = new FanLayout(geometry, [new FanGroup(_slots.Count)]);
        var size = new Vector2(geometry.CardWidth, geometry.CardHeight);
        foreach (var s in _slots)
        {
            if (s.Node.Size == size) continue;
            s.Node.Size = size;
            s.Node.PivotOffset = size / 2;
            s.Card.MoveTo(new Placement(new Box(0, 0, size.X, size.Y), 0, 0), false);
        }
        var width = Mathf.Min(Size.X - 80, 900);
        _header.CustomMinimumSize = new Vector2(width, 0);
        _header.Size = new Vector2(width, 0);
        _header.Position = new Vector2((Size.X - width) / 2, geometry.Header.Y);
        _buttons.Position = new Vector2(0, geometry.ButtonsTop);
        _buttons.Size = new Vector2(Size.X, FanGeometry.ButtonsHeight);
        _hint.Position = new Vector2(0, geometry.ButtonsTop + FanGeometry.ButtonsHeight + 6);
        _hint.Size = new Vector2(Size.X, 0);
        Arrange(Tokens.FanFlightSeconds, stagger: true);
    }

    // Give every card its target and look; a card not yet shown starts at the pile.
    private void Arrange(double seconds, bool stagger = false)
    {
        if (_layout == null || _pick == null) return;
        var placed = _layout.Place(_pick.Focus, _pick.Risen, _pick.SelectedIndex);
        var origin = FromPile(_layout.Geometry.CardWidth);
        var step = _slots.Count == 0 ? 0 : Math.Min(Tokens.FanStaggerSeconds, Tokens.FanStaggerTotalSeconds / _slots.Count);
        for (var i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            var p = placed[i];
            var to = new Vector4(p.Rect.CentreX, p.Rect.CentreY, p.RotationDegrees, p.Rect.Width);
            var fresh = !s.Node.Visible;
            if (fresh)
            {
                s.Now = origin;
                s.Node.Visible = true;
            }
            // A card still on its way keeps the time it has left (the pointer moving during the
            // opening flight must not make it jump).
            var left = Math.Max(0, s.Delay + s.Duration - s.Elapsed);
            s.From = s.Now;
            s.To = to;
            s.Elapsed = 0;
            s.Delay = fresh && stagger ? i * step : 0;
            s.Duration = Motion.Reduced ? 0 : fresh ? seconds : Math.Max(seconds, Math.Min(left, Tokens.FanFlightSeconds));
            s.Z = p.Z;
            var selected = _pick.SelectedIndex == i;
            s.Card.SetLook(selected ? CardGlow.Playable : _pick.Rises(i) ? CardGlow.Selectable : CardGlow.None, _pick.Dimmed(i));
            Apply(s);
        }
        // Godot picks and draws by tree order.
        var order = 0;
        foreach (var s in _slots.OrderBy(s => s.Z)) _cards.MoveChild(s.Node, order++);
        ShowPreview();
    }

    private Vector4 FromPile(float cardWidth)
    {
        var pile = Origin();
        var at = pile.GetCenter() - GetGlobalRect().Position;
        return new Vector4(at.X, at.Y, 0, Mathf.Min(cardWidth, Mathf.Max(24, pile.Size.X * 0.7f)));
    }

    private static void Apply(Slot s)
    {
        var t = s.Duration <= 0 ? 1.0 : Math.Clamp((s.Elapsed - s.Delay) / s.Duration, 0, 1);
        var eased = (float)(1 - Math.Pow(1 - t, 3));
        s.Now = s.From.Lerp(s.To, eased);
        s.Node.Position = new Vector2(s.Now.X, s.Now.Y) - s.Node.Size / 2;
        s.Node.RotationDegrees = s.Now.Z;
        var scale = s.Node.Size.X > 0 ? s.Now.W / s.Node.Size.X : 1;
        s.Node.Scale = new Vector2(scale, scale);
    }

    private static bool Flying(Slot s) => s.Elapsed < s.Delay + s.Duration;

    /// <summary>Some card is still on its way (the debug driver waits).</summary>
    public bool IsMoving => _slots.Concat(_leaving).Any(Flying);

    public override void _Process(double delta)
    {
        if (Held) HeldFor += delta;
        foreach (var s in _slots)
            if (Flying(s))
            {
                s.Elapsed += delta;
                Apply(s);
            }
        for (var i = _leaving.Count - 1; i >= 0; i--)
        {
            var s = _leaving[i];
            s.Elapsed += delta;
            Apply(s);
            if (Flying(s)) continue;
            s.Node.QueueFree();
            _leaving.RemoveAt(i);
        }
        if (!_closing) return;
        _closingFor += delta;
        if (_closingFor > Tokens.FanFlightSeconds + Tokens.FanStaggerTotalSeconds) QueueFree();
    }

    private void FlyOff(Slot s, Rect2? destination)
    {
        var to = destination ?? Origin();
        var at = to.GetCenter() - GetGlobalRect().Position;
        s.From = s.Now;
        s.To = new Vector4(at.X, at.Y, 0, Mathf.Max(24, Mathf.Min(to.Size.X, s.Now.W) * 0.7f));
        s.Elapsed = 0;
        s.Delay = 0;
        s.Duration = Motion.Reduced ? 0 : Tokens.FanFlightSeconds;
        s.Card.SetLook(CardGlow.None, false);
        _leaving.Add(s);
    }

    /// <summary>The prompt was answered: stay up, taking no input, in case the next pick follows.</summary>
    public void Hold()
    {
        Held = true;
        HeldFor = 0;
        _preview.Visible = false;
        foreach (var b in _buttons.GetChildren().OfType<Button>()) b.Disabled = true;
        ReleaseFocusInside();
    }

    private void ReleaseFocusInside()
    {
        if (IsInsideTree() && GetViewport().GuiGetFocusOwner() is { } owner && (owner == this || IsAncestorOf(owner))) owner.ReleaseFocus();
    }

    /// <summary>Close: at once it takes no input and leaves its screen; the cards fly back to their
    /// pile (a taken one to where it went) while the board comes back, then it frees itself.</summary>
    public void Close()
    {
        if (_closing || !IsInstanceValid(this) || IsQueuedForDeletion()) return;
        _closing = true;
        if (Motion.Reduced || !IsInsideTree())
        {
            GetParent()?.RemoveChild(this);
            QueueFree();
            return;
        }
        var destinations = _slots.ToDictionary(s => s.Id, s => Destination(s.Id));
        ReleaseFocusInside();
        SetMeta(ModalShell.ClosingMeta, true);
        SetProcessInput(false);
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
        foreach (var b in _buttons.GetChildren().OfType<Button>())
        {
            b.MouseFilter = MouseFilterEnum.Ignore;
            b.FocusMode = FocusModeEnum.None;
        }
        Reparent(GetTree().Root, false);
        this.Full();
        var step = _slots.Count == 0 ? 0 : Math.Min(Tokens.FanStaggerSeconds, Tokens.FanStaggerTotalSeconds / _slots.Count);
        for (var i = 0; i < _slots.Count; i++)
        {
            var s = _slots[i];
            FlyOff(s, destinations[s.Id]);
            s.Delay = i * step;
        }
        _slots.Clear();
        MotionTrace.Mark("modal-close", _header, _title.Text);
        var t = CreateTween().SetParallel();
        foreach (var c in new Control[] { _header, _buttons, _hint, _preview }) t.TweenProperty(c, "modulate:a", 0f, Tokens.ModalOutSeconds);
        t.TweenMethod(Callable.From<float>(a => _behindMaterial.SetShaderParameter("amount", a)), 1f, 0f, Tokens.FanFlightSeconds);
    }

    // ── Buttons ──────────────────────────────────────────────────────────
    /// <summary>Replace the buttons under the arc; Tab walks the fan, then them.</summary>
    public void SetButtons(params Button[] buttons)
    {
        var focus = GetViewport()?.GuiGetFocusOwner();
        var at = focus == null ? -1 : _buttons.GetChildren().IndexOf(focus);
        foreach (var old in _buttons.GetChildren())
        {
            _buttons.RemoveChild(old);
            old.QueueFree();
        }
        foreach (var b in buttons)
        {
            b.CustomMinimumSize = new Vector2(Mathf.Max(b.CustomMinimumSize.X, 190), FanGeometry.ButtonsHeight);
            _buttons.AddChild(b);
            // Room for the key beside a centred label (#147): else the keycap is not drawn.
            if (b.GetChildren().OfType<Keycap>().FirstOrDefault() is { } cap)
                b.CustomMinimumSize = new Vector2(Mathf.Max(Tokens.FanPrimaryWidth, cap.CentredWidth()), FanGeometry.ButtonsHeight);
        }
        var ring = new List<Control> { this };
        ring.AddRange(buttons.Where(b => !b.Disabled));
        if (!IsInsideTree()) return;
        for (var i = 0; i < ring.Count; i++)
        {
            ring[i].FocusNext = ring[i].GetPathTo(ring[(i + 1) % ring.Count]);
            ring[i].FocusPrevious = ring[i].GetPathTo(ring[(i - 1 + ring.Count) % ring.Count]);
        }
        // Focus stays where it was; a pressed or vanished button leaves it on the fan, never on a
        // button Enter would press by surprise.
        if (at >= 0)
        {
            if (at < buttons.Length && !buttons[at].Disabled) buttons[at].GrabFocus();
            else GrabFocus();
        }
    }

    public void FocusFan() => Callable.From(() =>
    {
        if (IsInsideTree() && !_closing) GrabFocus();
    }).CallDeferred();

    // ── Input ────────────────────────────────────────────────────────────
    private bool Active => !_closing && !Held && !Covered() && _pick != null && _layout != null;

    public override void _Input(InputEvent e)
    {
        if (!Active) return;
        switch (e)
        {
            case InputEventMouseMotion motion:
                PointerAt(motion.Position - GetGlobalRect().Position);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel:
                Step(wheel.ButtonIndex == MouseButton.WheelDown ? 1 : -1);
                GetViewport().SetInputAsHandled();
                break;
            case InputEventKey { Pressed: true, Keycode: Key.Left or Key.Right } key:
                Step(key.Keycode == Key.Right ? 1 : -1);
                GetViewport().SetInputAsHandled();
                break;
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        if (!Active) return;
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            if (CardAt(click.Position) is int i && _pick!.Click(i)) OnSelected();
            AcceptEvent();
        }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter })
        {
            if (_pick!.SelectFocused()) OnSelected();
            AcceptEvent();
        }
    }

    private void OnSelected()
    {
        Arrange(Tokens.FanTrackSeconds);
        SelectionChanged?.Invoke();
    }

    private void PointerAt(Vector2 local)
    {
        var focus = _layout!.FocusAt(local.X, local.Y);
        // Only the pointer leaving the arc clears the focus; moving elsewhere keeps a keyboard step.
        if (focus == null && !_pointerOnArc) return;
        _pointerOnArc = focus != null;
        _pick!.PointAt(focus);
        Arrange(Tokens.FanTrackSeconds);
    }

    private void Step(int delta)
    {
        _pick!.Step(delta);
        GrabFocus();
        Arrange(Tokens.FanTrackSeconds);
    }

    // The card drawn on top at a point of the fan, from where the cards are now.
    private int? CardAt(Vector2 local)
    {
        var placed = _slots.Select(s =>
        {
            var height = s.Node.Size.X > 0 ? s.Now.W * s.Node.Size.Y / s.Node.Size.X : 0;
            return new Placement(new Box(s.Now.X - s.Now.W / 2, s.Now.Y - height / 2, s.Now.W, height), s.Now.Z, s.Z);
        }).ToList();
        return FanLayout.HitTest(placed, local.X, local.Y);
    }

    // ── The large preview ────────────────────────────────────────────────
    private void ShowPreview()
    {
        if (_pick?.FocusedIndex is not int i || i >= _slots.Count || Held)
        {
            _preview.Visible = false;
            return;
        }
        var face = _slots[i].Face;
        // A long rules text may grow the painted frame a little; it is then scaled to fit.
        _preview.PreviewMaxHeight = CardNode.Canonical.Y * 1.4f;
        _preview.SetFace(face);
        _preview.SetLook(!_pick.Choosable(i) ? CardGlow.None : _pick.SelectedIndex == i ? CardGlow.Playable : CardGlow.Selectable, false);
        _preview.Visible = true;
        PlacePreview();
    }

    private void PlacePreview()
    {
        if (_layout == null || !_preview.Visible) return;
        var box = _layout.Geometry.Preview;
        var width = Mathf.Min(box.Width, box.Height * CardNode.Canonical.X / _preview.FrameHeight);
        _preview.MoveTo(new Placement(new Box(box.CentreX - width / 2, box.Y, width, width * CardNode.Canonical.Y / CardNode.Canonical.X), 0, 0), false);
    }

    /// <summary>The preview card (layout audit).</summary>
    public Control PreviewCard => _preview;

    public int CardCount => _slots.Count;

    /// <summary>The name the preview shows, or null (scenario state).</summary>
    public string? PreviewName => _preview.Visible ? _preview.Face.Name : null;

    // ── For the debug driver and gallery ─────────────────────────────────
    public bool Has(Guid id) => _slots.Any(s => s.Id == id);

    /// <summary>The card's place now (global, the box round its turned shape), or null.</summary>
    public Rect2? CardRect(Guid id) => _slots.FirstOrDefault(s => s.Id == id) is { } s
        ? s.Node.GetGlobalTransform() * new Rect2(Vector2.Zero, s.Node.Size)
        : null;

    /// <summary>The point (global) that brings the magnifier to the card and lies on it then.</summary>
    public Vector2? PointFor(Guid id)
    {
        var i = _slots.FindIndex(s => s.Id == id);
        if (i < 0 || _layout == null) return null;
        var (x, y) = _layout.AnchorOf(i);
        return GetGlobalRect().Position + new Vector2(x, y);
    }

    /// <summary>The card a click at <paramref name="global"/> would take, or null.</summary>
    public Guid? IdAt(Vector2 global) => CardAt(global - GetGlobalRect().Position) is int i ? _slots[i].Id : null;

    /// <summary>How many arrow steps from the focused card to <paramref name="id"/> (0 = focused;
    /// null = nothing focused yet, step once).</summary>
    public int? StepsTo(Guid id) => _pick?.FocusedIndex is int at ? _slots.FindIndex(s => s.Id == id) - at : null;

    /// <summary>Gallery: the magnifier on card <paramref name="index"/>.</summary>
    public void DebugFocus(int index)
    {
        if (_pick == null || _slots.Count == 0) return;
        _pick.PointAt(Math.Clamp(index, 0, _slots.Count - 1));
        Arrange(0);
    }

    /// <summary>Gallery: select a card as a click would.</summary>
    public void DebugSelect(Guid id)
    {
        var i = _slots.FindIndex(s => s.Id == id);
        if (i >= 0 && _pick!.Click(i)) OnSelected();
    }
}
