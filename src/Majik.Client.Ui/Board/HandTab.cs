namespace Majik.Client.Ui.Board;

/// <summary>
/// What a covered hand card shows on its visible left strip. A printed card has its cost at
/// the top right (covered whenever the card is covered) and its name from the top left, so the
/// strip shows a cost chip, and a name tab only when the printed name is actually cut.
/// </summary>
public static class HandTab
{
    /// <summary>Where the printed name starts, as a fraction of the card width.</summary>
    public const float NameStart = 0.08f;

    /// <summary>Average width of one character of the printed name, as a fraction of the card width.</summary>
    public const float NameCharWidth = 0.03f;

    /// <param name="Cost">Show the mana cost chip at the strip's top left.</param>
    /// <param name="Name">Show the name too (the printed name is not fully in view).</param>
    public readonly record struct Tab(bool Cost, bool Name)
    {
        public bool Any => Cost || Name;
    }

    /// <summary>Where the printed cost sits, as fractions of the card (top right, on the name line).</summary>
    public const float CostX = 0.86f, CostY = 0.07f;

    /// <summary>The card's own printed cost is hidden: the cost corner lies inside the next card
    /// (both rotated about their centres). Only then does the strip need a cost chip.</summary>
    public static bool CostCovered(Majik.Client.Ui.Layout.Placement card, Majik.Client.Ui.Layout.Placement next)
    {
        var r = card.Rect;
        var point = Rotate(new Vector(r.X + r.Width * CostX, r.Y + r.Height * CostY), new Vector(r.CentreX, r.CentreY), card.RotationDegrees);
        var n = next.Rect;
        var local = Rotate(point, new Vector(n.CentreX, n.CentreY), -next.RotationDegrees);
        return local.X >= n.X && local.X <= n.Right && local.Y >= n.Y && local.Y <= n.Bottom;
    }

    private readonly record struct Vector(float X, float Y);

    private static Vector Rotate(Vector p, Vector c, float degrees)
    {
        var a = degrees * MathF.PI / 180f;
        var (dx, dy) = (p.X - c.X, p.Y - c.Y);
        return new Vector(c.X + dx * MathF.Cos(a) - dy * MathF.Sin(a), c.Y + dx * MathF.Sin(a) + dy * MathF.Cos(a));
    }

    /// <summary>Width (card pixels) the printed name needs to be read in full.</summary>
    public static float PrintedNameEnd(string name, float cardWidth) =>
        cardWidth * (NameStart + NameCharWidth * (name ?? "").Length) + 4;

    /// <param name="visibleWidth">Card pixels of the left edge in view; null = the whole card.</param>
    /// <param name="showsImage">The card image is shown (its printed name is readable where in view);
    /// false for a frame whose name is not reliably in the strip.</param>
    /// <param name="printedNameEnd">Where the name drawn on the card ends (card pixels), when the
    /// client draws it itself (the painted frame) and so knows; overrides the estimate.</param>
    /// <param name="costCovered">The card's own cost is hidden by the next card (<see cref="CostCovered"/>).</param>
    public static Tab For(float? visibleWidth, float cardWidth, string name, string manaCost, bool showsImage, bool hidden,
        float? printedNameEnd = null, bool costCovered = true)
    {
        if (hidden || visibleWidth is not float v || v >= cardWidth - 12 || string.IsNullOrEmpty(name)) return default;
        var hasCost = !string.IsNullOrEmpty(manaCost) && costCovered;
        // With an image the visible strip already shows the printed name (or is too narrow to read,
        // when only the cost helps): never a name tab over a real card.
        var nameCut = !showsImage && (printedNameEnd is float end ? v < end : true);
        return new Tab(hasCost, nameCut);
    }
}

/// <summary>Fit a label into a width: shrink the font to a floor first, then cut at a word boundary.</summary>
public static class TextFit
{
    /// <param name="measure">Width of a string at a font size.</param>
    public static (string Text, int Size) Fit(string text, float width, int size, int floor, Func<string, int, float> measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measure);
        for (var s = size; s >= floor; s--)
            if (measure(text, s) <= width) return (text, s);
        return (Truncate(text, width, floor, measure), floor);
    }

    /// <summary>Fit text into at most <paramref name="maxLines"/> word-wrapped lines of a width:
    /// one line at full size if it fits, else wrapped, shrinking the font until it holds. Never
    /// cuts (a card name is never shown with "…"); stops at 1 px only in absurd cases.</summary>
    public static (int Lines, int Size) FitLines(string text, float width, int size, int maxLines, Func<string, int, float> measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measure);
        for (var s = size; s > 1; s--)
        {
            var lines = LinesAt(text, width, s, measure);
            if (lines <= maxLines) return (lines, s);
        }
        return (LinesAt(text, width, 1, measure), 1);
    }

    /// <summary>Lines a greedy word wrap takes; a word wider than the line counts as overflowing
    /// (int.MaxValue), since it would have to be cut.</summary>
    public static int LinesAt(string text, float width, int size, Func<string, int, float> measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measure);
        var lines = 1;
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (measure(word, size) > width) return int.MaxValue;
            var candidate = line.Length == 0 ? word : line + " " + word;
            if (measure(candidate, size) <= width) { line = candidate; continue; }
            lines++;
            line = word;
        }
        return lines;
    }

    /// <summary>The longest prefix ending at a word boundary that fits with an ellipsis; the first
    /// word cut by characters when even it does not fit.</summary>
    public static string Truncate(string text, float width, int size, Func<string, int, float> measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measure);
        if (measure(text, size) <= width) return text;
        var words = text.Split(' ');
        for (var n = words.Length - 1; n >= 1; n--)
        {
            var candidate = string.Join(' ', words.Take(n)).TrimEnd(',', ';', ':', '-', '—') + "…";
            if (measure(candidate, size) <= width) return candidate;
        }
        for (var n = words[0].Length - 1; n >= 1; n--)
        {
            var candidate = words[0][..n] + "…";
            if (measure(candidate, size) <= width) return candidate;
        }
        return "…";
    }
}
