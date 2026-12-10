using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Table;
using Majik.Client.Presentation.Match;

namespace Majik.Client.Game.Ui;

/// <summary>Screen transitions (#22): short tweens (150-250 ms) that never hold input; under reduce
/// motion every one is instant (the end state, no tween).</summary>
public static class Motion
{
    public static bool Reduced => SessionHost.Instance?.Settings.ReduceMotion ?? false;

    /// <summary>Only the afterimage moves. The board can replace or retarget its card immediately.</summary>
    public static void CardAfterimage(Control layer, Control target, CardMotionKind kind, bool towardsTop)
    {
        var (mark, ink, offset, endScale) = kind switch
        {
            CardMotionKind.Attack => ("attack", Tokens.Ember,
                (towardsTop ? Vector2.Up : Vector2.Down) * Tokens.AttackReach, Vector2.One),
            CardMotionKind.ToGraveyard => ("death", Tokens.GraveyardCueInk, Vector2.Down * Tokens.GraveyardDrop, Tokens.GraveyardCueScale),
            CardMotionKind.Exile => ("exile", Tokens.ExileCueInk, Vector2.Zero, Tokens.ExileCueScale),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        var transform = layer.GetGlobalTransform().AffineInverse() * target.GetGlobalTransform();
        var size = target.Size * transform.Scale.Abs();
        var echo = new Panel
        {
            Size = size, PivotOffset = size / 2, Rotation = transform.Rotation, ClipContents = true,
            Position = transform * (target.Size / 2) - size / 2, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        echo.AddThemeStyleboxOverride("panel", NightglassTheme.Box(ink with { A = 0.20f }, ink, Tokens.RingWidth,
            Mathf.RoundToInt(size.X * Tokens.CardCornerFraction)));
        if (target is CardNode card) card.PaintAfterimage(echo);
        layer.AddChild(echo);
        Debug.MotionTrace.Mark(mark, echo);
        var tween = echo.CreateTween().SetParallel().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(echo, "position", echo.Position + offset, Tokens.CardCueSeconds);
        tween.TweenProperty(echo, "scale", endScale, Tokens.CardCueSeconds);
        tween.TweenProperty(echo, "modulate:a", 0f, Tokens.CardCueSeconds).SetEase(Tween.EaseType.In);
        tween.Chain().TweenCallback(Callable.From(echo.QueueFree));
    }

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
