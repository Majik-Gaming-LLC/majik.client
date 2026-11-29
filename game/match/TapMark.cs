using Godot;
using Majik.Client.Game.Theme;

namespace Majik.Client.Game.Table;

/// <summary>
/// The tap glyph on a tapped compact tile (#34, owner decision: the tile stays upright, dimmed,
/// with a tap mark). A dark disc with a light ring and the tap arrow (an arc turning clockwise with
/// an arrowhead, after the {T} symbol), drawn as shapes so it stays crisp at any scale. It is what
/// tells a tapped tile (slight dim plus this mark) from one a prompt does not offer (full dim, no mark).
/// </summary>
public partial class TapMark : Control
{
    public TapMark()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = Size = new Vector2(Tokens.TapMarkSize, Tokens.TapMarkSize);
    }

    public override void _Draw()
    {
        var d = Tokens.TapMarkSize;
        var c = new Vector2(d, d) / 2;
        var r = d / 2f;
        DrawCircle(c, r, Tokens.TapMarkFill, true, -1, true);
        DrawArc(c, r - Tokens.TapMarkRing / 2, 0, Mathf.Tau, 40, Tokens.TapMarkRingColour, Tokens.TapMarkRing, true);
        // The arrow: three quarters of a circle from the top-left, clockwise, ending at the left
        // with its head pointing down (a quarter turn, as a permanent turns when tapped).
        var ar = r * 0.48f;
        var stroke = Mathf.Max(1.6f, d * 0.1f);
        var from = Mathf.DegToRad(-150);
        var to = Mathf.DegToRad(105);
        var centre = c + new Vector2(0, -r * 0.02f);
        DrawArc(centre, ar, from, to, 28, Tokens.TapMarkInk, stroke, true);
        var tip = centre + new Vector2(Mathf.Cos(to), Mathf.Sin(to)) * ar;
        var tangent = new Vector2(-Mathf.Sin(to), Mathf.Cos(to)); // clockwise direction at the end
        var normal = new Vector2(Mathf.Cos(to), Mathf.Sin(to));
        var head = d * 0.2f;
        var p0 = tip + tangent * head * 0.9f;
        var p1 = tip - tangent * head * 0.25f + normal * head * 0.75f;
        var p2 = tip - tangent * head * 0.25f - normal * head * 0.75f;
        DrawColoredPolygon([p0, p1, p2], Tokens.TapMarkInk);
        DrawPolyline([p0, p1, p2, p0], Tokens.TapMarkInk, 1f, true);
    }
}
