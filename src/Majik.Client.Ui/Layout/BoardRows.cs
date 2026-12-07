namespace Majik.Client.Ui.Layout;

/// <summary>The rows of one player's side of the table, from the combat line out.</summary>
/// <param name="Front">Creatures (and the planeswalker spot).</param>
/// <param name="Others">The half row of compact tiles (0 when it holds none).</param>
/// <param name="Lands">The land row.</param>
public readonly record struct SideRows(float Front, float Others, float Lands)
{
    public float Total => Front + Others + Lands;
}

/// <summary>What a row needs: the least height it may have (its cards stay readable) and the
/// most it can use (its cards at full size). Heights are logical pixels.</summary>
public readonly record struct RowNeed(float Min, float Max)
{
    public static readonly RowNeed None = new(0, 0);
}

/// <summary>One side's needs. A side without a half row passes <see cref="RowNeed.None"/>.</summary>
public readonly record struct SideNeeds(RowNeed Front, RowNeed Others, RowNeed Lands);

/// <summary>
/// Splits the battlefield's height between the two sides drawn: the shown player's (above the
/// combat line; which player that is is the caller's input, <c>Ui.Board.TableFocus</c>) and the
/// viewer's (#34, round 8). Every row first gets
/// its minimum (the size at which its cards stay readable: lands never shrink to nothing because a
/// half row appeared); the height left over goes, in order, to the creature rows (up to full size),
/// then the half rows, then the land rows, which take whatever remains (lands grow toward creature
/// size). When even the minimums do not fit, every row gives up the same fraction of its minimum.
/// Both sides get the same split of their shared rows, so the combat line stays centred.
/// </summary>
public static class BoardRows
{
    public static (SideRows Shown, SideRows You) Split(float height, SideNeeds shown, SideNeeds you)
    {
        var mins = Sum(shown, n => n.Min) + Sum(you, n => n.Min);
        if (height <= 0) return (default, default);
        if (mins >= height)
        {
            var k = height / mins;
            return (Scale(shown, k), Scale(you, k));
        }
        var spare = height - mins;
        float o1 = shown.Front.Min, y1 = you.Front.Min, o2 = shown.Others.Min, y2 = you.Others.Min;
        // Creatures first, then the half rows; each pair grows together.
        (o1, y1, spare) = Grow(o1, shown.Front.Max, y1, you.Front.Max, spare);
        (o2, y2, spare) = Grow(o2, shown.Others.Max, y2, you.Others.Max, spare);
        // Lands take the rest: first the shorter side catches up (a side without a half row gives
        // that height to its lands, and both sides end the same height, so the combat line stays
        // centred), then both share what is left. A land row larger than its cards is table.
        float oL = shown.Lands.Min, yL = you.Lands.Min;
        var diff = (o1 + o2 + oL) - (y1 + y2 + yL);
        var catchUp = Math.Min(spare, Math.Abs(diff));
        if (diff > 0) yL += catchUp; else oL += catchUp;
        spare -= catchUp;
        oL += spare / 2;
        yL += spare / 2;
        return (new SideRows(o1, o2, oL), new SideRows(y1, y2, yL));
    }

    private static (float A, float B, float Spare) Grow(float a, float aMax, float b, float bMax, float spare)
    {
        var aRoom = Math.Max(0, aMax - a);
        var bRoom = Math.Max(0, bMax - b);
        var give = Math.Min(spare, aRoom + bRoom);
        if (give <= 0) return (a, b, spare);
        // Evenly while both can use it; the rest to the one that still can.
        var each = Math.Min(give / 2, Math.Min(aRoom, bRoom));
        a += each; b += each;
        var left = give - 2 * each;
        var toA = Math.Min(left, aMax - a);
        a += Math.Max(0, toA);
        b += Math.Max(0, left - Math.Max(0, toA));
        return (a, b, spare - give);
    }

    private static float Sum(SideNeeds s, Func<RowNeed, float> f) => f(s.Front) + f(s.Others) + f(s.Lands);

    private static SideRows Scale(SideNeeds s, float k) => new(s.Front.Min * k, s.Others.Min * k, s.Lands.Min * k);
}
