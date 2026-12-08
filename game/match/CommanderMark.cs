using Godot;
using Majik.Client.Game.Theme;

namespace Majik.Client.Game.Table;

/// <summary>
/// The mark on a commander wherever it shows (#187, CR 903.3): a dark disc in a gold ring with a
/// crown, drawn as shapes so it stays crisp at any scale. The preview's note says the word.
/// </summary>
public partial class CommanderMark : Control
{
    public CommanderMark()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = Size = new Vector2(Tokens.CommanderMarkSize, Tokens.CommanderMarkSize);
    }

    public override void _Draw()
    {
        var d = Tokens.CommanderMarkSize;
        var c = new Vector2(d, d) / 2;
        var r = d / 2f;
        DrawCircle(c, r, Tokens.TapMarkFill, true, -1, true);
        DrawArc(c, r - 1, 0, Mathf.Tau, 40, Tokens.Gold, 1.6f, true);
        // Three points over a band.
        Vector2 At(float x, float y) => c + new Vector2(x, y) * r;
        Vector2[] crown =
        [
            At(-0.55f, 0.38f), At(-0.62f, -0.32f), At(-0.26f, -0.02f), At(0, -0.5f),
            At(0.26f, -0.02f), At(0.62f, -0.32f), At(0.55f, 0.38f),
        ];
        DrawColoredPolygon(crown, Tokens.Gold);
        DrawPolyline([.. crown, crown[0]], Tokens.Gold, 1f, true);
    }
}
