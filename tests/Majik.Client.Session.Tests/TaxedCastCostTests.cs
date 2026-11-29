using Majik.Client.Session.Scripting;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Engine #3833 (CR 601.2f): with a tax on the battlefield, a cast option's cost is the true total
/// and the mana prompt that follows asks exactly that. Neither of the owner's 75s has a taxing
/// card, so this plays real games against a bot deck of Thalia, Guardian of Thraben (noncreature
/// spells cost {1} more) and Trinisphere (a spell costs at least {3}); the human casts Lightning
/// Bolt, Lava Spike and Endurance (its evoke costs no mana, so under Trinisphere it asks for {3}).
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class TaxedCastCostTests(ITestOutputHelper output)
{
    private static readonly string[] Human =
    [
        .. Enumerable.Repeat("Mountain", 12), .. Enumerable.Repeat("Forest", 12),
        .. Enumerable.Repeat("Lightning Bolt", 12), .. Enumerable.Repeat("Lava Spike", 12), .. Enumerable.Repeat("Endurance", 12),
    ];

    private static readonly string[] Taxer =
    [
        .. Enumerable.Repeat("Plains", 28), .. Enumerable.Repeat("Thalia, Guardian of Thraben", 16), .. Enumerable.Repeat("Trinisphere", 16),
    ];

    [Fact]
    public async Task UnderATax_TheOptionsCost_IsWhatTheManaPromptAsks()
    {
        var costs = new CastCostCheck();
        for (var seed = 1; seed <= 20 && !(costs.Taxed >= 3 && costs.Matches.Keys.Any(k => k.StartsWith("Endurance (Evoke): {3}", StringComparison.Ordinal))); seed++)
        {
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Burn", "Burn", seed, MaxTurns: 12),
                new SimplePromptAnswerer(AnswerPolicy.Active),
                answeredWithState: (prompt, command, state) =>
                {
                    var names = state.Players.SelectMany(p => new[] { p.Hand, p.Battlefield, p.Graveyard, p.Exile }.SelectMany(z => z.Cards))
                        .Where(c => c.InstanceId != Guid.Empty).GroupBy(c => c.InstanceId).ToDictionary(g => g.Key, g => g.First().Name);
                    costs.Saw(prompt, command, state, id => names.GetValueOrDefault(id, "?"));
                },
                hooks: new SessionTestHooks(AliceDeckCards: Human, BobDeckCards: Taxer));
        }
        foreach (var (pair, n) in costs.Matches) output.WriteLine($"{n,4}  {pair}");
        foreach (var m in costs.Mismatches) output.WriteLine($"COST MISMATCH {m}");
        costs.Mismatches.Should().BeEmpty("the cost a cast option shows is what its mana prompt asks (engine #3833)");
        costs.Taxed.Should().BePositive("a game must reach a cast under Thalia or Trinisphere");
        costs.Matches.Keys.Should().Contain(k => k.StartsWith("Endurance (Evoke): {3}", StringComparison.Ordinal),
            "a free evoke under Trinisphere asks for {3} (engine #3833)");
    }
}
