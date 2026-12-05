using System.Numerics;
using Majik.Client.Ui.Audit;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

/// <summary>#148: a stack-to-target arrow starts on its stack entry, ends on its target and is never clipped.</summary>
public class ArrowRouteTests
{
    private static readonly Box Window = new(0, 0, 1440, 900);
    private static readonly Box Stack = new(1130, 150, 140, 196);

    private static bool Contains(Box b, Vector2 p, float slack = 0.01f) =>
        p.X >= b.X - slack && p.X <= b.Right + slack && p.Y >= b.Y - slack && p.Y <= b.Bottom + slack;

    private static bool OnEdge(Box b, Vector2 p, float slack = 0.01f) =>
        Contains(b, p, slack) && (Math.Abs(p.X - b.X) < slack || Math.Abs(p.X - b.Right) < slack || Math.Abs(p.Y - b.Y) < slack || Math.Abs(p.Y - b.Bottom) < slack);

    [Fact]
    public void StartsOnTheStackEntrysEdge_AndEndsInsideTheTarget()
    {
        var target = new Box(420, 380, 115, 160);

        var s = ArrowRoute.Plan(Stack, target, Window)!.Value;

        OnEdge(Stack, s.Start).Should().BeTrue();
        Contains(target, s.Tip).Should().BeTrue();
        s.Start.X.Should().BeApproximately(Stack.X, 0.01f, "the arrow leaves the side facing the target");
    }

    [Fact]
    public void TipDepthZero_EndsOnTheTargetsEdge()
    {
        var ring = new Box(14, 16, 64, 64);

        var s = ArrowRoute.Plan(Stack, ring, Window, tipDepth: 0)!.Value;

        OnEdge(ring, s.Tip, 0.05f).Should().BeTrue();
    }

    [Fact]
    public void TheCurveStaysInTheWindow_WhenTheTargetIsAtItsTopEdge()
    {
        // The opponent's plate at the window's top left: a bulge upward used to leave the window.
        var ring = new Box(14, 16, 64, 64);

        var s = ArrowRoute.Plan(Stack, ring, Window, tipDepth: 0)!.Value;

        foreach (var p in ArrowRoute.Sample(s))
            Contains(Window, p).Should().BeTrue($"{p} is outside the window");
        ArrowRoute.HeadCorners(s).Should().OnlyContain(p => Contains(Window, p));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1400, 20)]
    [InlineData(700, 860)]
    [InlineData(10, 450)]
    public void EveryRoute_StaysInTheWindow_WithItsHead(float x, float y)
    {
        var target = new Box(x, y, 40, 40);

        var s = ArrowRoute.Plan(Stack, target, Window)!.Value;

        foreach (var p in ArrowRoute.Sample(s).Concat(ArrowRoute.HeadCorners(s)))
            Contains(Window, p).Should().BeTrue($"{p} is outside the window");
        Contains(target.X < 0 ? Window : target, s.Tip).Should().BeTrue();
    }

    [Fact]
    public void ATargetPartlyOffScreen_IsAimedAtItsVisiblePart()
    {
        // A revealed card of the opponent's hand rides over the window's top edge.
        var handCard = new Box(480, -120, 100, 140);

        var s = ArrowRoute.Plan(Stack, handCard, Window)!.Value;

        Contains(Window, s.Tip).Should().BeTrue();
        Contains(handCard, s.Tip).Should().BeTrue();
    }

    [Fact]
    public void ATargetOutsideTheWindow_HasNoRoute() =>
        ArrowRoute.Plan(Stack, new Box(-300, -300, 100, 100), Window).Should().BeNull();

    [Fact]
    public void AnEntryOverlappingItsTarget_StillGetsAnArrow()
    {
        // A counterspell above the spell it targets: the stack fans its entries, so the boxes overlap.
        var below = new Box(1130, 190, 140, 196);

        var s = ArrowRoute.Plan(Stack, below, Window)!.Value;

        (s.Tip - s.Start).Length().Should().BeGreaterThanOrEqualTo(ArrowRoute.MinLength);
        Contains(below, s.Tip).Should().BeTrue();
    }

    [Fact]
    public void AnEntryHiddenUnderItsSource_IsAimedAtThePartShowing()
    {
        // The target peeks out 24 px above the counterspell fanned over it.
        var peeking = new Box(1130, 126, 140, 196);

        var s = ArrowRoute.Plan(Stack, peeking, Window)!.Value;

        Contains(new Box(1130, 126, 140, 24), s.Tip).Should().BeTrue("the tip is on the part of the entry that shows");
    }

    [Fact]
    public void AnAim_SetsWhereTheTipLands()
    {
        var ring = new Box(14, 16, 64, 64);
        var top = new Vector2(ring.CentreX, ring.Y);

        var s = ArrowRoute.Plan(Stack, ring, Window, aim: top)!.Value;

        s.Tip.X.Should().BeApproximately(top.X, 0.01f);
        s.Tip.Y.Should().BeApproximately(top.Y, 0.01f);
        foreach (var p in ArrowRoute.Sample(s).Concat(ArrowRoute.HeadCorners(s)))
            Contains(Window, p).Should().BeTrue($"{p} is outside the window");
    }

    [Fact]
    public void CentresTooCloseForAnArrow_HaveNoRoute() =>
        ArrowRoute.Plan(Stack, Stack, Window).Should().BeNull();

    [Fact]
    public void ASmallTarget_IsHitInsideItsRect()
    {
        var tile = new Box(300, 700, 70, 30);

        var s = ArrowRoute.Plan(Stack, tile, Window)!.Value;

        Contains(tile, s.Tip).Should().BeTrue();
    }
}

