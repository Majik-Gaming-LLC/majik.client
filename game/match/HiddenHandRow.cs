using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Game.Table;

/// <summary>The shown player's hand: card backs peeking over the top edge of the table, capped
/// with "+N" (<see cref="HiddenHandLayout"/>). Drawn under the board, so it never moves or
/// covers that player's permanents.</summary>
public partial class HiddenHandRow : Control
{
    // The board's small-card size (Tokens.CardLand), 58% of it showing: clearly cards, not a sliver.
    public const float CardW = 72, CardH = 100, Peek = 58;
    private IReadOnlyList<bool> _revealed = [];
    private int _count => _revealed.Count;
    private readonly Label _more;

    public HiddenHandRow()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _more = new Label { ThemeTypeVariation = NightglassTheme.V.Small, Visible = false };
        AddChild(_more);
    }

    /// <summary>The hand, one flag per card in hand order: true for a card revealed to the viewer
    /// (CR 701.20), drawn by the board as a face-up card in its box; the row draws only the backs.</summary>
    public void SetHand(IReadOnlyList<bool> revealed)
    {
        if (revealed.SequenceEqual(_revealed)) return;
        _revealed = revealed.ToList();
        QueueRedraw();
    }

    /// <summary>The layout for <paramref name="revealed"/> in a row <paramref name="width"/> wide.</summary>
    /// <summary>Backs overlap as far as they may, so the land row keeps readable lands (#34);
    /// BoardView sets it when the lands need the room.</summary>
    public bool Tight
    {
        get => _tight;
        set { if (_tight == value) return; _tight = value; QueueRedraw(); }
    }
    private bool _tight;

    public static HiddenHandLayout.Result Arrange(IReadOnlyList<bool> revealed, float width, bool tight = false) =>
        HiddenHandLayout.Layout(revealed, width, CardW, CardH, Peek, tight);

    /// <summary>Left edge (local x) of what the row shows for <paramref name="count"/> cards in a row
    /// <paramref name="width"/> wide: the count label left of the backs. Null with no cards.</summary>
    public float? LeftEdge(IReadOnlyList<bool> revealed, float width)
    {
        var count = revealed.Count;
        var r = Arrange(revealed, width, Tight);
        if (r.Backs.Count == 0) return null;
        var font = _more.GetThemeFont("font");
        var size = _more.GetThemeFontSize("font_size");
        var label = font.GetStringSize(count == 1 ? "1 card" : $"{count} cards", HorizontalAlignment.Left, -1, size).X;
        return r.Backs[0].X - label - 8;
    }

    /// <summary>The part of the row that shows (the backs' visible strip and the count), local.</summary>
    public Rect2? Occupied { get; private set; }

    /// <summary>The same in global coordinates (the layout audit's "hidden-hand" area).</summary>
    public Rect2? OccupiedGlobal => Occupied is { } o && Visible ? new Rect2(GetGlobalRect().Position + o.Position, o.Size) : null;

    public override void _Draw()
    {
        var r = Arrange(_revealed, Size.X, Tight);
        // The painted card back (the same one a hidden card shows), with its drop shadow.
        var tex = Paints.CardBack(new Vector2(CardW, CardH), Tokens.FrameRadius / Tokens.CardHand.X);
        var shadow = NightglassTheme.Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 0, 8, Tokens.CardShadow, 8);
        shadow.ShadowOffset = new Vector2(0, 6);
        foreach (var (b, up) in r.Backs.Zip(r.Revealed))
        {
            if (up) continue; // a revealed card is a board card node in this box
            var rect = new Rect2(b.X, b.Y, b.Width, b.Height);
            DrawStyleBox(shadow, rect);
            DrawTextureRect(tex, rect, false);
            // A brass lozenge in the part that shows.
            var c = new Vector2(rect.GetCenter().X, rect.End.Y - Peek / 2);
            Vector2[] lozenge = [c + new Vector2(0, -9), c + new Vector2(7, 0), c + new Vector2(0, 9), c + new Vector2(-7, 0)];
            DrawColoredPolygon(lozenge, Tokens.BrassLineStrong);
            DrawPolyline([.. lozenge, lozenge[0]], Tokens.BrassLineStrong, 1, true); // smooths the slanted edges
        }
        Occupied = r.Backs.Count == 0 ? null
            : new Rect2(r.Backs[0].X, 0, r.Backs[^1].X + r.Backs[^1].Width - r.Backs[0].X, Peek);
        // The count, always: "6 cards" (more than seven backs are not drawn).
        _more.Visible = _count > 0 && r.Backs.Count > 0;
        if (_more.Visible)
        {
            _more.Text = _count == 1 ? "1 card" : $"{_count} cards";
            _more.ResetSize();
            _more.Position = new Vector2(r.Backs[0].X - _more.Size.X - 8, (Peek - _more.Size.Y) / 2);
            Occupied = Occupied!.Value.Merge(new Rect2(_more.Position, _more.Size));
        }
    }
}
