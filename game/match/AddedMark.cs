using Godot;
using Majik.Client.Game.Theme;

namespace Majik.Client.Game.Table;

/// <summary>
/// The mark on a board card that has something an effect added (#267): a dark disc ringed in the
/// added blue with a plus sign. The plus is the cue that does not rely on colour; what was added, and
/// by which card, is in the hover preview's note.
/// </summary>
public partial class AddedMark : Control
{
    public AddedMark()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = Size = new Vector2(Tokens.AddedMarkSize, Tokens.AddedMarkSize);
    }

    public override void _Draw()
    {
        var d = Tokens.AddedMarkSize;
        var c = new Vector2(d, d) / 2;
        var r = d / 2f;
        DrawCircle(c, r, Tokens.TapMarkFill, true, -1, true);
        DrawArc(c, r - 1, 0, Mathf.Tau, 36, Tokens.Added, 1.6f, true);
        var arm = r * 0.5f;
        DrawLine(c + new Vector2(-arm, 0), c + new Vector2(arm, 0), Tokens.Added, 2f, true);
        DrawLine(c + new Vector2(0, -arm), c + new Vector2(0, arm), Tokens.Added, 2f, true);
    }
}
