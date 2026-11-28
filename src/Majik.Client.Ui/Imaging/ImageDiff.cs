using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Imaging;

/// <summary>The outcome of comparing a capture with its baseline.</summary>
/// <param name="ChangedPixels">Pixels whose largest channel difference exceeds the tolerance.</param>
/// <param name="Regions">Bounding boxes of the changed areas (merged 16 px cells).</param>
public sealed record DiffResult(bool SameSize, long ChangedPixels, long TotalPixels, IReadOnlyList<Box> Regions, RgbaImage Diff)
{
    public double ChangedFraction => TotalPixels == 0 ? 1 : ChangedPixels / (double)TotalPixels;

    public bool Passes(double threshold) => SameSize && ChangedFraction <= threshold;
}

/// <summary>Per-pixel image comparison for the golden-image check (layer 3) and scenario goldens.</summary>
public static class ImageDiff
{
    /// <summary>Default per-channel tolerance (0-255): absorbs dithering and gradient rounding.</summary>
    public const int DefaultTolerance = 24;

    /// <summary>Default failure threshold: more than 0.1% of the pixels changed.</summary>
    public const double DefaultThreshold = 0.001;

    private const int Cell = 16;

    public static DiffResult Compare(RgbaImage baseline, RgbaImage actual, int tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(actual);
        if (baseline.Width != actual.Width || baseline.Height != actual.Height)
            return new DiffResult(false, (long)actual.Width * actual.Height, (long)actual.Width * actual.Height,
                [new Box(0, 0, actual.Width, actual.Height)], Dimmed(actual));
        var w = actual.Width;
        var h = actual.Height;
        var diff = Dimmed(baseline);
        var cols = (w + Cell - 1) / Cell;
        var rows = (h + Cell - 1) / Cell;
        var cells = new bool[cols, rows];
        long changed = 0;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            var d = 0;
            for (var c = 0; c < 4; c++) d = Math.Max(d, Math.Abs(baseline.Pixels[i + c] - actual.Pixels[i + c]));
            if (d <= tolerance) continue;
            changed++;
            diff[x, y] = (255, 48, 48, 255);
            cells[x / Cell, y / Cell] = true;
        }
        var regions = Regions(cells, cols, rows, w, h);
        foreach (var r in regions) Outline(diff, r, (255, 214, 64, 255));
        return new DiffResult(true, changed, (long)w * h, regions, diff);
    }

    /// <summary>The image at a third of its brightness, in grey (the backdrop of a diff image).</summary>
    private static RgbaImage Dimmed(RgbaImage src)
    {
        var o = new RgbaImage(src.Width, src.Height);
        for (var i = 0; i < src.Pixels.Length; i += 4)
        {
            var grey = (byte)((src.Pixels[i] * 30 + src.Pixels[i + 1] * 59 + src.Pixels[i + 2] * 11) / 300);
            o.Pixels[i] = o.Pixels[i + 1] = o.Pixels[i + 2] = grey;
            o.Pixels[i + 3] = 255;
        }
        return o;
    }

    /// <summary>Connected groups of changed cells (8-neighbour), as pixel boxes.</summary>
    private static List<Box> Regions(bool[,] cells, int cols, int rows, int w, int h)
    {
        var seen = new bool[cols, rows];
        var result = new List<Box>();
        for (var cy = 0; cy < rows; cy++)
        for (var cx = 0; cx < cols; cx++)
        {
            if (!cells[cx, cy] || seen[cx, cy]) continue;
            int minX = cx, maxX = cx, minY = cy, maxY = cy;
            var queue = new Queue<(int, int)>();
            queue.Enqueue((cx, cy));
            seen[cx, cy] = true;
            while (queue.Count > 0)
            {
                var (x, y) = queue.Dequeue();
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= cols || ny >= rows || seen[nx, ny] || !cells[nx, ny]) continue;
                    seen[nx, ny] = true;
                    queue.Enqueue((nx, ny));
                }
            }
            var px = minX * Cell;
            var py = minY * Cell;
            result.Add(new Box(px, py, Math.Min(w, (maxX + 1) * Cell) - px, Math.Min(h, (maxY + 1) * Cell) - py));
        }
        return result;
    }

    public static void Outline(RgbaImage img, Box r, (byte, byte, byte, byte) colour, int thickness = 2)
    {
        int x = (int)r.X, y = (int)r.Y, w = (int)r.Width, h = (int)r.Height;
        img.Fill(x, y, w, thickness, colour);
        img.Fill(x, y + h - thickness, w, thickness, colour);
        img.Fill(x, y, thickness, h, colour);
        img.Fill(x + w - thickness, y, thickness, h, colour);
    }
}

/// <summary>Labelled thumbnails of many captures on one image (for a reviewer).</summary>
public static class ContactSheet
{
    public static RgbaImage Build(IReadOnlyList<(string Label, RgbaImage Image)> items, int columns = 3, int thumbWidth = 480)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0) throw new ArgumentException("Nothing to put on the sheet.", nameof(items));
        var thumbs = items.Select(i => (i.Label, Thumb: i.Image.Downscale(thumbWidth))).ToList();
        var thumbHeight = thumbs.Max(t => t.Thumb.Height);
        const int pad = 8, caption = 22;
        var rows = (thumbs.Count + columns - 1) / columns;
        var sheet = new RgbaImage(columns * (thumbWidth + pad) + pad, rows * (thumbHeight + caption + pad) + pad);
        sheet.Fill(0, 0, sheet.Width, sheet.Height, (16, 20, 28, 255));
        for (var i = 0; i < thumbs.Count; i++)
        {
            var x = pad + i % columns * (thumbWidth + pad);
            var y = pad + i / columns * (thumbHeight + caption + pad);
            TinyFont.Draw(sheet, $"{i + 1}. {thumbs[i].Label}", x, y + 4, (255, 226, 170, 255), scale: 2, maxWidth: thumbWidth);
            sheet.Paste(thumbs[i].Thumb, x, y + caption);
        }
        return sheet;
    }
}
