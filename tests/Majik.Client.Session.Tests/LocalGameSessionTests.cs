using System.Diagnostics;
using System.Text.Json;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

[Collection(EngineSessionCollection.Name)]
public class LocalGameSessionTests
{
    private static LocalGameOptions Options(int seed = 1) =>
        new("Tester", "Burn", "Prowess", seed);

    [Fact]
    public async Task Start_RaisesAMulliganPromptForTheViewer()
    {
        await using var session = LocalGameSession.Start(Options());
        var probe = new SessionProbe(session);

        var first = probe.NextPrompt();

        first.Prompt.ExpectedKinds.Should().Contain(nameof(MulliganCommand));
        first.Prompt.PlayerId.Should().Be(session.ViewerId);
    }

    [Fact]
    public async Task GetState_MasksOpponentHand_AndReportsViewer()
    {
        await using var session = LocalGameSession.Start(Options());
        var probe = new SessionProbe(session);
        probe.NextPrompt();
        (await session.SubmitAsync(new MulliganCommand(Keep: true))).Accepted.Should().BeTrue();
        probe.NextPrompt(); // by now both opening hands exist

        var state = session.GetState();

        state.Should().NotBeNull();
        state!.YouPlayerId.Should().Be(session.ViewerId);
        var me = state.Players.Single(p => p.Id == session.ViewerId);
        var opponent = state.Players.Single(p => p.Id != session.ViewerId);
        me.Hand.Cards.Should().NotBeEmpty()
            .And.OnlyContain(c => c.InstanceId != Guid.Empty && c.Name != "(hidden)");
        opponent.Hand.Cards.Should().NotBeEmpty()
            .And.OnlyContain(c => c.InstanceId == Guid.Empty && c.Name == "(hidden)");
    }

    [Fact]
    public async Task EngineRunsOffTheCallingThread()
    {
        var callbackThreads = new System.Collections.Concurrent.ConcurrentBag<int>();
        var caller = Environment.CurrentManagedThreadId;

        var sw = Stopwatch.StartNew();
        var session = LocalGameSession.Start(Options(),
            new SessionTestHooks(OnEngineCallback: () => callbackThreads.Add(Environment.CurrentManagedThreadId)));
        sw.Stop();
        try
        {
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));

            // Stay on the calling thread (blocking) until the first prompt, so a callback that
            // ran here would have been recorded with this thread's id.
            new SessionProbe(session).NextPrompt();
            Environment.CurrentManagedThreadId.Should().Be(caller);

            callbackThreads.Should().NotBeEmpty();
            callbackThreads.Should().NotContain(caller);
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    [Fact]
    public async Task Submit_WrongCommandType_IsRejectedNotThrown()
    {
        await using var session = LocalGameSession.Start(Options());
        var probe = new SessionProbe(session);
        probe.NextPrompt().Prompt.ExpectedKinds.Should().Contain(nameof(MulliganCommand));

        var rejected = await session.SubmitAsync(new PassPriorityCommand());

        rejected.Accepted.Should().BeFalse();
        rejected.RejectionReason.Should().NotBeNullOrWhiteSpace();

        // The same prompt is still answerable.
        var accepted = await session.SubmitAsync(new MulliganCommand(Keep: true));
        accepted.Accepted.Should().BeTrue();
        probe.NextPrompt().Should().NotBeNull();
    }

