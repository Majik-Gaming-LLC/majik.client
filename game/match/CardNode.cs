using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Layout;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>
/// The card scene. Shows the real card image when it is cached; until then a text-only frame
/// (name, cost, type line, rules text, P/T). The client draws nothing on the card face; it adds
/// only what sits around it: glow, dimming, tapped rotation, a current P/T badge, counters, a
/// tag ("Attacking") and a pile count. Built at one canonical size and scaled to its slot, so
/// the absolute layout inside it is the only absolute layout in the client.
/// </summary>
public partial class CardNode : Control
{
    public static readonly Vector2 Canonical = Tokens.CardHand;

    private static readonly Shader FaceShader = new()
    {
        Code = """
            shader_type canvas_item;
            uniform float radius = 0.0475;
            uniform float aspect = 1.393;
            uniform float brightness = 1.0;
            uniform float saturation = 1.0;
            void fragment() {
                vec4 c = texture(TEXTURE, UV);
                vec2 size = vec2(1.0, aspect);
                vec2 p = UV * size;
                vec2 q = abs(p - size * 0.5) - (size * 0.5 - vec2(radius));
                float d = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
                float a = 1.0 - smoothstep(-0.006, 0.0, d);
                float g = dot(c.rgb, vec3(0.299, 0.587, 0.114));
                c.rgb = mix(vec3(g), c.rgb, saturation) * brightness;
                COLOR = vec4(c.rgb, c.a * a) * COLOR;
            }
            """,
    };

    private readonly Panel _glow = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly TextureRect _art = new()
    {
        MouseFilter = MouseFilterEnum.Ignore,
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
        StretchMode = TextureRect.StretchModeEnum.Scale,
    };
    private readonly ShaderMaterial _material = new() { Shader = FaceShader };
    private readonly PanelContainer _frame;
    private readonly VBoxContainer _full;
    private readonly CenterContainer _compact;
    private readonly Label _name, _cost, _type, _text, _framePt, _bigName;
    private readonly PanelContainer _ptBadge, _counterBadge, _tagPill, _countPill;
    private readonly Label _pt, _counters, _tag, _count;
    private Tween? _move;
    private Tween? _pulse;
    private CardGlow _glowKind = (CardGlow)(-1);
    private float _scale = 1;
    private bool _dim;
    private Placement? _target;
    private string? _imageName;

    public CardNode()
    {
        Size = Canonical;
        CustomMinimumSize = Canonical;
        PivotOffset = Canonical / 2;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;

        AddChild(_glow);
        _glow.Size = Canonical;

        _art.Size = Canonical;
        _art.Material = _material;
        _art.Visible = false;
        AddChild(_art);

        // Name and type wrap at word boundaries only (never mid-word); rules text is cut at
        // the last whole line that fits, with an ellipsis (the enlarged preview shows it all).
        _name = Label("", V.CardName, wrap: true);
        _name.AutowrapMode = TextServer.AutowrapMode.Word;
        _name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _cost = Label("", V.CardCost);
        _type = Label("", V.CardType, wrap: true);
        _type.AutowrapMode = TextServer.AutowrapMode.Word;
        _text = Label("", V.CardText, wrap: true);
        _text.AutowrapMode = TextServer.AutowrapMode.Word;
        _text.SizeFlagsVertical = SizeFlags.ExpandFill;
        _text.ClipText = true;
        _text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _text.Resized += FitRulesText;
        _framePt = Label("", V.CardName, HorizontalAlignment.Right);
        var rule = new ColorRect { Color = Tokens.BrassLine, CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore };
        _full = VBox(4, HBox(4, _name, _cost), _type, rule, _text, _framePt);
        _full.MouseFilter = MouseFilterEnum.Ignore;
        _bigName = Label("", V.CardBig, HorizontalAlignment.Center, wrap: true);
        _bigName.CustomMinimumSize = new Vector2(Canonical.X - 20, 0);
        _bigName.AutowrapMode = TextServer.AutowrapMode.Word;
        _compact = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _compact.AddChild(_bigName);
        var stack = new Control { MouseFilter = MouseFilterEnum.Ignore };
        stack.AddChild(_full.Full());
        stack.AddChild(_compact.Full());
        _frame = Panel(V.TextFrame, stack);
        _frame.MouseFilter = MouseFilterEnum.Ignore;
        _frame.Size = Canonical;
        AddChild(_frame);

        _focusRing.Size = Canonical;
        AddChild(_focusRing);
        FocusEntered += () =>
        {
            var width = Mathf.Clamp(Mathf.RoundToInt(2 / _scale), 2, 5);
            _focusRing.AddThemeStyleboxOverride("panel", NightglassTheme.FocusRing(Mathf.RoundToInt(Canonical.X * Tokens.CardCornerFraction) + 4, width));
            _focusRing.Visible = true;
            Hovered?.Invoke(this, true);
        };
        FocusExited += () =>
        {
            _focusRing.Visible = false;
            Hovered?.Invoke(this, false);
        };
        FocusMode = FocusModeEnum.None;

        (_ptBadge, _pt) = Badge(V.BadgePanel, V.Badge);
        (_counterBadge, _counters) = Badge(V.BadgePanel, V.Small);
        (_tagPill, _tag) = Badge(V.Pill, V.Tag);
        (_countPill, _count) = Badge(V.Pill, V.Tag);
        foreach (var b in new Control[] { _ptBadge, _counterBadge, _tagPill, _countPill }) b.Visible = false;
    }

