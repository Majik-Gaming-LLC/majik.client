using System.Reflection;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.Cards;
using Majik.Core.Players;
using Majik.Core.Zones;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>#114 with the real engine: the ability menu of an earthbended land that has the four
/// abilities Agatha's Soul Cauldron lends from Yawgmoth, Thran Physician and Walking Ballista (both
/// exiled with it in the game: CR 613.1f, 607.2a), and of Grist, the Hunger Tide at 3 loyalty.
/// The position starts with the Cauldron, Grist and lands on the battlefield, Yawgmoth and Ballista in
/// the graveyard and Badgermole Cub in hand; the scripted human casts the Cub (earthbend 1 on a
/// Forest) and activates the Cauldron on each card over two turns, putting its counter on the Forest.
/// The menu is built from the engine's own snapshot and priority prompt.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class AbilityMenuInAGameTests(ITestOutputHelper output)
{
    private const string Yawgmoth = "Yawgmoth, Thran Physician";
    private const string Ballista = "Walking Ballista";
    private const string Cauldron = "Agatha's Soul Cauldron";
    private const string Grist = "Grist, the Hunger Tide";
    private const string Cub = "Badgermole Cub";

    [Fact]
    public async Task EarthbendedLand_ShowsAllFourLentAbilitiesWithSources_AndGristOneGreyedLoyaltyRow()
    {
        var deck = new[] { Cauldron, Grist, Yawgmoth, Ballista, Cub, "Forest", "Forest", "Forest", "Swamp", "Swamp" }
            .Concat(Enumerable.Repeat("Wastes", 50)).ToList();
        var hooks = new SessionTestHooks(
            ConfigureFacade: f =>
            {
                var alice = f.Alice;
                foreach (var name in new[] { Cauldron, Grist, "Forest", "Forest", "Forest", "Swamp", "Swamp" })
                    Place(f, alice, name, ZoneType.Battlefield);
                Place(f, alice, Yawgmoth, ZoneType.Graveyard);
                Place(f, alice, Ballista, ZoneType.Graveyard);
                Place(f, alice, Cub, ZoneType.Hand);
            },
            AliceDeckCards: deck,
            BobDeckCards: Enumerable.Repeat("Wastes", 60).ToList());
        var options = new LocalGameOptions("Scripted human", "Yawg", "Burn", 1, MaxTurns: 8, FirstSeat: Seat.Alice);
        await using var session = LocalGameSession.Start(options, hooks);
        var fallback = new SimplePromptAnswerer(AnswerPolicy.Passive);
        var cards = CardInfoService.Shared;
        IReadOnlyList<AbilityMenuRow>? landRows = null, gristRows = null;
        var stop = DateTime.UtcNow + TimeSpan.FromSeconds(90);

        while (landRows == null && DateTime.UtcNow < stop)
        {
            if (!session.TryDequeue(out var message))
            {
                await session.WaitForMessageAsync(TimeSpan.FromMilliseconds(250));
                continue;
            }
            if (message is EndedMessage ended) throw new InvalidOperationException($"the game ended first: {ended.Outcome} {ended.FaultText}");
            if (message is not PromptMessage { Prompt: var prompt }) continue;
            var state = session.GetState()!;
            var model = PromptClassifier.Classify(prompt);
            var view = MatchViewBuilder.Build(state, prompt.PlayerId, model);
            GameCommand command = fallback.Answer(prompt, state);
            if (model is PriorityPrompt p && view.ActivePlayerId == view.You.Id && (view.Phase ?? "").Contains("Main", StringComparison.Ordinal) && view.Stack.Count == 0)
            {
                var land = view.You.Battlefield.FirstOrDefault(c => c.Abilities.Count(a => a.GrantedFromCardName != null) == 4);
                var cub = view.You.Hand.FirstOrDefault(c => c.Name == Cub);
                var cauldron = view.You.Battlefield.First(c => c.Name == Cauldron);
                if (land != null)
                {
                    landRows = AbilityMenu.For(p, land, cards.Get(land.Name)?.OracleText);
                    var grist = view.You.Battlefield.First(c => c.Name == Grist);
                    gristRows = AbilityMenu.For(p, grist, cards.Get(Grist)?.OracleText);
                    break;
                }
                if (cub != null && p.CastableCardIds.Contains(cub.InstanceId)) command = Intents.Cast(cub.InstanceId, p.OptionsFor(cub.InstanceId).FirstOrDefault()?.Id);
                else if (p.AbilitiesOf(cauldron.InstanceId).FirstOrDefault(a => a.Kind == "Activated") is { } exile
                         && view.You.Graveyard.Any(c => c.Name is Yawgmoth or Ballista))
                    command = Intents.Activate(exile);
                else command = Intents.Pass();
            }
            else if (model is TargetsPrompt t && t.Cards.Count > 0)
            {
                // The Cauldron takes Yawgmoth first, then the Ballista; earthbend and the Cauldron's
                // counter go on a Forest (the earthbended one once it is a creature).
                var pick = new[] { Yawgmoth, Ballista, "Forest" }
                    .Select(n => t.Cards.Where(c => c.Name == n).OrderByDescending(c => c.Types.Contains("Creature")).FirstOrDefault())
                    .FirstOrDefault(c => c != null);
                if (pick != null) command = Intents.Targets([pick.InstanceId]);
            }
            var result = await session.SubmitAsync(command);
            if (!result.Accepted) throw new InvalidOperationException($"{command.GetType().Name} rejected: {result.RejectionReason}");
        }

        foreach (var r in (landRows ?? []).Concat(gristRows ?? []))
            output.WriteLine($"ROW [{r.Cost}] {r.Text} | from {r.From ?? "-"} | {(r.Enabled ? $"key {r.Key}" : r.Reason)}");
        landRows.Should().NotBeNull("the scripted human reaches a Forest with all four lent abilities within 8 turns");
        var lent = landRows!.Where(r => r.From != null).ToList();
        lent.Select(r => r.From).Should().BeEquivalentTo([Yawgmoth, Yawgmoth, Ballista, Ballista]);
        lent.Should().OnlyContain(r => r.Text.Length > 0 && !r.Text.StartsWith("Activate", StringComparison.Ordinal));
        lent.Select(r => r.Cost).Should().Contain(["Pay 1 life, Sacrifice another creature", "{B}{B}, Discard a card", "{4}", "Remove a +1/+1 counter"]);
        lent.Should().OnlyContain(r => r.Enabled || r.Reason != null, "a greyed row says why");
        lent.Select(r => (r.Cost, r.Text, r.From)).Distinct().Should().HaveCount(4, "no two rows read the same");

        gristRows.Should().NotBeNull();
        gristRows!.Select(r => r.Cost).Should().Equal("+1", "−2", "−5");
        gristRows.Should().OnlyContain(r => r.IsLoyalty && r.Text.Length > 20, "each row is its printed ability text");
        gristRows.Count(r => !r.Enabled).Should().Be(1, "at 3 loyalty only the −5 can't be paid (CR 606.5)");
        gristRows.Single(r => !r.Enabled).Should().Match<AbilityMenuRow>(r => r.Cost == "−5" && r.Reason == "Not enough loyalty");
    }

    // A starting position (the engine harness's StartingPosition, through reflection: its members are
    // internal to the engine): the card leaves the library and is placed, not moved, so nothing
    // triggers; a permanent is under Alice's control and not summoning sick.
    private static void Place(GameFacade facade, Player p, string name, ZoneType to)
    {
        var card = p.Zones.Library.GetCards().First(c => c.Name == name);
        p.Zones.Library.RemoveCard(card);
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        if (to == ZoneType.Battlefield) typeof(Card).GetProperty("Controller", Any)!.SetValue(card, p);
        typeof(Card).GetMethod("BeginCommit", Any)!.Invoke(card, null);
        try
        {
            var zone = p.Zones.GetZone(to);
            zone.GetType().GetMethod("Place", Any, [typeof(ICard), typeof(int?)])!.Invoke(zone, [card, null]);
        }
        finally { typeof(Card).GetMethod("EndCommit", Any)!.Invoke(card, null); }
        if (to == ZoneType.Battlefield && card is Permanent permanent)
        {
            typeof(Permanent).GetMethod("MarkEnteredBattlefield", Any)!.Invoke(permanent, null);
            typeof(Permanent).GetProperty("HasSummoningSickness", Any)!.SetValue(permanent, false);
        }
        facade.Triggers.BindCard(card);
    }
}
