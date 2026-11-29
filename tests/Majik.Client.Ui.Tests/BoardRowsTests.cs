using FluentAssertions;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

public class BoardRowsTests
{
    private static readonly RowNeed Front = new(120, 166);
    private static readonly RowNeed Others = new(58, 95);
    private static readonly RowNeed Lands = new(90, 192);
    private static SideNeeds Side(bool others) => new(Front, others ? Others : RowNeed.None, Lands);

    [Theory]
    [InlineData(536f)] // 1280x720 (1280x800 logical) battlefield height
    [InlineData(636f)] // 1440x900
    [InlineData(816f)] // 1920x1080
    public void EveryRow_GetsAtLeastItsMinimum_AndTheHeightIsUsedExactly(float height)
    {
        var (opp, you) = BoardRows.Split(height, Side(true), Side(true));
        foreach (var s in new[] { opp, you })
        {
            s.Front.Should().BeGreaterThanOrEqualTo(Front.Min);
            s.Others.Should().BeGreaterThanOrEqualTo(Others.Min);
            s.Lands.Should().BeGreaterThanOrEqualTo(Lands.Min, "lands never shrink below readable because a half row appeared");
        }
        (opp.Total + you.Total).Should().BeApproximately(height, 0.01f);
    }

    [Fact]
    public void SpareHeight_GoesToCreatures_ThenTheHalfRows_ThenLands()
    {
        var (opp, you) = BoardRows.Split(2 * (120 + 58 + 90) + 60, Side(true), Side(true));
        opp.Front.Should().Be(150, "the first 60 px: 30 to each creature row");
        opp.Others.Should().Be(Others.Min);
        opp.Lands.Should().Be(Lands.Min);

        (opp, you) = BoardRows.Split(2 * (166 + 95 + 90) + 40, Side(true), Side(true));
        opp.Front.Should().Be(166);
        opp.Others.Should().Be(95);
        opp.Lands.Should().Be(110, "lands take the rest");
        you.Should().Be(opp);
    }

    [Fact]
    public void ASideWithoutAHalfRow_GivesThatHeightToItsLands()
    {
        var (opp, you) = BoardRows.Split(700, Side(false), Side(true));
        opp.Others.Should().Be(0);
        you.Others.Should().BeGreaterThan(0);
        opp.Lands.Should().BeGreaterThan(you.Lands);
        opp.Front.Should().Be(you.Front, "the combat line stays centred");
    }

    [Fact]
    public void TooLittleHeight_EveryRowGivesUpTheSameFraction()
    {
        var mins = 2 * (Front.Min + Others.Min + Lands.Min);
        var (opp, _) = BoardRows.Split(mins / 2, Side(true), Side(true));
        opp.Front.Should().BeApproximately(Front.Min / 2, 0.01f);
        opp.Lands.Should().BeApproximately(Lands.Min / 2, 0.01f);
    }
}
