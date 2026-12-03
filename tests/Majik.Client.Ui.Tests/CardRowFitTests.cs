using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

public sealed class CardRowFitTests
{
    [Fact]
    public void SevenDesignSizeCards_DoNotFitTheOldFixedRow_SoTheyWrapped()
    {
        // The bug: at 1920x1080 the opening hand's cards are 196 wide; the row was 1320 wide,
        // so the seventh card wrapped onto a line the row's height did not hold.
        CardRowFit.PerLine(1320, 196).Should().Be(6);
        CardRowFit.Lines(7, 1320, 196).Should().Be(2);
    }

    [Theory]
    [InlineData(1920, 196)] // design size: the sheet widens, the cards keep their size
    [InlineData(1440, 164)] // 1440x900: the minimum sizes
    [InlineData(1280, 164)] // 1280x720: the cards shrink to stay on one line
    public void AnOpeningHandOfSeven_IsOneLine_AtEverySupportedWidth(float window, float designTile)
    {
        var room = window - 48 - 56;
        var row = Math.Min(room, CardRowFit.OneLineWidth(7, designTile));
        var tile = CardRowFit.OneLineTileWidth(row, 7, designTile, 104);

        tile.Should().BeLessThanOrEqualTo(designTile);
        CardRowFit.Lines(7, row, tile).Should().Be(1);
        row.Should().BeLessThanOrEqualTo(room);
    }

    [Fact]
    public void AtTheDesignSize_TheCardsKeepTheirFullSize()
    {
        var row = CardRowFit.OneLineWidth(7, 196);
        CardRowFit.OneLineTileWidth(row, 7, 196, 104).Should().Be(196);
    }

    [Fact]
    public void BelowTheMinimumTile_TheRowWrapsInsteadOfShrinkingFurther()
    {
        var tile = CardRowFit.OneLineTileWidth(600, 7, 196, 104);
        tile.Should().Be(104);
        CardRowFit.Lines(7, 600, tile).Should().BeGreaterThan(1);
    }
}
