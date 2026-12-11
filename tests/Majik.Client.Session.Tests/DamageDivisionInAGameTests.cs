using System.Threading.Channels;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.Cards;
using Majik.Core.Domain.DomainEvents;
using Majik.Core.Effects;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

// The same stepper model and command used by the damage modal, driven by real seat prompts.
[Collection(EngineSessionCollection.Name)]
public sealed class DamageDivisionInAGameTests
{
    private const string Wurm = "Craw Wurm";
    private const string Bears = "Grizzly Bears";
    private const string Bob = "Bob";
    private const string Giant = "Hill Giant";
    private const string Memnite = "Memnite";
    private const string Knight = "Knight of Sorrows";

    [Fact]
    public async Task MultipleBlockers_CanPutAllDamageOnOneBlocker()
    {
        var result = await Fight([Wurm], [Bears, Giant], null,
            (_, _) => [(Bears, 6), (Giant, 0)]);

        result.Prompts.Should().ContainSingle().Which.Seat.Should().Be(Seat.Alice);
        result.Damage.Should().ContainSingle(d => d.Source == Wurm).Which.Should().Be(new Hit(Wurm, Bears, 6));
    }

    [Theory]
    [InlineData(2, 4)]
    [InlineData(6, 0)]
    public async Task Trample_CanSpillOrOverassignToABlocker(int toBlocker, int toPlayer)
    {
        var result = await Fight([Wurm], [Bears], cards => Grant(cards[Wurm], "trample"),
            (_, _) => [(Bears, toBlocker), (Bob, toPlayer)]);

        result.Prompts.Should().ContainSingle();
        result.Damage.Should().Contain(new Hit(Wurm, Bears, toBlocker));
        result.Damage.Where(d => d.Source == Wurm && d.Target == Bob).Sum(d => d.Amount).Should().Be(toPlayer);
    }

    [Fact]
    public async Task DeathtouchWithTrample_CanAssignOneToTheBlocker()
    {
        const string engineer = "Plague Engineer";
        var result = await Fight([engineer], [Bears], cards => Grant(cards[engineer], "trample"),
            (_, _) => [(Bears, 1), (Bob, 1)]);

        result.Prompts.Should().ContainSingle();
        result.Damage.Should().Contain(new Hit(engineer, Bears, 1)).And.Contain(new Hit(engineer, Bob, 1));
    }

    [Fact]
    public async Task IllegalTrample_ReopensWithAReason_AndUsesTheCorrectedDivision()
    {
        var result = await Fight([Wurm], [Bears], cards => Grant(cards[Wurm], "trample"),
            (_, revised) => revised ? [(Bears, 5), (Bob, 1)] : [(Bears, 1), (Bob, 5)]);

        result.Prompts.Should().Equal(new Asked(Wurm, Seat.Alice, false), new Asked(Wurm, Seat.Alice, true));
        result.Damage.Where(d => d.Source == Wurm).Should().BeEquivalentTo(
            new[] { new Hit(Wurm, Bears, 5), new Hit(Wurm, Bob, 1) });
    }

    [BandingCombatFact]
    public async Task FlankingPastAMarkedIndestructibleBlocker_BothDivisionsCanBeSubmitted()
    {
        foreach (var toPlayer in new[] { 0, 1 })
        {
            var result = await Fight([Memnite], [Bears], cards =>
            {
                Grant(cards[Memnite], "flanking");
                Grant(cards[Memnite], "trample");
                Grant(cards[Bears], "indestructible");
                cards[Bears].MarkDamage(1);
            }, (_, _) => [(Bears, 1 - toPlayer), (Bob, toPlayer)]);

            result.Prompts.Should().ContainSingle();
            result.Damage.Should().ContainSingle(d => d.Source == Memnite).Which
                .Should().Be(new Hit(Memnite, toPlayer == 0 ? Bears : Bob, 1));
        }
    }

