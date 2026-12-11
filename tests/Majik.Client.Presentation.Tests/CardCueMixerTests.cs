using System.Text.Json;
using Majik.Client.Presentation.Match;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Tests;

public class CardCueMixerTests
{
    [Fact]
    public void FourSeatShuffleBurstsRespectBothRollingLimits()
    {
        var rig = new Rig();
        var classifier = new CardMotionCues();
        var seats = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToArray();
        var sequence = 0;
        void Shuffle(int time)
        {
            rig.At(time);
            var events = seats.Select(playerId => new EventDto(Guid.Empty, "LibraryShuffledEvent",
                DateTime.UnixEpoch, JsonSerializer.SerializeToElement(new { playerId }), ++sequence)).ToArray();
            var cues = classifier.Consume(events);
            cues.Should().ContainSingle().Which.Members.Should().HaveCount(4);
            CardCuePlayback.Present(cues, true, _ => throw new InvalidOperationException(), rig.Mixer);
            classifier.Consume(events.ToArray()).Should().BeEmpty();
        }

        Shuffle(0);
        Shuffle(249);
        Shuffle(250);
        rig.Send(CardCueSound.Counter, 499);
        // The samples can finish before the rolling start window closes.
        rig.First.Stop();
        Shuffle(500);
        rig.Started.Should().Equal(CardCueSound.Riffle, CardCueSound.Riffle, CardCueSound.Riffle);
        rig.UI.Playing.Should().BeFalse();
    }

    [Fact]
    public void SaturationFadesOnlyTheLowestVoiceAndAResultCancelsSfx()
    {
        var rig = new Rig();
        rig.Send(CardCueSound.Cast, 0);
        rig.Send(CardCueSound.Attack, 10);
        rig.Send(CardCueSound.Riffle, 500);
        rig.First.Fades.Should().Equal(TimeSpan.FromMilliseconds(15));
        rig.Second.Fades.Should().BeEmpty();
        rig.At(514);
        rig.Started.Should().Equal(CardCueSound.Cast, CardCueSound.Attack);
        rig.At(515);
        rig.Send(CardCueSound.Riffle, 765);
        rig.Send(CardCueSound.Resolve, 770);
        rig.First.Fades.Should().HaveCount(1);
        rig.Send(CardCueSound.Attention, 771);
        rig.Send(CardCueSound.Result, 772);
        rig.At(787);
        rig.Started.Should().Equal(CardCueSound.Cast, CardCueSound.Attack, CardCueSound.Riffle,
            CardCueSound.Attention, CardCueSound.Result);
        rig.First.Playing.Should().BeFalse();
        rig.Second.Playing.Should().BeFalse();
        rig.UI.Playing.Should().BeTrue();
    }

    [Fact]
    public void FocusAndDeviceOutageStopTailsAndDiscardPendingReplacement()
    {
        var rig = new Rig();
        var available = true;
        var outages = 0;
        var device = new DeviceCardCuePlayback(() => available, rig.Mixer.Play, () =>
        {
            outages++;
            rig.Mixer.Stop();
        });

        void Live(CardCueSound sound, int milliseconds)
        {
            rig.At(milliseconds);
            device.Play(new(default, CardCueOnset.BoardUpdate, sound));
        }

        Live(CardCueSound.Cast, 0);
        Live(CardCueSound.Attack, 10);
        Live(CardCueSound.Counter, 510);
        rig.Mixer.Configure(CueProfile.Full, silent: true, sfxMuted: false, uiMuted: false);
        Live(CardCueSound.Attention, 520);
        rig.Mixer.Configure(CueProfile.Full, silent: false, sfxMuted: false, uiMuted: false);
        rig.At(600);
        rig.Started.Should().Equal(CardCueSound.Cast, CardCueSound.Attack);

        Live(CardCueSound.Cast, 700);
        Live(CardCueSound.Attack, 710);
        Live(CardCueSound.Counter, 1210);
        available = false;
        device.CheckDevice().Should().BeFalse();
        Live(CardCueSound.Attention, 1220);
        device.CheckDevice().Should().BeFalse();
        available = true;
        device.CheckDevice().Should().BeTrue();
        rig.At(1500);
        rig.Started.Should().Equal(CardCueSound.Cast, CardCueSound.Attack, CardCueSound.Cast, CardCueSound.Attack);
        Live(CardCueSound.Riffle, 1501);
        rig.Started.Last().Should().Be(CardCueSound.Riffle);
        outages.Should().Be(1);
    }

