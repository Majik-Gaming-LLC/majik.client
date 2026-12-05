using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

/// <summary>#77: the hover preview floats beside the hovered card.</summary>
public class PreviewPlacementTests
{
    private static readonly Box Window = new(0, 0, 1920, 1080);

    // The 1080p preview wanted: 1.7 x 280 wide, a card's aspect.
    private const float W = 476, H = 665, Min = 280;

    // Bottom right: the action cluster; right: the log column (as at 1920x1080).
    private static readonly Box Cluster = new(1336, 820, 570, 246);
    private static readonly Box Log = new(1654, 16, 252, 786);
    private static readonly Box[] Clear = [Cluster, Log];

    [Fact]
    public void GoesRightOfTheHoveredCard_WhenThereIsRoom_CentredOnIt()
    {
        var hovered = new Box(400, 300, 140, 196);

        var spot = PreviewPlacement.Place(Window, hovered, Clear, W, H, Min)!.Value;

        spot.RightSide.Should().BeTrue();
        spot.Card.X.Should().BeApproximately(hovered.Right + PreviewPlacement.Gap, 0.01f);
        spot.Card.Width.Should().BeApproximately(W, 0.01f);
        spot.Card.CentreY.Should().BeApproximately(hovered.CentreY, 0.01f);
    }

    [Fact]
    public void FlipsLeft_NearTheRightEdge()
    {
        var hovered = new Box(1100, 300, 140, 196);

        var spot = PreviewPlacement.Place(Window, hovered, Clear, W, H, Min)!.Value;

        spot.RightSide.Should().BeFalse();
        spot.Card.Right.Should().BeApproximately(hovered.X - PreviewPlacement.Gap, 0.01f);
        spot.Card.Width.Should().BeApproximately(W, 0.01f);
    }

    [Fact]
    public void StaysInsideTheWindow_ClampedVertically()
    {
        var low = new Box(400, 900, 140, 196);
        var high = new Box(400, -40, 140, 196);

        var down = PreviewPlacement.Place(Window, low, [], W, H, Min)!.Value;
        var up = PreviewPlacement.Place(Window, high, [], W, H, Min)!.Value;

        down.Total.Bottom.Should().BeApproximately(Window.Bottom - PreviewPlacement.Margin, 0.01f);
        up.Card.Y.Should().BeApproximately(PreviewPlacement.Margin, 0.01f);
    }

    [Fact]
    public void TheNoteUnderTheCard_StaysInsideTheWindow()
    {
        var hovered = new Box(400, 800, 140, 196);

        var spot = PreviewPlacement.Place(Window, hovered, [], W, H, Min, below: 60)!.Value;

        spot.Total.Height.Should().BeApproximately(spot.Card.Height + 60, 0.01f);
        spot.Total.Bottom.Should().BeLessThanOrEqualTo(Window.Bottom - PreviewPlacement.Margin + 0.01f);
    }

    [Fact]
    public void NeverCoversARectToKeepClear()
    {
        // A card right beside the action cluster's column: the preview must move or flip.
        foreach (var hovered in Grid())
        {
            var spot = PreviewPlacement.Place(Window, hovered, Clear, W, H, Min, below: 46);
            if (spot is not { } s) continue;
            foreach (var k in Clear)
                PreviewPlacement.Overlaps(s.Total, k).Should().BeFalse($"hovered {hovered} gave {s.Total}, over {k}");
        }
    }

    [Fact]
    public void MovesUp_ToClearTheActionCluster()
    {
        // A hand card low on the right: right of it is the cluster's column.
        var hovered = new Box(1000, 860, 180, 252);

        var spot = PreviewPlacement.Place(Window, hovered, Clear, 300, 420, 220)!.Value;

        PreviewPlacement.Overlaps(spot.Total, Cluster).Should().BeFalse();
        PreviewPlacement.Overlaps(spot.Total, hovered).Should().BeFalse();
    }

    [Fact]
    public void NeverCoversTheHoveredCard()
    {
        foreach (var hovered in Grid())
        {
            var spot = PreviewPlacement.Place(Window, hovered, Clear, W, H, Min, below: 46);
            spot.Should().NotBeNull($"there is room beside {hovered}");
            PreviewPlacement.Overlaps(spot!.Value.Total, hovered).Should().BeFalse($"hovered {hovered} gave {spot.Value.Total}");
            spot.Value.Total.X.Should().BeGreaterThanOrEqualTo(Window.X + PreviewPlacement.Margin - 0.01f);
            spot.Value.Total.Right.Should().BeLessThanOrEqualTo(Window.Right - PreviewPlacement.Margin + 0.01f);
            spot.Value.Total.Y.Should().BeGreaterThanOrEqualTo(Window.Y + PreviewPlacement.Margin - 0.01f);
            spot.Value.Total.Bottom.Should().BeLessThanOrEqualTo(Window.Bottom - PreviewPlacement.Margin + 0.01f);
        }
    }