    [BandingCombatFact]
    public async Task DefendingSeat_DividesTheOpposingAttackersDamage()
    {
        var result = await Fight([Wurm], [Bears, Giant], cards => Grant(cards[Giant], "banding"),
            (_, _) => [(Bears, 6), (Giant, 0)]);

        result.Prompts.Should().ContainSingle().Which.Should().Be(new Asked(Wurm, Seat.Bob, false));
        result.Damage.Should().ContainSingle(d => d.Source == Wurm).Which.Should().Be(new Hit(Wurm, Bears, 6));
    }

    [BandingCombatFact]
    public async Task ReopenedDivision_ShowsReasonAndAcceptsEditsFromTheNewSuggestions()
    {
        var result = await Fight([Wurm, Bears], [Knight, Memnite], cards =>
        {
            Grant(cards[Wurm], "trample");
            Grant(cards[Wurm], "banding");
        }, (prompt, revised) => prompt.SourceCardName switch
        {
            Wurm when !revised => [(Knight, 1), (Memnite, 1), (Bob, 4)],
            Wurm => [(Knight, 3), (Memnite, 0), (Bob, 3)],
            Bears => [(Knight, 0), (Memnite, 2)],
            _ => [],
        });

        foreach (var source in new[] { Wurm, Bears })
            result.Prompts.Where(p => p.Source == source).Should().Equal(
                new Asked(source, Seat.Alice, false), new Asked(source, Seat.Alice, true));
        result.Damage.Should().Contain(new Hit(Wurm, Knight, 3)).And.Contain(new Hit(Wurm, Bob, 3))
            .And.Contain(new Hit(Bears, Memnite, 2));
    }

    private sealed record Hit(string Source, string Target, int Amount);
    private sealed record Asked(string Source, int Seat, bool Revised);

