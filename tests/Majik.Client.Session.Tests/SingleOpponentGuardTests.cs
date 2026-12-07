using System.Text.RegularExpressions;

namespace Majik.Client.Session.Tests;

/// <summary>
/// majik.client#190: a match is a list of players. Production code (<c>src/</c>, <c>game/</c>) may
/// not grow a name for one opponent again, nor find "the opponent" by taking the first other
/// player. The files below still say it, each for a stated reason and with an exact count: a new
/// use anywhere fails this test, and so does removing one without lowering its count here.
/// Comments are not read; strings are (a line of copy that says "your opponent" assumes one too).
/// </summary>
public sealed class SingleOpponentGuardTests
{
    private const string TwoSeatSession = "the two-seat session layer and its options (C1: majik.client#188 seats a list)";
    private const string OnlineLink = "the online link has one other person (C5, C6: online play at a table is a later stage)";

    /// <summary>File → how many times it may name one opponent, and why.</summary>
    private static readonly Dictionary<string, (int Count, string Why)> Allowed = new()
    {
        ["src/Majik.Client.Presentation/Decks/DeckProfiles.cs"] = (1, "a built-in deck's description, as shown on deck select"),
        ["src/Majik.Client.Session/LocalGameOptions.cs"] = (1, TwoSeatSession),
        ["src/Majik.Client.Session/LocalGameSession.cs"] = (2, TwoSeatSession),
        ["src/Majik.Client.Session/Online/ConnectionStatus.cs"] = (1, OnlineLink),
        ["src/Majik.Client.Session/Online/HostForwarder.cs"] = (5, OnlineLink),
        ["src/Majik.Client.Session/Online/OnlineHost.cs"] = (1, OnlineLink),
        ["src/Majik.Client.Session/Online/RemoteGameSession.cs"] = (2, OnlineLink),
        ["game/autoload/SessionHost.cs"] = (1, "reads LocalGameOptions.OpponentDeck: " + TwoSeatSession),
        ["game/debug/Autoplay.cs"] = (5, "reads LocalGameOptions.OpponentDeck: " + TwoSeatSession),
        ["game/debug/Gallery.cs"] = (9, "names of gallery scenes, which are the golden files' names"),
        ["game/debug/ScenarioHost.cs"] = (5, "the UI scenario protocol's words for the shown other player (C7: the two-seat scenarios)"),
        ["game/match/ConnectionBanner.cs"] = (1, "reads IConnectionStatus.OpponentName: " + OnlineLink),
        ["game/scenes/DeckSelect.cs"] = (2, "\"Random opponent\", the bot's deck of a two-seat game: " + TwoSeatSession),
        ["game/scenes/GameOver.cs"] = (2, "reads LocalGameOptions.OpponentDeck: " + TwoSeatSession),
        ["game/scenes/Loading.cs"] = (3, "reads LocalGameOptions.OpponentDeck: " + TwoSeatSession),
        ["game/scenes/Match.cs"] = (1, "reads LocalGameOptions.OpponentDeck for a table of two: " + TwoSeatSession),
    };

    // A name for one opponent: "opponent" in any spelling, or the short form (OppPlate, _oppLands,
    // opp_a, opp, plateOpp).
    private static readonly Regex Named = new(@"(?i:opponent)|\b_?[oO]pp(?:[A-Z_]\w*)?\b|\w+Opp\b", RegexOptions.Compiled);

    // "The opponent" found by position: the first player who is not someone, or a fixed seat.
    private static readonly Regex ByPosition = new(
        @"Players\s*\.\s*(?:First|FirstOrDefault|Single|SingleOrDefault)\s*\(\s*\w+\s*=>\s*\w+\.Id\s*!="
        + @"|Others\s*\[\s*0\s*\]|Others\s*\.\s*(?:First|Single)(?:OrDefault)?\s*\(\s*\)|Players\s*\[\s*[01]\s*\]",
        RegexOptions.Compiled);

    private static readonly Regex Comments = new(@"/\*.*?\*/|//[^\n]*", RegexOptions.Singleline | RegexOptions.Compiled);

    private static IEnumerable<(string File, string Code)> Production()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "tests", "Majik.Client.Session.Tests"))) dir = dir.Parent;
        dir.Should().NotBeNull("the repository is found from the test output");
        var skip = new[] { "obj", "bin", ".godot" };
        foreach (var root in new[] { "src", "game" })
            foreach (var file in Directory.EnumerateFiles(Path.Combine(dir!.FullName, root), "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(dir.FullName, file).Replace('\\', '/');
                if (relative.Split('/').Any(skip.Contains)) continue;
                yield return (relative, Comments.Replace(File.ReadAllText(file), ""));
            }
    }

    [Fact]
    public void NoProductionCodeNamesOneOpponent_BeyondTheListedFiles()
    {
        var problems = new List<string>();
        var seen = new HashSet<string>();
        foreach (var (file, code) in Production())
        {
            var found = Named.Matches(code).Select(m => m.Value).ToList();
            var (allowed, why) = Allowed.GetValueOrDefault(file);
            if (found.Count > 0) seen.Add(file);
            if (found.Count > allowed)
                problems.Add($"{file}: {found.Count} (allowed {allowed}): {string.Join(", ", found.Distinct())}. "
                    + "A match is a list of players: read a player by id (MatchView.Player, Others, OtherName) or take the shown player as an input (TableFocus).");
            else if (found.Count < allowed)
                problems.Add($"{file}: {found.Count}, fewer than the {allowed} allowed ({why}): lower its count in {nameof(SingleOpponentGuardTests)}.");
        }
        foreach (var gone in Allowed.Keys.Where(f => !seen.Contains(f)))
            problems.Add($"{gone}: no longer names an opponent (or is gone): remove it from {nameof(SingleOpponentGuardTests)}.");
        problems.Distinct().Should().BeEmpty();
    }

    [Fact]
    public void NoProductionCodeFindsTheOpponentByPosition()
    {
        var offenders = Production()
            .SelectMany(f => ByPosition.Matches(f.Code).Select(m => $"{f.File}: {m.Value}"))
            .ToList();
        offenders.Should().BeEmpty("who the other players are comes from the view's list (MatchView.Others, in turn order), "
            + "never from the first player who is not the viewer or from a fixed seat");
    }

    [Theory]
    [InlineData("var them = view.Opponent.ShortName;", true)]
    [InlineData("private Control _oppLands;", true)]
    [InlineData("uniform vec4 opp_a;", true)]
    [InlineData("var (opp, you) = Split();", true)]
    [InlineData("Vector2 plateOpp;", true)]
    [InlineData("$\"on your opponent's turn\"", true)]
    [InlineData("var stopped = Stop(); var opposite = 1;", false)]
    [InlineData("foreach (var other in view.Others) Show(other);", false)]
    public void TheNamePattern_CatchesEverySpelling(string code, bool caught) =>
        Named.IsMatch(code).Should().Be(caught);

    [Theory]
    [InlineData("state.Players.FirstOrDefault(p => p.Id != you)", true)]
    [InlineData("view.Others[0]", true)]
    [InlineData("view.Others.First()", true)]
    [InlineData("state.Players[1]", true)]
    [InlineData("view.Others.FirstOrDefault(p => !p.HasLost)", false)]
    [InlineData("state.Players[(seat + i) % state.Players.Count]", false)]
    public void ThePositionPattern_CatchesTheFirstOtherPlayer(string code, bool caught) =>
        ByPosition.IsMatch(code).Should().Be(caught);
}
