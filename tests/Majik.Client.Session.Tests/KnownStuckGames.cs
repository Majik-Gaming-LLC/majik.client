namespace Majik.Client.Session.Tests;

/// <summary>
/// Deck/seed combinations whose scripted-human game cannot complete because of an engine defect
/// (not an answerer gap). Each is skipped by <see cref="FullGameTests"/>; remove an entry once
/// the engine is fixed. Answerer gaps are fixed in <c>SimplePromptAnswerer</c>, never listed here.
/// <para>Empty today. (The 25 Neobrand seed-2 games once listed here, stuck on an order-triggers
/// prompt that carried no trigger ids, run since the engine ships <c>PromptDto.TriggerOptions</c>.)</para>
/// </summary>
public static class KnownStuckGames
{
    /// <summary>(human deck, bot deck, seed) → one-line diagnosis.</summary>
    public static IReadOnlyDictionary<(string Deck, string BotDeck, int Seed), string> Entries { get; } = Build();

    public static string? Reason(string deck, string botDeck, int seed) =>
        Entries.TryGetValue((deck, botDeck, seed), out var reason) ? reason : null;

    private static Dictionary<(string, string, int), string> Build() => new();
}
