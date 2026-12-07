using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Paint;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>The player plate (left side): life ring, name, a status line (hand size or mana
/// pool), the library's count and the graveyard and exile piles (<see cref="ZonePile"/>, #153). The
/// life ring is a real button: it is how a player is chosen as a target.</summary>
public partial class PlayerPlate : VBoxContainer
{
    private readonly bool _isYou;
    private readonly Button _life;
    private readonly Label _name;
    private readonly Label _status;
    private readonly HBoxContainer _pips;
    private readonly PanelContainer _library;
    private readonly Label _libraryCount;
    private readonly ZonePile _grave;
    private readonly ZonePile _exile;
    private PlayerView? _player;
    private readonly Label _priority;
    private readonly Button _show;
    private readonly Control _zones;
    private string _ringState = "";

    private const int LifeRingSize = 64, InfoGap = 12;

    public PlayerPlate(bool isYou)
    {
        _isYou = isYou;
        AddThemeConstantOverride("separation", 10);
        _life = new Button { CustomMinimumSize = new Vector2(LifeRingSize, LifeRingSize), FocusMode = FocusModeEnum.All, ThemeTypeVariation = V.LifeRing };
        _life.Pressed += () => { if (_player != null) LifeClicked?.Invoke(_player.Id); };
        _name = Label("", V.Eyebrow);
        _name.AddThemeColorOverride("font_color", Tokens.Text);
        _name.AddThemeFontSizeOverride("font_size", 15);
        _status = Label("", V.Muted, wrap: true);
        // A wrapped label's minimum height is its line count at the width it has now. A plate
        // made for a seat that joins a laid-out column (#190) would start at width 0, one word a
        // line, and the column sorted with that height keeps it. Start at the width the plate
        // gives it (the left column less the life ring and the gap).
        _status.Size = new Vector2(Tokens.LeftColumn - LifeRingSize - InfoGap, 0);
        _pips = HBox(3);
        _priority = Label("Has priority", V.Small);
        _priority.AddThemeColorOverride("font_color", Tokens.Brass);
        _priority.TooltipText = "This player is deciding what to do (CR 117)";
        _priority.MouseFilter = MouseFilterEnum.Pass;
        _priority.Visible = false;
        // Only on a short plate (another player whose side of the table is not the one drawn).
        _show = Button("Show board", V.ChipSmall, () => { if (_player != null) ShowClicked?.Invoke(_player.Id); });
        _show.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _show.Visible = false;
        var info = VBox(4, _name, _priority, _status, _pips, _show);
        info.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        info.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        info.CustomMinimumSize = new Vector2(110, 0);
        AddChild(HBox(InfoGap, _life, info));

        _libraryCount = Label("0", V.Badge, HorizontalAlignment.Center);
        _library = Panel(V.Info, VBox(0, Label("Library", V.Muted, HorizontalAlignment.Center), _libraryCount));
        _library.TooltipText = "Cards left in the library";
        _library.MouseFilter = MouseFilterEnum.Pass;
        _library.CustomMinimumSize = new Vector2(0, Tokens.PileHeight);
        _grave = new ZonePile("Grave");
        _grave.Pressed += () => ZoneClicked?.Invoke(_player!, "Graveyard");
        _exile = new ZonePile("Exile");
        _exile.Pressed += () => ZoneClicked?.Invoke(_player!, "Exile");
        _zones = HBox(6, _library.Expand(), _grave.Expand(), _exile.Expand());
        AddChild(_zones);
        SetRing("");
    }

    public event Action<Guid>? LifeClicked;
    public event Action<PlayerView, string>? ZoneClicked;

    /// <summary>"Show board" on a short plate: draw this player's side of the table.</summary>
    public event Action<Guid>? ShowClicked;

    /// <summary>A short plate (#190): another player whose battlefield is not the one drawn. The
    /// life ring, name and status stay (the player can still be picked as a target); the library
    /// and the piles show only while a pile is lit, and "Show board" brings their side up.</summary>
    public bool Compact { get; set; }

    public Control LibraryButton => _library;

    /// <summary>Printed card data, for the faces on the piles.</summary>
    public ICardInfoService? Cards { get; set; }

    /// <summary>The current prompt lets this player be picked (audit).</summary>
    public bool IsSelectable { get; private set; }
    public ZonePile GraveButton => _grave;
    public ZonePile ExileButton => _exile;
    public Button LifeRing => _life;

    /// <summary>The graveyard / exile piles that hold cards you can cast or choose now (in the Tab ring).</summary>
    public IEnumerable<Control> LitZones => new[] { _grave, _exile }.Where(p => p.IsLit);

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
        _grave.Render(player.Graveyard, Cards, castableFromGrave, choose);
        _exile.Render(player.Exile, Cards, castableFromExile, choose);
        _status.Text = statusOverride ?? (_isYou ? "" : $"{player.HandCount} card{(player.HandCount == 1 ? "" : "s")} in hand");
        _status.ThemeTypeVariation = statusOverride != null ? V.Warning : V.Muted;
        // A selectable player's caption ("Legal target") is cyan, the colour of what can be picked.
        if (statusOverride != null && selectable) _status.AddThemeColorOverride("font_color", Tokens.TargetCaption);
        else _status.RemoveThemeColorOverride("font_color");
        _status.Visible = _status.Text.Length > 0;
        RenderPips(player.Mana);
        _life.Disabled = false;
        _priority.Visible = hasPriority;
        _show.Visible = Compact;
        _show.TooltipText = $"Show {player.ShortName}'s side of the table";
        _zones.Visible = !Compact || _grave.IsLit || _exile.IsLit;
        SetRing(chosen ? "chosen" : selectable ? "target" : player.IsActive ? "active" : "");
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
