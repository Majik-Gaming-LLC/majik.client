using System.Numerics;

namespace Majik.Client.Ui.Layout;

/// <summary>A curved arrow: a quadratic curve from <see cref="Start"/> to <see cref="Tip"/> through <see cref="Control"/>.</summary>
public readonly record struct ArrowShape(Vector2 Start, Vector2 Control, Vector2 Tip);

/// <summary>
/// Where a stack-to-target arrow goes (#148). It starts on the edge of its stack entry (the side
/// facing the target) and ends inside the target: the head's tip lies between the target's edge
/// and its centre (<see cref="TipDepth"/>), so it points at what it names even among neighbours.
/// The whole arrow, head and glow included, stays <see cref="Margin"/> inside the window: a target
/// at the window's edge is aimed at its visible part, and a curve that would leave the window
/// bows the other way, then less, then not at all. Pure; the Godot layer only draws the result.
/// </summary>
public static class ArrowRoute
{
    /// <summary>Kept free at the window's edges: the head's half width plus a little glow.</summary>
    public const float Margin = 14;

    /// <summary>Shorter than this (head 22 px long) there is no room for an arrow.</summary>
    public const float MinLength = 30;

    /// <summary>The curve's sideways push, as a fraction of its length.</summary>
    public const float Bulge = 0.18f;

    /// <summary>How far in from the target's edge to its centre the tip lies.</summary>
    public const float TipDepth = 0.5f;

    /// <summary>Length and half width of the head (the drawn arrow head).</summary>
    public const float HeadLength = 22, HeadHalfWidth = 11;

    private const int Samples = 28;

    /// <summary>The route from <paramref name="source"/> to <paramref name="target"/>, or null when the target is
    /// outside <paramref name="bounds"/> or too close to the source for an arrow. <paramref name="aim"/> names the point on
    /// the target the tip lands on (a player's sphere: its top, clear of the name beside it), else the tip lies
    /// <paramref name="tipDepth"/> of the way from the target's edge to its centre. A target the source overlaps
    /// (a stack fanned over its own target) is aimed at the part left showing.</summary>
    public static ArrowShape? Plan(Box source, Box target, Box bounds, float tipDepth = TipDepth, Vector2? aim = null)
    {
        var safe = Deflate(bounds, Margin);
        if (Intersect(target, safe) is not { } tgt) return null;
        var src = Intersect(source, safe) ?? source;
        var overlapped = Intersect(src, tgt) != null;
        if (overlapped)
        {
            if (Showing(tgt, src) is not { } shown) return null;
            (tgt, aim) = (shown, null);
        }
        var from = new Vector2(src.CentreX, src.CentreY);
        var to = aim is { } a ? Vector2.Clamp(a, new Vector2(safe.X, safe.Y), new Vector2(safe.Right, safe.Bottom)) : new Vector2(tgt.CentreX, tgt.CentreY);
        var chord = to - from;
        if (chord.Length() < MinLength) return null;
        var dir = Vector2.Normalize(chord);

        var start = overlapped ? from : from + dir * ExitDistance(src, dir);
        var entry = aim != null ? to : to - dir * ExitDistance(tgt, dir);
        var tip = aim != null ? to : Vector2.Lerp(entry, to, Math.Clamp(tipDepth, 0, 1));
        // Boxes that touch: from the source's centre, so the arrow still reads.
        if (Vector2.Dot(tip - start, dir) < MinLength)
        {
            start = from;
            tip = aim != null ? to : Vector2.Lerp(entry, to, Math.Clamp(Math.Max(tipDepth, 0.5f), 0, 1));
            if (Vector2.Dot(tip - start, dir) < MinLength) tip = to;
            if ((tip - start).Length() < MinLength) return null;
        }

        var span = tip - start;
        var normal = new Vector2(-span.Y, span.X); // as long as the span: scaled by the bow
        var mid = (start + tip) / 2;
        // Preferred bow first (as drawn before), then the other side, then shallower; straight always fits.
        foreach (var bow in new[] { Bulge, -Bulge, Bulge / 2, -Bulge / 2, 0f })
        {
            var shape = new ArrowShape(start, mid + normal * bow, tip);
            if (Fits(shape, safe)) return shape;
        }
        return new ArrowShape(start, mid, tip);
    }

    /// <summary>The curve's points, start to tip.</summary>
    public static IReadOnlyList<Vector2> Sample(ArrowShape s)
    {
        var points = new Vector2[Samples + 1];
        for (var i = 0; i <= Samples; i++)
        {
            var t = i / (float)Samples;
            points[i] = (1 - t) * (1 - t) * s.Start + 2 * (1 - t) * t * s.Control + t * t * s.Tip;
        }
        return points;
    }

    /// <summary>The head's three corners: the tip and the two back corners, along the curve's last stretch.</summary>
    public static IReadOnlyList<Vector2> HeadCorners(ArrowShape s)
    {
        var p = Sample(s);
        var dir = Vector2.Normalize(p[^1] - p[^3]);
        var side = new Vector2(-dir.Y, dir.X);
        return [s.Tip, s.Tip - dir * HeadLength + side * HeadHalfWidth, s.Tip - dir * HeadLength - side * HeadHalfWidth];
    }

    private static bool Fits(ArrowShape s, Box safe) =>
        Sample(s).Concat(HeadCorners(s)).All(p => p.X >= safe.X - 0.01f && p.X <= safe.Right + 0.01f && p.Y >= safe.Y - 0.01f && p.Y <= safe.Bottom + 0.01f);

    // How far from a box's centre a ray along dir leaves it.
    private static float ExitDistance(Box b, Vector2 dir)
    {
        var tx = Math.Abs(dir.X) < 1e-6f ? float.PositiveInfinity : b.Width / 2 / Math.Abs(dir.X);
        var ty = Math.Abs(dir.Y) < 1e-6f ? float.PositiveInfinity : b.Height / 2 / Math.Abs(dir.Y);
        return Math.Min(tx, ty);
    }

    // The largest part of target outside the source (above, below, left or right of it), or null.
    private static Box? Showing(Box target, Box source)
    {
        Box[] parts =
        [
            new(target.X, target.Y, target.Width, source.Y - target.Y),
            new(target.X, source.Bottom, target.Width, target.Bottom - source.Bottom),
            new(target.X, target.Y, source.X - target.X, target.Height),
            new(source.Right, target.Y, target.Right - source.Right, target.Height),
        ];
        var best = parts.Where(p => p.Width > 4 && p.Height > 4).OrderByDescending(p => p.Width * p.Height).Select(p => (Box?)p).FirstOrDefault();
        return best;
    }

    private static Box Deflate(Box b, float m) => new(b.X + m, b.Y + m, Math.Max(0, b.Width - 2 * m), Math.Max(0, b.Height - 2 * m));

    private static Box? Intersect(Box a, Box b)
    {
        float x = Math.Max(a.X, b.X), y = Math.Max(a.Y, b.Y);
        float r = Math.Min(a.Right, b.Right), bt = Math.Min(a.Bottom, b.Bottom);
        return r > x && bt > y ? new Box(x, y, r - x, bt - y) : null;
    }
}
