using Majik.Client.Ui.Interaction;

namespace Majik.Client.Ui.Tests;

/// <summary>A button's label never runs into its keycap (#23): the label shrinks to a floor, else
/// the keycap is dropped. The label is centred; the keycap sits <c>inset</c> from the right edge.</summary>
public class KeycapFitTests
{
    // 400 wide button, keycap 60 wide 34 from the right: its left edge is at 306.
    private static KeycapFit.Result Fit(float label, int size = 26, int floor = 20) =>
        KeycapFit.Choose(buttonWidth: 400, labelWidth: label, keycapWidth: 60, inset: 34, gap: 8, fontSize: size, minFontSize: floor);

    [Fact]
    public void ShortLabel_KeepsItsSize_AndTheKeycap() =>
        Fit(120).Should().Be(new KeycapFit.Result(26, true));

    [Fact]
    public void LongLabel_ShrinksUntilItClearsTheKeycap()
    {
        // Right edge at size s: 200 + (L * s/26)/2 must be <= 306 - 8 = 298, so L*s/26 <= 196.
        var r = Fit(220);
        r.ShowKeycap.Should().BeTrue();
        r.FontSize.Should().Be(23); // 220*23/26 = 194.6; at 24 it would be 203
    }

    [Fact]
    public void LabelTooLongEvenAtTheFloor_DropsTheKeycap_AtFullSize() =>
        Fit(330).Should().Be(new KeycapFit.Result(26, false));

    [Fact]
    public void NoRoomAtAll_ForTheKeycap_DropsIt() =>
        KeycapFit.Choose(80, 20, 60, 34, 8, 13, 12).ShowKeycap.Should().BeFalse();
}
