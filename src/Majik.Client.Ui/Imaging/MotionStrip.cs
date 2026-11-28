using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Imaging;

/// <summary>One captured frame of a transition: its time since the mark, where the moving card
/// was (when the transition has one), and how much of the screen changed since the frame before
/// (fraction of pixels, 0..1).</summary>
public sealed record MotionSample(int Frame, double Ms, Box? Subject, double ScreenChange);

/// <summary>A machine finding about one transition.</summary>
public sealed record MotionFinding(string Rule, string Message);

/// <summary>What a transition measured: when the card stopped moving, when the screen stopped
/// changing, how far the card went and its largest single-frame step (as a share of the travel).</summary>
public sealed record MotionReport(double? SettleMs, double ActiveMs, double Travel, double MaxStepShare, IReadOnlyList<MotionFinding> Findings);

/// <summary>
/// Measures captured transitions (debug <c>MotionRecorder</c> bursts at a fixed frame rate) and
/// picks the frames for a filmstrip. Motion budget: tweens 150-250 ms (a card leaving the board
/// 1.25x), never blocking input.
/// </summary>
public static class MotionStrip
{
    /// <summary>A card still moving after this is slow.</summary>
    public const double SlowMs = 340;

    /// <summary>A pixel change below this share of the screen is noise (a cursor, a caret).</summary>
    public const double ScreenNoise = 0.0005;

    /// <summary>A step larger than this share of the whole travel, in one frame, is a jump.</summary>
    public const double JumpShare = 0.6;

    /// <summary>Travel below this many pixels is no movement.</summary>
    public const double StillPx = 2;

    /// <summary>Frames without movement that end the transition (later movement is the next one).</summary>
    public const int RestFrames = 3;

    private static (double X, double Y, double W, double H) V(Box b) => (b.X, b.Y, b.Width, b.Height);

    private static double Dist(Box a, Box b)
    {
        var (ax, ay, aw, ah) = V(a);
        var (bx, by, bw, bh) = V(b);
        return Math.Max(Math.Abs(ax - bx) + Math.Abs(aw - bw), Math.Abs(ay - by) + Math.Abs(ah - bh));
    }

    /// <param name="expectsMove">The transition moves a card (cast, resolve, draw, hover...): no
    /// movement at all is then a finding.</param>
    public static MotionReport Analyse(IReadOnlyList<MotionSample> samples, bool expectsMove)
    {
        ArgumentNullException.ThrowIfNull(samples);
        var findings = new List<MotionFinding>();
        var active = samples.Where(s => s.ScreenChange > ScreenNoise).Select(s => s.Ms).DefaultIfEmpty(0).Max();
        var rects = samples.Where(s => s.Subject != null).ToList();
        double? settle = null;
        double travel = 0, maxStep = 0;
        if (rects.Count >= 2)
        {
            // The transition is the first movement up to its first rest (RestFrames still frames);
            // movement after that belongs to the next action.
            var first = rects[0].Subject!.Value;
            var end = rects.Count - 1;
            var moved = false;
            var still = 0;
            settle = 0;
            for (var i = 1; i < rects.Count; i++)
            {
                var step = Dist(rects[i - 1].Subject!.Value, rects[i].Subject!.Value);
                if (step > 0.5) { moved = true; still = 0; settle = rects[i].Ms; maxStep = Math.Max(maxStep, step); continue; }
                if (++still >= RestFrames && (moved || i >= RestFrames)) { end = i; break; }
            }
            var last = rects[end].Subject!.Value;
            travel = Dist(first, last);
            var share = travel > StillPx ? maxStep / travel : 0;
            if (expectsMove && travel <= StillPx && maxStep <= StillPx)
                findings.Add(new("instant", "the card did not move: it snapped (or Reduce motion is on)"));
            if (travel > 40 && share > JumpShare)
                findings.Add(new("jump", $"one frame covers {share:P0} of the {travel:0} px move: no easing"));
            if (settle > SlowMs)
                findings.Add(new("slow", $"the card is still moving at {settle:0} ms (budget 150-250 ms, a leave 1.25x)"));
            // A card that is gone by the last frame (it left the board) has finished.
            if (end == rects.Count - 1 && still < RestFrames && moved && samples[^1].Subject != null)
                findings.Add(new("unsettled", "the card is still moving in the last captured frame"));
            return new MotionReport(settle, active, travel, share, findings);
        }
        if (expectsMove && active == 0)
            findings.Add(new("instant", "nothing on screen changed: the transition snapped"));
        return new MotionReport(settle, active, travel, 0, findings);
    }

    /// <summary>Indices of <paramref name="count"/> frames spread evenly from the first frame to
    /// two frames past <paramref name="endIndex"/> (the settle), always including both ends.</summary>
    public static IReadOnlyList<int> Pick(int total, int endIndex, int count)
    {
        if (total <= 0) return [];
        var last = Math.Clamp(endIndex + 2, Math.Min(count - 1, total - 1), total - 1);
        if (last + 1 <= count) return Enumerable.Range(0, last + 1).ToList();
        return Enumerable.Range(0, count).Select(i => (int)Math.Round(i * last / (double)(count - 1))).Distinct().ToList();
    }

    /// <summary>The area the strip shows: the union of the card's rects with a margin, inside the
    /// screen; the whole screen when there is no card.</summary>
    public static Box Focus(IEnumerable<Box?> rects, int width, int height, float margin = 60)
    {
        var list = rects.Where(r => r != null).Select(r => r!.Value).ToList();
        if (list.Count == 0) return new Box(0, 0, width, height);
        var x0 = Math.Max(0, list.Min(r => r.X) - margin);
        var y0 = Math.Max(0, list.Min(r => r.Y) - margin);
        var x1 = Math.Min(width, list.Max(r => r.X + r.Width) + margin);
        var y1 = Math.Min(height, list.Max(r => r.Y + r.Height) + margin);
        return new Box(x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
    }
}
