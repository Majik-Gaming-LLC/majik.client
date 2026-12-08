using Godot;
using Majik.Client.Game.Theme;

namespace Majik.Client.Game.Table;

/// <summary>
/// The mark on a hand card the engine refuses (#52): a dark disc with a light ring and a slash,
/// drawn as shapes so it stays crisp at any scale. With the grey face it is what tells a refused
/// card (never castable) from one that is only dimmed because it can't be cast now (its colour
/// kept, no mark). It needs no room beyond a covered hand card's visible strip, where a word tag
/// would run into the next card's; the words are in the preview's note.
/// </summary>
public partial class RefusedMark : Control
{
    public RefusedMark()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = Size = new Vector2(Tokens.RefusedMarkSize, Tokens.RefusedMarkSize);
    }

    public override void _Draw()
    {
        var d = Tokens.RefusedMarkSize;
        var c = new Vector2(d, d) / 2;
        var r = d / 2f;
        DrawCircle(c, r, Tokens.TapMarkFill, true, -1, true);
        var ring = r - Tokens.RefusedMarkStroke / 2 - 1;
        DrawArc(c, ring, 0, Mathf.Tau, 40, Tokens.RefusedMarkInk, Tokens.RefusedMarkStroke, true);
        // The slash, top-left to bottom-right, ending on the ring.
        var reach = new Vector2(1, 1).Normalized() * ring;
        DrawLine(c - reach, c + reach, Tokens.RefusedMarkInk, Tokens.RefusedMarkStroke, true);
    }
}
