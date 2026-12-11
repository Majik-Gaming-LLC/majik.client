using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Majik.Client.Ui.Imaging;

namespace Majik.Client.VisualCheck;

/// <summary>
/// The offline half of <c>tools/visual-check.ps1</c>:
/// <list type="bullet">
/// <item><c>golden --baseline dir --actual dir --out dir [--update] [--threshold f] [--tolerance n]</c>:
///   compare every capture under <c>actual/&lt;size&gt;/</c> with <c>baseline/&lt;size&gt;/</c>; diff
///   images and <c>golden.json</c> into <c>out</c>. <c>--update</c> rewrites the baselines (only then
///   are they touched). Exit 1 when a scene changed beyond the threshold, has no baseline, or (unless
///   <c>--filtered</c>) a baseline of a captured size has no capture.</item>
/// <item><c>package --artifacts dir [--changed-only] [--timings file]</c>: the review pack for a
///   vision reviewer (layer 4) and the merged <c>report.json</c> / <c>report.html</c>. Exit 1 when
///   any hard check failed.</item>
/// <item><c>hidden [--desktop name] -- exe args...</c>: run a rendering process on its own desktop,
///   never on the visible one (<see cref="HiddenRun"/>).</item>
/// </list>
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // PNG work runs on several cores (#250). Capped: each worker holds whole frames in memory.
    private static readonly int Workers = Math.Min(Environment.ProcessorCount, 8);

    public static int Main(string[] args)
    {
        // The child's arguments are passed through untouched.
        if (args.Length > 0 && args[0] == "hidden") return HiddenRun.Run(args[1..]);
        try
        {
            var a = Args.Parse(args);
            return a.Command switch
            {
                "golden" => Golden(a),
                "package" => Package(a),
                "scenarios" => Scenarios(a),
                "fidelity" => Fidelity(a),
                "design-review" => DesignReview(a),
                "strips" => Strips(a),
                _ => Usage(),
            };
        }
        catch (Exception e) when (Cause(e) is IOException or InvalidDataException or ArgumentException or JsonException)
        {
            Console.Error.WriteLine($"visual-check: {Cause(e).Message}");
            return 2;
        }
    }

    // A failure on a worker arrives wrapped.
    private static Exception Cause(Exception e) => e is AggregateException { InnerException: { } inner } ? inner : e;

    private static int Usage()
    {
        Console.Error.WriteLine("usage: golden --baseline dir --actual dir --out dir [--update] | package --artifacts dir [--changed-only]");
        return 2;
    }

    // ── Design review: a JSON sidecar per frame and a contact sheet per folder ──
    // design-review --dir <root>   (root/<size>/<source>/*.png, written by tools/visual-check.ps1 -DesignReview)
    private static int DesignReview(Args a)
    {
        var root = a.Get("dir") ?? throw new ArgumentException("--dir dir");
        var sheets = 0;
        var frames = 0;
        foreach (var dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Prepend(root))
        {
            if (Path.GetRelativePath(root, dir).Split(Path.DirectorySeparatorChar)[0] == "audit") continue;
            var pngs = Directory.EnumerateFiles(dir, "*.png").Where(f => !Path.GetFileName(f).StartsWith("contact-", StringComparison.Ordinal))
                .OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (pngs.Count == 0) continue;
            var rel = Path.GetRelativePath(root, dir).Replace('\\', '/');
            var parts = rel.Split('/');
            var items = new List<(string, RgbaImage)>();
            foreach (var png in pngs)
            {
                var img = Png.Load(png);
                var name = Path.GetFileNameWithoutExtension(png);
                var sidecar = new
                {
                    Frame = name,
                    Size = parts.Length > 0 ? parts[0] : "",
                    Source = parts.Length > 1 ? parts[1] : "",
                    Width = img.Width,
                    Height = img.Height,
                    Images = parts.Length > 1 && parts[1].StartsWith("frames", StringComparison.Ordinal)
                        ? "offline (local image cache only, no network)" : "online (Scryfall, every image fetched before capture)",
                    Purpose = parts.Length > 1 && parts[1].StartsWith("frames", StringComparison.Ordinal)
                        ? "motion: consecutive frames at 15 fps (Godot movie writer, fixed frame rate)"
                        : parts.Length > 1 && parts[1].StartsWith("play", StringComparison.Ordinal)
                        ? "via-UI playthrough: the first screen of each prompt kind, and the board every third turn from turn 6"
                        : "gallery scene: a scripted moment (mockup scenes 90-94, modals, stress board)",
                    Look = "Nightglass mockups (docs/superpowers/specs/nightglass-mockups) are the reference",
                };
                File.WriteAllText(Path.ChangeExtension(png, ".json"), JsonSerializer.Serialize(sidecar, Json));
                items.Add((name, img));
                frames++;
            }
            for (var i = 0; i < items.Count; i += 12)
            {
                var sheet = ContactSheet.Build(items.Skip(i).Take(12).ToList(), 3, 480);
                Png.Save(sheet, Path.Combine(dir, $"contact-{i / 12 + 1:00}.png"));
                sheets++;
            }
        }
        Console.WriteLine($"design-review: {frames} frame(s), {sheets} contact sheet(s) in {root}");
        // The layout audit over every captured frame (real games included): list what it found.
        var audit = Path.Combine(root, "audit");
        if (Directory.Exists(audit))
        {
            var lines = new List<string>();
            foreach (var file in Directory.EnumerateFiles(audit, "frames-*.json", SearchOption.AllDirectories))
            {
                var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file));
                var list = node as System.Text.Json.Nodes.JsonArray ?? node?["Frames"] as System.Text.Json.Nodes.JsonArray;
                foreach (var frame in list ?? [])
                foreach (var f in frame?["Findings"] as System.Text.Json.Nodes.JsonArray ?? [])
                    lines.Add($"{f?["Severity"]}	{f?["Rule"]}	{frame?["Scene"]}	{f?["Detail"]}");
            }
            File.WriteAllLines(Path.Combine(root, "audit-findings.txt"), lines);
            Console.WriteLine($"design-review audit: {lines.Count} finding(s) (audit-findings.txt)");
            foreach (var g in lines.GroupBy(l => string.Join(' ', l.Split('	').Take(2)))) Console.WriteLine($"  {g.Key}: {g.Count()}");
        }
        return frames > 0 ? 0 : 1;
    }

    // ── Motion filmstrips: strips --dir dir (one or more run folders with motion.json) ──
    // Each transition kind (first capture across the runs, then the second) becomes one labelled
    // image of up to 8 frames, cropped to where the card moved, with a sidecar of the measures and
    // the machine checks (MotionStrip). Output: dir/strips/<kind>[-2].png/.json and findings.txt.
    private static readonly Dictionary<string, (string Title, bool Moves)> MotionKinds = new()
    {
        ["cast"] = ("cast: hand to stack", true),
        ["resolve"] = ("resolve: stack to battlefield", true),
        ["stack-leave"] = ("stack to graveyard", true),
        ["tap"] = ("tap", true),
        ["attack"] = ("attacker declared", true),
        ["shuffle"] = ("shuffle: library edges separate", true),
        ["damage"] = ("damage", false),
        ["death"] = ("battlefield to graveyard", true),
        ["exile"] = ("move to exile", true),
        ["arrow"] = ("target arrow appears", false),
        ["modal-open"] = ("modal opens", false),
        ["modal-close"] = ("modal closes", false),
        ["draw"] = ("draw: hand re-fans", true),
        ["hover"] = ("hover raise", true),
        ["turn"] = ("my turn begins: ring on the turn line", false),
        ["attention"] = ("a prompt needs me: ring on the prompt", false),
        ["game-over"] = ("match result: the board dims behind the panel", false),
    };

    private static int Strips(Args a)
    {
        var root = a.Get("dir") ?? throw new ArgumentException("--dir dir");
        var outDir = Path.Combine(root, "strips");
        Directory.CreateDirectory(outDir);
        var bursts = new List<(string Run, System.Text.Json.Nodes.JsonNode Burst)>();
        foreach (var file in Directory.EnumerateFiles(root, "motion.json", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
        {
            var doc = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file));
            foreach (var b in doc?["Bursts"] as System.Text.Json.Nodes.JsonArray ?? [])
                if (b != null) bursts.Add((Path.GetDirectoryName(file)!, b));
        }
        var findings = new List<string>();
        var made = 0;
        foreach (var group in bursts.GroupBy(b => b.Burst["Kind"]!.GetValue<string>()))
        {
            var n = 0;
            foreach (var (run, burst) in group.Take(2))
            {
                n++;
                var kind = group.Key;
                var (title, moves) = MotionKinds.GetValueOrDefault(kind, (kind, false));
                var samples = (burst["Samples"] as System.Text.Json.Nodes.JsonArray)!.Select(x => x!).ToList();
                var images = samples.Select(x => Png.Load(Path.Combine(run, x["File"]!.GetValue<string>()))).ToList();
                var measured = new List<MotionSample>();
                for (var i = 0; i < samples.Count; i++)
                {
                    var r = samples[i]["Subject"] as System.Text.Json.Nodes.JsonArray;
                    Majik.Client.Ui.Layout.Box? box = r == null ? null : new Majik.Client.Ui.Layout.Box(r[0]!.GetValue<float>(), r[1]!.GetValue<float>(), r[2]!.GetValue<float>(), r[3]!.GetValue<float>());
                    var change = i == 0 ? 0 : ImageDiff.Compare(images[i - 1], images[i]).ChangedFraction;
                    measured.Add(new MotionSample(samples[i]["Frame"]!.GetValue<int>(), samples[i]["Ms"]!.GetValue<double>(), box, change));
                }
                var report = MotionStrip.Analyse(measured, moves);
                var endMs = report.SettleMs ?? report.ActiveMs;
                var end = Math.Max(0, measured.FindLastIndex(m => m.Ms <= endMs));
                var picks = MotionStrip.Pick(measured.Count, end, 8);
                var focus = MotionStrip.Focus(measured.Take(end + 3).Select(m => m.Subject), images[0].Width, images[0].Height);
                var thumbs = picks.Select(i =>
                {
                    var crop = images[i].Crop((int)focus.X, (int)focus.Y, (int)focus.Width, (int)focus.Height);
                    var w = (int)Math.Min(360, Math.Min(crop.Width, crop.Width * 300.0 / crop.Height));
                    return (Label: $"+{measured[i].Ms:0} MS", Image: crop.Downscale(Math.Max(40, w)));
                }).ToList();
                const int pad = 8, caption = 22, head = 34;
                var th = thumbs.Max(t => t.Image.Height);
                var sheet = new RgbaImage(Math.Max(900, pad + thumbs.Sum(t => t.Image.Width + pad)), head + caption + th + pad);
                sheet.Fill(0, 0, sheet.Width, sheet.Height, (16, 20, 28, 255));
                var detail = burst["Detail"]?.GetValue<string>() ?? "";
                var settle = report.SettleMs is double ms ? $"CARD SETTLES {ms:0} MS" : "NO MOVING CARD";
                TinyFont.Draw(sheet, $"{title} {detail} - {settle} - SCREEN ACTIVE {report.ActiveMs:0} MS", pad, 10, (255, 226, 170, 255), 2, sheet.Width - 2 * pad);
                var x = pad;
                foreach (var (label, img) in thumbs)
                {
                    TinyFont.Draw(sheet, label, x, head + 4, (190, 210, 230, 255), 2, img.Width);
                    sheet.Paste(img, x, head + caption);
                    x += img.Width + pad;
                }
                var name = n == 1 ? kind : $"{kind}-{n}";
                Png.Save(sheet, Path.Combine(outDir, name + ".png"));
                var sidecar = new
                {
                    Strip = name,
                    Transition = title,
                    Detail = detail,
                    Run = Path.GetFileName(run),
                    FramesCaptured = measured.Count,
                    FrameMs = measured.Count > 1 ? Math.Round(measured[^1].Ms / (measured.Count - 1), 2) : 0,
                    Shown = picks.Select(i => new { Index = i, measured[i].Frame, measured[i].Ms }),
                    CardSettlesMs = report.SettleMs,
                    ScreenActiveMs = report.ActiveMs,
                    TravelPx = Math.Round(report.Travel, 1),
                    LargestStepShare = Math.Round(report.MaxStepShare, 2),
                    Crop = focus,
                    Findings = report.Findings,
                    Notes = "Fixed 60 fps game clock (Godot --fixed-fps); frames captured from the mark that starts the transition. " +
                            "Card settle: last frame the moving card's on-screen box changed by more than 0.5 px. Screen active: last frame where more " +
                            "than 0.05% of the pixels changed (looping glows keep this high). Budget: 150-250 ms per tween, a leave 1.25x.",
                };
                File.WriteAllText(Path.Combine(outDir, name + ".json"), JsonSerializer.Serialize(sidecar, Json));
                foreach (var f in report.Findings) findings.Add($"{name}: {f.Rule}: {f.Message}");
                made++;
            }
        }
        foreach (var k in MotionKinds.Keys.Where(k => bursts.All(b => b.Burst["Kind"]!.GetValue<string>() != k)))
            findings.Add($"{k}: missing: no capture of this transition in the runs");
        File.WriteAllLines(Path.Combine(outDir, "findings.txt"), findings);
        Console.WriteLine($"strips: {made} strip(s), {findings.Count} finding(s) in {outDir}");
        foreach (var f in findings) Console.WriteLine("  " + f);
        return made > 0 ? 0 : 1;
    }


    // ── Nightglass fidelity: mockup (left) and build (right), one image per screen ──
    // fidelity --mock dir --build dir --out dir --pairs "Mockup=scene,Other=scene"
    private static int Fidelity(Args a)
    {
        var mock = a.Get("mock") ?? throw new ArgumentException("--mock dir");
        var build = a.Get("build") ?? throw new ArgumentException("--build dir");
        var output = a.Get("out") ?? throw new ArgumentException("--out dir");
        Directory.CreateDirectory(output);
        var made = 0;
        foreach (var pair in (a.Get("pairs") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var (left, right) = (pair.Split('=')[0], pair.Split('=')[1]);
            var lp = Path.Combine(mock, left + ".png");
            var rp = Path.Combine(build, right + ".png");
            if (!File.Exists(lp) || !File.Exists(rp))
            {
                Console.Error.WriteLine($"fidelity: missing {(File.Exists(lp) ? rp : lp)}");
                continue;
            }
            var l = Png.Load(lp);
            var r = Png.Load(rp);
            const int label = 34, gap = 16;
            var h = Math.Max(l.Height, r.Height);
            var img = new RgbaImage(l.Width + r.Width + gap, h + label);
            img.Fill(0, 0, img.Width, img.Height, (16, 18, 24, 255));
            img.Paste(l, 0, label);
            img.Paste(r, l.Width + gap, label);
            TinyFont.Draw(img, $"MOCKUP {left}", 10, 9, (255, 226, 170, 255), 3);
            TinyFont.Draw(img, $"BUILD {right}", l.Width + gap + 10, 9, (127, 227, 255, 255), 3);
            Png.Save(img, Path.Combine(output, $"{left}.png"));
            made++;
        }
        Console.WriteLine($"fidelity: {made} side-by-side images in {output}");
        return made > 0 ? 0 : 1;
    }

    // ── Layer 3: golden images ───────────────────────────────────────────
    public sealed record GoldenResult(string Scene, string Size, string Status, double ChangedPercent, long ChangedPixels,
        IReadOnlyList<Majik.Client.Ui.Layout.Box> Regions, string? Diff, string Actual, string? Baseline);

    private static int Golden(Args a)
    {
        var baseline = a.Require("baseline");
        var actual = a.Require("actual");
        var output = a.Require("out");
        var update = a.Has("update");
        var threshold = a.Double("threshold", ImageDiff.DefaultThreshold);
        var tolerance = (int)a.Double("tolerance", ImageDiff.DefaultTolerance);
        Directory.CreateDirectory(output);
        GoldenResult Check(string file)
        {
            var rel = Path.GetRelativePath(actual, file);
            var size = Path.GetDirectoryName(rel) ?? "";
            var scene = Path.GetFileNameWithoutExtension(rel);
            var base_ = Path.Combine(baseline, rel);
            if (update)
            {
                var changed = !File.Exists(base_) || !ImageDiff.Compare(Png.Load(base_), Png.Load(file), tolerance).Passes(0);
                if (changed)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(base_)!);
                    // Re-encoded by our codec: the same pixels, one deterministic encoding.
                    Png.Save(Png.Load(file), base_);
                }
                return new GoldenResult(scene, size, changed ? "updated" : "same", 0, 0, [], null, file, base_);
            }
            if (!File.Exists(base_)) return new GoldenResult(scene, size, "new", 100, 0, [], null, file, null);
            var r = ImageDiff.Compare(Png.Load(base_), Png.Load(file), tolerance);
            string? diff = null;
            if (r.ChangedPixels > 0)
            {
                diff = Path.Combine(output, "diff", size, scene + ".png");
                Png.Save(r.Diff, diff);
            }
            return new GoldenResult(scene, size, r.Passes(threshold) ? "same" : "changed", Math.Round(r.ChangedFraction * 100, 4),
                r.ChangedPixels, r.Regions, diff, file, base_);
        }
        // Each capture is independent; the results keep the file order.
        var results = Directory.EnumerateFiles(actual, "*.png", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .AsParallel().AsOrdered().WithDegreeOfParallelism(Workers).Select(Check).ToList();
        // A baseline with no capture is a scene that was removed, renamed or skipped (#255). Only the
        // sizes this run captured are looked at: not the other tier's, and not scenarios/.
        if (!update && !a.Has("filtered"))
            foreach (var size in results.Select(r => r.Size).Distinct().ToList())
            {
                var dir = Path.Combine(baseline, size);
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "*.png").Order(StringComparer.Ordinal))
                    if (!File.Exists(Path.Combine(actual, size, Path.GetFileName(file))))
                        results.Add(new GoldenResult(Path.GetFileNameWithoutExtension(file), size, "missing", 0, 0, [], null, "", file));
            }
        File.WriteAllText(Path.Combine(output, "golden.json"), JsonSerializer.Serialize(results, Json));
        var bad = results.Where(Fails).ToList();
        long bytes = Directory.Exists(baseline) ? Directory.EnumerateFiles(baseline, "*.png", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0;
        Console.WriteLine($"golden: {results.Count(r => r.Status != "missing")} capture(s); {results.Count(r => r.Status == "same")} same, "
            + $"{results.Count(r => r.Status == "changed")} changed, {results.Count(r => r.Status == "new")} without a baseline, "
            + $"{results.Count(r => r.Status == "updated")} updated, {results.Count(r => r.Status == "missing")} baseline(s) not captured; "
            + $"baselines {Directory.EnumerateFiles(baseline, "*.png", SearchOption.AllDirectories).Count()} file(s), {bytes / 1024.0 / 1024.0:0.0} MB");
        foreach (var r in bad) Console.WriteLine($"  {r.Status}: {r.Size}/{r.Scene} {Detail(r)} {r.Diff}");
        return bad.Count == 0 ? 0 : 1;
    }

    private static bool Fails(GoldenResult r) => r.Status is "changed" or "new" or "missing";

    private static string Detail(GoldenResult r) =>
        r.Status == "missing" ? "(a baseline with no capture; delete it if its scene is gone)" : $"{r.ChangedPercent}%";

    // ── Layer 4: review pack and the merged report ──────────────────────
    private static int Package(Args a)
    {
        var art = a.Require("artifacts");
        var changedOnly = a.Has("changed-only");
        var review = Path.Combine(art, "review");
        if (Directory.Exists(review)) Directory.Delete(review, true);
        Directory.CreateDirectory(review);

        var golden = ReadGolden(Path.Combine(art, "golden", "golden.json"));
        var frames = Directory.Exists(Path.Combine(art, "audit"))
            ? Directory.EnumerateFiles(Path.Combine(art, "audit"), "frames-*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .SelectMany(f => JsonNode.Parse(File.ReadAllText(f))!.AsArray().Select(n => n!.AsObject())).ToList()
            : [];
        var viaUi = Directory.Exists(Path.Combine(art, "audit"))
            ? Directory.EnumerateFiles(Path.Combine(art, "audit"), "via-ui-*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
                .Select(f => JsonNode.Parse(File.ReadAllText(f))!.AsObject()).ToList()
            : [];
        var scenarios = File.Exists(Path.Combine(art, "ui-scenarios", "results.json"))
            ? JsonNode.Parse(File.ReadAllText(Path.Combine(art, "ui-scenarios", "results.json")))
            : null;

        // Review frames: every captured frame, with its golden result when it has one.
        var sheet = new List<(string Label, string Image)>();
        var packaged = 0;
        var index = 0;
        var sidecars = new JsonArray();
        var liveKinds = new HashSet<string>();
        foreach (var f in frames)
        {
            var name = (string)f["Name"]!;
            var layer = (string)f["Layer"]!;
            var size = $"{(int)f["Width"]!}x{(int)f["Height"]!}";
            var findings = f["Findings"]!.AsArray();
            var g = golden.FirstOrDefault(x => x.Scene == name && Path.GetFileName(Path.GetDirectoryName(x.Actual) ?? "") is var d
                && f["Image"]!.ToString().Replace('\\', '/').Contains($"/{d}/", StringComparison.Ordinal));
            var changed = g is { Status: "changed" or "new" };
            if (changedOnly && !changed && findings.Count == 0) continue;
            // Live (via-UI) frames: every one is audited, but a reviewer sees only those with
            // findings and the first of each prompt kind per input (hundreds of near-identical frames otherwise).
            if (!layer.StartsWith("gallery", StringComparison.Ordinal) && findings.Count == 0
                && !liveKinds.Add((string?)f["PromptKind"] + "|" + layer.Split('-').ElementAtOrDefault(2))) continue;
            index++;
            var image = (string)f["Image"]!;
            var file = $"{index:000}-{layer}-{Sanitise(name)}";
            if (File.Exists(image))
            {
                File.Copy(image, Path.Combine(review, file + ".png"), true);
                sheet.Add(($"{index:000} {name}", image));
            }
            var side = new JsonObject
            {
                ["frame"] = name,
                ["layer"] = layer,
                ["image"] = file + ".png",
                ["size"] = size,
                ["purpose"] = f["Purpose"]?.DeepClone(),
                ["promptKind"] = f["PromptKind"]?.DeepClone(),
                ["playerIsAsked"] = f["PromptText"]?.DeepClone(),
                ["expectedHeadline"] = f["Headline"]?.DeepClone(),
                ["expectedHint"] = f["Hint"]?.DeepClone(),
                ["expectedPrimaryButton"] = f["PrimaryLabel"]?.DeepClone(),
                ["otherButtons"] = f["Buttons"]?.DeepClone(),
                ["highlightedCards"] = f["Highlights"]?.DeepClone(),
                ["colourMeaning"] = "gold = can act on it now; cyan = a target / selectable; ember = attacking or on the stack; green = assigned blocker; dimmed = not actionable",
                ["auditFindings"] = findings.DeepClone(),
                ["golden"] = g == null ? null : new JsonObject
                {
                    ["status"] = g.Status,
                    ["changedPercent"] = g.ChangedPercent,
                    ["diff"] = g.Diff,
                    ["baseline"] = g.Baseline,
                },
            };
            File.WriteAllText(Path.Combine(review, file + ".json"), side.ToJsonString(Json));
            sidecars.Add(side);
            packaged++;
        }
        Parallel.ForEach(sheet.Chunk(12).Select((frames_, i) => (Frames: frames_, Number: i + 1)),
            new ParallelOptions { MaxDegreeOfParallelism = Workers }, page =>
            {
                var items = new List<(string, RgbaImage)>();
                foreach (var (label, image) in page.Frames)
                {
                    try { items.Add((label, Png.Load(image))); }
                    catch (Exception e) when (e is InvalidDataException or NotSupportedException) { /* not a PNG we read: skip its thumbnail */ }
                }
                if (items.Count > 0) Png.Save(ContactSheet.Build(items), Path.Combine(review, $"contact-sheet-{page.Number}.png"));
            });
        File.WriteAllText(Path.Combine(review, "rubric.md"), Rubric);

        // The merged report.
        var auditHard = frames.Sum(f => f["Findings"]!.AsArray().Count(x => (string?)x!["Severity"]?.ToString() is "0" or "Hard"));
        var exercised = new SortedDictionary<string, int>();
        foreach (var r in viaUi)
            foreach (var (k, v) in r["Exercised"]!.AsObject())
                exercised[k] = exercised.GetValueOrDefault(k) + (int)v!;
        var notExercised = AllPromptKinds.Where(k => !exercised.ContainsKey(k)).ToList();
        var viaUiFailures = viaUi.Sum(r => r["Failures"]!.AsArray().Count);
        var goldenBad = golden.Count(Fails);
        var scenarioFailed = scenarios?["failed"]?.GetValue<int>() ?? 0;
        var report = new JsonObject
        {
            ["layers"] = new JsonObject
            {
                ["audit"] = new JsonObject { ["frames"] = frames.Count, ["hardFindings"] = auditHard },
                ["golden"] = new JsonObject
                {
                    ["captures"] = golden.Count(g => g.Status != "missing"), ["changed"] = golden.Count(g => g.Status == "changed"),
                    ["new"] = golden.Count(g => g.Status == "new"), ["missing"] = golden.Count(g => g.Status == "missing"),
                },
                ["viaUi"] = new JsonObject
                {
                    ["runs"] = viaUi.Count, ["failures"] = viaUiFailures,
                    ["exercised"] = JsonSerializer.SerializeToNode(exercised), ["notExercised"] = JsonSerializer.SerializeToNode(notExercised),
                },
                ["scenarios"] = scenarios?.DeepClone(),
                ["review"] = new JsonObject { ["frames"] = packaged, ["changedOnly"] = changedOnly },
            },
            ["timings"] = a.Get("timings") is { } t && File.Exists(t) ? JsonNode.Parse(File.ReadAllText(t)) : null,
            ["failures"] = new JsonArray(
                frames.SelectMany(f => f["Findings"]!.AsArray().Select(x => (JsonNode)new JsonObject
                {
                    ["layer"] = "audit", ["frame"] = f["Name"]!.DeepClone(), ["rule"] = x!["Rule"]!.DeepClone(),
                    ["node"] = x["NodePath"]!.DeepClone(), ["detail"] = x["Detail"]!.DeepClone(),
                }))
                .Concat(viaUi.SelectMany(r => r["Failures"]!.AsArray().Select(x => (JsonNode)new JsonObject
                {
                    ["layer"] = "via-ui", ["input"] = r["Input"]!.DeepClone(), ["frame"] = x!["Frame"]!.DeepClone(),
                    ["promptKind"] = x["PromptKind"]!.DeepClone(), ["target"] = x["Target"]!.DeepClone(),
                    ["node"] = x["NodePath"]!.DeepClone(), ["detail"] = x["Reason"]!.DeepClone(), ["screenshot"] = x["Screenshot"]?.DeepClone(),
                })))
                .Concat(golden.Where(Fails).Select(g => (JsonNode)new JsonObject
                {
                    ["layer"] = "golden", ["frame"] = $"{g.Size}/{g.Scene}", ["detail"] = $"{g.Status} {Detail(g)}", ["diff"] = g.Diff,
                }))
                .ToArray()),
        };
        File.WriteAllText(Path.Combine(art, "report.json"), report.ToJsonString(Json));
        File.WriteAllText(Path.Combine(art, "report.html"), Html(report, sidecars));
        var failed = auditHard + viaUiFailures + goldenBad + scenarioFailed;
        Console.WriteLine($"audit: {frames.Count} frame(s), {auditHard} hard finding(s)");
        Console.WriteLine($"golden: {golden.Count(g => g.Status != "missing")} capture(s), {golden.Count(g => g.Status == "changed")} changed, "
            + $"{golden.Count(g => g.Status == "new")} without a baseline, {golden.Count(g => g.Status == "missing")} baseline(s) not captured");
        if (viaUi.Count > 0)
            Console.WriteLine($"via-ui: {viaUi.Count} run(s), {viaUiFailures} failure(s); not exercised: {(notExercised.Count == 0 ? "none" : string.Join(", ", notExercised))}");
        if (scenarios != null) Console.WriteLine($"scenarios: {scenarios["passed"]} passed, {scenarioFailed} failed");
        Console.WriteLine($"review: {packaged} frame(s) in {review}");
        return failed == 0 ? 0 : 1;
    }

    // ── Layer 5: UI scenario results (from the dotnet test trx) ─────────
    private static int Scenarios(Args a)
    {
        var trx = a.Require("trx");
        var output = a.Require("out");
        Directory.CreateDirectory(output);
        if (!File.Exists(trx))
        {
            Console.WriteLine("scenarios: no results (the test run did not produce a trx)");
            File.WriteAllText(Path.Combine(output, "results.json"), new JsonObject { ["passed"] = 0, ["failed"] = 1, ["error"] = "no trx" }.ToJsonString(Json));
            return 1;
        }
        var doc = System.Xml.Linq.XDocument.Load(trx);
        System.Xml.Linq.XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
        var tests = doc.Descendants(ns + "UnitTestResult").Select(r => new JsonObject
        {
            ["name"] = (string?)r.Attribute("testName"),
            ["outcome"] = (string?)r.Attribute("outcome"),
            ["seconds"] = TimeSpan.TryParse((string?)r.Attribute("duration"), System.Globalization.CultureInfo.InvariantCulture, out var d) ? Math.Round(d.TotalSeconds, 1) : 0,
            ["message"] = r.Descendants(ns + "Message").FirstOrDefault()?.Value is { } m ? m.Split('\n')[0] : null,
        }).OrderBy(t => (string?)t["name"], StringComparer.Ordinal).ToList();
        int Count(string outcome) => tests.Count(t => (string?)t["outcome"] == outcome);
        var result = new JsonObject
        {
            ["passed"] = Count("Passed"),
            ["failed"] = Count("Failed"),
            ["skipped"] = Count("NotExecuted"),
            ["seconds"] = Math.Round(tests.Sum(t => (double)t["seconds"]!), 1),
            ["tests"] = new JsonArray(tests.Select(t => (JsonNode)t).ToArray()),
        };
        File.WriteAllText(Path.Combine(output, "results.json"), result.ToJsonString(Json));
        foreach (var t in tests)
            Console.WriteLine($"  {(string?)t["outcome"],-8} {(double)t["seconds"]!,6:0.0} s  {(string?)t["name"]}{((string?)t["message"] is { } msg ? $": {msg}" : "")}");
        Console.WriteLine($"scenarios: {result["passed"]} passed, {result["failed"]} failed, {result["skipped"]} skipped, {result["seconds"]} s");
        return Count("Failed") == 0 ? 0 : 1;
    }

    /// <summary>Every prompt family the driver can answer (for "never came up").</summary>
    public static readonly string[] AllPromptKinds =
    [
        "Mulligan", "BottomCards", "Priority", "Targets", "ChooseX", "Mode", "Choice(modes)", "PayMana", "PayMana(cancel)",
        "Targets(cancel)", "OrderTriggers", "Attackers", "Blockers", "Scry", "Surveil", "LibraryPick", "Reveal", "YesNo",
        "Choice", "DamageDivision",
    ];

    private static List<GoldenResult> ReadGolden(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<List<GoldenResult>>(File.ReadAllText(path)) ?? [] : [];

    private static string Sanitise(string s) => new(s.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray());

    private static string Html(JsonObject report, JsonArray frames)
    {
        static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "");
        var b = new StringBuilder();
        b.Append("<!doctype html><meta charset=utf-8><title>Visual check</title><style>")
         .Append("body{font:14px system-ui;background:#0b1220;color:#e8eef5;margin:24px}h1,h2{font-weight:600}table{border-collapse:collapse;width:100%}")
         .Append("td,th{border-bottom:1px solid #243248;padding:6px;text-align:left;vertical-align:top}.bad{color:#ffb999}.ok{color:#8fdba6}")
         .Append(".grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(300px,1fr));gap:12px}.grid img{width:100%;border:1px solid #243248}")
         .Append("code{color:#c9f4ff}</style><h1>Visual check</h1><pre>")
         .Append(E(report["layers"]!.ToJsonString(Json))).Append("</pre>");
        var failures = report["failures"]!.AsArray();
        b.Append($"<h2 class={(failures.Count == 0 ? "ok" : "bad")}>{failures.Count} failure(s)</h2><table><tr><th>Layer</th><th>Frame</th><th>What</th><th>Node</th></tr>");
        foreach (var f in failures)
            b.Append($"<tr><td>{E(f!["layer"]?.ToString())}</td><td>{E(f["frame"]?.ToString())}</td><td>{E(f["rule"]?.ToString())} {E(f["detail"]?.ToString())}</td><td><code>{E(f["node"]?.ToString())}</code></td></tr>");
        b.Append("</table><h2>Frames</h2><div class=grid>");
        foreach (var f in frames)
            b.Append($"<figure><img loading=lazy src=\"review/{E(f!["image"]!.ToString())}\"><figcaption>{E(f["frame"]!.ToString())}<br>{E(f["playerIsAsked"]?.ToString())}"
                + $"{(f["auditFindings"]!.AsArray().Count > 0 ? $" <span class=bad>{f["auditFindings"]!.AsArray().Count} finding(s)</span>" : "")}"
                + $"{(f["golden"] is JsonObject g && (string?)g["status"] is "changed" or "new" ? $" <span class=bad>golden {g["status"]} {g["changedPercent"]}%</span>" : "")}</figcaption></figure>");
        b.Append("</div>");
        return b.ToString();
    }

    private const string Rubric = """
        # Visual review rubric

        You are reviewing screenshots of the Majik desktop client (a Magic: The Gathering table). Each
        `NNN-*.png` has a `NNN-*.json` sidecar saying what the frame is meant to show: its purpose, the
        prompt kind, what the player is asked, the expected headline and buttons, which cards should
        glow in which colour, the layout-audit findings for that frame, and whether its golden image
        changed (with the diff image). The `contact-sheet-N.png` files show twelve frames each.

        The look to match is the Nightglass mockups in `../docs/superpowers/specs/nightglass-mockups/`
        (umbrella repo): a dark blue table with a brass line, gold for "act on this now", cyan for
        targets, ember for attacking / on the stack, green for assigned blockers, dimmed for not
        actionable.

        ## For each image, check

        1. **Clear what to do and how.** Is it obvious what the player is being asked and which control
           answers it? Does the headline match the sidecar's `expectedHeadline` and `playerIsAsked`?
        2. **The important thing dominates.** Is the question / primary action the most prominent element?
           Is anything competing with it?
        3. **Matches the Nightglass mockups.** Colours, spacing, type, panel style, the table and brass inlay.
        4. **Text readable.** No text too small, too faint, or over a busy background.
        5. **Nothing overlapping or cut off.** Cards, labels, buttons, badges, the log, the stack.
        6. **Colour meaning correct.** Compare the glows with `highlightedCards` and `colourMeaning`.
        7. **First-time player.** Anything a new player would misread or not notice (a disabled button that
           looks enabled, a pile that looks like one card, a hidden count, ambiguous wording)?
        8. **Golden change.** If `golden.status` is `changed`, look at the diff image: is the change intended?

        ## Output

        A JSON list, one entry per issue (an empty list if a frame is fine):

        ```json
        [
          {
            "scene": "033-gallery-33d-modal-list-mode-unavailable",
            "severity": "blocker | major | minor",
            "region": "where on the screen (e.g. 'action cluster, bottom right' or x,y,w,h)",
            "issue": "what is wrong, in one or two sentences",
            "suggestedFix": "what to change"
          }
        ]
        ```

        Severity: **blocker** = the player cannot tell what to do or cannot do it; **major** = likely to
        be misread or clearly off the design; **minor** = polish.
        """;

    private sealed class Args
    {
        private readonly Dictionary<string, string> _v = new(StringComparer.OrdinalIgnoreCase);

        public string Command { get; private set; } = "";

        public static Args Parse(string[] args)
        {
            var a = new Args();
            for (var i = 0; i < args.Length; i++)
            {
                if (i == 0 && !args[i].StartsWith("--", StringComparison.Ordinal)) { a.Command = args[i]; continue; }
                if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
                var key = args[i][2..];
                var value = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : "";
                a._v[key] = value;
            }
            return a;
        }

        public bool Has(string k) => _v.ContainsKey(k);
        public string? Get(string k) => _v.TryGetValue(k, out var v) ? v : null;
        public string Require(string k) => Get(k) is { Length: > 0 } v ? v : throw new ArgumentException($"--{k} is required");
        public double Double(string k, double fallback) =>
            double.TryParse(Get(k), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : fallback;
    }
}
