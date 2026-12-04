using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Ui.Board;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>A secondary action under the big button.</summary>
public sealed record SecondaryAction(string Text, Action OnPressed, bool Enabled = true, bool Toggled = false, string? Tooltip = null);

/// <summary>
/// The action cluster (bottom right): what is being asked, a hint, an optional info panel,
/// a refusal line, the phase track with stop toggles, one large contextual button and a row of
/// secondary buttons ending in Concede (which asks once more before it acts).
/// </summary>
public partial class ActionCluster : VBoxContainer
{
    private readonly Label _heading;
    // The heading when it holds mana symbols ("Pay {1}{R} for Lightning Bolt"): drawn with pips.
    private readonly RichTextLabel _headingPips;
    private readonly Label _hint;
    private readonly PanelContainer _info;
    private readonly RichTextLabel _infoText;
    private readonly Label _rejection;
    private readonly Button[] _stops;
    private readonly Button _primary;
    private readonly HBoxContainer _secondary;
    private readonly Button _concede;
    private Action? _onPrimary;
    private double _concedeArmed = -1;

    public ActionCluster()
    {
        AddThemeConstantOverride("separation", 10);
        Alignment = AlignmentMode.End;
        _heading = Label("", V.Heading, HorizontalAlignment.Right, wrap: true);
        _hint = Label("", V.Small, HorizontalAlignment.Right, wrap: true);
        _headingPips = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _infoText = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, MouseFilter = MouseFilterEnum.Ignore };
        _info = Panel(V.Info, _infoText);
        _rejection = Label("", V.Warning, HorizontalAlignment.Right, wrap: true);

        var settings = SessionHost.Instance.Settings;
        _stops = PhaseTrack.Segments.Select(segment =>
        {
            var b = new Button
            {
                Text = segment,
                ThemeTypeVariation = V.Stop,
                ToggleMode = true,
                ButtonPressed = settings.PhaseStops.Contains(segment),
                CustomMinimumSize = new Vector2(0, Tokens.PillHeight),
                FocusMode = FocusModeEnum.All,
                TooltipText = $"Stop at {segment.ToLowerInvariant()} on your opponent's turn even when you can only make mana",
            };
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            b.Toggled += on =>
            {
                if (on) settings.PhaseStops.Add(segment);
                else settings.PhaseStops.Remove(segment);
                settings.Save();
            };
            return b;
        }).ToArray();
        var track = HBox(5, _stops);

