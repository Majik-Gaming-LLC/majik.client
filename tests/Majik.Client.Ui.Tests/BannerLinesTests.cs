using Majik.Client.Ui.Layout;

namespace Majik.Client.Ui.Tests;

/// <summary>#31: the game-end banner's final-blow line.</summary>
public class BannerLinesTests
{
    // 14 px a character, about Marcellus at the banner's 28 px.
    private static float Measure(string s) => s.Length * 14f;

    [Theory]
    [InlineData("Monastery Swiftspear attacked for 1.")]
    [InlineData("Lightning Bolt dealt 3 damage.")]
    [InlineData("Krang, Pinnacle Emissary attacked for 12 dmg.")] // 45 characters
    [InlineData("Phlage, Titan of Fire's Fury dealt 3 damage, ok.")] // 48 characters
    public void UpTo48Characters_IsOneLine(string line)
    {
        var (text, width) = BannerLines.Fit(line, Measure, 420, Measure(new string('x', 48)));
        text.Should().Be(line);
        width.Should().BeGreaterThanOrEqualTo(Measure(line));
    }

    [Fact]
    public void Longer_IsTwoBalancedLines_NoWordAloneAtTheEnd()
    {
        var line = "Emrakul, the Promised End's Eldrazi Spawn token attacked for 1.";
        var (text, width) = BannerLines.Fit(line, Measure, 420, Measure(new string('x', 48)));
        var lines = text.Split('\n');
        lines.Should().HaveCount(2);
        lines.Should().OnlyContain(l => l.Split(' ').Length >= 2);
        Math.Abs(Measure(lines[0]) - Measure(lines[1])).Should().BeLessThan(Measure("Promised End's"));
        width.Should().Be(lines.Max(Measure));
    }

    [Fact]
    public void Short_KeepsTheMinimumWidth() =>
        BannerLines.Fit("You conceded.", Measure, 420, 700).Width.Should().Be(420);
}
