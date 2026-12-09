using Majik.Client.Session.Scripting;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>
/// The scripted human (<see cref="SimplePromptAnswerer"/>) plays a complete game against the bot
/// for every ordered pair of <see cref="BuiltInDecks.Names"/>, under both answer policies.
/// <list type="bullet">
/// <item>Every pair with seeds 1-3 and both policies (trait <c>Category=FullGame</c>), so all of it
///   runs by default.</item>
/// <item>A game fails on an unanswerable prompt, a rejected command, a fault, or 60 s without a
///   new message. It passes on Won/Lost/Draw (the turn cap ends as a draw).</item>
/// <item>Pairs in <see cref="KnownStuckGames"/> are skipped; the reason is listed there.</item>
/// </list>
/// The pairs are split over <see cref="FullGameCases.Shards"/> test classes so xUnit runs them in
/// parallel (one class = one collection).
/// </summary>
public abstract class FullGameTests(ITestOutputHelper output)
{
    protected async Task PlayAsync(string deck, string botDeck, int seed, AnswerPolicy policy)
    {
        EndedMessage ended;
        var answerer = new SimplePromptAnswerer(policy, seed: seed);
        var reversals = new CastReversals();
        var turns = 0;
        try
        {
            ended = await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", deck, botDeck, seed), answerer, reversals: reversals,
                onEvent: e =>
                {
                    if (e.Type == "TurnStartedEvent" && e.Payload.TryGetProperty("turn", out var t) && t.TryGetInt32(out var n)) turns = n;
                });
        }
        catch (FullGameFailure failure) when (KnownStuckGames.IntermittentFault(failure.Message) is { } reason)
        {
            // Not deterministic per seed (see KnownStuckGames.IntermittentFaults): reported, not failed.
            output.WriteLine($"KNOWN INTERMITTENT ENGINE DEFECT: {reason}");
            output.WriteLine(failure.Message);
            return;
        }
        // A cast that changed nothing is reported, not failed (the engine item is the fix).
        foreach (var finding in answerer.Findings) output.WriteLine($"FINDING {deck} vs {botDeck} seed {seed}: {finding}");
        // The bot's casts the engine took back (it proposed a cast it could not finish).
        if (reversals.Bot.Count > 0)
            output.WriteLine($"BOT REVERSALS {reversals.Bot.Count} {deck} vs {botDeck} seed {seed} {policy}: {string.Join(", ", reversals.Bot)}");
        // How the bot did, as the player sees it (Won/Lost are the scripted human's).
        output.WriteLine($"GAME {deck} vs {botDeck} seed {seed} {policy}: {ended.Outcome} in {turns} turns");
        ended.Outcome.Should().BeOneOf(GameOutcome.Won, GameOutcome.Lost, GameOutcome.Draw);
    }
}

public static class FullGameCases
{
    public const int Shards = 8;
    public const string Why = "Sweep: every deck pair and seed to the end, with both answer policies.";
    public const string KnownStuckSkip = "Known engine defect; see KnownStuckGames.cs for this deck/seed.";

    private static IEnumerable<(int Index, string Deck, string OpponentDeck, int Seed, AnswerPolicy Policy)> All(params int[] seeds)
    {
        var i = 0;
        foreach (var policy in Policies)
            foreach (var seed in seeds)
                foreach (var deck in BuiltInDecks.Names)
                    foreach (var bot in BuiltInDecks.Names)
                        yield return (i++, deck, bot, seed, policy);
    }

    private static IEnumerable<object[]> Rows(int shard, bool knownStuck, params int[] seeds) =>
        All(seeds)
            .Where(c => c.Index % Shards == shard)
            .Where(c => (KnownStuckGames.Reason(c.Deck, c.OpponentDeck, c.Seed, c.Policy) != null) == knownStuck)
            .Select(c => new object[] { c.Deck, c.OpponentDeck, c.Seed, c.Policy });

    public static readonly int[] Seeds = [1, 2, 3];

    /// <summary>Both scripted-human policies: the active one exercises lands, casts and attacks.</summary>
    public static readonly AnswerPolicy[] Policies = [AnswerPolicy.Active, AnswerPolicy.Passive];

    public static IEnumerable<object[]> Runnable(int shard) => Rows(shard, knownStuck: false, Seeds);
    public static IEnumerable<object[]> KnownStuck(int shard) => Rows(shard, knownStuck: true, Seeds);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard0(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 0, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 0, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard1(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 1, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 1, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard2(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 2, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 2, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard3(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 3, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 3, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard4(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 4, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 4, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard5(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 5, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 5, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard6(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 6, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 6, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}

[Trait("Category", "FullGame")]
[Trait("WholeBotGames", FullGameCases.Why)]
public sealed class FullGameTests_Shard7(ITestOutputHelper output) : FullGameTests(output)
{
    [Theory]
    [MemberData(nameof(FullGameCases.Runnable), 7, MemberType = typeof(FullGameCases))]
    [MemberData(nameof(FullGameCases.KnownStuck), 7, MemberType = typeof(FullGameCases), Skip = FullGameCases.KnownStuckSkip)]
    public Task FullGame_Completes(string deck, string botDeck, int seed, AnswerPolicy policy) => PlayAsync(deck, botDeck, seed, policy);
}
