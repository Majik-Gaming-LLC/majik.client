namespace Majik.Client.Ui.Layout;

/// <summary>One slot of a battlefield row: a card, or a pile of identical lands.</summary>
/// <param name="Tapped">Drawn rotated 90 degrees (CR 701.26a), so it takes the card's height in width.</param>
/// <param name="Layers">Cards in the pile; more than one draws a second card peeking out behind.</param>
public readonly record struct RowSlot(bool Tapped, int Layers = 1);

/// <summary>Where a slot's cards go.</summary>
/// <param name="Top">The front card's unrotated rectangle.</param>
/// <param name="Behind">The peeking card of a pile (same size, offset), or null.</param>
public readonly record struct SlotPlacement(Box Top, Box? Behind, float RotationDegrees);

/// <summary>The arrangement of one row.</summary>
/// <param name="Scale">Card scale used (1 = the base size).</param>
/// <param name="Overlapping">The row was too long even at the minimum scale, so cards overlap.</param>
public sealed record RowArrangement(float Scale, bool Overlapping, IReadOnlyList<SlotPlacement> Slots);

public enum RowAlign { Start, Centre }

/// <summary>
/// Lays out a battlefield row inside its region: cards keep the base size while they fit,
/// then shrink down to <c>minScale</c>, then overlap evenly. Nothing ever leaves the region
/// (plan review focus 5: nothing overlaps the stack, log or prompt area).
/// </summary>
public static class RowLayout
{
    /// <summary>How far a pile's second card peeks out (fraction of card width / height).</summary>
    public const float PeekX = 0.2f;
    public const float PeekY = 0.08f;

    public static RowArrangement Arrange(IReadOnlyList<RowSlot> slots, Box region, float cardWidth, float cardHeight,
        float gap, float minScale = 0.6f, RowAlign align = RowAlign.Centre)
    {
        ArgumentNullException.ThrowIfNull(slots);
        if (slots.Count == 0 || region.Width <= 0 || region.Height <= 0)
            return new RowArrangement(1, false, []);

        // Unscaled footprint of each slot.
        float FootW(RowSlot s) => (s.Tapped ? cardHeight : cardWidth) + (s.Layers > 1 ? cardWidth * PeekX : 0);
        float FootH(RowSlot s) => (s.Tapped ? cardWidth : cardHeight) + (s.Layers > 1 ? cardHeight * PeekY : 0);

        var tallest = slots.Max(FootH);
        var fitHeight = Math.Min(1f, region.Height / tallest);
        var sumW = slots.Sum(FootW);
        var gaps = gap * (slots.Count - 1);

        var scale = fitHeight;
        if (sumW * scale + gaps > region.Width)
            scale = Math.Clamp((region.Width - gaps) / sumW, Math.Min(minScale, fitHeight), fitHeight);

        var step = gap;
        var total = sumW * scale + gaps;
        var overlapping = false;
        if (total > region.Width + 0.01f)
        {
            overlapping = true;
            step = slots.Count > 1 ? (region.Width - sumW * scale) / (slots.Count - 1) : 0;
            total = region.Width;
        }

        var x = align == RowAlign.Centre ? region.X + (region.Width - total) / 2 : region.X;
        var result = new List<SlotPlacement>(slots.Count);
        foreach (var s in slots)
        {
            var fw = FootW(s) * scale;
            var fh = FootH(s) * scale;
            var top = region.Y + (region.Height - fh) / 2;
            var w = cardWidth * scale;
            var h = cardHeight * scale;
            // The card's unrotated rectangle is centred on its (rotated) footprint.
            var visW = s.Tapped ? h : w;
            var visH = s.Tapped ? w : h;
            var cx = x + visW / 2;
            var cy = top + visH / 2;
            var front = new Box(cx - w / 2, cy - h / 2, w, h);
            Box? behind = s.Layers > 1 ? front with { X = front.X + cardWidth * PeekX * scale, Y = front.Y + cardHeight * PeekY * scale } : null;
            result.Add(new SlotPlacement(front, behind, s.Tapped ? 90 : 0));
            x += fw + step;
        }
        return new RowArrangement(scale, overlapping, result);
    }
}
