using Godot;
using Majik.Client.Game.Theme;

namespace Majik.Client.Game.Table;

/// <summary>One arrow on the table: targeting (cyan), an attack (ember, dashed) or a block (green).</summary>
/// <param name="Shaft">False: only the head (a marker pointing at <paramref name="To"/>).</param>
/// <param name="Stop">How far short of <paramref name="To"/> the head stops (pixels).</param>
public readonly record struct Arrow(Vector2 From, Vector2 To, Color Colour, bool Dashed = false, bool Head = true, bool Shaft = true, float Stop = 34);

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
            var d = a.To - a.From;
            if (d.Length() < 60) continue;
            var tip = a.To - d.Normalized() * a.Stop;
            yield return a.Shaft ? (o + a.From, o + tip) : (o + tip - d.Normalized() * 20, o + tip);
        }
    }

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
        var d = a.To - a.From;
        if (d.Length() < 60) return;
        // Stop short of the target's centre so the head does not cover what it points at.
        a = a with { To = a.To - d.Normalized() * a.Stop };
        d = a.To - a.From;
        // A gentle curve: control point pushed sideways by a fifth of the length.
        // A head-only marker is straight (no curve tilting it).
        var normal = a.Shaft ? new Vector2(-d.Y, d.X).Normalized() * d.Length() * 0.18f : Vector2.Zero;
        var c = (a.From + a.To) / 2 + normal;
        const int n = 28;
        var points = new Vector2[n + 1];
        for (var i = 0; i <= n; i++)
        {
            var t = i / (float)n;
            points[i] = (1 - t) * (1 - t) * a.From + 2 * (1 - t) * t * c + t * t * a.To;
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

/// <summary>The table inlay: a thin brass combat line between the two front rows and faint rings.</summary>
public partial class TableInlay : Control
{
    private float _y;
    private float _left;
    private float _right;
    private Color _colour = Tokens.Brass;

    public TableInlay()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public void SetLine(float y, float left, float right, bool combat)
    {
        _y = y;
        _left = left;
        _right = right;
        _colour = combat ? Tokens.Ember : Tokens.Brass;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_right <= _left) return;
        var centre = new Vector2((_left + _right) / 2, _y);
        const int segments = 40;
        var w = (_right - _left) / segments;
        for (var i = 0; i < segments; i++)
        {
            var t = (i + 0.5f) / segments;
            var alpha = 0.85f * (1 - Mathf.Abs(t - 0.5f) * 2);
            DrawLine(new Vector2(_left + i * w, _y), new Vector2(_left + (i + 1) * w, _y), _colour with { A = alpha }, 2);
        }
        DrawArc(centre, 150, 0, Mathf.Tau, 96, Tokens.Brass with { A = 0.14f }, 1.5f, true);
        DrawArc(centre, 210, 0, Mathf.Tau, 128, Tokens.Brass with { A = 0.08f }, 1f, true);
        // The outer ring is dotted (mockup: r 300, 5%, dash 2 gap 10).
        const float r = 300;
        var step = 12f / r;
        for (var a = 0f; a < Mathf.Tau; a += step)
            DrawArc(centre, r, a, a + 2f / r, 2, Tokens.Brass with { A = 0.05f }, 1f, true);
    }
}
