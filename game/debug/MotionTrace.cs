using Godot;

namespace Majik.Client.Game.Debug;

/// <summary>
/// Debug: where a visible transition starts (a cast, a tap, a modal opening...). Costs nothing
/// unless a <see cref="MotionRecorder"/> listens (<c>--motion=dir</c>). Kinds: cast, resolve,
/// stack-leave, tap, attack, shuffle, damage, death, exile, arrow, modal-open, modal-close, draw, hover, turn, attention,
/// game-over.
/// </summary>
public static class MotionTrace
{
    public static Action<string, Control?, string>? Sink { get; set; }

    /// <param name="subject">The node that moves (its rect is sampled every frame), if any.</param>
    public static void Mark(string kind, Control? subject, string detail = "") => Sink?.Invoke(kind, subject, detail);
}
