using System.Text.Json;
using Godot;

namespace Majik.Client.Game.Debug;

/// <summary>
/// Debug only (<c>--motion=dir</c>, run with Godot's <c>--fixed-fps 60</c> so every frame advances
/// the same time whatever the capture costs): when a transition starts (<see cref="MotionTrace"/>),
/// saves every frame of the next <see cref="BurstFrames"/> to <c>dir/frames/</c> and, per frame, the
/// moving card's on-screen rect. The first <see cref="PerKind"/> of each kind are kept, listed in
/// <c>dir/motion.json</c> (rewritten after each burst). <c>tools/VisualCheck strips</c> turns them
/// into labelled filmstrips with measured durations.
/// </summary>
public partial class MotionRecorder : Node
{
    public const int BurstFrames = 30;
    public const int PerKind = 2;

    public sealed record Sample(int Frame, double Ms, float[]? Subject, string File);

    public sealed record Burst(string Kind, string Detail, int StartFrame, List<Sample> Samples)
    {
        [System.Text.Json.Serialization.JsonIgnore] public Control? Subject { get; init; }
        [System.Text.Json.Serialization.JsonIgnore] public int Length { get; init; } = BurstFrames;
        [System.Text.Json.Serialization.JsonIgnore] public double Clock { get; set; }
    }

    private readonly string _dir;
    private readonly List<Burst> _done = new();
    private readonly List<Burst> _active = new();
    private readonly Dictionary<string, int> _counts = new();
    private int _frame;
    private double _delta;

    public MotionRecorder(string dir)
    {
        _dir = dir;
        System.IO.Directory.CreateDirectory(System.IO.Path.Combine(dir, "frames"));
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = int.MaxValue; // after everything that moves this frame
    }

    public override void _EnterTree()
    {
        MotionTrace.Sink = OnMark;
        RenderingServer.FramePostDraw += OnFrameDrawn;
    }

    public override void _ExitTree()
    {
        MotionTrace.Sink = null;
        RenderingServer.FramePostDraw -= OnFrameDrawn;
        Write();
    }

    public override void _Process(double delta) => _delta = delta;

    private void OnMark(string kind, Control? subject, string detail)
    {
        if (_counts.GetValueOrDefault(kind) >= PerKind) return;
        if (_active.Any(b => b.Kind == kind)) return;
        _counts[kind] = _counts.GetValueOrDefault(kind) + 1;
        _active.Add(new Burst(kind, detail, _frame, new List<Sample>())
        {
            Subject = subject,
            Length = kind is "game-over" or "game-end" or "modal-open" ? BurstFrames + 10 : BurstFrames,
            Clock = -_delta,
        });
    }

    private void OnFrameDrawn()
    {
        _frame++;
        if (_active.Count == 0) return;
        var file = $"frames/{_frame:D6}.png";
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(_dir, file));
        foreach (var b in _active)
        {
            b.Clock += _delta;
            b.Samples.Add(new Sample(_frame, Math.Round(Math.Max(0, b.Clock) * 1000, 1), RectOf(b.Subject), file));
        }
        var finished = _active.Where(b => b.Samples.Count >= b.Length).ToList();
        if (finished.Count == 0) return;
        foreach (var b in finished) { _active.Remove(b); _done.Add(b); }
        Write();
    }

    // The subject's on-screen box in window pixels (rotation and the stretch transform included).
    private float[]? RectOf(Control? c)
    {
        if (c == null || !IsInstanceValid(c) || !c.IsInsideTree() || !c.IsVisibleInTree()) return null;
        var xf = GetViewport().GetFinalTransform() * c.GetGlobalTransformWithCanvas();
        var r = xf * new Rect2(Vector2.Zero, c.Size);
        return [r.Position.X, r.Position.Y, r.Size.X, r.Size.Y];
    }

    private void Write()
    {
        var path = System.IO.Path.Combine(_dir, "motion.json");
        var doc = new
        {
            Width = (int)DisplayServer.WindowGetSize().X,
            Height = (int)DisplayServer.WindowGetSize().Y,
            Note = "Bursts of consecutive frames after each transition starts (MotionTrace). Ms is game time since the mark (fixed frame rate).",
            Bursts = _done,
        };
        System.IO.File.WriteAllText(path, JsonSerializer.Serialize(doc, VisualRecorder.Json));
    }
}
