using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Events;
using Majik.Core.Game;
using Microsoft.Extensions.Time.Testing;

namespace Majik.Client.Session.Tests;

/// <summary>Real engine games covering concessions at tables with bots and people (CR 104.3a, 800.4a).</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class ConcedeGameGoesOnTests
{
    private static GameHostOptions ThreeSeatsTwoHumans() => new(
        [new SeatOptions("Ann", "Burn"), new SeatOptions("Ben", "Prowess"), new SeatOptions("Bot", "Burn", SeatController.Bot)],
        Seed: 1, FirstSeat: Seat.Alice);

    [Theory]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    public async Task LastHumanConcedes_ReportsLossBeforeTheEngineStops(int seats, int humans)
    {
        var table = Enumerable.Range(0, seats)
            .Select(seat => new SeatOptions($"Player {seat + 1}", "Burn",
                seat < humans ? SeatController.Human : SeatController.Bot)).ToArray();
        var lastHuman = humans - 1;
        var clock = new FakeTimeProvider();
        var timeout = SessionProbe.DefaultTimeout;
        using var releaseEngine = new ManualResetEventSlim();
        var left = new TaskCompletionSource<PlayerLostEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = GameHost.Start(new GameHostOptions(table, Seed: 1, FirstSeat: lastHuman, AutoPass: false),
            new SessionTestHooks(Time: clock, ConfigureFacade: facade =>
                facade.EventBus.Subscribe<PlayerLostEvent>(e =>
                {
                    if (e.Player.Id != facade.SeatsAsSetUp[lastHuman].Id) return;
                    left.TrySetResult(e);
                    releaseEngine.Wait(timeout);
                })));

        var conceder = host.SessionFor(lastHuman);
        var probe = new SessionProbe(conceder);
        probe.NextPrompt();
        for (var seat = 0; seat < lastHuman; seat++) await host.SessionFor(seat).ConcedeAsync();
        (await conceder.SubmitAsync(new MulliganCommand(Keep: true))).Accepted.Should().BeTrue();
        probe.WaitFor<PromptMessage>(p => p.Prompt.ExpectedKinds.Contains(nameof(PassPriorityCommand)));

        var concession = conceder.ConcedeAsync();
        try
        {
            var ended = probe.WaitFor<EndedMessage>();
            ended.Outcome.Should().Be(GameOutcome.Lost);
            ended.FaultText.Should().BeNull();
            ended.WinnerId.Should().Be(seats - humans == 1 ? host.PlayerId(humans) : null);
            (await conceder.SubmitAsync(new PassPriorityCommand())).Accepted.Should().BeFalse();

            var departure = await left.Task.WaitAsync(timeout);
            departure.Reason.Should().Be(LeaveReason.Conceded);
            host.EngineTask.IsCompleted.Should().BeFalse();
        }
        finally
        {
            releaseEngine.Set();
        }

        await concession.WaitAsync(timeout);
        await host.EngineTask.WaitAsync(timeout);
        var players = conceder.GetState()!.Players;
        players.Where(p => p.HasLost).Select(p => p.Id)
            .Should().BeEquivalentTo(Enumerable.Range(0, humans).Select(host.PlayerId));
        probe.Drain();
        probe.Seen.OfType<EndedMessage>().Should().ContainSingle();
    }

    [Fact]
    public async Task LastHumanConcedes_DirectlyDisposingAfterLossLetsTheEngineApplyTheDeparture()
    {
        var table = new[]
        {
            new SeatOptions("Ann", "Burn"),
            new SeatOptions("Bot 1", "Burn", SeatController.Bot),
            new SeatOptions("Bot 2", "Burn", SeatController.Bot),
        };
        var timeout = SessionProbe.DefaultTimeout;
        using var releaseMulligan = new ManualResetEventSlim();
        var lost = new TaskCompletionSource<(LeaveReason Reason, bool EngineFinished)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var host = GameHost.Start(new GameHostOptions(table, Seed: 1, FirstSeat: Seat.Alice),
            new SessionTestHooks(Time: new FakeTimeProvider(), ConfigureFacade: facade =>
            {
                facade.SubscribePrompts(_ => releaseMulligan.Wait(timeout));
                facade.EventBus.Subscribe<PlayerLostEvent>(e =>
                {
                    if (e.Player.Id == facade.SeatsAsSetUp[Seat.Alice].Id)
                        lost.TrySetResult((e.Reason, facade.FullGameTask?.IsCompleted == true));
                });
            }));
        var session = host.SessionFor(Seat.Alice);
        var probe = new SessionProbe(session);
        Task disposed;
        try
        {
            probe.NextPrompt();
            await session.ConcedeAsync();
            probe.WaitFor<EndedMessage>().Outcome.Should().Be(GameOutcome.Lost);
            // The result screen disposes the host before the first state check can apply the leave.
            disposed = host.DisposeAsync().AsTask();
        }
        finally
        {
            releaseMulligan.Set();
        }

        await disposed.WaitAsync(timeout);
        host.EngineTask.IsCompletedSuccessfully.Should().BeTrue();
        lost.Task.IsCompletedSuccessfully.Should().BeTrue("shutdown follows the engine's concession event");
        var departure = await lost.Task;
        departure.Reason.Should().Be(LeaveReason.Conceded);
        departure.EngineFinished.Should().BeFalse("the engine must apply the concession during the game");
    }

    [Fact]
    public async Task ThreeSeats_OneHumanConcedesWhileTheOthersPromptIsOpen_NothingFaultsAndTheGameGoesOn()
    {
        var clock = new FakeTimeProvider();
        await using var host = GameHost.Start(ThreeSeatsTwoHumans(), new SessionTestHooks(Time: clock));
        var alice = host.SessionFor(Seat.Alice);
        var bob = host.SessionFor(Seat.Bob);
        var aliceProbe = new SessionProbe(alice);
        var bobProbe = new SessionProbe(bob);

        // Alice has a prompt open and leaves it unanswered.
        var open = aliceProbe.NextPrompt();

        var conceded = bob.ConcedeAsync();
        clock.Advance(GameHost.EngineStopTimeout * 6); // far past the bound
        await conceded.WaitAsync(TimeSpan.FromSeconds(30)); // returns without waiting for Alice

        var bobEnd = bobProbe.WaitFor<EndedMessage>();
        bobEnd.Outcome.Should().Be(GameOutcome.Lost);
        bobEnd.FaultText.Should().BeNull("Alice taking her time is not an engine fault");
        aliceProbe.Drain();
        aliceProbe.Seen.OfType<EndedMessage>().Should().BeEmpty("the game goes on for Alice and the bot");

        // She answers; the game goes on past her answer.
        var answerer = new SimplePromptAnswerer();
        var prompt = open.Prompt;
        for (var i = 0; i < 6; i++)
        {
            (await alice.SubmitAsync(answerer.Answer(prompt, alice.GetState()!))).Accepted.Should().BeTrue();
            prompt = aliceProbe.NextPrompt().Prompt; // throws if the game ended or faulted instead
        }
        aliceProbe.Seen.OfType<EndedMessage>().Should().BeEmpty();

        // Once taken up, Bob has left (CR 800.4a): Alice saw his concession and her view shows it.
        aliceProbe.Drain();
        aliceProbe.Seen.OfType<EventMessage>().Where(e => e.Event.Type == "PlayerLostEvent")
            .Should().ContainSingle()
            .Which.Event.Payload.Should().Match<System.Text.Json.JsonElement>(p =>
                p.GetProperty("playerId").GetGuid() == bob.ViewerId && p.GetProperty("reason").GetString() == "Conceded");
        alice.GetState()!.Players.Single(p => p.Id == bob.ViewerId).HasLost.Should().BeTrue();
    }
}
