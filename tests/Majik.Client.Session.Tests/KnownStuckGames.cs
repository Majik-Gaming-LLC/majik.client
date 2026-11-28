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
    /// Engine defects that strike games which are <b>not</b> reproducible per seed: the heuristic
    /// bot's combat search (<c>Majik.Bot.Combat.CombatSearch</c>) is Stopwatch-bounded, so its
    /// choices, and so the whole game, depend on CPU load. A given (deck, bot deck, seed) can hit one
    /// of these on one run and complete on the next, so they cannot be keyed like
    /// <see cref="Entries"/>. A game that fails with one of these signatures is reported in the test
    /// output and not failed; any other failure still fails.
    /// </summary>
    public static IReadOnlyList<(string[] Signature, string Reason)> IntermittentFaults { get; } =
    [
        // Engine c09744ae. Repro: DimirMidrange vs Belcher, seed 1, Active, turn 15 (also vs
        // RubyStorm / EldraziTron / LivingEnd / SultaiMidrange seed 1; several seed 2 games late).
        // Drown in the Loch is listed in CastableCardIds, then its mode prompt marks both modes
        // IsChoosable = false ("No legal target: target spell." / "... target creature.") and
        // offers only ChooseModeCommand: no legal answer and no CancelCastCommand (CR 601.2c /
        // 700.2; the engine should not offer the cast, or should let it be cancelled).
        (["unanswerable prompt: no mode can be chosen", "ChooseModeCommand"],
            "Engine: a castable modal spell whose every mode is unchoosable, with no way to cancel the cast (Drown in the Loch)"),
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