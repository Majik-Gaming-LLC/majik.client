using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Game.Table;

/// <summary>One arrow on the table: targeting (cyan), an attack (ember, dashed) or a block (green).</summary>
/// <param name="Shaft">False: only the head (a marker pointing at <paramref name="To"/>).</param>
/// <param name="Stop">How far short of <paramref name="To"/> the head stops (pixels).</param>
/// <param name="FromRect">With <paramref name="ToRect"/>: a stack-to-target arrow (#148), routed by <c>Ui.Layout.ArrowRoute</c>
/// from the stack entry's edge to inside the target, always inside the window.</param>
/// <param name="Aim">The point the tip lands on (inside or on the edge of the target), else it is by <paramref name="TipDepth"/>.</param>
/// <param name="TipDepth">How far in from the target's edge to its centre the tip lies (0 = on its edge).</param>
public readonly record struct Arrow(Vector2 From, Vector2 To, Color Colour, bool Dashed = false, bool Head = true, bool Shaft = true, float Stop = 34,
    Rect2? FromRect = null, Rect2? ToRect = null, float TipDepth = ArrowRoute.TipDepth, Vector2? Aim = null)
{
    /// <summary>An arrow from a stack entry's rect to its target's rect (both in this layer's coordinates).</summary>
    public static Arrow Between(Rect2 from, Rect2 to, Color colour, float tipDepth = ArrowRoute.TipDepth, Vector2? aim = null) =>
        new(from.GetCenter(), to.GetCenter(), colour, FromRect: from, ToRect: to, TipDepth: tipDepth, Aim: aim);
}

/// <summary>Draws curved glowing arrows over the board. Purely decorative: no input.</summary>
public partial class ArrowLayer : Control
{
    private IReadOnlyList<Arrow> _arrows = [];

    public ArrowLayer()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>The arrows now drawn, as global segments (what the layout audit checks): the
    /// shaft's chord, or for a head-only marker just the head.</summary>
    public IEnumerable<(Vector2 From, Vector2 To)> GlobalSegments()
    {
        var o = GetGlobalRect().Position;
        foreach (var a in _arrows)
        {
            if (Route(a) is { } shape) { yield return (o + ToV(shape.Start), o + ToV(shape.Tip)); continue; }
            var d = a.To - a.From;
            if (d.Length() < 60) continue;
            var tip = a.To - d.Normalized() * a.Stop;
            yield return a.Shaft ? (o + a.From, o + tip) : (o + tip - d.Normalized() * 20, o + tip);
        }
    }

    /// <summary>What the layout audit checks of each stack-to-target arrow (#148): its curve and its head, in global
    /// coordinates, and the rects it starts and ends on.</summary>
    public IEnumerable<(IReadOnlyList<Vector2> Path, IReadOnlyList<Vector2> Head, Rect2 Source, Rect2 Target)> GlobalRoutes()
    {
        var o = GetGlobalRect().Position;
        foreach (var a in _arrows)
        {
            if (a.FromRect is not { } src || a.ToRect is not { } dst || Route(a) is not { } shape) continue;
            var path = ArrowRoute.Sample(shape).Select(p => o + ToV(p)).ToList();
            var head = ArrowRoute.HeadCorners(shape).Select(p => o + ToV(p)).ToList();
            yield return (path, head, new Rect2(o + src.Position, src.Size), new Rect2(o + dst.Position, dst.Size));
        }
    }

    private static Vector2 ToV(System.Numerics.Vector2 v) => new(v.X, v.Y);
    private static Box ToBox(Rect2 r) => new(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y);

    /// <summary>The route of a stack-to-target arrow: from the stack entry's edge into the target, inside this layer.</summary>
    private ArrowShape? Route(Arrow a) =>
        a.FromRect is { } src && a.ToRect is { } dst ? ArrowRoute.Plan(ToBox(src), ToBox(dst), new Box(0, 0, Size.X, Size.Y), a.TipDepth, a.Aim is { } m ? new System.Numerics.Vector2(m.X, m.Y) : null) : null;

    public void SetArrows(IReadOnlyList<Arrow> arrows)
    {
        if (_arrows.Count(a => a.Shaft) == 0 && arrows.Any(a => a.Shaft)) Debug.MotionTrace.Mark("arrow", null, $"{arrows.Count} arrow(s)");
        _arrows = arrows;
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var a in _arrows) DrawArrow(a);
    }

    private void DrawArrow(Arrow a)
    {
        const int n = 28;
        Vector2[] points;
        if (Route(a) is { } shape)
            points = ArrowRoute.Sample(shape).Select(ToV).ToArray();
        else
        {
            var d = a.To - a.From;
            if (d.Length() < 60) return;
            // Stop short of the target's centre so the head does not cover what it points at.
            a = a with { To = a.To - d.Normalized() * a.Stop };
            d = a.To - a.From;
            // A gentle curve: control point pushed sideways by a fifth of the length.
            // A head-only marker is straight (no curve tilting it).
            var normal = a.Shaft ? new Vector2(-d.Y, d.X).Normalized() * d.Length() * 0.18f : Vector2.Zero;
            var c = (a.From + a.To) / 2 + normal;
            points = new Vector2[n + 1];
            for (var i = 0; i <= n; i++)
            {
                var t = i / (float)n;
                points[i] = (1 - t) * (1 - t) * a.From + 2 * (1 - t) * t * c + t * t * a.To;
            }
        }
        var end = points[n];
        var dir = (points[n] - points[n - 2]).Normalized();
        // Stop the line short of the head.
        var shaft = a.Head ? points[..(n - 1)] : points;
        // The glow is a soft falloff (widening, fainter passes), not one flat band with a hard edge.
        (float Width, float Alpha)[] glow = [(18, 0.06f), (13, 0.09f), (9, 0.13f), (6.5f, 0.18f)];
        if (!a.Shaft) { }
        else if (a.Dashed)
        {
            for (var i = 0; i + 1 < shaft.Length; i += 2)
            {
                foreach (var (w, alpha) in glow) DrawLine(shaft[i], shaft[i + 1], a.Colour with { A = alpha }, w, true);
                DrawLine(shaft[i], shaft[i + 1], a.Colour, 4, true);
            }
        }
        else
        {
            foreach (var (w, alpha) in glow) DrawPolyline(shaft, a.Colour with { A = alpha }, w, true);
            DrawPolyline(shaft, a.Colour, 4, true);
        }
        if (!a.Head) return;
        var side = new Vector2(-dir.Y, dir.X);
        var head = new[] { end, end - dir * 22 + side * 11, end - dir * 22 - side * 11 };
        DrawColoredPolygon(head, a.Colour);
        // A polygon's slanted edges are not anti-aliased: a soft 1 px outline smooths them.
        DrawPolyline([.. head, head[0]], a.Colour, 1, true);
    }
}
