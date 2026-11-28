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
                TooltipText = $"Stop at {segment.ToLowerInvariant()} on the bot's turn even when you can only make mana",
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
        _secondary = HBox(8);
        _concede = Button("Concede", null, ArmConcede, Tokens.PillHeight);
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
    public void SetPrimary(string text, Action? onPressed, string variation = V.Primary)
    {
        _primary.Text = text;
        _primary.ThemeTypeVariation = variation;
        _onPrimary = onPressed;
        _primary.Disabled = onPressed == null;
    }

    public void PressPrimary()
    {
        if (!_primary.Disabled) _onPrimary?.Invoke();
    }

    public void SetSecondary(params SecondaryAction[] actions)
    {
        foreach (var c in _secondary.GetChildren())
            if (c != _concede) c.QueueFree();
        if (_concede.GetParent() == null) _secondary.AddChild(_concede);
        foreach (var a in actions)
        {
            var b = Button(a.Text, null, a.OnPressed, Tokens.PillHeight);
            b.Disabled = !a.Enabled;
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            if (a.Toggled)
            {
                b.ToggleMode = true;
                b.ThemeTypeVariation = V.Chip;
                b.SetPressedNoSignal(true);
            }
            if (a.Tooltip != null) b.TooltipText = a.Tooltip;
            _secondary.AddChild(b);
        }
        _secondary.MoveChild(_concede, -1);
    }

    /// <summary>Light the phase-track segment of the current step.</summary>
    public void SetPhase(string? phase, bool yourTurn)
    {
        var current = PhaseTrack.SegmentOf(phase);
        for (var i = 0; i < _stops.Length; i++)
        {
            var on = i == current;
            _stops[i].ThemeTypeVariation = V.Stop;
            if (on)
            {
                _stops[i].AddThemeColorOverride("font_color", yourTurn ? Tokens.Gold : Tokens.Ember);
                _stops[i].AddThemeColorOverride("font_pressed_color", yourTurn ? Tokens.Gold : Tokens.Ember);
                _stops[i].AddThemeStyleboxOverride("normal", NightglassTheme.Box(Tokens.ButtonSurface, yourTurn ? Tokens.Gold : Tokens.Ember, 2, 22,
                    (yourTurn ? Tokens.GoldGlow : Tokens.EmberGlow) with { A = 0.45f }, 12));
                _stops[i].AddThemeStyleboxOverride("pressed", _stops[i].GetThemeStylebox("normal"));
            }
            else
            {
                _stops[i].RemoveThemeColorOverride("font_color");
                _stops[i].RemoveThemeColorOverride("font_pressed_color");
                _stops[i].RemoveThemeStyleboxOverride("normal");
                _stops[i].RemoveThemeStyleboxOverride("pressed");
            }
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
