namespace Majik.Client.Ui.Layout;

/// <summary>
/// The opponent's hand as a row of card backs peeking over the top edge of the table (the
/// "Open Table" layout: their hand mirrors yours). Only the count is known (CR 402.3: a hand is
/// hidden), so at most <see cref="MaxShown"/> backs are drawn and the rest is a "+N" label.
/// The row lives in the strip above the battlefield and never takes height from it.
/// </summary>
public static class HiddenHandLayout
{
    /// <summary>How much of each back shows in a tight row (still more than the 25% floor).</summary>
    public const float TightStep = 0.3f;

    /// <summary>Backs drawn before the rest becomes "+N".</summary>
    public const int MaxShown = 7;

    /// <param name="Backs">One box per drawn card, left to right.</param>
    /// <param name="Overflow">Cards not drawn (shown as "+N"); 0 when every card is drawn.</param>
    /// <param name="Indices">The hand position of each drawn card.</param>
    /// <param name="Revealed">Whether each drawn card is revealed (face up) rather than a back.</param>
    public readonly record struct Result(IReadOnlyList<Box> Backs, int Overflow, IReadOnlyList<int> Indices, IReadOnlyList<bool> Revealed);

    /// <summary>Backs <paramref name="cardWidth"/> x <paramref name="cardHeight"/>, overlapping so
    /// the row fits <paramref name="width"/> (right-aligned, away from the lands, which fill from the left), each raised so only <paramref name="visibleHeight"/>
    /// of it shows below the row's top edge (y = 0).</summary>
    public static Result Layout(int count, float width, float cardWidth, float cardHeight, float visibleHeight) =>
        Layout(Enumerable.Repeat(false, Math.Max(0, count)).ToList(), width, cardWidth, cardHeight, visibleHeight);

    /// <summary>The same for a hand with some cards revealed to the viewer (CR 701.20), one flag per
    /// card in hand order: every revealed card is drawn, face up in its own position; backs fill
    /// the rest up to <see cref="MaxShown"/> (the first ones in hand order).</summary>
    /// <param name="tight">Backs overlap as far as they may (<see cref="TightStep"/> of a card's
    /// width each), leaving the opponent's land row the room (#34: lands keep a readable size).</param>
    public static Result Layout(IReadOnlyList<bool> revealed, float width, float cardWidth, float cardHeight, float visibleHeight, bool tight = false)
    {
        var count = revealed.Count;
        if (count <= 0 || width <= 0) return new Result([], 0, [], []);
        var backsRoom = Math.Max(0, MaxShown - revealed.Count(r => r));
        var indices = new List<int>();
        for (var i = 0; i < count; i++)
            if (revealed[i] || backsRoom-- > 0) indices.Add(i);
        var shown = indices.Count;
        // Overlap: each back shows at least 40% of its width, more when there is room.
        // Backs overlap; with a revealed card the cards sit side by side when there is room, so
        // each face shows its whole width (its name tab).
        var spread = indices.Any(i => revealed[i]) ? cardWidth + 4 : cardWidth * (tight ? TightStep : 0.62f);
        var step = shown == 1 ? cardWidth : Math.Min(spread, (width - cardWidth) / (shown - 1));
        step = Math.Max(step, cardWidth * 0.25f);
        var total = cardWidth + step * (shown - 1);
        var x0 = Math.Max(0, width - total);
        var y = visibleHeight - cardHeight;
        var backs = Enumerable.Range(0, shown).Select(i => new Box(x0 + i * step, y, cardWidth, cardHeight)).ToList();
        return new Result(backs, count - shown, indices, indices.Select(i => revealed[i]).ToList());
    }
}
