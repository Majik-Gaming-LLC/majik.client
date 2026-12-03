namespace Majik.Client.Ui.Layout;

/// <summary>
/// Sizes for a modal's wrapping row of card tiles (the opening hand, library searches, card
/// choices): how many tiles fit on a line, how wide a row must be for a whole hand, and the
/// widest tile that keeps a hand on one line. The row has <see cref="Pad"/> of padding in all
/// (room for the glows) and <see cref="Gap"/> between tiles.
/// </summary>
public static class CardRowFit
{
    /// <summary>Space between two tiles on a line.</summary>
    public const float Gap = 12;

    /// <summary>The row's horizontal padding, both sides together.</summary>
    public const float Pad = 64;

    /// <summary>Tiles of <paramref name="tileWidth"/> that fit on one line of a row
    /// <paramref name="rowWidth"/> wide (padding included); at least one.</summary>
    public static int PerLine(float rowWidth, float tileWidth)
    {
        if (tileWidth <= 0) return 1;
        return Math.Max(1, (int)MathF.Floor((rowWidth - Pad + Gap) / (tileWidth + Gap)));
    }

    /// <summary>Lines needed for <paramref name="count"/> tiles.</summary>
    public static int Lines(int count, float rowWidth, float tileWidth) =>
        count <= 0 ? 1 : (int)Math.Ceiling(count / (double)PerLine(rowWidth, tileWidth));

    /// <summary>The row width (padding included) that holds <paramref name="count"/> tiles on one line.</summary>
    public static float OneLineWidth(int count, float tileWidth) =>
        Pad + Math.Max(1, count) * tileWidth + Gap * (Math.Max(1, count) - 1);

    /// <summary>The widest tile, at most <paramref name="maxTile"/> and at least
    /// <paramref name="minTile"/>, that puts <paramref name="count"/> tiles on one line of a row
    /// <paramref name="rowWidth"/> wide. Below the minimum the row wraps instead.</summary>
    public static float OneLineTileWidth(float rowWidth, int count, float maxTile, float minTile)
    {
        var n = Math.Max(1, count);
        var fit = MathF.Floor((rowWidth - Pad - Gap * (n - 1)) / n);
        return Math.Clamp(fit, Math.Min(minTile, maxTile), maxTile);
    }
}
