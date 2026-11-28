namespace Majik.Client.Session.Tests;

/// <summary>
/// Deck/seed combinations whose scripted-human game cannot complete because of an engine defect
/// (not an answerer gap). Each is skipped by <see cref="FullGameTests"/>; remove an entry once
/// the engine is fixed. Answerer gaps are fixed in <c>SimplePromptAnswerer</c>, never listed here.
/// </summary>
public static class KnownStuckGames
{
    /// <summary>
    /// Neobrand, seed 2, against every bot deck, turn 2: the opening hand holds two Chancellor of
    /// the Tangle, both revealed (CR 103.5; the human is never asked), so two delayed "add {G}"
    /// triggers fire at the human's first main phase. <c>RemoteAgent.OrderTriggersAsync</c> raises
    /// an <c>OrderTriggersCommand</c> prompt with no payload: the trigger ids the command must list
    /// in full are not on the prompt, the stack or the events, so no legal answer exists and the
    /// game cannot continue. Engine defect (prompt surface).
    /// </summary>
    public const string OrderTriggersWithoutIds =
        "Engine: OrderTriggersCommand prompt carries no trigger ids (two Chancellor of the Tangle opening-hand triggers).";

    /// <summary>(human deck, bot deck, seed) → one-line diagnosis.</summary>
    public static IReadOnlyDictionary<(string Deck, string BotDeck, int Seed), string> Entries { get; } = Build();

    public static string? Reason(string deck, string botDeck, int seed) =>
        Entries.TryGetValue((deck, botDeck, seed), out var reason) ? reason : null;

    private static Dictionary<(string, string, int), string> Build()
    {
        var entries = new Dictionary<(string, string, int), string>();
        foreach (var bot in BuiltInDecks.Names)
            entries[("Neobrand", bot, 2)] = OrderTriggersWithoutIds;
        return entries;
    }
}