    /// <summary>Instance id (or stack object id) this node shows.</summary>
    public Guid Key { get; set; }

    /// <summary>The card as of the last render (null for stack abilities and previews).</summary>
    public CardView? Card { get; set; }

    public BoardZone Zone
    {
        get => _zone;
        set { _zone = value; UpdateFocusable(); }
    }

    private BoardZone _zone;

    /// <summary>Whether Tab / arrow keys may land here; null = automatic (a card in hand, or
    /// any card glowing as actionable). Modal tiles set it from whether they can be clicked.</summary>
    public bool? KeyboardFocusable
    {
        get => _keyboardFocusable;
        set { _keyboardFocusable = value; UpdateFocusable(); }
    }

    private bool? _keyboardFocusable;
    private readonly Panel _focusRing = new() { MouseFilter = MouseFilterEnum.Ignore, Visible = false };

    private void UpdateFocusable()
    {
        var can = !Leaving && (_keyboardFocusable ?? (_zone == BoardZone.Hand || (_glowKind > CardGlow.None && !_dim)));
        FocusMode = can ? FocusModeEnum.All : FocusModeEnum.None;
        if (!can && HasFocus()) ReleaseFocus();
    }

    public CardFace Face { get; private set; } = CardFace.Hidden;

    /// <summary>Leaving the board: no longer clickable or re-targeted.</summary>
    public bool Leaving
    {
        get => _leaving;
        set { _leaving = value; UpdateFocusable(); }
    }

    private bool _leaving;

    public event Action<CardNode, MouseButton>? Clicked;
    public event Action<CardNode, bool>? Hovered;

    private static bool ReduceMotion => SessionHost.Instance?.Settings.ReduceMotion ?? false;

    private (PanelContainer, Label) Badge(string panel, string label)
    {
        var l = Label("", label, HorizontalAlignment.Center);
        var p = Panel(panel, l);
        p.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(p);
        return (p, l);
    }

    // The compact frame wraps between words only; a word too long for the card shrinks the
    // font instead of being split ("Bloodstained" never becomes "Bloodstain / ed").
    private void FitBigName()
    {
        _bigName.RemoveThemeFontSizeOverride("font_size");
        var font = _bigName.GetThemeFont("font");
        var size = _bigName.GetThemeFontSize("font_size");
        var words = _bigName.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        float Widest(int s) => words.Length == 0 ? 0 : words.Max(w => font.GetStringSize(w, HorizontalAlignment.Left, -1, s).X);
        var fit = size;
        while (fit > 12 && Widest(fit) > Canonical.X - 20) fit--;
        if (fit != size) _bigName.AddThemeFontSizeOverride("font_size", fit);
    }

    private void FitRulesText()
    {
        var line = _text.GetLineHeight() + _text.GetThemeConstant("line_spacing");
        _text.MaxLinesVisible = line <= 0 ? -1 : Math.Max(1, (int)(_text.Size.Y / line));
    }

    private float _badgeRotation = float.NaN;

    public override void _Process(double delta)
    {
        // Badges stay upright while the card face rotates (tapped, CR 701.26a).
        if (!Mathf.IsEqualApprox(Rotation, _badgeRotation)) UpdateBadges();
    }