        _primary = new Button { ThemeTypeVariation = V.Primary, CustomMinimumSize = new Vector2(0, Tokens.PrimaryHeight), FocusMode = FocusModeEnum.All };
        _primary.Pressed += () => _onPrimary?.Invoke();
        _primaryKey = new Keycap();
        _primary.AddChild(_primaryKey);
        _secondary = HBox(8);
        _concede = Button("Concede", V.Destructive, ArmConcede, Tokens.PillHeight);
        _concede.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        AddChild(_heading);
        AddChild(_headingPips);
        AddChild(_hint);
        AddChild(_info);
        AddChild(_rejection);
        AddChild(track);
        AddChild(_primary);
        AddChild(_secondary);
        Set("", "");
    }

    /// <summary>Concede was confirmed.</summary>
    public event Action? Concede;

    public Button Primary => _primary;

    /// <summary>The status heading as set (audit / review).</summary>
    public string Heading => _heading.Text;

    /// <summary>The hint under the heading (audit / review).</summary>
    public string Hint => _hint.Text;

    /// <summary>The secondary buttons (Full control, Cancel, Concede...).</summary>
    public IEnumerable<Button> Secondary => _secondary.GetChildren().OfType<Button>();

    /// <summary>The cluster's controls in Tab order: the big button, the secondary buttons, the phase stops.</summary>
    public IEnumerable<Control> TabOrder => new Control[] { _primary }.Concat(Secondary).Concat(_stops)
        .Where(c => c.IsVisibleInTree() && c.FocusMode == FocusModeEnum.All && c is not BaseButton { Disabled: true } && !c.IsQueuedForDeletion());

    public void Set(string heading, string hint, string? infoBbcode = null)
    {
        _heading.Text = heading;
        var pips = heading.Contains('{');
        _heading.Visible = !pips;
        _headingPips.Visible = pips;
        if (pips)
        {
            _headingPips.AddThemeFontOverride("normal_font", _heading.GetThemeFont("font"));
            _headingPips.AddThemeFontSizeOverride("normal_font_size", _heading.GetThemeFontSize("font_size"));
            _headingPips.Text = "[right]" + ManaBbcode.Pips(heading.Replace("[", "[lb]")) + "[/right]";
        }
        _hint.Text = hint;
        _hint.Visible = hint.Length > 0;
        _infoText.Text = infoBbcode ?? "";
        _info.Visible = !string.IsNullOrEmpty(infoBbcode);
    }

    /// <summary>The engine's refusal, already readable (<see cref="Majik.Client.Ui.Interaction.RejectionText"/>).</summary>
    public void SetRejection(string? text)
    {
        _rejection.Text = text ?? "";
        _rejection.Visible = text != null;
    }

    /// <summary>The big button. Null <paramref name="onPressed"/> disables it (waiting states).</summary>
    private readonly Keycap _primaryKey;

    public void SetPrimary(string text, Action? onPressed, string variation = V.Primary)
    {
        // The label is the action; the key is a keycap at the button's right edge.
        var (label, key) = Majik.Client.Ui.Interaction.KeyHint.Split(text);
        _primary.Text = label;
        _primaryKey.Key = key;
        _primary.ThemeTypeVariation = variation;
        _onPrimary = onPressed;
        _primary.Disabled = onPressed == null;
    }

    public void PressPrimary()
    {
        if (!_primary.Disabled) _onPrimary?.Invoke();
    }

    // The current action of each secondary button (a button is reused while its slot holds the
    // same kind of action, so a refresh never frees a button the Tab ring or focus points at).
    private readonly Dictionary<Button, Action> _secondaryActions = new();

    /// <summary>The secondary buttons were added or removed (#29): the Tab ring must be relinked
    /// now, before the next key press, not on the next frame.</summary>
    public event Action? TabOrderChanged;

    public void SetSecondary(params SecondaryAction[] actions)
    {
        if (_concede.GetParent() == null) _secondary.AddChild(_concede);
        var existing = Secondary.Where(b => b != _concede && !b.IsQueuedForDeletion()).ToList();
        var changed = existing.Count != actions.Length;
        for (var i = 0; i < actions.Length; i++)
        {
            var a = actions[i];
            var (label, key) = Majik.Client.Ui.Interaction.KeyHint.Split(a.Text);
            Button b;
            if (i < existing.Count) b = existing[i];
            else
            {
                b = Button(label, null, () => { }, Tokens.PillHeight);
                b.Pressed += () => { if (_secondaryActions.TryGetValue(b, out var act)) act(); };
                b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                _secondary.AddChild(b);
            }
            _secondaryActions[b] = a.OnPressed;
            b.Text = label;
            var cap = b.GetChildren().OfType<Keycap>().FirstOrDefault();
            if (key == null) cap?.QueueFree();
            else if (cap == null) b.AddChild(new Keycap { Key = key, Small = true });
            else cap.Key = key;
            if (b.Disabled == a.Enabled) changed = true;
            b.Disabled = !a.Enabled;
            b.ToggleMode = a.Toggled;
            b.ThemeTypeVariation = a.Toggled ? V.Chip : "";
            b.SetPressedNoSignal(a.Toggled);
            b.TooltipText = a.Tooltip ?? "";
        }
        // Buttons no longer needed leave the tree now (never left behind as freed nodes).
        foreach (var extra in existing.Skip(actions.Length))
        {
            _secondaryActions.Remove(extra);
            if (extra.HasFocus()) extra.ReleaseFocus();
            _secondary.RemoveChild(extra);
            extra.QueueFree();
        }
        _secondary.MoveChild(_concede, -1);
        if (changed) TabOrderChanged?.Invoke();
    }

    /// <summary>Light the phase-track segment of the current step.</summary>
    public void SetPhase(string? phase, bool yourTurn)
    {
        var current = PhaseTrack.SegmentOf(phase);
        for (var i = 0; i < _stops.Length; i++)
        {
            // The current phase is its own variant of the stop pill (#28): gold on your turn, ember on the bot's.
            _stops[i].ThemeTypeVariation = i != current ? V.Stop : yourTurn ? V.StopNowYours : V.StopNowTheirs;
        }
    }

    private void ArmConcede()
    {
        if (_concedeArmed >= 0)
        {
            _concedeArmed = -1;
            _concede.Text = "Concede";
            Concede?.Invoke();
            return;
        }
        _concedeArmed = 0;
        _concede.Text = "Really concede?";
    }

    public override void _Process(double delta)
    {
        if (_concedeArmed < 0) return;
        _concedeArmed += delta;
        if (_concedeArmed > 4)
        {
            _concedeArmed = -1;
            _concede.Text = "Concede";
        }
    }
}

