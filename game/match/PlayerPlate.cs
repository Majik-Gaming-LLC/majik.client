using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Paint;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>The player plate (left side): life ring, name, a status line (hand size or mana
/// pool), and Library / Grave / Exile zone buttons. The life ring is a real button: it is how a
/// player is chosen as a target.</summary>
public partial class PlayerPlate : VBoxContainer
{
    private readonly bool _isYou;
    private readonly Button _life;
    private readonly Label _name;
    private readonly Label _status;
    private readonly HBoxContainer _pips;
    private readonly PanelContainer _library;
    private readonly Label _libraryCount;
    private readonly Button _grave;
    private readonly Button _exile;
    private readonly Label _graveCastable;
    private readonly Label _exileCastable;
    private PlayerView? _player;
    private readonly Label _priority;
    private string _ringState = "";

    public PlayerPlate(bool isYou)
    {
        _isYou = isYou;
        AddThemeConstantOverride("separation", 10);
        _life = new Button { CustomMinimumSize = new Vector2(64, 64), FocusMode = FocusModeEnum.All, ThemeTypeVariation = V.LifeRing };
        _life.Pressed += () => { if (_player != null) LifeClicked?.Invoke(_player.Id); };
        _name = Label("", V.Eyebrow);
        _name.AddThemeColorOverride("font_color", Tokens.Text);
        _name.AddThemeFontSizeOverride("font_size", 15);
        _status = Label("", V.Muted, wrap: true);
        _pips = HBox(3);
        _priority = Label("Has priority", V.Small);
        _priority.AddThemeColorOverride("font_color", Tokens.Brass);
        _priority.TooltipText = "This player is deciding what to do (CR 117)";
        _priority.MouseFilter = MouseFilterEnum.Pass;
        _priority.Visible = false;
        var info = VBox(4, _name, _priority, _status, _pips);
        info.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        info.CustomMinimumSize = new Vector2(110, 0);
        AddChild(HBox(12, _life, info));

        _libraryCount = Label("0", V.Badge, HorizontalAlignment.Center);
        _library = Panel(V.Info, VBox(0, Label("Library", V.Muted, HorizontalAlignment.Center), _libraryCount));
        _library.TooltipText = "Cards left in the library";
        _library.MouseFilter = MouseFilterEnum.Pass;
        _grave = ZoneButton("Grave", () => ZoneClicked?.Invoke(_player!, "Graveyard"));
        _exile = ZoneButton("Exile", () => ZoneClicked?.Invoke(_player!, "Exile"));
        _graveCastable = CastableBadge(_grave);
        _exileCastable = CastableBadge(_exile);
        var zones = HBox(6, _library.Expand(), _grave.Expand(), _exile.Expand());
        AddChild(zones);
        SetRing("");
    }

    public event Action<Guid>? LifeClicked;
    public event Action<PlayerView, string>? ZoneClicked;

    public Control LibraryButton => _library;

    /// <summary>The current prompt lets this player be picked (audit).</summary>
    public bool IsSelectable { get; private set; }
    public Control GraveButton => _grave;
    public Control ExileButton => _exile;
    public Button LifeRing => _life;

    /// <summary>The graveyard / exile piles that hold cards you can cast or choose now (in the Tab ring).</summary>
    public IEnumerable<Control> LitZones => new[] { _grave, _exile }
        .Where(b => (b.ThemeTypeVariation == V.ZoneLit || b.ThemeTypeVariation == V.ZoneTarget) && !b.Disabled);

    /// <summary>The count of cards the prompt lets you cast from a pile, a gold disc on its corner.</summary>
    private static Label CastableBadge(Button zone)
    {
        var badge = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            CustomMinimumSize = new Vector2(Tokens.ZoneBadge, Tokens.ZoneBadge), MouseFilter = MouseFilterEnum.Ignore, Visible = false,
        };
        badge.AddThemeColorOverride("font_color", Tokens.TextOnGold);
        badge.AddThemeFontSizeOverride("font_size", Tokens.FontBodyMin);
        badge.SetAnchorsPreset(LayoutPreset.TopRight);
        badge.Position = new Vector2(-Tokens.ZoneBadge + 4, -6);
        zone.AddChild(badge);
        return badge;
    }

    private static Button ZoneButton(string title, Action onPressed)
    {
        var b = new Button { ThemeTypeVariation = V.Zone, CustomMinimumSize = new Vector2(0, 48), FocusMode = FocusModeEnum.All };
        b.Text = title + "\n0";
        b.Pressed += onPressed;
        return b;
    }

    /// <summary>Show <paramref name="player"/>; <paramref name="selectable"/> lights the life ring
    /// cyan (a legal target / choice), <paramref name="chosen"/> brighter. A pile with cards the
    /// prompt lets you act on shows their count: gold to cast or use, cyan (<paramref name="choose"/>)
    /// to pick for a target or choice (#92).</summary>
    public void Render(PlayerView player, bool selectable, bool chosen, string? statusOverride = null, bool hasPriority = false,
        int castableFromGrave = 0, int castableFromExile = 0, bool choose = false)
    {
        _player = player;
        IsSelectable = selectable;
        _life.Text = player.Life.ToString();
        _life.TooltipText = $"{player.Name}: {player.Life} life";
        // "Bot · Burn", as the mockup writes it.
        _name.Text = _isYou ? "You" : player.Name.Replace(" — ", " · ");
        _libraryCount.Text = player.LibraryCount.ToString();
        _grave.Text = $"Grave\n{player.GraveyardCount}";
        _exile.Text = $"Exile\n{player.ExileCount}";
        _grave.Disabled = player.GraveyardCount == 0;
        _exile.Disabled = player.ExileCount == 0;
        Lit(_grave, _graveCastable, castableFromGrave, choose);
        Lit(_exile, _exileCastable, castableFromExile, choose);
        _status.Text = statusOverride ?? (_isYou ? "" : $"{player.HandCount} card{(player.HandCount == 1 ? "" : "s")} in hand");
        _status.ThemeTypeVariation = statusOverride != null ? V.Warning : V.Muted;
        // A selectable player's caption ("Legal target") is cyan, the colour of what can be picked.
        if (statusOverride != null && selectable) _status.AddThemeColorOverride("font_color", Tokens.TargetCaption);
        else _status.RemoveThemeColorOverride("font_color");
        _status.Visible = _status.Text.Length > 0;
        RenderPips(player.Mana);
        _life.Disabled = false;
        _priority.Visible = hasPriority;
        SetRing(chosen ? "chosen" : selectable ? "target" : player.IsActive ? "active" : "");
    }

    // Gold ring and glow plus the count when the priority prompt offers casts from this pile; cyan
    // when a target or choice prompt has legal picks in it.
    private static void Lit(Button zone, Label badge, int count, bool choose)
    {
        zone.ThemeTypeVariation = count == 0 ? V.Zone : choose ? V.ZoneTarget : V.ZoneLit;
        badge.Text = count.ToString();
        badge.Visible = count > 0;
        var colour = choose ? Tokens.Cyan : Tokens.Gold;
        badge.AddThemeStyleboxOverride("normal", NightglassTheme.Box(colour, colour, 0, Tokens.ZoneBadge / 2));
        zone.TooltipText = count == 0 ? ""
            : choose ? $"{count} card{(count == 1 ? "" : "s")} you can choose from here"
            : $"{count} card{(count == 1 ? "" : "s")} you can cast from here";
    }

    private void RenderPips(Majik.Core.Api.Dtos.ManaPoolDto mana)
    {
        foreach (var c in _pips.GetChildren()) c.QueueFree();
        void Add(char colour, int n)
        {
            for (var i = 0; i < Math.Min(n, 8); i++)
            {
                var pip = new Label { Text = colour == 'C' ? "◇" : colour.ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                pip.CustomMinimumSize = new Vector2(20, 20);
                pip.ThemeTypeVariation = V.Tag;
                pip.AddThemeStyleboxOverride("normal", NightglassTheme.Box(Tokens.Pip(colour), Tokens.Pip(colour), 0, 10));
                pip.AddThemeFontSizeOverride("font_size", Tokens.FontBodyMin);
                pip.TooltipText = $"{colour} mana in your pool";
                pip.MouseFilter = MouseFilterEnum.Pass;
                _pips.AddChild(pip);
            }
        }
        Add('W', mana.White);
        Add('U', mana.Blue);
        Add('B', mana.Black);
        Add('R', mana.Red);
        Add('G', mana.Green);
        Add('C', mana.Colorless + mana.Generic);
        _pips.Visible = _pips.GetChildCount() > 0;
    }

    private void SetRing(string state)
    {
        if (state == _ringState && _life.HasThemeStyleboxOverride("normal")) return;
        _ringState = state;
        // A lit sphere (radial highlight) in a brass ring with a soft outer ring (mockup);
        // a prompt's colour replaces the ring and adds its glow.
        var (ring, glow, width) = state switch
        {
            "chosen" => (Tokens.CyanBright, (Color?)(Tokens.CyanGlow with { A = 0.85f }), 4),
            "target" => (Tokens.Cyan, Tokens.CyanGlow, 3),
            "active" => (Tokens.Gold, Tokens.GoldGlow with { A = 0.5f }, 2),
            _ => (Tokens.Rgb(0xb8894a), (Color?)null, 2),
        };
        // The button component (#28): the ring inside the sphere's edge, the glow round it.
        var look = Tokens.Buttons.Life(_isYou, ring, width, glow);
        var name = $"life:{_isYou}:{state}";
        foreach (var (s, b) in new[] { ("normal", ButtonState.Rest), ("hover", ButtonState.Hover), ("pressed", ButtonState.On), ("hover_pressed", ButtonState.On), ("disabled", ButtonState.Rest) })
            _life.AddThemeStyleboxOverride(s, new ButtonBox(look, b, name));
        _life.AddThemeStyleboxOverride("focus", new ButtonBox(look, ButtonState.Rest, name, focus: true));
        _life.MouseDefaultCursorShape = state is "target" or "chosen" ? CursorShape.PointingHand : CursorShape.Arrow;
    }
}
