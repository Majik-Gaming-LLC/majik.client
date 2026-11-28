namespace Majik.Client.Ui.Layout;

/// <summary>
/// The hand fanned over the bottom edge (RealCards.dc.html): cards overlap, tilt outward a few
/// degrees and follow a shallow arc. Cards that can be played now sit a little higher; the
/// hovered card rises fully into view and is drawn on top.
/// </summary>
public static class HandFanLayout
{
    public const float MaxTiltDegrees = 6f;
    public const float LiftPlayable = 26f;
    public const float LiftHover = 70f;
    public const float ArcDepth = 18f;

    /// <param name="count">Cards in hand.</param>
    /// <param name="region">The hand's band; cards are centred in it and their tops start at its top.</param>
    /// <param name="cardWidth">Base card width.</param>
    /// <param name="cardHeight">Base card height.</param>
    /// <param name="lifted">Per card: playable now (raised a little).</param>
    /// <param name="hoverIndex">The hovered card, or -1.</param>
    /// <param name="minOverlap">Cards always overlap by at least this much.</param>
    public static IReadOnlyList<Placement> Arrange(int count, Box region, float cardWidth, float cardHeight,
        IReadOnlyList<bool>? lifted = null, int hoverIndex = -1, float minOverlap = 24f)
    {
        if (count <= 0) return [];
        // Step between card origins: overlap at least minOverlap, more when the hand is wide.
        var step = cardWidth - minOverlap;
        if (count > 1 && cardWidth + step * (count - 1) > region.Width)
            step = Math.Max(12f, (region.Width - cardWidth) / (count - 1));
        var total = cardWidth + step * (count - 1);
        var left = region.X + (region.Width - total) / 2;
        var mid = (count - 1) / 2f;
        var result = new Placement[count];
        for (var i = 0; i < count; i++)
        {
            var t = count == 1 ? 0 : (i - mid) / Math.Max(mid, 1f); // -1 .. 1
            var tilt = MaxTiltDegrees * t;
            var y = region.Y + ArcDepth * t * t;
            if (lifted != null && i < lifted.Count && lifted[i]) y -= LiftPlayable;
            var z = i;
            if (i == hoverIndex)
            {
                y = region.Y - LiftHover;
                tilt = 0;
                z = count + 1;
            }
            result[i] = new Placement(new Box(left + step * i, y, cardWidth, cardHeight), tilt, z);
        }
        return result;
    }
}

/// <summary>The stack as a column of cards at the right, top object first and frontmost;
/// lower objects peek out below it, compressing when the column runs out of room.</summary>
public static class StackLayout
{
    public static IReadOnlyList<Placement> Arrange(int count, Box region, float cardWidth, float cardHeight, float peek = 46f)
    {
        if (count <= 0) return [];
        var scale = Math.Min(1f, region.Width / cardWidth);
        var w = cardWidth * scale;
        var h = cardHeight * scale;
        var step = count > 1 ? Math.Min(peek, Math.Max(10f, (region.Height - h) / (count - 1))) : 0;
        var x = region.X + (region.Width - w) / 2;
        var result = new Placement[count];
        for (var i = 0; i < count; i++)
        {
            // i = 0 is the top of the stack: drawn last (highest z), at the top of the column.
            var tilt = i == 0 ? 3f : (i % 2 == 0 ? 1.5f : -1.5f);
            result[i] = new Placement(new Box(x, region.Y + step * i, w, h), tilt, count - i);
        }
        return result;
    }
}
