using System.Text.RegularExpressions;

namespace Majik.Client.Session.Tests;

/// <summary>#119: a result that depends on how much real time passes fails on a loaded machine.
/// Production code takes a <see cref="TimeProvider"/>, and a test on a fake clock waits for
/// conditions, not for real time.</summary>
public sealed partial class RealClockGuardTests
{
    [GeneratedRegex(@"\bDateTime(Offset)?\.(Utc)?(Now|Today)\b|\bStopwatch\b|\bEnvironment\.TickCount")]
    private static partial Regex ClockRead();

    /// <summary>A loop (with no inner braces) that both steps a fake clock and sleeps.</summary>
    [GeneratedRegex(@"\b(for|foreach|while)\s*\(.*\)\s*\{(?=[^{}]*\.Advance\()(?=[^{}]*\b(Task\.Delay|Thread\.Sleep)\()[^{}]*\}")]
    private static partial Regex SteppedClockWithSleeps();

    [Fact]
    public void ProductionCodeReadsTheClockThroughATimeProvider() =>
        // EosP2PHub times retries of Epic's native SDK, which no test can run on a fake clock.
        Sources("src").Where(f => Path.GetFileName(f) != "EosP2PHub.cs")
            .Where(f => ClockRead().IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName).Should().BeEmpty("inject a TimeProvider and call GetUtcNow or GetTimestamp");

    [Fact]
    public void NoTestStepsAFakeClockWithRealSleepsBetween() =>
        Sources("tests").Where(f => SteppedClockWithSleeps().IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName).Should().BeEmpty("advance until a condition holds (Eventually.True): " +
                "a fixed number of steps with short sleeps assumes other threads keep up");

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
