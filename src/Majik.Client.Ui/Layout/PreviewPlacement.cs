namespace Majik.Client.Ui.Layout;

/// <summary>Where the floating card preview goes: the card's box, and the whole box with what
/// hangs under it (the note).</summary>
/// <param name="Card">The preview card, in the window's coordinates.</param>
/// <param name="Total">The card and the note under it.</param>
/// <param name="RightSide">Right of the hovered card (else left of it).</param>
public readonly record struct PreviewSpot(Box Card, Box Total, bool RightSide);

/// <summary>
/// The hover preview floats beside the hovered card (#77, owner decision 2026-12-03): on its right
/// when there is room, else on its left; the card is vertically centred on the hovered card and
/// kept inside the window with a margin. It never covers the hovered card or any of the rects to
/// keep clear (the action cluster, the log column): it moves up or down to clear them, else it
/// shrinks, first down to <c>minWidth</c> (today's preview) and below that only when nothing else
/// fits. Its height comes from its width (the card's aspect) plus a fixed-height part under it.
/// </summary>
public static class PreviewPlacement
{
    /// <summary>Between the hovered card and the preview.</summary>
    public const float Gap = 14;

    /// <summary>Kept free at the window's edges.</summary>
    public const float Margin = 12;

    /// <summary>The smallest width tried, as a fraction of <c>minWidth</c>, when nothing larger fits.</summary>
    public const float LastResort = 0.6f;

    /// <summary>
    /// The preview's place, or null when it fits nowhere (a hovered card as wide as the window).
    /// </summary>
    /// <param name="window">The area the preview stays inside (it keeps <see cref="Margin"/> from its edges).</param>
    /// <param name="hovered">The hovered card as drawn (never covered).</param>
    /// <param name="keepClear">Rects the preview never covers.</param>
    /// <param name="width">The width wanted.</param>
    /// <param name="height">The card's height at <paramref name="width"/> (its aspect).</param>
    /// <param name="minWidth">Today's preview width: the preview goes below it only when nothing fits.</param>
    /// <param name="below">Fixed height under the card (the note and its gap), not scaled.</param>
    public static PreviewSpot? Place(Box window, Box hovered, IReadOnlyList<Box> keepClear, float width, float height,
        float minWidth, float below = 0, float gap = Gap, float margin = Margin)
    {
        ArgumentNullException.ThrowIfNull(keepClear);
        if (width <= 0 || height <= 0) return null;
        var area = new Box(window.X + margin, window.Y + margin, Math.Max(0, window.Width - margin * 2), Math.Max(0, window.Height - margin * 2));
        var aspect = height / width;
        // The tallest card the window holds sets the largest width.
        var largest = Math.Min(width, (area.Height - below) / aspect);
        if (largest <= 0) return null;
        var floor = Math.Min(minWidth, largest) * LastResort;
        var right = Best(true);
        var left = Best(false);
        // Right when it takes the full size, else left when that does, else the larger (right on a tie).
        if (right is { } r && r.Card.Width >= largest - 0.5f) return r;
        if (left is { } l && l.Card.Width >= largest - 0.5f) return l;
        if (right is { } r2 && (left is not { } l2 || r2.Card.Width >= l2.Card.Width - 0.5f)) return r2;
        if (left != null) return left;
        // Nothing clears every rect: still never over the hovered card, on the roomier side.
        return Fallback();

        PreviewSpot? Best(bool rightSide)
        {
            var room = rightSide ? area.Right - (hovered.Right + gap) : hovered.X - gap - area.X;
            var w = Math.Min(largest, room);
            var step = Math.Max(1f, largest * 0.04f);
            for (; w >= floor - 0.01f; w -= step)
                if (Try(rightSide, w, true) is { } spot) return spot;
            return null;
        }

        PreviewSpot? Fallback()
        {
            var roomRight = area.Right - (hovered.Right + gap);
            var roomLeft = hovered.X - gap - area.X;
            var rightSide = roomRight >= roomLeft;
            var w = Math.Min(largest, Math.Max(roomRight, roomLeft));
            return w < floor ? null : Try(rightSide, w, false);
        }

        PreviewSpot? Try(bool rightSide, float w, bool clear)
        {
            var x = rightSide ? hovered.Right + gap : hovered.X - gap - w;
            if (x < area.X - 0.01f || x + w > area.Right + 0.01f) return null;
            var h = w * aspect;
            var total = h + below;
            var top = area.Y;
            var bottom = area.Bottom - total;
            if (bottom < top - 0.01f) return null;
            var ideal = Math.Clamp(hovered.CentreY - h / 2, top, Math.Max(top, bottom));
            // The nearest height to the ideal that clears every rect beside this column.
            var blocking = clear ? keepClear.Where(k => k.X < x + w && k.Right > x).ToList() : [];
            var candidates = new List<float> { ideal };
            foreach (var k in blocking)
            {
                candidates.Add(k.Y - gap - total);
                candidates.Add(k.Bottom + gap);
            }
            foreach (var y in candidates.Select(c => Math.Clamp(c, top, Math.Max(top, bottom))).OrderBy(c => Math.Abs(c - ideal)))
            {
                var box = new Box(x, y, w, total);
                if (Overlaps(box, hovered) || blocking.Any(k => Overlaps(box, k))) continue;
                return new PreviewSpot(new Box(x, y, w, h), box, rightSide);
            }
            return null;
        }
    }

    /// <summary>The two boxes share some area (touching edges do not).</summary>
    public static bool Overlaps(Box a, Box b) =>
        Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X) > 0.01f && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y) > 0.01f;
}
