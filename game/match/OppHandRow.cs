using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Game.Table;

/// <summary>The opponent's hand: card backs peeking over the top edge of the table, capped
/// with "+N" (<see cref="HiddenHandLayout"/>). Drawn under the board, so it never moves or
/// covers the opponent's permanents.</summary>
public partial class OppHandRow : Control
{
    private const float CardW = 40, CardH = 56, Peek = 28;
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
            var c = rect.GetCenter() + new Vector2(0, CardH * 0.25f);
            DrawColoredPolygon([c + new Vector2(0, -5), c + new Vector2(4, 0), c + new Vector2(0, 5), c + new Vector2(-4, 0)], Tokens.BrassLine);
        }
        _more.Visible = r.Overflow > 0;
        if (r.Overflow > 0 && r.Backs.Count > 0)
        {
            _more.Text = $"+{r.Overflow}";
            _more.ResetSize();
            _more.Position = new Vector2(r.Backs[0].X - _more.Size.X - 6, Mathf.Max(0, Peek - _more.Size.Y));
        }
    }
}
