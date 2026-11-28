using Godot;

namespace Majik.Client.Game.Debug;

/// <summary>Saves viewport captures as PNGs (debug runs only). A capture waits a few frames so
/// tweens settle, then reads the root viewport's texture.</summary>
public partial class Screenshots : Node
{
    private readonly string _dir;
    private readonly HashSet<string> _taken = new();
    private string? _pending;
    private int _frames;
    private double _wait;

    public Screenshots(string dir)
    {
        _dir = dir;
        System.IO.Directory.CreateDirectory(dir);
    }

    /// <summary>A capture is in progress.</summary>
    public bool Busy => _pending != null;

    /// <summary>Settle time before a capture (seconds).</summary>
    public double Settle { get; set; } = 0.45;

    public bool Has(string name) => _taken.Contains(name);

    /// <summary>Start a capture named <paramref name="name"/> unless one with that name was taken.
    /// Returns true while the capture is pending (callers wait).</summary>
    public bool Take(string name)
    {
        if (_pending != null) return true;
        if (!_taken.Add(name)) return false;
        _pending = name;
        _frames = 0;
        _wait = 0;
        return true;
    }

    public override void _Process(double delta)
    {
        if (_pending == null) return;
        _wait += delta;
        if (++_frames < 4 || _wait < Settle) return;
        var image = GetViewport().GetTexture().GetImage();
        var path = System.IO.Path.Combine(_dir, _pending + ".png");
        var err = image.SavePng(path);
        GD.Print($"[shot] {_pending} {image.GetWidth()}x{image.GetHeight()} -> {path} ({err})");
        _pending = null;
    }
}