    private static async Task<(List<Asked> Prompts, List<Hit> Damage)> Fight(
        string[] attackers, string[] blockers, Action<Dictionary<string, Permanent>>? configure,
        Func<DamageDivisionPrompt, bool, (string Target, int Amount)[]> choose)
    {
        var placed = new Dictionary<string, Permanent>(StringComparer.Ordinal);
        var queue = Channel.CreateUnbounded<PromptDto>();
        var hits = new List<Hit>();
        IDisposable? subscription = null;
        var hooks = new SessionTestHooks(
            ConfigureFacade: facade =>
            {
                Place(Seat.Alice, attackers);
                Place(Seat.Bob, blockers);
                using (facade.SeatsAsSetUp[Seat.Alice].Game!.EnterScope())
                    configure?.Invoke(placed);
                facade.EventBus.Subscribe<CombatDamageDealtEvent>(e =>
                    hits.Add(new Hit(e.Source.Name, e.TargetCard?.Name ?? e.TargetPlayer!.Name, e.Amount)));
                subscription = facade.SubscribePrompts(p => queue.Writer.TryWrite(p));

                void Place(int seat, string[] names)
                {
                    PlacedGame.Place(facade, seat, names.Select(name => (name, ZoneType.Battlefield)).ToArray());
                    foreach (var card in facade.SeatsAsSetUp[seat].Zones.Battlefield.GetCards().OfType<Permanent>())
                        placed.Add(card.Name, card);
                }
            },
            DeckCards: Seat.Cards([.. attackers, .. Enumerable.Repeat("Wastes", 60 - attackers.Length)],
                [.. blockers, .. Enumerable.Repeat("Wastes", 60 - blockers.Length)]));
        await using var host = GameHost.Start(new GameHostOptions(
            [new SeatOptions("Alice", "Burn"), new SeatOptions(Bob, "Burn")], Seed: 1, MaxTurns: 1, FirstSeat: Seat.Alice), hooks);
        using var prompts = subscription;
        IGameSession[] sessions = [host.SessionFor(Seat.Alice), host.SessionFor(Seat.Bob)];
        var probes = sessions.Select(s => new SessionProbe(s)).ToArray();
        var defenderId = sessions[Seat.Bob].ViewerId;
        var passive = new SimplePromptAnswerer(AnswerPolicy.Passive);
        var asked = new List<Asked>();
        using var deadline = new CancellationTokenSource(SessionProbe.DefaultTimeout);

        while (true)
        {
            var raw = await queue.Reader.ReadAsync(deadline.Token);
            var seat = Array.FindIndex(sessions, session => session.ViewerId == raw.PlayerId);
            seat.Should().BeGreaterThanOrEqualTo(0);
            probes[seat].NextPrompt().Prompt.Should().BeSameAs(raw);
            var state = sessions[seat].GetState()!;
            var prompt = PromptClassifier.Classify(raw);
            var view = MatchViewBuilder.Build(state, raw.PlayerId, prompt);
            if (view.Phase == "PostCombatMain") return (asked, hits);

            var command = prompt switch
            {
                AttackersPrompt when seat == Seat.Alice => Intents.Attack(attackers.Select(a => Declare(a))),
                BlockersPrompt when seat == Seat.Bob => Intents.Block(blockers.Select(b =>
                    new BlockerDeclarationDto(placed[b].InstanceId, placed[attackers[0]].InstanceId))),
                DamageDivisionPrompt damage => Divide(damage, seat),
                _ => passive.Answer(raw, state),
            };
            var result = await sessions[seat].SubmitAsync(command);
            result.Accepted.Should().BeTrue(result.RejectionReason);
        }

        AttackerDeclarationDto Declare(string name)
        {
            var declaration = new AttackerDeclarationDto(placed[name].InstanceId, defenderId);
            if (attackers.Length > 1)
                BandingCombatFactAttribute.Band!.SetValue(declaration, 1);
            return declaration;
        }

        GameCommand Divide(DamageDivisionPrompt prompt, int seat)
        {
            var split = new DamageSplit(prompt);
            split.Amounts.Should().Equal(prompt.Raw.DamageDivisionView!.Targets.Select(t => t.SuggestedAmount!.Value));
            split.CanConfirm.Should().BeTrue();

            var revised = prompt.Raw.Label?.Contains("Revise", StringComparison.Ordinal) == true;
            if (revised) prompt.Text.Should().Be(prompt.Raw.Label).And.Contain("short of lethal damage");
            if (prompt.Notice is { } notice)
            {
                notice.Should().Contain("not a legal assignment of combat damage");
                revised = true;
            }
            asked.Add(new Asked(prompt.SourceCardName, seat, revised));
            var answer = choose(prompt, revised).ToDictionary(a => a.Target, a => a.Amount);
            if (answer.Count > 0)
            {
                var amounts = prompt.Targets.Select(t => answer[t.Name]).ToArray();
                for (var i = 0; i < amounts.Length; i++)
                    while (split.Amounts[i] > amounts[i])
                        if (!split.Decrease(i)) throw new InvalidOperationException($"Cannot decrease {prompt.Targets[i].Name}.");
                for (var i = 0; i < amounts.Length; i++)
                    while (split.Amounts[i] < amounts[i])
                        if (!split.Increase(i)) throw new InvalidOperationException($"Cannot increase {prompt.Targets[i].Name}.");
            }
            split.CanConfirm.Should().BeTrue();
            return split.Command();
        }

    }

    private static void Grant(Permanent creature, string keyword) =>
        creature.ActiveEffects!.Register(AbilityEffects.GrantUntilEndOfTurn(creature, keyword));
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class BandingCombatFactAttribute : FactAttribute
{
    internal static readonly System.Reflection.PropertyInfo? Band = typeof(AttackerDeclarationDto).GetProperty("Band");

    public BandingCombatFactAttribute()
    {
        // Either part of #5576 reaching engine main activates these contracts. If only one
        // part lands, the resulting failures call out the missing part in the client CI run.
        if (Band == null && typeof(Majik.Core.Combat.CombatDamageChoice).GetProperty("PromptNote") == null)
            Skip = "Requires the combat changes in Majik-Gaming/majik#5576.";
    }
}
