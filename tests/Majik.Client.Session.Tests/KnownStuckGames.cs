using Majik.Client.Session.Scripting;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Deck/seed/policy combinations whose scripted-human game cannot complete because of an engine
/// defect (not an answerer gap). Each is skipped by <see cref="FullGameTests"/>; remove an entry
/// once the engine is fixed. Answerer gaps are fixed in <c>SimplePromptAnswerer</c>, never listed here.
/// <para>No game is listed today: every deck pair, seed and policy completes.</para>
/// </summary>
public static class KnownStuckGames
{
    /// <summary>
    /// Engine defects that strike games which are <b>not</b> reproducible per seed. Since engine
    /// 4229372a / e92ff1d4 random rules choices come from the game's seeded RNG and the bot's greedy
    /// attack pass always completes, but its deep combat pass is still Stopwatch-bounded (its answer
    /// is used only when it finished), so under heavy load (the suite runs eight shards in parallel)
    /// a game can still diverge from its seed. A given (deck, bot deck, seed) can hit one of these on
    /// one run and complete on the next, so they cannot be keyed like <see cref="Entries"/>. A game that fails with one of these signatures is reported in the test
    /// output and not failed; any other failure still fails.
    /// </summary>
    public static IReadOnlyList<(string[] Signature, string Reason)> IntermittentFaults { get; } =
    [
        // Empty since engine d8a8563a: Drown in the Loch with no choosable mode now offers
        // CancelCastCommand and the scripted player takes the cast back (CR 601.2). Add an entry
        // only with the exact failure text and a repro.
    ];

    /// <summary>The reason a full-game failure message matches a known intermittent engine defect, or null.</summary>
    public static string? IntermittentFault(string failureMessage) =>
        IntermittentFaults.FirstOrDefault(f => f.Signature.All(s => failureMessage.Contains(s, StringComparison.Ordinal))).Reason;

    /// <summary>(human deck, bot deck, seed, answerer policy) → one-line diagnosis.</summary>
    public static IReadOnlyDictionary<(string Deck, string BotDeck, int Seed, AnswerPolicy Policy), string> Entries { get; } = Build();

    public static string? Reason(string deck, string botDeck, int seed, AnswerPolicy policy) =>
        Entries.TryGetValue((deck, botDeck, seed, policy), out var reason) ? reason : null;

    private static Dictionary<(string, string, int, AnswerPolicy), string> Build()
    {
        var entries = new Dictionary<(string, string, int, AnswerPolicy), string>();
        // Empty since engine f5be5208, which fixed the four defects once listed here (land
        // creatures refused as attackers, repeated trigger ids, Drown in the Loch's destroy mode
        // without a target, Skateboard tapping a tapped target). Add an entry only with the
        // exact current failure and a repro:
        // entries.Add((deck, botDeck, seed, AnswerPolicy.Active), "Engine: <failure>");

        return entries;
    }
}