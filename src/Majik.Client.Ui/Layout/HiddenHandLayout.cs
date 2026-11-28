namespace Majik.Client.Ui.Layout;

/// <summary>
/// The opponent's hand as a row of card backs peeking over the top edge of the table (the
/// "Open Table" layout: their hand mirrors yours). Only the count is known (CR 402.3: a hand is
/// hidden), so at most <see cref="MaxShown"/> backs are drawn and the rest is a "+N" label.
/// The row lives in the strip above the battlefield and never takes height from it.
/// </summary>
public static class HiddenHandLayout
{
    /// <summary>Backs drawn before the rest becomes "+N".</summary>
    public const int MaxShown = 7;

    /// <param name="Backs">One box per drawn back, left to right.</param>
    /// <param name="Overflow">Cards not drawn (shown as "+N"); 0 when every card is drawn.</param>
    public readonly record struct Result(IReadOnlyList<Box> Backs, int Overflow);

    /// <summary>Backs <paramref name="cardWidth"/> x <paramref name="cardHeight"/>, overlapping so
    /// the row fits <paramref name="width"/> (right-aligned, away from the lands, which fill from the left), each raised so only <paramref name="visibleHeight"/>
    /// of it shows below the row's top edge (y = 0).</summary>
    public static Result Layout(int count, float width, float cardWidth, float cardHeight, float visibleHeight)
    {
        if (count <= 0 || width <= 0) return new Result([], 0);
        var shown = Math.Min(count, MaxShown);
        // Overlap: each back shows at least 40% of its width, more when there is room.
        var step = shown == 1 ? cardWidth : Math.Min(cardWidth * 0.62f, (width - cardWidth) / (shown - 1));
        step = Math.Max(step, cardWidth * 0.25f);
        var total = cardWidth + step * (shown - 1);
        var x0 = Math.Max(0, width - total);
        var y = visibleHeight - cardHeight;
        var backs = Enumerable.Range(0, shown).Select(i => new Box(x0 + i * step, y, cardWidth, cardHeight)).ToList();
        return new Result(backs, count - shown);
    }
}
