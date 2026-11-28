using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Game.Table;

/// <summary>The opponent's hand: card backs peeking over the top edge of the table, capped
/// with "+N" (<see cref="HiddenHandLayout"/>). Drawn under the board, so it never moves or
/// covers the opponent's permanents.</summary>
public partial class OppHandRow : Control
{
    // The board's small-card size (Tokens.CardLand), 42% of it showing: enough to read as cards.
    public const float CardW = 72, CardH = 100, Peek = 42;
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
        var back = new StyleBoxFlat
        {
            BgColor = Tokens.CardBack,
            BorderColor = Tokens.BrassLineStrong,
            ShadowColor = new Color(0, 0, 0, 0.45f),
            ShadowSize = 4,
        };
        back.SetBorderWidthAll(1);
        back.SetCornerRadiusAll(Mathf.RoundToInt(CardW * Tokens.CardCornerFraction) + 2);
        foreach (var b in r.Backs)
        {
            var rect = new Rect2(b.X, b.Y, b.Width, b.Height);
            DrawStyleBox(back, rect);
            // A small brass lozenge, the only mark on the back.
            // An inner brass frame and a lozenge in the part that shows.
            var inner = rect.Grow(-5);
            DrawRect(inner, Tokens.BrassLine with { A = 0.35f }, false, 1);
            var c = new Vector2(rect.GetCenter().X, Peek / 2 + 2);
            DrawColoredPolygon([c + new Vector2(0, -8), c + new Vector2(6, 0), c + new Vector2(0, 8), c + new Vector2(-6, 0)], Tokens.BrassLine);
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
