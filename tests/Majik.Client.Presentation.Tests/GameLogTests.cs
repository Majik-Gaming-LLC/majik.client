using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using static Majik.Client.Presentation.Tests.Fixtures;

namespace Majik.Client.Presentation.Tests;

/// <summary>One test per event type the log formats from its payload (engine e3be9ba0 shapes).
/// The viewer is "You" with second-person verbs; the opponent goes by name ("Bot").</summary>
public class GameLogTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Bot = Guid.NewGuid();

    private readonly FakeSession _session = new(Me);
    private readonly MatchViewModel _vm;
    private readonly Majik.Core.Api.Dtos.CardSnapshotDto _guide = Creature("Goblin Guide", 2, 2);
    private readonly Majik.Core.Api.Dtos.CardSnapshotDto _swiftspear = Creature("Monastery Swiftspear", 1, 2);
    private readonly Majik.Core.Api.Dtos.CardSnapshotDto _mountain = Land("Mountain");

    public GameLogTests()
    {
        _session.State = State(Me, Player(Me, "Alice", battlefield: Zone(_swiftspear)), Player(Bot, "Bot — Burn", battlefield: Zone(_guide, _mountain)));
        _vm = new MatchViewModel(_session, CardInfoService.Shared);
    }

    private IReadOnlyList<string> Visible(params (string Type, object Payload)[] events)
    {
        var before = _vm.Log.Count;
        foreach (var (type, payload) in events) _session.Event(type, payload);
        _vm.Pump();
        return _vm.Log.Skip(before).Where(l => !l.IsMinor).Select(l => l.Text).ToList();
    }

    private string Line(string type, object payload) => Visible((type, payload)).Single();

    [Fact]
    public void ManaAbility_FoldsTheTapBeforeIt_IntoOneLine()
    {
        Visible(
            ("PermanentTappedEvent", new { permanentId = _mountain.InstanceId, permanentName = "Mountain", controllerId = Bot, causedById = Bot }),
            ("ManaAbilityActivatedEvent", new { playerId = Bot, sourceId = _mountain.InstanceId, sourceName = "Mountain", mana = "{R}" }))
            .Should().Equal("Bot taps Mountain for {R}");
        _vm.Log.Should().HaveCount(2, "the tap line is kept, folded (minor)");
    }

    [Fact]
    public void ConsecutiveManaAbilitiesOfOnePayment_ReadAsOneLine()
    {
        var vents = Guid.NewGuid();
        var mountain = Guid.NewGuid();
        Visible(
            ("PermanentTappedEvent", new { permanentId = vents, permanentName = "Steam Vents", controllerId = Me, causedById = Me }),
            ("ManaAbilityActivatedEvent", new { playerId = Me, sourceId = vents, sourceName = "Steam Vents", mana = "{U}" }),
            ("PermanentTappedEvent", new { permanentId = mountain, permanentName = "Mountain", controllerId = Me, causedById = Me }),
            ("ManaAbilityActivatedEvent", new { playerId = Me, sourceId = mountain, sourceName = "Mountain", mana = "{R}" }))
            .Should().Equal("You tap Steam Vents and Mountain for {U}{R}");
    }

    [Fact]
    public void ManaLinesSeparatedByAnotherLine_StaySeparate()
    {
        var stack = Guid.NewGuid();
        Visible(
            ("ManaAbilityActivatedEvent", new { playerId = Me, sourceId = Guid.NewGuid(), sourceName = "Mountain", mana = "{R}" }),
            ("SpellCastEvent", new { stackId = stack, controllerId = Me, kind = "Spell", description = "Lava Dart", cardId = Guid.NewGuid(), cardName = "Lava Dart" }),
            ("ManaAbilityActivatedEvent", new { playerId = Me, sourceId = Guid.NewGuid(), sourceName = "Steam Vents", mana = "{U}" }))
            .Should().Equal("You cast Lava Dart for {R}", "You activate Steam Vents for {U}");
    }

    [Fact]
    public void ACastAndItsPayment_AreOneLine()
    {
        var mountain = Guid.NewGuid();
        Visible(
            ("PermanentTappedEvent", new { permanentId = mountain, permanentName = "Mountain", controllerId = Bot, causedById = Bot }),
            ("ManaAbilityActivatedEvent", new { playerId = Bot, sourceId = mountain, sourceName = "Mountain", mana = "{R}" }),
            ("CardMovedEvent", new { cardId = Guid.NewGuid(), cardName = "Goblin Guide", ownerId = Bot, from = "Hand", to = "Stack" }),
            ("SpellCastEvent", new { stackId = Guid.NewGuid(), controllerId = Bot, kind = "Spell", description = "Goblin Guide", cardName = "Goblin Guide" }))
            .Should().Equal("Bot casts Goblin Guide for {R}");
    }

    [Fact]
    public void ACastWithPaymentAndTargets_ReadsInOrder()
    {
        var stack = Guid.NewGuid();
        Visible(
            ("ManaAbilityActivatedEvent", new { playerId = Bot, sourceId = Guid.NewGuid(), sourceName = "Mountain", mana = "{R}" }),
            ("SpellCastEvent", new { stackId = stack, controllerId = Bot, kind = "Spell", description = "Lightning Bolt", cardName = "Lightning Bolt" }),
            ("TargetsChosenEvent", new { stackId = stack, targets = new[] { new { id = Me, kind = "Player" } } }))
            .Should().Equal("Bot casts Lightning Bolt for {R} targeting you");
    }

    [Fact]
    public void Mana_FromAnEarlierPriorityWindow_IsNotFoldedIntoACast() =>
        Visible(
            ("ManaAbilityActivatedEvent", new { playerId = Bot, sourceId = Guid.NewGuid(), sourceName = "Mountain", mana = "{R}" }),
            ("PriorityPassedEvent", new { playerId = Bot }),
            ("SpellCastEvent", new { stackId = Guid.NewGuid(), controllerId = Bot, kind = "Spell", description = "Shock", cardName = "Shock" }))
            .Should().Equal("Bot activates Mountain for {R}", "Bot casts Shock");

    [Fact]
    public void APermanentSpellResolvingAndEntering_IsOneLine()
    {
        var guide = Guid.NewGuid();
        Visible(
            ("StackObjectResolvedEvent", new { stackId = Guid.NewGuid(), controllerId = Bot, kind = "Spell", description = "Goblin Guide" }),
            ("CardMovedEvent", new { cardId = guide, cardName = "Goblin Guide", ownerId = Bot, from = "Stack", to = "Battlefield" }))
            .Should().Equal("Goblin Guide enters the battlefield");
    }

    [Fact]
    public void APermanentSpellEnteringThenResolving_IsOneLine() =>
        Visible(
            ("CardMovedEvent", new { cardId = Guid.NewGuid(), cardName = "Goblin Guide", ownerId = Bot, from = "Stack", to = "Battlefield" }),
            ("StackObjectResolvedEvent", new { stackId = Guid.NewGuid(), controllerId = Bot, kind = "Spell", description = "Goblin Guide" }))
            .Should().Equal("Goblin Guide enters the battlefield");

    [Fact]
    public void AnInstantResolving_StillSaysSo() =>
        Visible(("StackObjectResolvedEvent", new { stackId = Guid.NewGuid(), controllerId = Bot, kind = "Spell", description = "Lightning Bolt" }))
            .Should().Equal("Lightning Bolt resolves");

    [Fact]
    public void Sections_AreChronological_WithTurnHeaders_AndNoMinorLines()
    {
        var log = new List<LogEntry>
        {
            new(1, "LibraryShuffledEvent", "You shuffle your library", false),
            new(2, "TurnStartedEvent", "Turn 1 · Your turn", false),
            new(3, "StepStartedEvent", "Upkeep", true),
            new(4, "CardMovedEvent", "Mountain enters the battlefield", false),
            new(5, "TurnStartedEvent", "Turn 2 · Bot's turn", false),
            new(6, "SpellCastEvent", "Bot casts Goblin Guide ({R})", false),
            new(7, "CardMovedEvent", "Goblin Guide enters the battlefield", false),
        };

        var sections = LogSections.Of(log);

        sections.Select(s => s.Header).Should().Equal(null, "Turn 1 · Your turn", "Turn 2 · Bot's turn");
        sections[2].Lines.Select(l => l.Text).Should().Equal("Bot casts Goblin Guide ({R})", "Goblin Guide enters the battlefield");
        sections[1].Lines.Should().ContainSingle();
        LogSections.Of(log, lastSections: 1).Single().Header.Should().Be("Turn 2 · Bot's turn");
    }

    [Fact]
    public void ALandThatEntersTapped_SaysSo_FromTheMovePayload() =>
        Visible(("CardMovedEvent", new { cardId = Guid.NewGuid(), cardName = "Steam Vents", ownerId = Me, from = "Hand", to = "Battlefield", tapped = true }))
            .Should().Equal("Steam Vents enters the battlefield tapped");

    [Fact]
    public void ATapAfterEntering_IsATap_NotEnteringTapped()
    {
        var mountain = Guid.NewGuid();
        Visible(
            ("CardMovedEvent", new { cardId = mountain, cardName = "Mountain", ownerId = Me, from = "Hand", to = "Battlefield", tapped = false }),
            ("PermanentTappedEvent", new { permanentId = mountain, permanentName = "Mountain", controllerId = Me, causedById = Me }),
            ("ManaAbilityActivatedEvent", new { playerId = Me, sourceId = mountain, sourceName = "Mountain", mana = "{R}" }))
            .Should().Equal("Mountain enters the battlefield", "You tap Mountain for {R}");
    }

    [Fact]
    public void ACancelledCast_PrintsNothing()
    {
        var solitude = Guid.NewGuid();
        var plains = Guid.NewGuid();
        Visible(
            ("CardMovedEvent", new { cardId = solitude, cardName = "Solitude", ownerId = Bot, from = "Hand", to = "Stack" }),
            ("PermanentTappedEvent", new { permanentId = plains, permanentName = "Plains", controllerId = Bot, causedById = Bot }),
            ("ManaAbilityActivatedEvent", new { playerId = Bot, sourceId = plains, sourceName = "Plains", mana = "{W}" }),
            ("CardMovedEvent", new { cardId = solitude, cardName = "Solitude", ownerId = Bot, from = "Stack", to = "Hand" }))
            .Should().BeEmpty();
        _vm.Log.Should().Contain(l => l.IsMinor && l.Text.Contains("cancelled", StringComparison.Ordinal));
    }

    [Fact]
    public void ASpellBouncedFromTheStack_AfterItWasCast_IsStillSaid()
    {
        var bolt = Guid.NewGuid();
        Visible(
            ("CardMovedEvent", new { cardId = bolt, cardName = "Lightning Bolt", ownerId = Bot, from = "Hand", to = "Stack" }),
            ("SpellCastEvent", new { stackId = Guid.NewGuid(), controllerId = Bot, kind = "Spell", description = "Lightning Bolt", cardId = bolt, cardName = "Lightning Bolt" }),
            ("CardMovedEvent", new { cardId = bolt, cardName = "Lightning Bolt", ownerId = Bot, from = "Stack", to = "Hand" }))
            .Should().Equal("Bot casts Lightning Bolt", "Lightning Bolt returns to Bot's hand");
    }

    [Fact]
    public void ATriggerOfANameEndingInS_TakesABareApostrophe() =>
        Line("StackObjectResolvedEvent", new { stackId = Guid.NewGuid(), controllerId = Bot, kind = "TriggeredAbility", description = "Thundering Falls trigger" })
            .Should().Be("Thundering Falls' trigger resolves");

    [Fact]
    public void ACreatureGoingToTheGraveyardFromTheBattlefield_Dies() =>
        Line("CardMovedEvent", new { cardId = _guide.InstanceId, cardName = "Goblin Guide", ownerId = Bot, from = "Battlefield", to = "Graveyard", types = new[] { "Creature" } })
            .Should().Be("Goblin Guide dies");

    [Fact]
    public void Damage_NamesItsSource_FromThePayload() =>
        Line("DamageDealtEvent", new { sourceInstanceId = Guid.NewGuid(), sourceName = "Lava Dart", amount = 1, targetInstanceId = _guide.InstanceId, targetIsPlayer = false })
            .Should().Be("Lava Dart deals 1 damage to Goblin Guide");

    [Fact]
    public void APlayerAsDamageSource_AgreesWithYou() =>
        Line("DamageDealtEvent", new { sourceInstanceId = Me, amount = 1, targetInstanceId = Bot, targetIsPlayer = true })
            .Should().StartWith("You deal 1 damage");

    [Fact]
    public void OpponentGoesByTheirShortName() =>
        Line("LifePaidEvent", new { playerId = Bot, amount = 3, wasCost = true }).Should().Be("Bot pays 3 life");

    [Fact]
    public void SpellCountered_ByANamedSource() =>
        Line("SpellCounteredEvent", new { stackId = Guid.NewGuid(), cardId = Guid.NewGuid(), cardName = "Lightning Bolt", controllerId = Bot,
                counteringControllerId = Me, counteringStackId = Guid.NewGuid(), counteringName = "Counterspell", reason = "CounteredByEffect" })
            .Should().Be("Counterspell counters Lightning Bolt");

    [Fact]
    public void SpellCountered_BecauseItsTargetsAreGone() =>
        Line("SpellCounteredEvent", new { stackId = Guid.NewGuid(), cardId = Guid.NewGuid(), cardName = "Lightning Bolt", controllerId = Bot,
                reason = "AllTargetsIllegal" })
            .Should().Be("Lightning Bolt is countered: its targets are gone");

    [Fact]
    public void LoopSafetyNet_IsSaidPlainly() =>
        Line("LoopSafetyNetTrippedEvent", new { message = "No progress", actionsThisStep = 5000, stackDepth = 0 })
            .Should().Be("The game was stopped as a draw: it stopped making progress (an engine fault)");

    [Fact]
    public void PermanentTapped_ByAnEffect_IsItsOwnLine() =>
        Line("PermanentTappedEvent", new { permanentId = _guide.InstanceId, permanentName = "Goblin Guide", controllerId = Bot, causedById = Me })
            .Should().Be("You tap Goblin Guide");

    [Fact]
    public void AttackTap_FoldsIntoTheAttackLine()
    {
        Visible(
            ("PermanentTappedEvent", new { permanentId = _guide.InstanceId, permanentName = "Goblin Guide", controllerId = Bot }),
            ("AttackersDeclaredEvent", new { attackingPlayerId = Bot, attackers = new[] { new { attackerId = _guide.InstanceId, attackerName = "Goblin Guide", defendingPlayerId = Me } } }),
            ("CreatureAttacksEvent", new { attackerId = _guide.InstanceId, attackerName = "Goblin Guide", controllerId = Bot, defendingPlayerId = Me }))
            .Should().Equal("Goblin Guide attacks you");
    }

    [Fact]
    public void CreatureAttacks_NamesTheDefendingPlayer() =>
        Line("CreatureAttacksEvent", new { attackerId = _swiftspear.InstanceId, attackerName = "Monastery Swiftspear", controllerId = Me, defendingPlayerId = Bot })
            .Should().Be("Monastery Swiftspear attacks Bot");

    [Fact]
    public void CreatureBlocks() =>
        Line("CreatureBlocksEvent", new { blockerId = _swiftspear.InstanceId, blockerName = "Monastery Swiftspear", blockerControllerId = Me, attackerId = _guide.InstanceId, attackerName = "Goblin Guide" })
            .Should().Be("Monastery Swiftspear blocks Goblin Guide");

    [Fact]
    public void Discarded() =>
        Line("DiscardedEvent", new { playerId = Bot, cardId = Guid.NewGuid(), cardName = "Lava Dart", wasCost = false })
            .Should().Be("Bot discards Lava Dart");

    [Fact]
    public void PermanentSacrificed() =>
        Line("PermanentSacrificedEvent", new { playerId = Me, cardId = Guid.NewGuid(), cardName = "Mishra's Bauble", wasToken = false })
            .Should().Be("You sacrifice Mishra's Bauble");

    [Fact]
    public void SpellCountered_SaysWhoCounteredIt() =>
        Line("SpellCounteredEvent", new { stackId = Guid.NewGuid(), cardId = Guid.NewGuid(), cardName = "Lightning Bolt", controllerId = Bot, counteringControllerId = Me })
            .Should().Be("You counter Lightning Bolt");

    [Fact]
    public void TriggeredAbilityCountered() =>
        Line("TriggeredAbilityCounteredEvent", new { stackId = Guid.NewGuid(), sourceId = _guide.InstanceId, sourceName = "Goblin Guide", controllerId = Bot, reason = "InterveningIf" })
            .Should().Be("Goblin Guide's triggered ability is removed from the stack");

    [Fact]
    public void TriggeredAbilityTriggered_AndItsMaskedShape()
    {
        var ability = Guid.NewGuid();
        Line("TriggeredAbilityTriggeredEvent", new { abilityId = ability, controllerId = Bot, sourceId = Guid.NewGuid(), sourceName = "Eidolon of the Great Revel", text = "..." })
            .Should().Be("Eidolon of the Great Revel triggers");
        _vm.Log.Last(l => l.EventType == "TriggeredAbilityTriggeredEvent").Link.Should().Be(ability, "the line links to the stack entry with this AbilityId");
        Line("TriggeredAbilityTriggeredEvent", new { abilityId = Guid.NewGuid(), controllerId = Bot, hidden = true })
            .Should().Be("An ability of a hidden card triggers");
    }

    [Fact]
    public void LifePaid() =>
        Line("LifePaidEvent", new { playerId = Me, amount = 2, wasCost = true }).Should().Be("You pay 2 life");

    [Fact]
    public void LibraryShuffled_UsesTheirOrYour()
    {
        Line("LibraryShuffledEvent", new { playerId = Bot, cardCount = 50, reason = "Search" }).Should().Be("Bot shuffles their library");
        Line("LibraryShuffledEvent", new { playerId = Me, cardCount = 50, reason = "Search" }).Should().Be("You shuffle your library");
    }

    [Fact]
    public void Surveil_NamesTheGraveyardCards_AndCountsTheRest() =>
        Line("SurveilEvent", new { playerId = Me, n = 2, toGraveyard = new[] { new { cardId = Guid.NewGuid(), cardName = "Lava Dart" } }, toTopCount = 1 })
            .Should().Be("You surveil 2: Lava Dart to the graveyard, 1 on top");

    [Fact]
    public void Surveil_ByTheOpponent_WithAWithheldName_SaysACard() =>
        Line("SurveilEvent", new { playerId = Bot, n = 1, toGraveyard = new[] { new { cardId = Guid.Empty, cardName = "" } }, toTopCount = 0 })
            .Should().Be("Bot surveils 1: a card to the graveyard");

    [Fact]
    public void CardCycled() =>
        Line("CardCycledEvent", new { playerId = Bot, cardId = Guid.NewGuid(), cardName = "Street Wraith" }).Should().Be("Bot cycles Street Wraith");

    [Fact]
    public void ExtraTurnAdded() =>
        Line("ExtraTurnAddedEvent", new { playerId = Bot }).Should().Be("Bot takes an extra turn");

    [Fact]
    public void TargetsChosen_FoldsIntoTheCastLine()
    {
        var stack = Guid.NewGuid();
        Visible(
            ("SpellCastEvent", new { stackId = stack, controllerId = Bot, kind = "Spell", description = "Lightning Bolt", cardId = Guid.NewGuid(), cardName = "Lightning Bolt" }),
            ("TargetsChosenEvent", new { stackId = stack, controllerId = Bot, targets = new[] { new { id = _swiftspear.InstanceId, kind = "Card" }, new { id = Me, kind = "Player" } } }))
            .Should().Equal("Bot casts Lightning Bolt targeting Monastery Swiftspear and you");
    }

    [Fact]
    public void TargetsChosen_WithAHiddenTarget_SaysACard()
    {
        var stack = Guid.NewGuid();
        Visible(
            ("SpellCastEvent", new { stackId = stack, controllerId = Me, kind = "Spell", description = "Thoughtseize", cardId = Guid.NewGuid(), cardName = "Thoughtseize" }),
            ("TargetsChosenEvent", new { stackId = stack, controllerId = Me, targets = new[] { new { id = Guid.Empty, kind = "Card" } } }))
            .Should().Equal("You cast Thoughtseize targeting a card");
    }

    [Fact]
    public void Bookkeeping_StaysMinor()
    {
        Visible(
            ("PriorityReceivedEvent", new { playerId = Me }),
            ("PriorityPassedEvent", new { playerId = Bot }),
            ("CostsPaidEvent", new { stackId = Guid.NewGuid(), controllerId = Me, costs = new[] { "{R}" } }),
            ("CombatStartedEvent", new { activePlayerId = Me }),
            ("CombatEndedEvent", new { activePlayerId = Me }),
            ("BlockersDeclaredEvent", new { defendingPlayerId = Me, blockers = Array.Empty<object>() }))
            .Should().BeEmpty();
        _vm.Log.Select(l => l.Text).Should().Contain(["You receive priority", "Bot passes priority", "Costs paid: {R}"]);
    }

    [Fact]
    public void MaskedOrUnknownNames_NeverPrintAnIdOrNothing()
    {
        var unknown = Guid.NewGuid();
        var lines = Visible(
            ("PermanentTappedEvent", new { permanentId = unknown, permanentName = "", controllerId = Bot }),
            ("DiscardedEvent", new { playerId = Guid.NewGuid(), cardId = unknown, cardName = "", wasCost = false }),
            ("CreatureBlocksEvent", new { blockerId = unknown, blockerName = "", attackerId = unknown, attackerName = "" }));

        lines.Should().Equal("Bot taps a permanent", "The opponent discards a card", "A creature blocks a creature");
        _vm.Log.Should().NotContain(l => l.Text.Contains(unknown.ToString()) || l.Text.Contains("  ") || l.Text.Contains('?'));
    }
}