    public override void _Ready()
    {
        MouseEntered += () => Hovered?.Invoke(this, true);
        MouseExited += () => Hovered?.Invoke(this, false);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (Leaving) return;
        if (e is InputEventMouseButton { Pressed: true } mb && mb.ButtonIndex is MouseButton.Left or MouseButton.Right)
        {
            Clicked?.Invoke(this, mb.ButtonIndex);
            AcceptEvent();
        }
        // Enter acts on the focused card like a left click; Space stays the primary action.
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Godot.Key.Enter or Godot.Key.KpEnter })
        {
            Clicked?.Invoke(this, MouseButton.Left);
            AcceptEvent();
        }
    }

    /// <summary>Show <paramref name="face"/>: the cached image if there is one, else the text frame.</summary>
    public void SetFace(CardFace face)
    {
        if (face == Face && _imageName == face.ImageName) return;
        Face = face;
        _name.Text = face.IsHidden ? "" : face.Name;
        _cost.Text = face.ManaCost;
        _type.Text = face.TypeLine;
        _text.Text = face.RulesText;
        _framePt.Text = face.PowerToughness ?? "";
        _bigName.Text = face.IsHidden ? "Majik" : face.Name;
        FitBigName();
        _full.Visible = !face.IsHidden && _scale * Canonical.X >= 95;
        _compact.Visible = !_full.Visible;
        if (_imageName != face.ImageName)
        {
            _imageName = face.ImageName;
            _art.Texture = null;
            _art.Visible = false;
            _frame.Visible = true;
            if (face.ImageName is { } name && CardImages.Instance?.Get(name, OnImage) is { } tex) ShowArt(tex);
        }
        UpdateBadges();
    }

    private void OnImage(string name, Texture2D texture)
    {
        if (IsInstanceValid(this) && name == _imageName) ShowArt(texture);
    }

    private void ShowArt(Texture2D texture)
    {
        _art.Texture = texture;
        _art.Visible = true;
        _frame.Visible = false;
        UpdateBadges(); // the P/T badge shows over art only
    }

    /// <summary>The badges round the card: current P/T, counters, a tag and a pile count.</summary>
    public void SetBadges(string? tag, CardGlow tagColour, int pileCount)
    {
        _tag.Text = tag ?? "";
        _tagPill.Visible = tag != null;
        var colour = tagColour switch
        {
            CardGlow.Blocking => Tokens.Green,
            CardGlow.Attacking => Tokens.Ember,
            CardGlow.Selectable or CardGlow.Chosen => Tokens.Cyan,
            CardGlow.Playable => Tokens.Gold,
            _ => Tokens.TextSoft,
        };
        _tagPill.SelfModulate = colour;
        _count.Text = pileCount > 1 ? $"×{pileCount}" : "";
        _countPill.Visible = pileCount > 1;
        UpdateBadges();
    }

    private void UpdateBadges()
    {
        var showPt = Face.PowerToughness != null && _art.Visible;
        _pt.Text = Face.PowerToughness ?? "";
        _ptBadge.Visible = showPt || (Face.PowerToughness != null && !_full.Visible);
        _counters.Text = Face.Counters ?? "";
        _counterBadge.Visible = Face.Counters != null;
        // Badges keep a readable size when the card is scaled down, and stay upright: each is
        // anchored to a corner of the card's on-screen (rotated) bounding box and counter-rotated.
        _badgeRotation = Rotation;
        var k = Mathf.Clamp(1f / _scale, 1f, 2.2f);
        var cos = Mathf.Abs(Mathf.Cos(Rotation));
        var sin = Mathf.Abs(Mathf.Sin(Rotation));
        var half = new Vector2(Canonical.X * cos + Canonical.Y * sin, Canonical.X * sin + Canonical.Y * cos) / 2;
        Place(_ptBadge, new Vector2(half.X + 6, half.Y + 8), new Vector2(1, 1), k);
        Place(_counterBadge, new Vector2(0, -half.Y - 6), new Vector2(0.5f, 1), k);
        Place(_tagPill, new Vector2(0, half.Y + 14), new Vector2(0.5f, 0), k);
        Place(_countPill, new Vector2(half.X + 4, -half.Y - 10), new Vector2(1, 0), k);
    }

    // Anchor a badge's pivot (a fraction of its size) at an on-screen offset from the card's
    // centre, upright whatever the card's rotation.
    private void Place(Control badge, Vector2 visualOffset, Vector2 pivot, float scale)
    {
        if (!badge.Visible) return;
        badge.ResetSize();
        var size = badge.GetCombinedMinimumSize();
        badge.Size = size;
        badge.PivotOffset = size * pivot;
        badge.Scale = new Vector2(scale, scale);
        badge.Rotation = -Rotation;
        var local = Canonical / 2 + visualOffset.Rotated(-Rotation);
        badge.Position = local - size * pivot;
    }

    /// <summary>Glow and dimming (colour meaning is fixed, see <see cref="CardGlow"/>).</summary>
    public void SetLook(CardGlow glow, bool dim)
    {
        _dim = dim;
        _material.SetShaderParameter("brightness", dim ? Tokens.DimBrightness : 1f);
        _material.SetShaderParameter("saturation", dim ? Tokens.DimSaturation : 1f);
        _frame.Modulate = dim ? new Color(0.62f, 0.62f, 0.66f) : Colors.White;
        if (glow == _glowKind) { UpdateFocusable(); return; }
        _glowKind = glow;
        UpdateFocusable();
        _pulse?.Kill();
        _pulse = null;
        _glow.Modulate = Colors.White;
        if (glow == CardGlow.None)
        {
            _glow.Visible = false;
            return;
        }
        var (ring, halo) = glow switch
        {
            CardGlow.Playable => (Tokens.Gold, Tokens.GoldGlow),
            CardGlow.Selectable => (Tokens.Cyan, Tokens.CyanGlow),
            CardGlow.Chosen => (Tokens.CyanBright, Tokens.CyanGlow with { A = 0.85f }),
            CardGlow.Attacking => (Tokens.Ember, Tokens.EmberGlow),
            _ => (Tokens.Green, Tokens.GreenGlow),
        };
        var ringWidth = Mathf.Clamp(Mathf.RoundToInt(Tokens.RingWidth / _scale), 3, 6);
        _glow.AddThemeStyleboxOverride("panel", NightglassTheme.Glow(ring, halo, Canonical.X, ringWidth,
            glow == CardGlow.Chosen ? Tokens.GlowSize + 10 : Tokens.GlowSize));
        _glow.Visible = true;
        if (!ReduceMotion && glow is CardGlow.Playable or CardGlow.Selectable)
        {
            _pulse = CreateTween().SetLoops();
            _pulse.TweenProperty(_glow, "modulate:a", 0.6f, Tokens.PulseSeconds / 2).SetTrans(Tween.TransitionType.Sine);
            _pulse.TweenProperty(_glow, "modulate:a", 1f, Tokens.PulseSeconds / 2).SetTrans(Tween.TransitionType.Sine);
        }
    }

    /// <summary>Move to <paramref name="p"/> (in the parent's coordinates). Tweens when asked and
    /// motion is allowed; a move that arrives mid-tween snaps to the new state.</summary>
    public void MoveTo(Placement p, bool animate, bool glide = false)
    {
        if (animate && _target == p) return;
        _target = p;
        var s = p.Rect.Width / Canonical.X;
        var position = new Vector2(p.Rect.X, p.Rect.Y) - PivotOffset * (1 - s);
        var rotation = Mathf.DegToRad(p.RotationDegrees);
        var scale = new Vector2(s, s);
        SetScaleMode(s);
        var running = _move != null && _move.IsValid() && _move.IsRunning();
        _move?.Kill();
        _move = null;
        if (!animate || (running && !glide) || ReduceMotion || !IsInsideTree())
        {
            Position = position;
            Rotation = rotation;
            Scale = scale;
            return;
        }
        _move = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        _move.TweenProperty(this, "position", position, Tokens.MoveSeconds);
        _move.TweenProperty(this, "rotation", rotation, Tokens.MoveSeconds);
        _move.TweenProperty(this, "scale", scale, Tokens.MoveSeconds);
    }

    private void SetScaleMode(float s)
    {
        if (Mathf.IsEqualApprox(s, _scale)) return;
        _scale = s;
        _full.Visible = !Face.IsHidden && s * Canonical.X >= 95;
        _compact.Visible = !_full.Visible;
        var glow = _glowKind;
        _glowKind = (CardGlow)(-1);
        SetLook(glow == (CardGlow)(-1) ? CardGlow.None : glow, _dim);
        UpdateBadges();
    }

    /// <summary>Fade in where it stands (a card that just appeared).</summary>
    public void FadeIn()
    {
        if (ReduceMotion) return;
        Modulate = new Color(1, 1, 1, 0);
        var t = CreateTween();
        t.TweenProperty(this, "modulate:a", 1f, Tokens.MoveSeconds);
    }

    /// <summary>Leave the board: tween towards <paramref name="to"/> (or fade in place) and free.</summary>
    public void LeaveTo(Vector2? to)
    {
        Leaving = true;
        MouseFilter = MouseFilterEnum.Ignore;
        if (ReduceMotion)
        {
            QueueFree();
            return;
        }
        _move?.Kill();
        _target = null;
        var t = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
        if (to is { } target)
        {
            t.TweenProperty(this, "position", target - PivotOffset, Tokens.MoveSeconds * 1.25);
            t.TweenProperty(this, "scale", new Vector2(0.25f, 0.25f), Tokens.MoveSeconds * 1.25);
        }
        t.TweenProperty(this, "modulate:a", 0f, Tokens.MoveSeconds * 1.25);
        t.Chain().TweenCallback(Callable.From(QueueFree));
    }
}
