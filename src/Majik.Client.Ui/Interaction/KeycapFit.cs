namespace Majik.Client.Ui.Interaction;

/// <summary>Fits a button's centred label beside the keycap at its right edge (#23): the label
/// keeps its size when it clears the keycap by <c>gap</c>; otherwise it shrinks, one point at a
/// time, down to a floor; when even the floor does not clear, the keycap is dropped and the label
/// keeps its full size (the key is still listed in the controls help).</summary>
public static class KeycapFit
{
    public sealed record Result(int FontSize, bool ShowKeycap);

    /// <param name="labelWidth">The label's width at <paramref name="fontSize"/> (text width scales with the size).</param>
    public static Result Choose(float buttonWidth, float labelWidth, float keycapWidth, float inset, float gap, int fontSize, int minFontSize)
    {
        var capLeft = buttonWidth - inset - keycapWidth;
        for (var size = fontSize; size >= Math.Min(minFontSize, fontSize); size--)
        {
            var right = (buttonWidth + labelWidth * size / fontSize) / 2;
            if (right + gap <= capLeft) return new Result(size, true);
        }
        return new Result(fontSize, false);
    }
}
