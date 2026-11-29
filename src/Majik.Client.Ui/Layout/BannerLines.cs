namespace Majik.Client.Ui.Layout;

/// <summary>
/// Lines for a centred banner (the game-end "Final blow" line, #31): one line when it fits
/// <c>maxWidth</c>, else two balanced lines split at a word boundary, never a single word alone on
/// the last line when a better split exists. Returns the text with the break written in and the
/// width the label needs (so autowrap cannot re-break it).
/// </summary>
public static class BannerLines
{
    public static (string Text, float Width) Fit(string text, Func<string, float> measure, float minWidth, float maxWidth)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measure);
        var one = measure(text);
        if (one <= maxWidth) return (text, Math.Max(minWidth, one));

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return (text, Math.Max(minWidth, Math.Min(one, maxWidth)));
        // Every split point; prefer one with at least two words on each line, then the narrowest.
        var best = Enumerable.Range(1, words.Length - 1)
            .Select(k => (K: k, A: string.Join(' ', words[..k]), B: string.Join(' ', words[k..])))
            .Select(s => (s.K, s.A, s.B, W: Math.Max(measure(s.A), measure(s.B)), Lonely: s.K == words.Length - 1 || s.K == 1))
            .OrderBy(s => s.Lonely && words.Length >= 4 ? 1 : 0)
            .ThenBy(s => s.W)
            .First();
        return (best.A + "\n" + best.B, Math.Max(minWidth, best.W));
    }
}