    [Fact]
    public void EssentialAndBusMutesDoNotChangeMotionOrReplayAStart()
    {
        var rig = new Rig();
        var motion = new List<CardMotionCue>();
        var cue = new CardMotionCue(new(CueOrigin.Event, 1), CardMotionKind.Shuffle,
            CardCueOnset.FirstEdgeSeparates, [], CardCueSound.Riffle);
        rig.Mixer.Configure(CueProfile.Essential, false, false, false);
        CardCuePlayback.Present([cue], false, c => { motion.Add(c); return true; }, rig.Mixer);
        rig.Send(CardCueSound.Turn, 1);
        motion.Should().Equal(cue);
        rig.Started.Should().Equal(CardCueSound.Turn);
        rig.Mixer.Configure(CueProfile.Full, false, sfxMuted: true, uiMuted: true);
        rig.Send(CardCueSound.Attention, 2);
        rig.Send(CardCueSound.Riffle, 3);
        rig.UI.Playing.Should().BeFalse();
        rig.Mixer.Configure(CueProfile.Full, false, false, false);
        rig.At(400);
        rig.Started.Should().Equal(CardCueSound.Turn);
    }

    [Fact]
    public void OneOnsetPerBusUsesRankThenEarliestAndTheResultTakesTheBatch()
    {
        static CardMotionCue Cue(long id, CardCueSound sound) =>
            new(new(CueOrigin.Event, id), CardMotionKind.Shuffle, CardCueOnset.FirstEdgeSeparates, [], sound);
        CardMotionCue[] batch = [
            Cue(6, CardCueSound.Counter), Cue(5, CardCueSound.Exile), Cue(4, CardCueSound.Counter),
            Cue(3, CardCueSound.Cast), Cue(2, CardCueSound.Attention), Cue(1, CardCueSound.Turn),
        ];
        var heard = new RecordingPlayback();
        CardCuePlayback.Present(batch, true, _ => throw new InvalidOperationException(), heard);
        heard.Cues.Select(cue => (cue.Identity.Number, cue.Sound, cue.Onset)).Should().Equal(
            (4L, CardCueSound.Counter, CardCueOnset.BoardUpdate),
            (2L, CardCueSound.Attention, CardCueOnset.BoardUpdate));
        heard.Cues.Clear();
        CardCuePlayback.Present([.. batch, Cue(7, CardCueSound.Result)], false, _ => true, heard);
        heard.Cues.Should().ContainSingle().Which.Identity.Number.Should().Be(7);
    }

    private sealed class RecordingPlayback : ICardCuePlayback
    {
        public List<CardCuePlayback> Cues { get; } = [];
        public void Play(CardCuePlayback cue) => Cues.Add(cue);
    }

    private sealed class Rig
    {
        private TimeSpan _now;
        public List<CardCueSound> Started { get; } = [];
        public RecordingVoice First { get; }
        public RecordingVoice Second { get; }
        public RecordingVoice UI { get; }
        public CardCueMixer Mixer { get; }

        public Rig()
        {
            First = new(Started);
            Second = new(Started);
            UI = new(Started);
            Mixer = new(() => _now, First, Second, UI);
        }

        public void At(int milliseconds)
        {
            _now = TimeSpan.FromMilliseconds(milliseconds);
            Mixer.Tick();
        }

        public void Send(CardCueSound sound, int milliseconds)
        {
            At(milliseconds);
            Mixer.Play(new(default, CardCueOnset.BoardUpdate, sound));
        }
    }

    private sealed class RecordingVoice(List<CardCueSound> started) : ICardCueVoice
    {
        public List<TimeSpan> Fades { get; } = [];
        public bool Playing { get; private set; }

        public void Start(CardCueSound sound)
        {
            started.Add(sound);
            Playing = true;
        }

        public void Fade(TimeSpan duration) => Fades.Add(duration);
        public void Stop() => Playing = false;
    }
}