public class ArrowAuditRuleTests
{
    private static readonly Box Screen = new(0, 0, 1440, 900);

    private static AuditNode Arrow(Box? source, Box? target, params (float X, float Y)[] path) =>
        new("Arrow0", AuditRole.Other, new Box(0, 0, 0, 0))
        {
            Segment = (path[0].X, path[0].Y, path[^1].X, path[^1].Y), ArrowPath = path, ArrowSource = source, ArrowTarget = target,
        };

    private static IReadOnlyList<AuditFinding> Check(params AuditNode[] nodes) =>
        LayoutAuditRules.Check(new AuditFrame("t", Screen, nodes, null));

    [Fact]
    public void AnArrowEndingInsideItsTarget_AndItsSource_Passes() =>
        Check(Arrow(new Box(1100, 100, 140, 196), new Box(400, 400, 100, 140), (1100, 200), (700, 300), (450, 450)))
            .Should().NotContain(f => f.Rule == LayoutAuditRules.ArrowOnTarget || f.Rule == LayoutAuditRules.ArrowClipped);

    [Fact]
    public void AnArrowEndingOffItsTarget_IsAHardFinding() =>
        Check(Arrow(new Box(1100, 100, 140, 196), new Box(400, 400, 100, 140), (1100, 200), (700, 300), (560, 450)))
            .Should().ContainSingle(f => f.Rule == LayoutAuditRules.ArrowOnTarget && f.Severity == Severity.Hard);

    [Fact]
    public void AnArrowNotStartingOnItsStackEntry_IsAHardFinding() =>
        Check(Arrow(new Box(1100, 100, 140, 196), new Box(400, 400, 100, 140), (900, 200), (700, 300), (450, 450)))
            .Should().ContainSingle(f => f.Rule == LayoutAuditRules.ArrowOnTarget);

    [Fact]
    public void AnArrowLeavingTheWindow_IsClipped() =>
        Check(Arrow(null, null, (1100, 200), (700, -30), (450, 450)))
            .Should().ContainSingle(f => f.Rule == LayoutAuditRules.ArrowClipped && f.Severity == Severity.Hard);

    [Fact]
    public void AnArrowWithNoTarget_IsOnlyCheckedForClipping() =>
        Check(Arrow(null, null, (1100, 200), (700, 300), (450, 450))).Should().BeEmpty();
}
