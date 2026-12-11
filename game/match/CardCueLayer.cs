using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Match;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>Match-owned, input-transparent decoration. Each slot owns one tween at most.</summary>
public partial class CardCueLayer : Control
{
    internal readonly record struct Pose(Vector2 Position, Vector2 Size, float Rotation);

    internal sealed record Gesture(OverlayRank Rank, OverlayProperty SeatProperty, string Mark,
        Func<PlayerPlate, Control> Anchor, Color Ink, Vector2 Offset, Vector2 EndScale);

    private static readonly Dictionary<CardMotionKind, Gesture> Gestures = new()
    {
        [CardMotionKind.Attack] = new(OverlayRank.Combat, OverlayProperty.AttackSeat, "attack",
            p => p.LifeRing, Tokens.Ember, Vector2.Up * Tokens.AttackReach, Vector2.One),
        [CardMotionKind.ToGraveyard] = new(OverlayRank.Departure, OverlayProperty.Graveyard, "death",
            p => p.GraveButton, Tokens.GraveyardCueInk, Vector2.Down * Tokens.GraveyardDrop, Tokens.GraveyardCueScale),
        [CardMotionKind.Exile] = new(OverlayRank.Departure, OverlayProperty.Exile, "exile",
            p => p.ExileButton, Tokens.ExileCueInk, Vector2.Zero, Tokens.ExileCueScale),
        [CardMotionKind.Shuffle] = new(OverlayRank.Texture, OverlayProperty.Shuffle, "shuffle",
            p => p.ShuffleAnchor, Tokens.ShuffleCueInk, Vector2.Zero, Vector2.One),
    };

    internal static Gesture? GestureFor(CardMotionKind kind) => Gestures.GetValueOrDefault(kind);

    private readonly CardOverlayBudget _budget = new();
    private readonly Slot[] _slots = new Slot[CardOverlayBudget.Slots];
    public int ActiveSlots => _slots.Count(slot => slot.Lease != null);
    /// <summary>The slot reserved for the ring on a prompt is in use.</summary>
    internal bool Attending => _slots[CardOverlayBudget.BoardSlots].Lease != null;
    internal int PaintedSlots => _slots.Count(slot => slot.Texture.Texture != null || slot.Texture.Material != null);

