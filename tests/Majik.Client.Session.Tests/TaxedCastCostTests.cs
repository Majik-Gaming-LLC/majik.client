using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Core.Api.Commands;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Engine #3833 (CR 601.2f): with a tax on the battlefield, a cast option's cost is the true total
/// and the mana prompt that follows asks exactly that. The bot has Thalia, Guardian of Thraben
/// (noncreature spells cost {1} more) and Trinisphere (a spell costs at least {3}) on the
/// battlefield; the human casts Lightning Bolt, Lava Spike and an evoked Endurance (its evoke costs
/// no mana, so under Thalia and Trinisphere it asks for {3}).
/// </summary>
[Collection(EngineSessionCollection.Name)]
public sealed class TaxedCastCostTests
{
    [Fact]
    public async Task UnderATax_TheOptionsCost_IsWhatTheManaPromptAsks()
    {
        await using var game = PlacedGame.Start(
            [
                ("Lightning Bolt", ZoneType.Hand), ("Lava Spike", ZoneType.Hand),
                // The second Endurance is the green card the first one's evoke exiles.
                ("Endurance", ZoneType.Hand), ("Endurance", ZoneType.Hand),
                .. Enumerable.Repeat(("Mountain", ZoneType.Battlefield), 9),
            ],
            [("Thalia, Guardian of Thraben", ZoneType.Battlefield), ("Trinisphere", ZoneType.Battlefield)]);
        var costs = new CastCostCheck();
        var toCast = new Queue<(string Card, string Kind)>([("Lightning Bolt", "Normal"), ("Lava Spike", "Normal"), ("Endurance", "Evoke")]);

        while (true)
        {
            var m = game.Next();
            // A main phase with an empty stack: the only time Lava Spike, a sorcery, can be cast.
            var resting = m.Model is PriorityPrompt && m.View.Stack.Count == 0 && (m.View.Phase ?? "").Contains("Main", StringComparison.Ordinal);
            if (resting && toCast.Count == 0) break;
            var command = game.Passive(m);
            if (resting && m.Model is PriorityPrompt p)
            {
                var (name, kind) = toCast.Dequeue();
                var card = m.View.You.Hand.First(c => c.Name == name).InstanceId;
                command = Intents.Cast(card, p.OptionsFor(card).Single(o => o.Kind == kind).Id);
            }
            else if (m.Model is TargetsPrompt t && t.CandidateIds.Contains(m.View.Others.Single().Id))
            {
                command = Intents.Targets([m.View.Others.Single().Id]);
            }
            var names = m.State.Players.SelectMany(s => new[] { s.Hand, s.Battlefield, s.Graveyard, s.Exile }.SelectMany(z => z.Cards))
                .Where(c => c.InstanceId != Guid.Empty).GroupBy(c => c.InstanceId).ToDictionary(g => g.Key, g => g.First().Name);
            costs.Saw(m.Prompt, command, m.State, id => names.GetValueOrDefault(id, "?"));
            await game.SubmitAsync(command);
        }

        costs.Mismatches.Should().BeEmpty("the cost a cast option shows is what its mana prompt asks (engine #3833)");
        costs.Matches.Keys.Should().Equal(
            "Endurance (Evoke): {3} (printed ?)",
            "Lava Spike: {2}{R} (printed {R})",
            "Lightning Bolt: {2}{R} (printed {R})");
        costs.Taxed.Should().Be(2);
    }
}
