using System.Text.Json;
using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Table;
using Majik.Client.Ui.Audit;
using Majik.Client.Ui.Board;
using MatchScreen = Majik.Client.Game.Scenes.Match;

namespace Majik.Client.Game.Debug;

/// <summary>A card glowing on a captured frame (for the review sidecar).</summary>
public sealed record GlowRecord(string Card, string Zone, string Glow, string Colour, bool Dim);

/// <summary>One captured frame: what it is meant to show, and what the layout audit found.</summary>
public sealed record FrameRecord(
    string Name,
    string Image,
    string Layer,
    int Width,
    int Height,
    string Purpose,
    string? PromptKind,
    string? PromptText,
    string? Headline,
    string? Hint,
    string? PrimaryLabel,
    IReadOnlyList<string> Buttons,
    IReadOnlyList<GlowRecord> Highlights,
    IReadOnlyList<AuditFinding> Findings);

/// <summary>
/// Debug only (<c>--audit=dir [--audit-layer=gallery]</c>): every time a screenshot is saved, runs
/// the <see cref="LayoutAudit"/> on that frame and records it, with what the screen is meant to
/// show, into <c>dir/frames-LAYER.json</c> (rewritten after each frame, so a crash keeps the rest).
/// </summary>
public partial class VisualRecorder : Node
{
    private readonly string _dir;
    private readonly string _layer;
    private readonly List<FrameRecord> _frames = new();

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public VisualRecorder(string dir, string layer)
    {
        _dir = dir;
        _layer = layer;
        System.IO.Directory.CreateDirectory(dir);
    }

    /// <summary>Every frame so far (the scenario host reads the last one).</summary>
    public IReadOnlyList<FrameRecord> Frames => _frames;

    public static Func<string, string>? Purpose { get; set; }

    public override void _EnterTree() => Screenshots.Captured += OnCaptured;

    public override void _ExitTree() => Screenshots.Captured -= OnCaptured;

    private void OnCaptured(string name, string path)
    {
        var record = Describe(GetTree(), name, path, _layer);
        _frames.Add(record);
        foreach (var f in record.Findings)
            GD.Print($"[audit] {name}: {f.Rule} {f.NodePath}: {f.Detail}");
        GD.Print($"[audit] {name}: {record.Findings.Count} finding(s)");
        System.IO.File.WriteAllText(System.IO.Path.Combine(_dir, $"frames-{_layer}.json"), JsonSerializer.Serialize(_frames, Json));
    }

    public static FrameRecord Describe(SceneTree tree, string name, string image, string layer)
    {
        var findings = LayoutAudit.Run(tree, name);
        var size = tree.Root.GetVisibleRect().Size;
        var match = tree.CurrentScene as MatchScreen;
        var vm = match?.Vm;
        var prompt = vm?.CurrentPrompt;
        var glows = match?.Board == null ? [] : match.Board.LiveNodes
            .Where(n => n.GlowKind != CardGlow.None || n.IsDim)
            .Select(n => new GlowRecord(n.Face.Name, n.Zone.ToString(), n.GlowKind.ToString(), n.GlowColourName, n.IsDim))
            .ToList();
        var buttons = match == null ? [] : match.ModalLayer.FindChildren("*", nameof(Button), true, false).OfType<Button>()
            .Where(b => b.IsVisibleInTree() && b.Text.Length > 0).Select(b => b.Disabled ? $"{b.Text} (disabled)" : b.Text)
            .Concat(match.Cluster.Secondary.Where(b => b.IsVisibleInTree()).Select(b => b.Text))
            .ToList();
        var purpose = Purpose?.Invoke(name) ?? (prompt != null ? $"The player is asked: {prompt.Text}" : $"Screen {tree.CurrentScene?.Name}");
        return new FrameRecord(name, image, layer, (int)size.X, (int)size.Y, purpose,
            prompt?.GetType().Name.Replace("Prompt", ""), prompt?.Text,
            match?.Cluster.Heading, match?.Cluster.Hint, match?.Cluster.Primary.Text,
            buttons, glows, findings);
    }
}