    public CardCueLayer()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        for (var i = 0; i < _slots.Length; i++)
        {
            var slot = _slots[i] = new Slot();
            AddChild(slot.Panel);
        }
    }

    internal Pose Capture(Control target)
    {
        var transform = GetGlobalTransform().AffineInverse() * target.GetGlobalTransform();
        var size = target.Size * transform.Scale.Abs();
        return new(transform * (target.Size / 2) - size / 2, size, transform.Rotation);
    }

    internal int Capacity(IEnumerable<OverlayTarget> keys, OverlayRank rank) => _budget.Capacity(keys, rank);

    internal Control? Start(CardMotionKind kind, Gesture gesture, OverlayTarget key, Pose pose, bool towardsTop,
        CardNode? source = null, string? face = null, Guid[]? attackers = null)
    {
        if (Rent(key, gesture.Rank, pose) is not { } slot) return null;

        slot.Kind = kind;
        slot.Attackers = attackers;
        if (kind == CardMotionKind.Shuffle)
        {
            slot.Panel.Position += new Vector2(pose.Size.X + Tokens.ShuffleEdgeSpread.X,
                (pose.Size.Y - Tokens.ShuffleEdgeSize.Y) / 2);
            slot.Panel.Size = Tokens.ShuffleEdgeSize;
            slot.Rear.Show();
            slot.Front.Show();
            var tween = slot.Tween = slot.Panel.CreateTween();
            tween.TweenMethod(Callable.From<float>(progress =>
            {
                var phase = progress < 1f / 3 ? progress * 3 : (1 - progress) * 1.5f;
                var separation = Tokens.ShuffleEdgeSpread * Mathf.Sin(phase * Mathf.Pi / 2);
                slot.Rear.Position = -separation;
                slot.Front.Position = separation;
                slot.Panel.Modulate = Colors.White with { A = 1 - progress * progress };
            }), 0f, 1f, Tokens.ShuffleCueSeconds);
            ReleaseOnCompletion(slot);
            return slot.Front;
        }

        var offset = gesture.SeatProperty == OverlayProperty.AttackSeat && !towardsTop ? -gesture.Offset : gesture.Offset;
        slot.Panel.ClipContents = true;
        slot.Style.BgColor = gesture.Ink with { A = 0.20f };
        slot.Style.BorderColor = gesture.Ink;
        slot.Style.SetBorderWidthAll(Tokens.RingWidth);
        slot.Style.SetCornerRadiusAll(Mathf.RoundToInt(pose.Size.X * Tokens.CardCornerFraction));
        slot.Panel.AddThemeStyleboxOverride("panel", slot.Style);
        if (source != null && face != null && source.PaintAfterimage(slot.Texture, pose.Size))
            slot.Face = face;
        var motion = slot.Tween = slot.Panel.CreateTween().SetParallel()
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        motion.TweenProperty(slot.Panel, "position", pose.Position + offset, Tokens.CardCueSeconds);
        motion.TweenProperty(slot.Panel, "scale", gesture.EndScale, Tokens.CardCueSeconds);
        motion.TweenProperty(slot.Panel, "modulate:a", 0f, Tokens.CardCueSeconds).SetEase(Tween.EaseType.In);
        motion.Chain();
        ReleaseOnCompletion(slot);
        return slot.Panel;
    }

    /// <summary>One ring around <paramref name="target"/> (the turn indicator, or the prompt) that
    /// closes in and fades. It follows the control, which may still be taking its place.</summary>
    internal Control? Accent(OverlayTarget key, OverlayRank rank, Control target, Color ink, double seconds)
    {
        if (Rent(key, rank, Capture(target) with { Rotation = 0 }) is not { } slot) return null;
        slot.Style.DrawCenter = false;
        slot.Style.BorderColor = ink;
        slot.Style.SetBorderWidthAll(Tokens.RingWidth);
        slot.Style.SetCornerRadiusAll(Tokens.AccentRadius);
        slot.Panel.AddThemeStyleboxOverride("panel", slot.Style);
        slot.Panel.ZIndex = 1; // a modal's ring shows over its scrim
        void Step(float progress)
        {
            if (!IsInstanceValid(target)) return;
            var pose = Capture(target);
            var grow = Vector2.One * (Tokens.AccentGap + Tokens.AccentTravel * (1 - progress));
            slot.Panel.Position = pose.Position - grow;
            slot.Panel.Size = pose.Size + grow * 2;
            slot.Panel.Modulate = Colors.White with { A = 1 - progress * progress };
        }
        Step(0);
        var tween = slot.Tween = slot.Panel.CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenMethod(Callable.From<float>(Step), 0f, 1f, seconds);
        ReleaseOnCompletion(slot);
        return slot.Panel;
    }

    internal Control? Damage(OverlayTarget key, Pose pose, string? text, bool player)
    {
        if (Rent(key, OverlayRank.Action, pose with { Rotation = 0 }) is not { } slot) return null;
        slot.Style.BgColor = Tokens.HitFlash;
        slot.Style.SetBorderWidthAll(0);
        slot.Style.SetCornerRadiusAll((int)(pose.Size.X * (player ? 0.5f : Tokens.CardCornerFraction)));
        slot.Flash.AddThemeStyleboxOverride("panel", slot.Style);
        slot.Flash.Size = pose.Size;
        slot.Flash.Show();
        var tween = slot.Tween = slot.Panel.CreateTween().SetParallel()
            .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(slot.Flash, "modulate:a", 0f, Tokens.HitFlashSeconds);
        var number = slot.Number;
        if (text != null)
        {
            number.Text = text;
            number.ResetSize();
            number.Position = (pose.Size - number.GetCombinedMinimumSize()) / 2;
            number.Show();
            tween.TweenProperty(number, "position:y", number.Position.Y - Tokens.HitRise, Tokens.HitRiseSeconds);
            tween.Chain().TweenProperty(number, "modulate:a", 0f, Tokens.HitFadeSeconds);
        }
        tween.Chain();
        ReleaseOnCompletion(slot);
        if (CardNode.FreezeCues)
        {
            tween.CustomStep(Tokens.HitRiseSeconds * 0.6);
            tween.Pause();
        }
        return text != null ? number : slot.Flash;
    }

    private Slot? Rent(OverlayTarget key, OverlayRank rank, Pose pose)
    {
        if (_budget.Rent(key, rank) is not { } lease) return null;
        var slot = _slots[lease.Slot];
        slot.Reset();
        slot.Key = key;
        slot.Lease = lease;
        slot.Panel.Size = pose.Size;
        slot.Panel.PivotOffset = pose.Size / 2;
        slot.Panel.Position = pose.Position;
        slot.Panel.Rotation = pose.Rotation;
        slot.Panel.Show();
        return slot;
    }

    private void ReleaseOnCompletion(Slot slot)
    {
        var lease = slot.Lease!.Value;
        slot.Tween!.TweenCallback(Callable.From(() => Release(lease)));
    }

    private void Release(OverlayLease lease)
    {
        if (_budget.Release(lease)) _slots[lease.Slot].Reset();
    }

    internal void Interrupt(Func<OverlayTarget, CardMotionKind?, string?, Guid[]?, bool> obsolete)
    {
        foreach (var slot in _slots)
            if (slot.Lease is { } lease && obsolete(slot.Key, slot.Kind, slot.Face, slot.Attackers)) Release(lease);
    }

    internal void Clear()
    {
        foreach (var slot in _slots)
            if (slot.Lease is { } lease) Release(lease);
    }

    private sealed class Slot
    {
        private static readonly StyleBoxFlat Empty = new() { DrawCenter = false };
        private static readonly StyleBoxFlat Back = NightglassTheme.Box(
            Tokens.ShuffleCueInk with { A = 0.12f }, Tokens.ShuffleCueInk, 1, 1);

        public Panel Panel { get; } = new();
        public Panel Flash { get; } = new();
        public Panel Rear { get; } = new();
        public Panel Front { get; } = new();
        public Label Number { get; } = Label("", V.DamageNumber, HorizontalAlignment.Center);
        public TextureRect Texture { get; } = new()
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            ShowBehindParent = true,
        };
        public StyleBoxFlat Style { get; } = new();
        public OverlayTarget Key { get; set; }
        public OverlayLease? Lease { get; set; }
        public Tween? Tween { get; set; }
        public string? Face { get; set; }
        public Guid[]? Attackers { get; set; }
        public CardMotionKind? Kind { get; set; }
        private readonly Control[] _nodes;

        public Slot()
        {
            Panel.MouseFilter = MouseFilterEnum.Ignore;
            _nodes = [Panel, Texture, Flash, Rear, Front, Number];
            foreach (var child in _nodes.Skip(1))
            {
                child.MouseFilter = MouseFilterEnum.Ignore;
                Panel.AddChild(child);
            }
            foreach (var back in new[] { Rear, Front })
                back.AddThemeStyleboxOverride("panel", Back);
            Reset();
        }

        public void Reset()
        {
            Tween?.Kill();
            Tween = null;
            Lease = null;
            Key = default;
            Face = null;
            Attackers = null;
            Kind = null;
            Texture.Texture = null;
            Texture.Material = null;
            Number.Text = "";
            Panel.ClipContents = false;
            Panel.ZIndex = 0;
            Style.DrawCenter = true;
            Panel.AddThemeStyleboxOverride("panel", Empty);
            Flash.AddThemeStyleboxOverride("panel", Empty);
            foreach (var node in _nodes)
            {
                node.Hide();
                node.Position = node.Size = node.PivotOffset = Vector2.Zero;
                node.Rotation = 0;
                node.Scale = Vector2.One;
                node.Modulate = node.SelfModulate = Colors.White;
            }
            Rear.Size = Front.Size = Tokens.ShuffleEdgeSize;
        }
    }
}
