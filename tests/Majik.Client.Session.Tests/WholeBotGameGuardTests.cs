using System.Text.RegularExpressions;

namespace Majik.Client.Session.Tests;

/// <summary>#241: CI builds against the engine's main branch and leaves out
/// <c>Category=FullGame</c>, so a test that hunts seeds for a bot game reaching some situation rots
/// there unseen: an engine or bot change loses the situation and nothing says so. A test about a
/// situation places it (<see cref="PlacedGame"/>) and runs in CI. Only a test whose subject is whole
/// games stays out, and says why in a <c>WholeBotGames</c> trait.</summary>
public sealed partial class WholeBotGameGuardTests
{
    [GeneratedRegex(@"Trait\(\s*""Category""\s*,\s*""FullGame""\s*\)")]
    private static partial Regex LeftOutOfCi();

    [GeneratedRegex(@"Trait\(\s*""Category""\s*,\s*""FullGame""\s*\)\]\s*\[Trait\(\s*""WholeBotGames""\s*,\s*(""[^""]{20,}""|[A-Za-z_][\w.]*)\s*\)\]")]
    private static partial Regex LeftOutWithAReason();

    /// <summary>A category written as anything but a literal, which could hide <c>FullGame</c>.</summary>
    [GeneratedRegex(@"Trait\(\s*""Category""\s*,(?!\s*"")")]
    private static partial Regex ComputedCategory();

    /// <summary>A loop with its whole body: braced (inner blocks included) or one statement.</summary>
    [GeneratedRegex(@"(\b(for|foreach|while)\s*\(.*\)|\bdo)\s*\{(?>[^{}]+|(?<open>\{)|(?<-open>\}))*(?(open)(?!))\}|\b(for|foreach)\s*\(.*\)\s*[^{};\s][^{};]*;")]
    private static partial Regex Loop();

    [GeneratedRegex(@"\b(FullGameRunner\.PlayAsync|LocalGameSession\.Start|GameHost\.Start|StartHost|CommanderPosition\.Start|PlacedGame\.Start|GameFacade\.Create)\b|\bPlay\w*\(\s*seed\b")]
    private static partial Regex GameStart();

    private static bool PlaysGamesOverSeeds(string source) => Loop().Matches(source)
        .Any(loop => loop.Value.Contains("seed", StringComparison.OrdinalIgnoreCase) && GameStart().IsMatch(loop.Value));

    private static bool AllLeftOutTestsSayWhy(string source) =>
        !ComputedCategory().IsMatch(source) && LeftOutOfCi().Count(source) == LeftOutWithAReason().Count(source);

    [Fact]
    public void ATestLeftOutOfCi_SaysWhyItNeedsWholeBotGames() =>
        TestSources().Where(f => !AllLeftOutTestsSayWhy(File.ReadAllText(f))).Select(Path.GetFileName).Should().BeEmpty(
            "place the position (PlacedGame) so the test runs in CI; if whole games are its subject, put " +
            "[Trait(\"WholeBotGames\", \"why\")] on the line after the FullGame trait");

    [Fact]
    public void NoTestSearchesSeedsForASituation() =>
        TestSources().Where(f => File.ReadAllText(f) is var source && PlaysGamesOverSeeds(source) && LeftOutWithAReason().Count(source) == 0)
            .Select(Path.GetFileName).Should().BeEmpty("a loop over seeds waits for a bot game to happen to reach " +
                "something: place the position instead (PlacedGame)");

    [Theory]
    [InlineData("for (var seed = 1; seed <= 6 && cast == 0; seed++)\n{\n    await FullGameRunner.PlayAsync(Options(seed));\n}")]
    [InlineData("foreach (var seed in new[] { 1, 2 }) { if (x) { await using var s = LocalGameSession.Start(Options(seed)); } }")]
    [InlineData("while (!found) { seed++; await using var host = GameHost.Start(Options(seed)); }")]
    [InlineData("for (var seed = 1; seed <= 20; seed++) await Play(seed, null);")]
    public void TheGuardSeesASeedSearch(string source) => PlaysGamesOverSeeds(source).Should().BeTrue();

    [Theory]
    [InlineData("for (var seed = 1; seed <= 20; seed++) { Offer.RandomBot(decks, seed); }")]
    [InlineData("while (true) { var m = game.Next(); await game.SubmitAsync(Intents.Pass()); }")]
    public void TheGuardLeavesOtherLoopsAlone(string source) => PlaysGamesOverSeeds(source).Should().BeFalse();

    [Theory]
    [InlineData("[Trait(\"Category\", \"FullGame\")]\npublic sealed class SomeTests", false)]
    [InlineData("[Trait(\"Category\", \"FullGame\")]\n[Trait(\"WholeBotGames\", \"\")]\npublic sealed class SomeTests", false)]
    [InlineData("[Trait(\"Category\", \"FullGame\")]\n    [Trait(\"WholeBotGames\", \"Sweep: every deck pair to the end.\")]", true)]
    [InlineData("[Trait(\"Category\", Categories.Slow)]\npublic sealed class SomeTests", false)]
    public void TheGuardAsksForAReason(string source, bool says) => AllLeftOutTestsSayWhy(source).Should().Be(says);

    private static List<string> TestSources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "tests", "Majik.Client.Session.Tests"))) root = root.Parent;
        root.Should().NotBeNull("the repository is found from the test output");
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(Path.Combine(root!.FullName, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"))
            .Where(f => Path.GetFileName(f) != "WholeBotGameGuardTests.cs") // holds the samples above
            .ToList();
        files.Should().NotBeEmpty();
        return files;
    }
}
