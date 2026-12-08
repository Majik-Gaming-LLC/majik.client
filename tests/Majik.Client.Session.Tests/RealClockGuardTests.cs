using System.Text.RegularExpressions;

namespace Majik.Client.Session.Tests;

/// <summary>#119: a result that depends on how much real time passes fails on a loaded machine.
/// Production code takes a <see cref="TimeProvider"/>, and a test on a fake clock waits for
/// conditions, not for real time.</summary>
public sealed partial class RealClockGuardTests
{
    [GeneratedRegex(@"\bDateTime(Offset)?\.(Utc)?(Now|Today)\b|\bStopwatch\b|\bEnvironment\.TickCount|\bTimeProvider\.System\.Get")]
    private static partial Regex ClockRead();

    /// <summary>A loop with its whole braced body, inner blocks included.</summary>
    [GeneratedRegex(@"(\b(for|foreach|while)\s*\(.*\)|\bdo)\s*\{(?>[^{}]+|(?<open>\{)|(?<-open>\}))*(?(open)(?!))\}")]
    private static partial Regex Loop();

    [GeneratedRegex(@"\b(Task\.Delay|Thread\.Sleep)\(")]
    private static partial Regex Sleep();

    private static bool StepsAFakeClockWithSleeps(string source) =>
        Loop().Matches(source).Any(loop => loop.Value.Contains(".Advance(") && Sleep().IsMatch(loop.Value));

    [Fact]
    public void ProductionCodeReadsTheClockThroughATimeProvider() =>
        // EosP2PHub times retries of Epic's native SDK, which no test can run on a fake clock.
        Sources("src").Where(f => Path.GetFileName(f) != "EosP2PHub.cs")
            .Where(f => ClockRead().IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName).Should().BeEmpty("inject a TimeProvider and call GetUtcNow or GetTimestamp");

    [Fact]
    public void NoTestStepsAFakeClockWithRealSleepsBetween() =>
        Sources("tests").Where(f => Path.GetFileName(f) != "RealClockGuardTests.cs") // holds the samples below
            .Where(f => StepsAFakeClockWithSleeps(File.ReadAllText(f)))
            .Select(Path.GetFileName).Should().BeEmpty("advance until a condition holds (Eventually.True): " +
                "a fixed number of steps with short sleeps assumes other threads keep up");

    [Theory]
    [InlineData("for (var i = 0; i < 9; i++) { time.Advance(second); await Task.Delay(5); }")]
    [InlineData("while (!done)\n{\n    time.Advance(second);\n    if (slow) { Thread.Sleep(5); }\n}")]
    [InlineData("do { if (step) { time.Advance(second); } await Task.Delay(5); } while (!done);")]
    public void TheGuardSeesASteppedClock(string source) => StepsAFakeClockWithSleeps(source).Should().BeTrue();

    [Theory]
    [InlineData("DateTime.UtcNow")]
    [InlineData("DateTimeOffset.Now")]
    [InlineData("Stopwatch.StartNew()")]
    [InlineData("Environment.TickCount64")]
    [InlineData("TimeProvider.System.GetUtcNow()")]
    public void TheGuardSeesAClockRead(string source) => ClockRead().IsMatch(source).Should().BeTrue();

    private static List<string> Sources(string folder)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "tests", "Majik.Client.Session.Tests"))) root = root.Parent;
        root.Should().NotBeNull("the repository is found from the test output");
        var sep = Path.DirectorySeparatorChar;
        var files = Directory.EnumerateFiles(Path.Combine(root!.FullName, folder), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}")).ToList();
        files.Should().NotBeEmpty();
        return files;
    }
}