    [Fact]
    public void ShrinksToFit_ASmallWindow_KeepingItsAspect()
    {
        var small = new Box(0, 0, 1422, 600);
        var hovered = new Box(500, 300, 116, 162);

        var spot = PreviewPlacement.Place(small, hovered, [], W, H, 220, below: 46)!.Value;

        spot.Total.Height.Should().BeApproximately(600 - PreviewPlacement.Margin * 2, 0.5f);
        spot.Card.Width.Should().BeLessThan(W).And.BeGreaterThanOrEqualTo(220);
        (spot.Card.Height / spot.Card.Width).Should().BeApproximately(H / W, 0.001f);
    }

    [Fact]
    public void ShrinksToTheRoomBesideTheCard_PreferringTheLargerSide()
    {
        // 260 px of room on the right, 900 on the left: left takes the full size.
        var hovered = new Box(950, 300, 140, 196);
        var narrow = new Box(0, 0, 1380, 1080);

        var spot = PreviewPlacement.Place(narrow, hovered, [], W, H, Min)!.Value;

        spot.RightSide.Should().BeFalse();
        spot.Card.Width.Should().BeApproximately(W, 0.01f);
    }

    [Fact]
    public void GoesBelowTodaysSize_OnlyWhenNothingElseFits()
    {
        // 200 px either side of a card in the middle: smaller than today's 220, still beside it.
        var narrow = new Box(0, 0, 600, 1080);
        var hovered = new Box(214, 300, 172, 240);

        var spot = PreviewPlacement.Place(narrow, hovered, [], W, H, 220)!.Value;

        spot.Card.Width.Should().BeLessThan(220).And.BeGreaterThanOrEqualTo(220 * PreviewPlacement.LastResort);
        PreviewPlacement.Overlaps(spot.Total, hovered).Should().BeFalse();
    }

    [Fact]
    public void NoPlace_WhenTheHoveredCardFillsTheWindow()
    {
        var hovered = new Box(0, 0, 1920, 400);

        PreviewPlacement.Place(Window, hovered, [], W, H, Min).Should().BeNull();
    }

    // Board, stack and hand positions across the window.
    private static IEnumerable<Box> Grid()
    {
        for (var x = 230f; x <= 1500; x += 90)
        for (var y = 0f; y <= 900; y += 75)
            yield return new Box(x, y, 140, 196);
    }

    [Fact]
    public void NoSpotClearOfTheControls_ShowsNoPreview()
    {
        // Both sides of the hovered card are covered by rects to keep clear.
        var hovered = new Box(900, 300, 140, 196);
        Box[] walls = [new(0, 0, 890, 1080), new(1050, 0, 870, 1080)];
        PreviewPlacement.Place(Window, hovered, walls, W, H, Min).Should().BeNull();
    }

    [Theory]
    [InlineData(float.NaN, 665f)]
    [InlineData(476f, float.NaN)]
    [InlineData(float.PositiveInfinity, 665f)]
    [InlineData(0f, 665f)]
    public void NonsenseSizes_ShowNoPreview(float width, float height) =>
        PreviewPlacement.Place(Window, new Box(400, 300, 140, 196), Clear, width, height, Min).Should().BeNull();

    [Fact]
    public void InAModal_NeitherTheHoveredCardNorTheModalsButtonsAreCovered()
    {
        // #149: a library search at 1440x900: a card in the middle of the row, the modal's two buttons just below the row.
        var window = new Box(0, 0, 1440, 900);
        var card = new Box(400, 240, 112, 153);
        Box[] buttons = [new Box(300, 440, 160, 56), new Box(470, 440, 140, 52)];

        var spot = PreviewPlacement.Place(window, card, buttons, 340, 475, 280)!.Value;

        new[] { card }.Concat(buttons).Should().OnlyContain(b => !PreviewPlacement.Overlaps(spot.Card, b));
        spot.Card.X.Should().BeGreaterThanOrEqualTo(PreviewPlacement.Margin);
        spot.Card.Bottom.Should().BeLessThanOrEqualTo(window.Height - PreviewPlacement.Margin);
    }
}
