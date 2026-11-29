using FluentAssertions;
using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

public class WindowPlacementTests
{
    [Theory]
    [InlineData(2560, 1400, 1920, 1080)]  // a 1440p display (usable area): the design size
    [InlineData(1920, 1040, 1600, 900)]   // a 1080p display's usable area (taskbar): the next that fits
    [InlineData(1440, 860, 1366, 768)]
    [InlineData(1280, 680, 1024, 640)]    // nothing fits: the smallest allowed
    public void TheDefaultWindow_IsTheDesignSize_WhenTheDisplayFitsIt_ElseTheLargestSupportedThatFits(int uw, int uh, int w, int h) =>
        WindowPlacement.DefaultSize(uw, uh).Should().Be((w, h));

    [Fact]
    public void ASavedSize_IsKept_WhenItStillFits_ElseTheDefault()
    {
        WindowPlacement.Initial(2560, 1400, (1700, 1000)).Should().Be((1700, 1000));
        WindowPlacement.Initial(1920, 1040, (2400, 1300)).Should().Be((1600, 900), "the display got smaller");
        WindowPlacement.Initial(1920, 1040, null).Should().Be((1600, 900));
    }
}
