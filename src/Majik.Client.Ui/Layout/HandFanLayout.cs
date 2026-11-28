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

    /// <summary>Each covered card keeps at least this much of its left edge in view, wide enough
    /// for the strip tab (mana cost, then the start of the name). Holds for up to 10 cards in a
    /// band at least 600 px wide; cards shrink to <see cref="MinCardScale"/> first.</summary>
    public const float MinVisibleStrip = 52f;

    public const float MinCardScale = 0.75f;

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
        {
            step = (region.Width - cardWidth) / (count - 1);
            if (step < MinVisibleStrip)
            {
                // Shrink the cards (not below MinCardScale) before covering the strips further.
                var w = Math.Max(cardWidth * MinCardScale, region.Width - MinVisibleStrip * (count - 1));
                cardHeight *= w / cardWidth;
                cardWidth = w;
                step = Math.Max(12f, (region.Width - cardWidth) / (count - 1));
            }
        }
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
    private const float MaxTilt = 3f;

    public static IReadOnlyList<Placement> Arrange(int count, Box region, float cardWidth, float cardHeight, float peek = 46f)
    {
        if (count <= 0) return [];
        var scale = Math.Min(1f, region.Width / cardWidth);
        var w = cardWidth * scale;
        var h = cardHeight * scale;
        // Tilted cards poke out of their rect by up to this much (rotation about the centre), so
        // the column is inset by it and nothing rises over the caption above it.
        var a = MaxTilt * MathF.PI / 180f;
        var pokeY = (w * MathF.Sin(a) + h * MathF.Cos(a) - h) / 2;
        var pokeX = (w * MathF.Cos(a) + h * MathF.Sin(a) - w) / 2;
        if (w + 2 * pokeX > region.Width)
        {
            var s = region.Width / (w + 2 * pokeX);
            w *= s; h *= s; pokeX *= s; pokeY *= s;
        }
        var room = region.Height - h - 2 * pokeY;
        var step = count > 1 ? Math.Min(peek, Math.Max(10f, room / (count - 1))) : 0;
        var x = region.X + (region.Width - w) / 2;
        var top = region.Y + pokeY;
        var result = new Placement[count];
        for (var i = 0; i < count; i++)
        {
            // i = 0 is the top of the stack: drawn last (highest z), at the top of the column.
            var tilt = i == 0 ? MaxTilt : (i % 2 == 0 ? 1.5f : -1.5f);
            result[i] = new Placement(new Box(x, top + step * i, w, h), tilt, count - i);
        }
        return result;
    }
}
