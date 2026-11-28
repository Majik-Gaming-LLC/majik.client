using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Game.Table;

/// <summary>The opponent's hand: card backs peeking over the top edge of the table, capped
/// with "+N" (<see cref="HiddenHandLayout"/>). Drawn under the board, so it never moves or
/// covers the opponent's permanents.</summary>
public partial class OppHandRow : Control
{
    // The board's small-card size (Tokens.CardLand), 58% of it showing: clearly cards, not a sliver.
    public const float CardW = 72, CardH = 100, Peek = 58;
    private int _count;
    private readonly Label _more;

    public OppHandRow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _more = new Label { ThemeTypeVariation = NightglassTheme.V.Small, Visible = false };
        AddChild(_more);
    }

    public void SetCount(int count)
    {
        if (count == _count) return;
        _count = count;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var r = HiddenHandLayout.Layout(_count, Size.X, CardW, CardH, Peek);
        // The painted card back (the same one a hidden card shows), with its drop shadow.
        var tex = Paints.CardBack(new Vector2(CardW, CardH), Tokens.FrameRadius / Tokens.CardHand.X);
        var shadow = NightglassTheme.Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 0, 8, Tokens.CardShadow, 8);
        shadow.ShadowOffset = new Vector2(0, 6);
        foreach (var b in r.Backs)
        {
            var rect = new Rect2(b.X, b.Y, b.Width, b.Height);
            DrawStyleBox(shadow, rect);
            DrawTextureRect(tex, rect, false);
            // A brass lozenge in the part that shows.
            var c = new Vector2(rect.GetCenter().X, rect.End.Y - Peek / 2);
            DrawColoredPolygon([c + new Vector2(0, -9), c + new Vector2(7, 0), c + new Vector2(0, 9), c + new Vector2(-7, 0)], Tokens.BrassLineStrong);
        }
        // The count, always: "6 cards" (more than seven backs are not drawn).
        _more.Visible = _count > 0 && r.Backs.Count > 0;
        if (_more.Visible)
        {
            _more.Text = _count == 1 ? "1 card" : $"{_count} cards";
            _more.ResetSize();
            _more.Position = new Vector2(r.Backs[0].X - _more.Size.X - 8, (Peek - _more.Size.Y) / 2);
        }
    }
}
