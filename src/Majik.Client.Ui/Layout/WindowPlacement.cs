namespace Majik.Client.Ui.Layout;

/// <summary>
/// The window's first size (#39): 1920x1080 (the design size) when the display's usable area fits
/// it, else the largest supported size that fits; a saved size is kept while it still fits.
/// Maximised and full-screen state are remembered separately (ClientSettings).
/// </summary>
public static class WindowPlacement
{
    /// <summary>Largest first. The last is the window's minimum size.</summary>
    public static readonly (int W, int H)[] Supported = [(1920, 1080), (1600, 900), (1440, 900), (1366, 768), (1280, 720), (1024, 640)];

    public static (int W, int H) DefaultSize(int usableWidth, int usableHeight)
    {
        foreach (var s in Supported)
            if (s.W <= usableWidth && s.H <= usableHeight) return s;
        return Supported[^1];
    }

    public static (int W, int H) Initial(int usableWidth, int usableHeight, (int W, int H)? saved) =>
        saved is { } s && s.W >= Supported[^1].W && s.H >= Supported[^1].H && s.W <= usableWidth && s.H <= usableHeight
            ? s
            : DefaultSize(usableWidth, usableHeight);
}
