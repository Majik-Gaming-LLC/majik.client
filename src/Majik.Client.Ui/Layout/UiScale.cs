namespace Majik.Client.Ui.Layout;

/// <summary>The window's scale (#39): the factor from logical to device pixels, the logical canvas,
/// and the play area inside it (plates, board, right column; at most 16:9, centred).</summary>
public readonly record struct UiScaleResult(float Factor, float LogicalWidth, float LogicalHeight, float PlayLeft, float PlayWidth);

/// <summary>
/// The sizing rule (#39, owner-approved 2026-11-28). The design size is 1920x1080 logical.
/// <list type="bullet">
/// <item>At or above it, the factor is min(w/1920, h/1080) snapped down to 1, 4/3, 3/2 or 2, so a
/// 1440p window is 1920x1080 at exactly 4/3 and a 4K window is 1920x1080 at 2.</item>
/// <item>Below it the factor is 1 (logical = device; the layout rules fit the board), except below
/// 800 px tall, where it is h/800 and never below 0.9 (1280x720 keeps its 13 px type floor).</item>
/// <item>The play area is at most 16:9 of the logical height, centred; on an ultrawide the table runs
/// on to the edges.</item>
/// </list>
/// </summary>
public static class UiScale
{
    public const float DesignWidth = 1920, DesignHeight = 1080;
    public const float CompactHeight = 800, MinFactor = 0.9f;
    public const float MaxPlayAspect = 16f / 9;

    /// <summary>The largest scale a card face is shown at in logical px (a hovered hand card,
    /// about 1.6 x 1.15): the bake must reach it times the factor to stay sharp.</summary>
    public const float LargestFaceScale = 1.84f;

    private static readonly float[] Steps = [1f, 4f / 3, 1.5f, 2f];

    public static UiScaleResult For(int width, int height)
    {
        if (width <= 0 || height <= 0) return new UiScaleResult(1, Math.Max(width, 1), Math.Max(height, 1), 0, Math.Max(width, 1));
        var fit = Math.Min(width / DesignWidth, height / DesignHeight);
        float factor;
        if (fit >= 1) factor = Steps.Last(s => s <= fit + 1e-4f);
        else if (height < CompactHeight) factor = Math.Max(MinFactor, height / CompactHeight);
        else factor = 1;
        var lw = width / factor;
        var lh = height / factor;
        var (left, play) = PlayArea(lw, lh);
        return new UiScaleResult(factor, lw, lh, left, play);
    }

    /// <summary>The play area of a logical canvas: at most 16:9, centred (within 1% of 16:9, as
    /// 1366x768, the whole width).</summary>
    public static (float Left, float Width) PlayArea(float logicalWidth, float logicalHeight)
    {
        var play = Math.Min(logicalWidth, logicalHeight * MaxPlayAspect);
        if (logicalWidth <= play * 1.01f) play = logicalWidth;
        return ((logicalWidth - play) / 2, play);
    }

    /// <summary>The card-face bake scale for a factor: whole steps, never below 2.</summary>
    public static float BakeScale(float factor) => Math.Max(2f, MathF.Ceiling(factor * LargestFaceScale - 1e-4f));
}

/// <summary>
/// Card and column sizes (#39): one set designed at 1920x1080 logical (<see cref="Design"/>) and a
/// stated minimum (<see cref="Minimum"/>, today's sizes, which 1440x900 and 1280x720 keep). In
/// between they grow smoothly with the play area. Type sizes, hit areas and paddings are not here:
/// they stay absolute.
/// </summary>
/// <param name="FrontRowMax">The creature row's most height (its cards at full size).</param>
/// <param name="CardBattlefieldWidth">A battlefield card at full size.</param>
/// <param name="CardHandWidth">A hand card (also the canonical card size).</param>
/// <param name="HandRoom">Room kept for the hand under the board.</param>
/// <param name="CardPreviewWidth">The enlarged preview.</param>
/// <param name="CardModalWidth">A card in a modal list.</param>
/// <param name="CardModalSmallWidth">A card in a crowded modal list.</param>
/// <param name="CardMulliganWidth">A card in the opening-hand sheet.</param>
/// <param name="RightColumn">The action cluster's width (stack and log above it).</param>
/// <param name="LogWideByDefault">The log starts wide.</param>
public sealed record BoardSizes(float FrontRowMax, float CardBattlefieldWidth, float CardHandWidth, float HandRoom,
                                float CardPreviewWidth, float CardModalWidth, float CardModalSmallWidth, float CardMulliganWidth,
                                float RightColumn, bool LogWideByDefault)
{
    /// <summary>Today's sizes (designed at 1440x900); nothing is ever smaller.</summary>
    public static readonly BoardSizes Minimum = new(166, 116, 156, 192, 220, 150, 104, 164, 416, false);

    /// <summary>The 1920x1080 design: larger battlefield cards first, then the hand, the columns,
    /// the preview and modals.</summary>
    public static readonly BoardSizes Design = new(200, 140, 180, 222, 280, 176, 122, 196, 570, true);

    /// <summary>The stack column's width today (416 - 14 gap - 122 compact log): the wide log at
    /// 1080p must not take it (the stack column keeps at least this).</summary>
    public const float StackColumnMin = 280;

    /// <summary>The play width from which the log starts wide.</summary>
    public const float LogWideFrom = 1800;

    /// <summary>The sizes for a logical canvas (its play area is at most 16:9).</summary>
    public static BoardSizes For(float logicalWidth, float logicalHeight)
    {
        var play = Math.Min(logicalWidth, logicalHeight * UiScale.MaxPlayAspect);
        var fit = Math.Min(play / UiScale.DesignWidth, logicalHeight / UiScale.DesignHeight);
        // 1440x900 (fit 0.75) and below keep the minimum; 1920x1080 (fit 1) is the design.
        var t = Math.Clamp((fit - 0.75f) / 0.25f, 0f, 1f);
        if (t >= 1) return Design;
        float L(float a, float b) => MathF.Round(a + (b - a) * t);
        var (m, d) = (Minimum, Design);
        return new BoardSizes(L(m.FrontRowMax, d.FrontRowMax), L(m.CardBattlefieldWidth, d.CardBattlefieldWidth),
            L(m.CardHandWidth, d.CardHandWidth), L(m.HandRoom, d.HandRoom), L(m.CardPreviewWidth, d.CardPreviewWidth),
            L(m.CardModalWidth, d.CardModalWidth), L(m.CardModalSmallWidth, d.CardModalSmallWidth),
            L(m.CardMulliganWidth, d.CardMulliganWidth), L(m.RightColumn, d.RightColumn), play >= LogWideFrom);
    }
}
