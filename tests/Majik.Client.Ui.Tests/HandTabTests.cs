using Majik.Client.Ui.Board;

namespace Majik.Client.Ui.Tests;

public sealed class HandTabTests
{
    private const float W = 140;

    [Fact]
    public void AWholeCard_HasNoTab() =>
        HandTab.For(null, W, "Lightning Bolt", "{R}", true, false).Any.Should().BeFalse();

    [Fact]
    public void ACoveredImageCard_WhoseNameIsInView_ShowsOnlyTheCost() =>
        // "Opt": the printed name ends well inside a 60 px strip.
        HandTab.For(60, W, "Opt", "{U}", true, false).Should().Be(new HandTab.Tab(Cost: true, Name: false));

    [Fact]
    public void ACoveredImageCard_WhoseNameIsCut_ShowsCostAndName() =>
        HandTab.For(60, W, "Expressive Iteration", "{U}{R}", true, false).Should().Be(new HandTab.Tab(true, true));

    [Fact]
    public void ATextFrame_ShowsTheName() =>
        HandTab.For(60, W, "Opt", "{U}", false, false).Should().Be(new HandTab.Tab(true, true));

    [Fact]
    public void ALand_HasNoCostChip_AndNoTabWhileItsNameShows()
    {
        HandTab.For(80, W, "Mountain", "", true, false).Any.Should().BeFalse();
        HandTab.For(40, W, "Mountain", "", true, false).Should().Be(new HandTab.Tab(false, true));
    }

    [Fact]
    public void AHiddenCard_HasNoTab() => HandTab.For(40, W, "", "", false, true).Any.Should().BeFalse();

    // Width proportional to size: 5 px per character at size 14 (the ellipsis counts as one).
    private static float Measure(string s, int size) => s.Length * 5f * size / 14f;

    [Theory]
    [InlineData(80, 14)] // 14 chars: 70 px at 14, fits
    [InlineData(60, 12)] // shrinks to 12 (60 px), still whole
    public void Fit_ShrinksBeforeTruncating(float width, int size)
    {
        var (fitted, s) = TextFit.Fit("Lightning Bolt", width, 14, 10, Measure);
        fitted.Should().Be("Lightning Bolt");
        s.Should().Be(size);
    }

    [Fact]
    public void Fit_AtTheFloor_CutsAtAWordBoundary()
    {
        var (fitted, s) = TextFit.Fit("Dragon's Rage Channeler", 70, 14, 10, Measure);
        s.Should().Be(10);
        fitted.Should().Be("Dragon's Rage…");
    }

    [Fact]
    public void Truncate_OneLongWord_IsCutByCharacters() =>
        TextFit.Truncate("Thoughtcast", 30, 14, Measure).Should().Be("Thoug…");

    [Fact]
    public void ManaSymbols_ParseColoursNumbersAndHybrids() =>
        ManaSymbols.Parse("{2}{U}{R/G}{B/P}{X}{C}").Select(s => (s.Colours, s.Label)).Should().Equal(
            ("", "2"), ("U", ""), ("RG", ""), ("B", "P"), ("", "X"), ("", "C"));

    [Fact]
    public void ManaSymbols_SegmentsKeepTheTextAround() =>
        ManaSymbols.Segments("Add {R}.").Select(s => s.Text ?? $"[{s.Symbol!.Text}]").Should().Equal("Add ", "[R]", ".");

    [Fact]
    public void PaintedFrame_WithAMeasuredNameEnd_ShowsTheNameOnlyWhenItIsCut()
    {
        // The painted frame prints its name on one line from the top left, like a real card.
        HandTab.For(60, 140, "Lava Dart", "{R}", showsImage: false, hidden: false, printedNameEnd: 58)
            .Should().Be(new HandTab.Tab(Cost: true, Name: false));
        HandTab.For(40, 140, "Lava Dart", "{R}", showsImage: false, hidden: false, printedNameEnd: 58)
            .Should().Be(new HandTab.Tab(Cost: true, Name: true));
    }
}
