using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Board;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>
/// A player's command zone on their plate, beside their graveyard and exile (#187): the room for the
/// commander card (the card itself is a board node there, <see cref="BoardView.CommandRegion"/>, so
/// it is hovered, focused and clicked like any card), the commander tax (CR 903.8) and, when the
/// prompt offers the cast, its total cost as the engine gives it.
/// </summary>
public partial class CommandSlot : PanelContainer
{
    private readonly Control _cards = new() { MouseFilter = MouseFilterEnum.Ignore };
    private readonly Label _tax = Label("", V.Muted, HorizontalAlignment.Center);
    private readonly Label _caption = Label("", V.Muted, HorizontalAlignment.Center);
    private readonly ManaPips _cost = new();
    private int _count;

    public CommandSlot()
    {
        ThemeTypeVariation = V.Info;
        MouseFilter = MouseFilterEnum.Pass;
        CustomMinimumSize = new Vector2(0, Tokens.PileHeight);
        var body = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(body);
        _cards.SetAnchorsPreset(LayoutPreset.TopWide);
        // Shorter than a pile card by the room the tax line takes under it.
        _cards.OffsetBottom = Tokens.PileCard.Y - 3;
        _cards.Draw += DrawEmpty;
        _cards.Resized += _cards.QueueRedraw;
        body.AddChild(_cards);
        _tax.AddThemeColorOverride("font_color", Tokens.Brass);
        Strip(_tax, Tokens.PileCard.Y - 2);
        body.AddChild(_tax);
        Strip(_caption, Tokens.PileCard.Y + Tokens.CommandLine - 4);
        body.AddChild(_caption);
        var cost = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        cost.AddChild(_cost);
        Strip(cost, Tokens.PileCard.Y + Tokens.CommandLine - 1);
        body.AddChild(cost);
        // The panel's own padding would push the strips out of the slot.
        AddThemeStyleboxOverride("panel", NightglassTheme.Box(Tokens.CommandFill, Tokens.CommandEdge, 1, Tokens.CommandRadius));
    }

    private static void Strip(Control c, float top)
    {
        c.MouseFilter = MouseFilterEnum.Ignore;
        c.SetAnchorsPreset(LayoutPreset.TopWide);
        c.OffsetTop = top;
        c.OffsetBottom = top + Tokens.CommandLine;
    }

    /// <summary>Where the board draws the commander card(s).</summary>
    public Control CardArea => _cards;

    public void Render(PlayerView player, string? offeredCost)
    {
        if (_count != player.Command.Count)
        {
            _count = player.Command.Count;
            _cards.QueueRedraw();
        }
        _tax.Text = CommanderReadout.Tax(player) ?? "";
        _caption.Text = offeredCost == null ? CommanderReadout.Caption : "";
        var symbols = ManaSymbols.Parse(offeredCost).Count;
        // The pips shrink for a long cost rather than run out of the slot.
        _cost.PipSize = symbols == 0 ? Tokens.CommandPip : Mathf.Min(Tokens.CommandPip, Mathf.Floor((Tokens.CommandCostWidth + 2) / symbols) - 2);
        _cost.SetCost(offeredCost);
        TooltipText = _count == 0 ? "Command zone: the commander is elsewhere" : "Command zone";
    }

    // An empty zone shows where the commander goes back to.
    private void DrawEmpty()
    {
        if (_count > 0) return;
        var size = Tokens.PileCard;
        var at = new Vector2(Mathf.Round((_cards.Size.X - size.X) / 2) + 0.5f, 2.5f);
        var end = new Vector2(at.X + size.X - 1, _cards.Size.Y - 0.5f);
        void Line(Vector2 a, Vector2 b) => _cards.DrawDashedLine(a, b, Tokens.CommandEdge, 1, 4);
        Line(at, new Vector2(end.X, at.Y));
        Line(new Vector2(end.X, at.Y), end);
        Line(end, new Vector2(at.X, end.Y));
        Line(new Vector2(at.X, end.Y), at);
    }
}
