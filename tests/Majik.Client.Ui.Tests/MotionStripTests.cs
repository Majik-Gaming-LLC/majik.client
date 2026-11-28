using Majik.Client.Ui.Imaging;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

public class MotionStripTests
{
    private const double F = 1000.0 / 60;

    // A card moving 200 px right over the given frames with ease-out, then resting.
    private static List<MotionSample> Move(int moveFrames, int total, double distance = 200)
    {
        var list = new List<MotionSample>();
        for (var i = 0; i < total; i++)
        {
            var t = Math.Min(1, i / (double)moveFrames);
            var eased = 1 - Math.Pow(1 - t, 3);
            list.Add(new MotionSample(i, i * F, new Box((float)(100 + distance * eased), 300, 100, 140), i == 0 || t >= 1 && i > moveFrames ? 0 : 0.02));
        }
        return list;
    }

    [Fact]
    public void AnEasedMove_SettlesInBudget_WithNoFindings()
    {
        var r = MotionStrip.Analyse(Move(12, 30), expectsMove: true);
        r.SettleMs.Should().BeApproximately(12 * F, F + 0.1); // the last sub-pixel step of an ease-out does not count
        r.Travel.Should().BeApproximately(200, 0.5);
        r.Findings.Should().BeEmpty();
    }

    [Fact]
    public void AMoveTakingTooLong_IsSlow_AndOneThatIsCutShort_IsUnsettled()
    {
        MotionStrip.Analyse(Move(27, 30), true).Findings.Should().Contain(f => f.Rule == "slow");
        MotionStrip.Analyse(Move(40, 30), true).Findings.Should().Contain(f => f.Rule == "unsettled");
    }

    [Fact]
    public void ALaterMove_AfterTheCardRested_IsNotPartOfTheTransition()
    {
        // The card settles by frame 12, rests, then the next action moves it at frame 26.
        var samples = Move(12, 30);
        for (var i = 26; i < 30; i++)
            samples[i] = samples[i] with { Subject = new Box(300 + (i - 25) * 40, 300, 100, 140) };
        var r = MotionStrip.Analyse(samples, true);
        r.SettleMs.Should().BeLessThan(13 * F);
        r.Findings.Should().BeEmpty();
    }

    [Fact]
    public void ACardThatLeavesMidMove_IsNotUnsettled()
    {
        // A card flying to the graveyard is freed when it arrives: no rect after frame 15.
        var samples = Move(15, 30).Select((s, i) => i > 15 ? s with { Subject = null } : s).ToList();
        samples[15] = samples[15] with { Subject = new Box(250, 300, 100, 140) };
        MotionStrip.Analyse(samples, true).Findings.Should().NotContain(f => f.Rule == "unsettled");
    }

    [Fact]
    public void ATeleport_IsAJump_AndNoMovementIsInstant()
    {
        var teleport = Enumerable.Range(0, 10).Select(i => new MotionSample(i, i * F, new Box(i < 3 ? 100 : 400, 300, 100, 140), 0.02)).ToList();
        MotionStrip.Analyse(teleport, true).Findings.Should().Contain(f => f.Rule == "jump");
        var still = Enumerable.Range(0, 10).Select(i => new MotionSample(i, i * F, new Box(100, 300, 100, 140), 0)).ToList();
        MotionStrip.Analyse(still, true).Findings.Should().Contain(f => f.Rule == "instant");
        MotionStrip.Analyse(still, false).Findings.Should().BeEmpty();
    }

    [Fact]
    public void Pick_SpreadsFramesFromStartToJustPastTheSettle()
    {
        var p = MotionStrip.Pick(total: 30, endIndex: 12, count: 8);
        p.Should().HaveCount(8);
        p[0].Should().Be(0);
        p[^1].Should().Be(14);
        p.Should().BeInAscendingOrder();
        MotionStrip.Pick(total: 5, endIndex: 2, count: 8).Should().Equal(0, 1, 2, 3, 4);
    }

    [Fact]
    public void Focus_IsTheUnionOfTheCardsRectsWithAMargin_InsideTheScreen()
    {
        var f = MotionStrip.Focus([new Box(10, 100, 100, 140), new Box(300, 120, 100, 140), null], 1440, 900, 20);
        f.Should().Be(new Box(0, 80, 420, 200));
        MotionStrip.Focus([null], 1440, 900).Should().Be(new Box(0, 0, 1440, 900));
    }
}
