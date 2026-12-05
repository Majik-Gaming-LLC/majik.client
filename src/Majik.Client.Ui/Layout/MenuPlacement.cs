namespace Majik.Client.Ui.Layout;

/// <summary>
/// Where a card's ability menu opens (#114): beside the clicked card, on its right when the menu
/// fits there, else on its left, level with the card's top; moved up when it would run off the
/// bottom, and always inside the window (a window too small for it pins it to the top-left margin).
/// Never at a fixed spot or at the mouse.
/// </summary>
public static class MenuPlacement
{
    /// <summary>Between the card and the menu.</summary>
    public const float Gap = 10;

    /// <summary>Kept free at the window's edges.</summary>
    public const float Margin = 12;

    public static (float X, float Y) Place(Box window, Box card, float width, float height)
    {
        var left = window.X + Margin;
        var right = window.Right - Margin;
        var top = window.Y + Margin;
        var bottom = window.Bottom - Margin;
        float x;
        if (card.Right + Gap + width <= right) x = card.Right + Gap;
        else if (card.X - Gap - width >= left) x = card.X - Gap - width;
        else x = Math.Min(Math.Max(card.Right + Gap, left), right - width);
        x = Math.Max(left, Math.Min(x, right - width));
        var y = Math.Max(top, Math.Min(card.Y, bottom - height));
        return (x, y);
    }
}