    [Fact]
    public async Task Submit_AfterDispose_IsRejected()
    {
        var session = LocalGameSession.Start(Options());
        new SessionProbe(session).NextPrompt();
        await session.DisposeAsync();

        var result = await session.SubmitAsync(new MulliganCommand(Keep: true));

        result.Accepted.Should().BeFalse();
        result.RejectionReason.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Dispose_WithPromptPending_EndsEngineTask_AndASecondGameCanStart()
    {
        var first = LocalGameSession.Start(Options(seed: 1));
        new SessionProbe(first).NextPrompt();

        await first.DisposeAsync();

        first.EngineTask.IsCompleted.Should().BeTrue();

        await using var second = LocalGameSession.Start(Options(seed: 2));
        var prompt = new SessionProbe(second).NextPrompt();
        prompt.Prompt.ExpectedKinds.Should().Contain(nameof(MulliganCommand));
        second.ViewerId.Should().NotBe(first.ViewerId);
    }

    [Fact]
    public async Task EngineFault_SurfacesAsEndedFaulted()
    {
        var unobserved = new List<Exception>();
        void OnUnobserved(object? _, UnobservedTaskExceptionEventArgs e) { lock (unobserved) unobserved.Add(e.Exception); }
        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            var thrown = 0;
            await using var session = LocalGameSession.Start(Options(), new SessionTestHooks(
                ConfigureFacade: facade => facade.SubscribeEnvelopes(_ =>
                {
                    if (Interlocked.Exchange(ref thrown, 1) == 0)
                        throw new InvalidOperationException("boom from a test subscriber");
                })));
            var probe = new SessionProbe(session);

            var ended = probe.WaitFor<EndedMessage>();

            ended.Outcome.Should().Be(GameOutcome.Faulted);
            ended.FaultText.Should().Contain("boom from a test subscriber");

            // Nothing after Ended.
            probe.Drain();
            probe.Seen.Last().Should().BeOfType<EndedMessage>();

            await session.DisposeAsync();
            session.EngineTask.IsCompleted.Should().BeTrue();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            lock (unobserved) unobserved.Should().BeEmpty();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    [Fact]
    public async Task Concede_EndsTheGameAsLost()
    {
        await using var session = LocalGameSession.Start(Options());
        var probe = new SessionProbe(session);
        probe.NextPrompt();

        await session.ConcedeAsync();

        var ended = probe.WaitFor<EndedMessage>(timeout: TimeSpan.FromSeconds(10));
        ended.Outcome.Should().Be(GameOutcome.Lost);
        ended.WinnerId.Should().NotBeNull().And.NotBe(session.ViewerId);
        ended.FaultText.Should().BeNull();
        await session.EngineTask.WaitAsync(TimeSpan.FromSeconds(10));
        (await session.SubmitAsync(new MulliganCommand(Keep: true))).Accepted.Should().BeFalse();
    }

    [Fact]
    public async Task Events_AreViewerMasked_AndSeqIsIncreasing()
    {
        // The engine emits no event for opening hands or draw-step draws, so hidden-zone
        // events are rare. Against EldraziBroodscale the bot tutors (Library -> Hand), which the
        // engine masks per viewer. Scan a few seeds for a game that has one.
        var maskedOpponentEvents = 0;
        for (var seed = 1; seed <= 5 && maskedOpponentEvents == 0; seed++)
        {
            var envelopes = new System.Collections.Concurrent.ConcurrentQueue<EventEnvelope>();
            Guid opponentId = Guid.Empty;
            await using var session = LocalGameSession.Start(
                new LocalGameOptions("Tester", "Burn", "EldraziBroodscale", seed),
                new SessionTestHooks(ConfigureFacade: f =>
                {
                    opponentId = f.Bob.Id;
                    f.SubscribeEnvelopes(envelopes.Enqueue);
                }));
            var probe = new SessionProbe(session);
            await PlayPassivelyToEndAsync(session, probe);

            var events = probe.Seen.OfType<EventMessage>().Select(e => e.Event).ToList();
            events.Should().NotBeEmpty();
            events.Select(e => e.Seq).Should().BeInAscendingOrder()
                .And.OnlyHaveUniqueItems()
                .And.OnlyContain(s => s > 0);

            var delivered = events.ToDictionary(e => e.Seq);
            foreach (var envelope in envelopes.Where(e => e.PerPlayer != null))
            {
                // The session hands the viewer its own variant, never the full-reveal one.
                delivered.Should().ContainKey(envelope.Public.Seq);
                var mine = delivered[envelope.Public.Seq];
                mine.Payload.GetRawText().Should().Be(envelope.PerPlayer![session.ViewerId].Payload.GetRawText());

                if (Prop(envelope.Public.Payload, "ownerId")?.GetGuid() == opponentId
                    || Prop(envelope.Public.Payload, "playerId")?.GetGuid() == opponentId)
                {
                    Prop(mine.Payload, "cardName").Should().BeNull();
                    Prop(mine.Payload, "cardId").Should().BeNull();
                    Prop(mine.Payload, "hidden")!.Value.GetBoolean().Should().BeTrue();
                    maskedOpponentEvents++;
                }
            }
        }

        maskedOpponentEvents.Should().BePositive("some game should contain a hidden opponent card move");
    }

    /// <summary>Keep, pass, no attackers, no blockers, until the game ends.</summary>
    private static async Task PlayPassivelyToEndAsync(IGameSession session, SessionProbe probe)
    {
        for (var i = 0; i < 5000; i++)
        {
            var message = probe.WaitFor<SessionMessage>(m => m is PromptMessage or EndedMessage);
            if (message is EndedMessage ended)
            {
                ended.Outcome.Should().NotBe(GameOutcome.Faulted, ended.FaultText);
                return;
            }
            var kinds = ((PromptMessage)message).Prompt.ExpectedKinds;
            GameCommand answer = kinds switch
            {
                _ when kinds.Contains(nameof(MulliganCommand)) => new MulliganCommand(Keep: true),
                _ when kinds.Contains(nameof(PassPriorityCommand)) => new PassPriorityCommand(),
                _ when kinds.Contains(nameof(DeclareAttackersCommand)) => new DeclareAttackersCommand([]),
                _ when kinds.Contains(nameof(DeclareBlockersCommand)) => new DeclareBlockersCommand([]),
                _ => throw new InvalidOperationException($"Unexpected prompt {string.Join("/", kinds)}"),
            };
            var result = await session.SubmitAsync(answer);
            result.Accepted.Should().BeTrue(result.RejectionReason);
        }
        throw new InvalidOperationException("Game did not end within 5000 prompts.");
    }
    private static JsonElement? Prop(JsonElement payload, string name)
    {
        if (payload.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in payload.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)
                && p.Value.ValueKind != JsonValueKind.Null)
                return p.Value;
        return null;
    }
}
