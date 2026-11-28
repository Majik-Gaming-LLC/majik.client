using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>One test per prompt shape the engine can raise, built from hand-made DTOs.</summary>
public class SimplePromptAnswererTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Opponent = Guid.NewGuid();
    private readonly SimplePromptAnswerer _answerer = new();

    private static CardSnapshotDto Card(string name = "Card") =>
        new(Guid.NewGuid(), name, "", ["Instant"], null, null, false, false, []);

    private static GameStateDto State(params CardSnapshotDto[] myHand)
    {
        static ZoneDto Z(params CardSnapshotDto[] c) => new(c);
        var me = new PlayerDto(Me, "Me", 20, false, ManaPoolDto.Empty, Z(myHand), Z(), Z(), Z(), Z());
        var opp = new PlayerDto(Opponent, "Bot", 20, false, ManaPoolDto.Empty, Z(), Z(), Z(), Z(), Z());
        return new GameStateDto(Guid.NewGuid(), 1, "PreCombatMain", Me, [me, opp], [], Me);
    }

    private static PromptDto Prompt(params string[] kinds) => new(Guid.NewGuid(), Me, kinds);

    private GameCommand Answer(PromptDto prompt, GameStateDto? state = null)
    {
        var command = _answerer.Answer(prompt, state ?? State());
        command.PlayerId.Should().Be(Me);
        return command;
    }

    [Fact]
    public void Mulligan_Keeps() =>
        Answer(Prompt(nameof(MulliganCommand))).Should().Be(new MulliganCommand(true) { PlayerId = Me });

    [Fact]
    public void BottomCards_PutsTheFirstNHandCardsOnTheBottom()
    {
        var hand = new[] { Card("a"), Card("b"), Card("c") };
        var cmd = Answer(Prompt(nameof(ChooseCardsToBottomCommand)) with { BottomCount = 2 }, State(hand));
        cmd.Should().BeOfType<ChooseCardsToBottomCommand>()
            .Which.CardInstanceIds.Should().Equal(hand[0].InstanceId, hand[1].InstanceId);
    }

    [Fact]
    public void BottomCards_WithoutACount_IsUnanswerable() =>
        FluentActions.Invoking(() => Answer(Prompt(nameof(ChooseCardsToBottomCommand)), State(Card())))
            .Should().Throw<UnanswerablePromptException>();

    [Fact]
    public void Priority_Passes() =>
        Answer(Prompt(nameof(PassPriorityCommand), nameof(PlayLandCommand), nameof(CastSpellCommand)))
            .Should().BeOfType<PassPriorityCommand>();

    [Fact]
    public void PayMana_AutoPays() =>
        Answer(Prompt(nameof(ChooseManaCommand), nameof(CancelCastCommand)))
            .Should().BeOfType<ChooseManaCommand>().Which.SourceInstanceIds.Should().BeEmpty();

    [Fact]
    public void Targets_PicksTheFirstCardCandidate()
    {
        var a = Card("a");
        var prompt = Prompt(nameof(ChooseTargetsCommand)) with
        {
            Candidates = [a, Card("b")],
            PlayerCandidates = [new PlayerCandidateDto(Opponent, "Bot", 20)],
        };
        Answer(prompt).Should().BeOfType<ChooseTargetsCommand>().Which.TargetInstanceIds.Should().Equal(a.InstanceId);
    }

    [Fact]
    public void Targets_PicksAPlayerWhenNoCardIsOffered()
    {
        var prompt = Prompt(nameof(ChooseTargetsCommand)) with { PlayerCandidates = [new PlayerCandidateDto(Opponent, "Bot", 20)] };
        Answer(prompt).Should().BeOfType<ChooseTargetsCommand>().Which.TargetInstanceIds.Should().Equal(Opponent);
    }

    [Fact]
    public void Targets_PicksAStackObjectWhenThatIsAllThereIs()
    {
        var spell = Guid.NewGuid();
        var prompt = Prompt(nameof(ChooseTargetsCommand)) with { StackCandidates = [new StackCandidateDto(spell, "Bolt", Opponent)] };
        Answer(prompt).Should().BeOfType<ChooseTargetsCommand>().Which.TargetInstanceIds.Should().Equal(spell);
    }

    [Fact]
    public void Targets_WithNoCandidates_SubmitsNone() =>
        Answer(Prompt(nameof(ChooseTargetsCommand)))
            .Should().BeOfType<ChooseTargetsCommand>().Which.TargetInstanceIds.Should().BeEmpty();

    [Fact]
    public void ChooseX_IsZero() => Answer(Prompt(nameof(ChooseXCommand))).Should().Be(new ChooseXCommand(0) { PlayerId = Me });

    [Fact]
    public void ChooseMode_IsTheFirst() => Answer(Prompt(nameof(ChooseModeCommand))).Should().Be(new ChooseModeCommand(0) { PlayerId = Me });

    [Fact]
    public void OrderTriggers_CarriesNoTriggerIds_SoIsUnanswerable() =>
        FluentActions.Invoking(() => Answer(Prompt(nameof(OrderTriggersCommand))))
            .Should().Throw<UnanswerablePromptException>().Which.Prompt.ExpectedKinds.Should().Contain(nameof(OrderTriggersCommand));

    [Fact]
    public void Attackers_DeclaresNone() =>
        Answer(Prompt(nameof(DeclareAttackersCommand))).Should().BeOfType<DeclareAttackersCommand>().Which.Attackers.Should().BeEmpty();

    [Fact]
    public void Blockers_DeclaresNone() =>
        Answer(Prompt(nameof(DeclareBlockersCommand))).Should().BeOfType<DeclareBlockersCommand>().Which.Blockers.Should().BeEmpty();

    [Fact]
    public void Scry_KeepsEverythingOnTopInOrder()
    {
        var a = Card("a"); var b = Card("b");
        var cmd = Answer(Prompt(nameof(ChooseScryCommand)) with { ScryView = [a, b] }).Should().BeOfType<ChooseScryCommand>().Subject;
        cmd.ToBottomInstanceIds.Should().BeEmpty();
        cmd.TopOrderInstanceIds.Should().Equal(a.InstanceId, b.InstanceId);
    }

    [Fact]
    public void Surveil_KeepsEverythingOnTopInOrder()
    {
        var a = Card("a"); var b = Card("b");
        var cmd = Answer(Prompt(nameof(ChooseSurveilCommand)) with { SurveilView = [a, b] }).Should().BeOfType<ChooseSurveilCommand>().Subject;
        cmd.ToGraveyardInstanceIds.Should().BeEmpty();
        cmd.TopOrderInstanceIds.Should().Equal(a.InstanceId, b.InstanceId);
    }

    [Fact]
    public void LibraryPick_TakesTheFirstCandidate()
    {
        var a = Card("a");
        Answer(Prompt(nameof(ChooseLibraryPickCommand)) with { Candidates = [a, Card("b")], LibraryView = [a] })
            .Should().Be(new ChooseLibraryPickCommand(a.InstanceId) { PlayerId = Me });
    }

    [Fact]
    public void LibraryPick_WithNoCandidates_FindsNothing() =>
        Answer(Prompt(nameof(ChooseLibraryPickCommand)) with { Candidates = [], LibraryView = [] })
            .Should().Be(new ChooseLibraryPickCommand(null) { PlayerId = Me });

    [Fact]
    public void Reveal_Optional_Declines()
    {
        var a = Card("a");
        var view = new RevealView([a], new HashSet<Guid> { a.InstanceId }, Optional: true, "pick");
        Answer(Prompt(nameof(ChooseFromRevealedCommand)) with { RevealView = view })
            .Should().Be(new ChooseFromRevealedCommand(null) { PlayerId = Me });
    }

    [Fact]
    public void Reveal_Mandatory_PicksTheFirstEligibleInRevealOrder()
    {
        var a = Card("a"); var b = Card("b"); var c = Card("c");
        var view = new RevealView([a, b, c], new HashSet<Guid> { c.InstanceId, b.InstanceId }, Optional: false, "pick");
        Answer(Prompt(nameof(ChooseFromRevealedCommand)) with { RevealView = view })
            .Should().Be(new ChooseFromRevealedCommand(b.InstanceId) { PlayerId = Me });
    }

    [Fact]
    public void Reveal_MandatoryWithNothingEligible_Declines()
    {
        var a = Card("a");
        var view = new RevealView([a], new HashSet<Guid>(), Optional: false, "pick");
        Answer(Prompt(nameof(ChooseFromRevealedCommand)) with { RevealView = view })
            .Should().Be(new ChooseFromRevealedCommand(null) { PlayerId = Me });
    }

    [Fact]
    public void YesNo_SaysNo() =>
        Answer(Prompt(nameof(ChooseYesNoCommand)) with { YesNoView = new YesNoViewDto("Pay 2 life?") })
            .Should().Be(new ChooseYesNoCommand(false) { PlayerId = Me });

    [Theory]
    [InlineData("PickOne", 1, 1, 1)]
    [InlineData("PickN", 2, 3, 2)]
    [InlineData("PickN", 0, 3, 0)]
    [InlineData("OrderedPickN", 2, 2, 2)]
    [InlineData("SplitIntoPiles", 0, 3, 0)]
    public void Choice_PicksTheFirstMinimumCandidates(string kind, int min, int max, int expected)
    {
        var cards = new[] { Card("a"), Card("b"), Card("c") };
        var cmd = Answer(Prompt(nameof(ChoiceCommand)) with { Candidates = cards, ChoiceView = new ChoiceViewDto(kind, min, max) })
            .Should().BeOfType<ChoiceCommand>().Subject;
        cmd.Kind.Should().Be(kind);
        cmd.SelectedInstanceIds.Should().Equal(cards.Take(expected).Select(c => c.InstanceId));
    }

    [Fact]
    public void Choice_Order_ListsEveryCandidate()
    {
        var cards = new[] { Card("a"), Card("b") };
        var cmd = Answer(Prompt(nameof(ChoiceCommand)) with { Candidates = cards, ChoiceView = new ChoiceViewDto("Order", 2, 2) })
            .Should().BeOfType<ChoiceCommand>().Subject;
        cmd.SelectedInstanceIds.Should().Equal(cards.Select(c => c.InstanceId));
    }

    [Fact]
    public void Choice_YesNo_SaysNo()
    {
        var cmd = Answer(Prompt(nameof(ChoiceCommand)) with { ChoiceView = new ChoiceViewDto("YesNo", 0, 1) })
            .Should().BeOfType<ChoiceCommand>().Subject;
        cmd.Kind.Should().Be("YesNo");
        cmd.YesNo.Should().BeFalse();
        cmd.SelectedInstanceIds.Should().BeEmpty();
    }

    [Fact]
    public void Choice_RequiredPickWithNoCandidates_IsUnanswerable() =>
        FluentActions.Invoking(() => Answer(Prompt(nameof(ChoiceCommand)) with { ChoiceView = new ChoiceViewDto("PickOne", 1, 1) }))
            .Should().Throw<UnanswerablePromptException>();

    [Fact]
    public void Choice_WithoutAView_IsUnanswerable() =>
        FluentActions.Invoking(() => Answer(Prompt(nameof(ChoiceCommand)) with { Candidates = [Card()] }))
            .Should().Throw<UnanswerablePromptException>();

    [Theory]
    [InlineData(5, 2, new[] { 3, 2 })]
    [InlineData(4, 2, new[] { 2, 2 })]
    [InlineData(3, 3, new[] { 1, 1, 1 })]
    [InlineData(7, 3, new[] { 3, 2, 2 })]
    public void DamageDivision_SplitsEvenly(int total, int targets, int[] expected)
    {
        var rows = Enumerable.Range(0, targets).Select(i => new DamageDivisionTargetDto(Guid.NewGuid(), $"t{i}")).ToList();
        var cmd = Answer(Prompt(nameof(ChooseDamageDivisionCommand)) with
        {
            DamageDivisionView = new DamageDivisionViewDto("Arc Lightning", total, rows),
        }).Should().BeOfType<ChooseDamageDivisionCommand>().Subject;
        cmd.Allocations.Select(a => a.TargetId).Should().Equal(rows.Select(r => r.TargetId));
        cmd.Allocations.Select(a => a.Amount).Should().Equal(expected);
    }

    [Fact]
    public void UnknownKind_IsUnanswerable() =>
        FluentActions.Invoking(() => Answer(Prompt("SomeFutureCommand")))
            .Should().Throw<UnanswerablePromptException>().Which.Message.Should().Contain("SomeFutureCommand");
}
