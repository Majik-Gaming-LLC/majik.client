using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Session;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using static Majik.Client.Presentation.Tests.Fixtures;

namespace Majik.Client.Presentation.Tests;

/// <summary>The three local cues (client#291): my turn, a prompt that needs me, the match result.</summary>
public class TurnPromptResultCueTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    private sealed class Seat
    {
        public FakeSession Session { get; }
        public MatchViewModel Vm { get; }

        public Seat(Guid viewer)
        {
            Session = new(viewer) { State = State(viewer, Player(Me, "Me"), Player(Other, "Other")) };
            Vm = new MatchViewModel(Session, CardInfoService.Shared);
        }

        public IReadOnlyList<CardMotionCue> Pump()
        {
            Vm.Pump();
            return Vm.TakeCardCues();
        }

        public void Answer(GameCommand command) => Vm.Submit(command).IsCompleted.Should().BeTrue();
    }

    private static PromptDto Priority(params Guid[] lands) =>
        new(Guid.NewGuid(), Me, [nameof(PassPriorityCommand), nameof(PlayLandCommand)])
        {
            LegalActions = new LegalActionsDto(lands, [], []),
        };

    private static PromptDto YesNo(Guid player) => new(Guid.NewGuid(), player, ["ChooseYesNoCommand"])
    {
        YesNoView = new YesNoViewDto("Draw a card?", "Yes", "No", "A card"),
    };

    private static void Turn(Seat seat, Guid player, int turn) =>
        seat.Session.Event("TurnStartedEvent", new { playerId = player, turn });

    private static CardMotionKind[] Kinds(IEnumerable<CardMotionCue> cues) => cues.Select(c => c.Kind).ToArray();

    [Fact]
    public void MyTurnIsMarkedOnceIncludingAnExtraTurn_AndAnotherSeatsTurnIsSilent()
    {
        var seat = new Seat(Me);
        Turn(seat, Me, 3);
        var first = seat.Pump().Should().ContainSingle().Subject;
        (first.Kind, first.Sound, first.Onset).Should()
            .Be((CardMotionKind.Turn, CardCueSound.Turn, CardCueOnset.AccentAppears));
        seat.Pump().Should().BeEmpty("a redraw repeats nothing");

        Turn(seat, Me, 4); // CR 500.7: an extra turn is a turn of its own
        Kinds(seat.Pump()).Should().Equal(CardMotionKind.Turn);
        Turn(seat, Other, 5);
        seat.Pump().Should().BeEmpty();
    }

    [Fact]
    public void APromptAfterWaitingIsMarkedOnce_AndRedrawsAndPassOnlyWindowsAreSilent()
    {
        var seat = new Seat(Me);
        seat.Session.Prompt(Priority());
        seat.Pump().Should().BeEmpty("passing is all there is to do");

        seat.Session.Prompt(Priority(Guid.NewGuid()));
        var cue = seat.Pump().Should().ContainSingle().Subject;
        (cue.Kind, cue.Sound, cue.Identity.Origin).Should()
            .Be((CardMotionKind.Attention, CardCueSound.Attention, CueOrigin.LocalTransition));

        seat.Session.Prompt(Priority(Guid.NewGuid()));
        seat.Pump().Should().BeEmpty("priority again in the same interaction");
        seat.Session.Event("LifeChangedEvent", new { playerId = Me, previous = 20, current = 19 });
        Kinds(seat.Pump()).Should().NotContain(CardMotionKind.Attention, "an event redraws the same prompt");
        seat.Session.Event("PriorityReceivedEvent", new { playerId = Me });
        seat.Pump().Should().BeEmpty();
    }

    [Fact]
    public void PassingOrHandingPriorityAwayRearmsThePrompt()
    {
        var seat = new Seat(Me);
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        seat.Pump().Should().ContainSingle();

        seat.Answer(Intents.Pass());
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        Kinds(seat.Pump()).Should().Equal(CardMotionKind.Attention);

        // An answer that is not a pass keeps the interaction through the gap before its next step...
        seat.Answer(new PlayLandCommand(Guid.NewGuid()));
        seat.Session.Event("LifeChangedEvent", new { playerId = Me, previous = 20, current = 19 });
        seat.Pump();
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        Kinds(seat.Pump()).Should().BeEmpty();

        // ...until someone else gets priority: the next prompt comes after waiting.
        seat.Answer(new PlayLandCommand(Guid.NewGuid()));
        seat.Session.Event("PriorityReceivedEvent", new { playerId = Other });
        seat.Pump();
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        Kinds(seat.Pump()).Should().Equal(CardMotionKind.Attention);
    }

    [Fact]
    public void AWindowTheClientPassesBeforeShowingItIsSilent()
    {
        var seat = new Seat(Me);
        // F6: the screen answers from inside the change notification, before it takes the cues.
        seat.Vm.Changed += () =>
        {
            if (seat.Vm.CurrentPrompt != null) seat.Answer(Intents.Pass());
        };
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        seat.Pump().Should().BeEmpty();
    }

    [Fact]
    public void AChoiceTheClientAnswersItselfIsSilentAndDoesNotCoverTheNextOne()
    {
        var seat = new Seat(Me);
        var auto = true;
        // Automatic payment: like auto-pass, the screen answers before it takes the cues.
        seat.Vm.Changed += () =>
        {
            if (!auto || seat.Vm.CurrentPrompt == null) return;
            auto = false;
            seat.Answer(Intents.AutoPayMana());
        };
        seat.Session.Prompt(YesNo(Me));
        seat.Pump().Should().BeEmpty("nothing was ever shown");

        seat.Session.Prompt(YesNo(Me));
        Kinds(seat.Pump()).Should().Equal(CardMotionKind.Attention);
    }

    [Fact]
    public void ARefusedAnswerDoesNotAskForAttentionAgain()
    {
        var seat = new Seat(Me);
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        seat.Pump().Should().ContainSingle();
        seat.Session.Responder = _ => Task.FromResult(SubmitResult.Rejected("No."));
        seat.Answer(Intents.Pass());
        seat.Pump().Should().BeEmpty();
    }

    [Fact]
    public void AChoiceAskedOfOneGuestIsMarkedOnlyThere()
    {
        var chooser = new Seat(Me);
        var watcher = new Seat(Other);
        chooser.Session.Prompt(YesNo(Me));
        watcher.Session.Event("PriorityReceivedEvent", new { playerId = Me });
        watcher.Session.Prompt(YesNo(Me)); // never sent to another seat; ignored if it were

        Kinds(chooser.Pump()).Should().Equal(CardMotionKind.Attention);
        watcher.Pump().Should().BeEmpty();
    }

    [Fact]
    public void AModalReplacedByTheNextChoiceIsOneInteraction()
    {
        var seat = new Seat(Me);
        seat.Session.Prompt(YesNo(Me));
        seat.Pump().Should().ContainSingle();
        seat.Session.Prompt(YesNo(Me));
        seat.Pump().Should().BeEmpty("replaced without an answer");
        seat.Answer(new ChooseYesNoCommand(true));
        seat.Pump().Should().BeEmpty();
        seat.Session.Prompt(YesNo(Me));
        seat.Pump().Should().BeEmpty("the answer's next step");
    }

    [Fact]
    public void AReconnectMarksThePendingDecisionOnce()
    {
        var seat = new Seat(Me);
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        seat.Pump().Should().ContainSingle();
        seat.Session.Enqueue(new EventMessage(new EventDto(Guid.NewGuid(), "TurnStartedEvent", DateTime.UnixEpoch,
            System.Text.Json.JsonSerializer.SerializeToElement(new { playerId = Me, turn = 2 }), 40)) { IsReplay = true });
        seat.Session.Prompt(Priority(Guid.NewGuid()));

        Kinds(seat.Pump()).Should().Equal(CardMotionKind.Attention);
        seat.Pump().Should().BeEmpty();
    }

    [Fact]
    public void ACommanderEliminationThatLeavesTheGameRunningHasNoResultCue()
    {
        var seat = new Seat(Me);
        seat.Session.Event("PlayerLostEvent", new { playerId = Other, reason = "CommanderDamage" });
        Kinds(seat.Pump()).Should().NotContain(CardMotionKind.Result);
        seat.Vm.Ended.Should().BeNull();
    }

    [Theory]
    [InlineData(GameOutcome.Won)]
    [InlineData(GameOutcome.Lost)]
    [InlineData(GameOutcome.Draw)]
    public void TheResultIsMarkedOnceAndTakesTheWholeSoundOfItsUpdate(GameOutcome outcome)
    {
        var seat = new Seat(Me);
        Turn(seat, Me, 9);
        seat.Session.Event("LibraryShuffledEvent", new { playerId = Me });
        seat.Session.Prompt(Priority(Guid.NewGuid()));
        seat.Session.End(outcome, null);
        var cues = seat.Pump();

        Kinds(cues).Should().Equal(CardMotionKind.Shuffle, CardMotionKind.Result);
        var heard = new Recording();
        CardCuePlayback.Present(cues, false, _ => true, heard);
        heard.Cues.Select(c => (c.Sound, c.Onset)).Should().Equal((CardCueSound.Result, CardCueOnset.AccentAppears));

        seat.Session.Event("LifeChangedEvent", new { playerId = Me, previous = 1, current = 0 });
        Kinds(seat.Pump()).Should().NotContain(CardMotionKind.Result);
    }

    [Fact]
    public void AnEngineFaultIsNotAGameResult()
    {
        var seat = new Seat(Me);
        seat.Session.End(GameOutcome.Faulted, null, "boom");
        seat.Pump().Should().BeEmpty();
    }

    [Fact]
    public void ReduceMotionKeepsTheSoundOnTheBoardUpdate_MuteAndHeadlessChangeNoDecision()
    {
        var cues = new[]
        {
            Cue(seat => Turn(seat, Me, 1)),
            Cue(seat => seat.Session.Prompt(Priority(Guid.NewGuid()))),
            Cue(seat => seat.Session.End(GameOutcome.Draw, null)),
        };
        cues.Select(c => c.Sound).Should().Equal(CardCueSound.Turn, CardCueSound.Attention, CardCueSound.Result);
        foreach (var cue in cues)
        {
            var reduced = new Recording();
            CardCuePlayback.Present(cue, true, false, _ => throw new InvalidOperationException("no motion"), reduced);
            reduced.Cues.Should().ContainSingle().Which.Onset.Should().Be(CardCueOnset.BoardUpdate);

            var drawn = false;
            var muted = new Voice();
            var mixer = new CardCueMixer(() => TimeSpan.Zero, new Voice(), new Voice(), muted);
            mixer.Configure(CueProfile.Full, silent: false, sfxMuted: false, uiMuted: true);
            CardCuePlayback.Present(cue, false, false, _ => drawn = true, mixer);
            drawn.Should().BeTrue("mute leaves the accent");
            muted.Started.Should().BeEmpty();

            // Essential cues only: the three of them are the essential ones.
            mixer.Configure(CueProfile.Essential, silent: false, sfxMuted: false, uiMuted: false);
            CardCuePlayback.Present(cue, false, false, _ => true, mixer);
            muted.Started.Should().Equal(cue.Sound!.Value);

            CardCuePlayback.Present(cue, true, false, _ => false, SilentCardCuePlayback.Instance);
        }

        CardMotionCue Cue(Action<Seat> happen)
        {
            var seat = new Seat(Me);
            happen(seat);
            return seat.Pump().Should().ContainSingle().Subject;
        }
    }

    [Fact]
    public void TwoGuestsWithDifferentPrivateCardsAndTheSamePublicViewGetIdenticalCues()
    {
        IReadOnlyList<CardMotionCue> Play()
        {
            var seat = new Seat(Me);
            var heard = new List<CardMotionCue>();
            Turn(seat, Me, 1);
            seat.Session.Prompt(Priority(Guid.NewGuid()));
            heard.AddRange(seat.Pump());
            seat.Answer(Intents.Pass());
            seat.Session.Prompt(Priority(Guid.NewGuid(), Guid.NewGuid()));
            heard.AddRange(seat.Pump());
            seat.Session.End(GameOutcome.Lost, Other);
            heard.AddRange(seat.Pump());
            return heard;
        }

        var first = Play();
        Kinds(first).Should().Equal(CardMotionKind.Turn, CardMotionKind.Attention,
            CardMotionKind.Attention, CardMotionKind.Result);
        Play().Should().BeEquivalentTo(first, options => options.WithStrictOrdering());
        first.Should().OnlyContain(c => c.Members.Count == 0, "no card, private or public, is named");
    }

    private sealed class Recording : ICardCuePlayback
    {
        public List<CardCuePlayback> Cues { get; } = [];
        public void Play(CardCuePlayback cue) => Cues.Add(cue);
    }

    private sealed class Voice : ICardCueVoice
    {
        public List<CardCueSound> Started { get; } = [];
        public bool Playing { get; private set; }
        public void Start(CardCueSound sound)
        {
            Started.Add(sound);
            Playing = true;
        }
        public void Fade(TimeSpan duration) { }
        public void Stop() => Playing = false;
    }
}
