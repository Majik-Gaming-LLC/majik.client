using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;

namespace Majik.Client.Game.Ui;

/// <summary>Screen transitions (#22): short tweens (150-250 ms) that never hold input; under reduce
/// motion every one is instant (the end state, no tween).</summary>
public static class Motion
{
    public static bool Reduced => SessionHost.Instance?.Settings.ReduceMotion ?? false;

    /// <summary>Scale-and-fade in: <paramref name="panel"/> grows from <see cref="Tokens.ModalStartScale"/>
    /// about its centre while it and <paramref name="also"/> fade in.</summary>
    public static void PopIn(Control panel, params Control[] also)
    {
        if (Reduced) return;
        panel.Modulate = panel.Modulate with { A = 0 };
        foreach (var c in also) c.Modulate = c.Modulate with { A = 0 };
        var t = panel.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        // The pivot follows the size: the panel is laid out by its container after this frame.
        t.TweenMethod(Callable.From<float>(k =>
        {
            panel.PivotOffset = panel.Size / 2;
            panel.Scale = new Vector2(k, k);
        }), Tokens.ModalStartScale, 1f, Tokens.ModalInSeconds);
        t.TweenProperty(panel, "modulate:a", 1f, Tokens.ModalInSeconds);
        foreach (var c in also) t.TweenProperty(c, "modulate:a", 1f, Tokens.ModalInSeconds);
    }

    /// <summary>Fade <paramref name="c"/> in from transparent.</summary>
    public static void FadeIn(Control c, double seconds)
    {
        if (Reduced) return;
        c.Modulate = c.Modulate with { A = 0 };
        c.CreateTween().TweenProperty(c, "modulate:a", 1f, seconds);
    }
}