/// <summary>A small keycap ("Space", "Esc") at the right edge of its button, in Inter, in the
/// button's own text colour: secondary to the action words. The button's label never runs into
/// it (#23, <see cref="Majik.Client.Ui.Interaction.KeycapFit"/>): the label shrinks to a floor, else
/// the keycap is not drawn.</summary>
public partial class Keycap : Control
{
    private string? _key;
    private bool _dropped;
    private string _fittedFor = "";

    public string? Key
    {
        get => _key;
        set
        {
            _key = value;
            Visible = value != null;
            Refit();
        }
    }

    public bool Small { get; init; }

    public Keycap()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
        Resized += Refit;
    }

    public override void _EnterTree()
    {
        if (GetParent() is Button b) b.Draw += CheckText;
    }

    public override void _ExitTree()
    {
        if (GetParent() is Button b) b.Draw -= CheckText;
    }

    // The label changed under the keycap (SetPrimary): fit again.
    private void CheckText()
    {
        if (GetParent() is Button b && b.Text + "|" + b.Size.X != _fittedFor) Callable.From(Refit).CallDeferred();
    }

    private int _inset => Small ? Tokens.KeycapInsetSmall : Tokens.KeycapInset;

    private Vector2 CapSize(Font font)
    {
        var text = font.GetStringSize(_key ?? "", HorizontalAlignment.Left, -1, Small ? Tokens.FontKeycapSmall : Tokens.FontKeycap);
        return new Vector2(text.X + Tokens.KeycapPad.X * 2, text.Y + Tokens.KeycapPad.Y * 2);
    }

    /// <summary>Where the keycap is drawn, in the button's coordinates (null when not drawn): audit.</summary>
    public Rect2? CapRect
    {
        get
        {
            if (_key == null || _dropped || !IsVisibleInTree()) return null;
            var box = CapSize(GetThemeDefaultFont());
            return new Rect2(new Vector2(Size.X - box.X - _inset, (Size.Y - box.Y) / 2), box);
        }
    }

    private void Refit()
    {
        if (GetParent() is not Button button || !IsInsideTree()) return;
        _fittedFor = button.Text + "|" + button.Size.X;
        button.RemoveThemeFontSizeOverride("font_size");
        _dropped = false;
        if (_key != null && button.Text.Length > 0 && Size.X > 0)
        {
            var font = button.GetThemeFont("font");
            var size = button.GetThemeFontSize("font_size");
            var label = font.GetStringSize(button.Text, HorizontalAlignment.Left, -1, size).X;
            var floor = Small ? Tokens.FontBodyMin : Tokens.FontPrimaryMin;
            var fit = Majik.Client.Ui.Interaction.KeycapFit.Choose(Size.X, label, CapSize(GetThemeDefaultFont()).X, _inset, Tokens.KeycapGap, size, floor);
            if (fit.FontSize != size) button.AddThemeFontSizeOverride("font_size", fit.FontSize);
            _dropped = !fit.ShowKeycap;
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_key == null || _dropped || GetParent() is not Button button) return;
        var font = GetThemeDefaultFont();
        var size = Small ? Tokens.FontKeycapSmall : Tokens.FontKeycap;
        var ink = button.GetThemeColor(button.Disabled ? "font_disabled_color" : "font_color");
        var pad = Tokens.KeycapPad;
        var box = CapSize(font);
        var at = new Vector2(Size.X - box.X - _inset, (Size.Y - box.Y) / 2);
        var cap = new StyleBoxFlat
        {
            BgColor = new Color(ink, 0.08f), BorderColor = new Color(ink, 0.45f),
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 2,
        };
        DrawStyleBox(cap, new Rect2(at, box));
        DrawString(font, at + new Vector2(pad.X, pad.Y + font.GetAscent(size)), _key, HorizontalAlignment.Left, -1, size, new Color(ink, 0.8f));
    }
}
