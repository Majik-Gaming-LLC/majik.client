using System.Diagnostics;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;

namespace Majik.Client.Session.Tests;

/// <summary>
/// The seat-agnostic host (spec "After M1": a player-hosted online game runs the engine with two
/// human seats). Each human seat has its own session, queue, masked state and events.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public class GameHostTests
{
    private static GameHostOptions TwoHumans(int seed = 1) => new(
        [new SeatOptions("Ann", "Burn"), new SeatOptions("Ben", "Prowess")],
        seed);

    [Fact]
    public void BotSeats_AreTheEnginesBotSeat()
    {
        // majik.client#45: the client's bot is the engine's seat bot (the gate plays the same one).
        GameHost.BotConfigFor("Burn", 3, BotPolicy.Heuristic).Should().Be(Majik.Bot.BotSeat.ConfigFor("Burn", 3));
        GameHost.BotConfigFor("Burn", 3, BotPolicy.Heuristic).SimCombatWorkBudget.Should().BeNull("the default search always completes");
        GameHost.BotConfigFor("Burn", 3, BotPolicy.Mcts).Strategy.Should().Be("mcts");
        Enumerable.Range(1, 50).Select(seed => GameHost.FirstPlayerSlot(seed)).Should().Equal(Enumerable.Range(1, 50).Select(Majik.Bot.BotSeat.FirstPlayerSlot));
    }

    [Fact]
    public async Task TwoHumanSeats_EachSeeOnlyTheirOwnHand()
    {
        await using var host = GameHost.Start(TwoHumans());
        var alice = host.SessionFor(Seat.Alice);
        var bob = host.SessionFor(Seat.Bob);
        alice.ViewerId.Should().Be(host.PlayerId(Seat.Alice)).And.NotBe(bob.ViewerId);
        // Opening hands are dealt and kept seat by seat, in turn order. Keep both, then look at
        // the first prompt after that.
        var sessions = new[] { alice, bob };
        var asked = new bool[2];
        var sw = Stopwatch.StartNew();
        while (true)
        {
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(30));
            var i = Array.FindIndex(sessions, HasPrompt);
            if (i < 0) { await Task.Delay(5); continue; }
            if (asked.All(a => a)) break;
            asked[i] = true;
            (await sessions[i].SubmitAsync(new MulliganCommand(Keep: true))).Accepted.Should().BeTrue();
        }

        foreach (var (me, them) in new[] { (alice, bob), (bob, alice) })
        {
            var state = me.GetState()!;
            state.YouPlayerId.Should().Be(me.ViewerId);
            state.Players.Single(p => p.Id == me.ViewerId).Hand.Cards.Should().HaveCount(7)
                .And.OnlyContain(c => c.InstanceId != Guid.Empty && c.Name != "(hidden)");
            state.Players.Single(p => p.Id == them.ViewerId).Hand.Cards.Should().HaveCount(7)
                .And.OnlyContain(c => c.InstanceId == Guid.Empty && c.Name == "(hidden)");
        }
    }

    [Fact]
    public async Task TwoHumanSeats_PromptsRouteToTheRightSession()
    {
        await using var host = GameHost.Start(TwoHumans());
        var sessions = new[] { host.SessionFor(Seat.Alice), host.SessionFor(Seat.Bob) };
        var probes = sessions.Select(s => new SessionProbe(s)).ToArray();
        var answerer = new SimplePromptAnswerer();
        var promptsPerSeat = new int[2];

        // Answer the first 30 prompts of the game, whichever seat they are for.
        var sw = Stopwatch.StartNew();
        while (promptsPerSeat.Sum() < 30)
        {
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60));
            for (var i = 0; i < 2; i++)
            {
                if (!sessions[i].TryDequeue(out var message))
                    continue;
                probes[i].Seen.Add(message);
                message.Should().NotBeOfType<EndedMessage>();
                if (message is not PromptMessage { Prompt: var prompt }) continue;
                prompt.PlayerId.Should().Be(sessions[i].ViewerId, "a seat only ever receives its own prompts");
                promptsPerSeat[i]++;
                var result = await sessions[i].SubmitAsync(answerer.Answer(prompt, sessions[i].GetState()!));
                result.Accepted.Should().BeTrue(result.RejectionReason);
            }
            await Task.Delay(1);
        }

        promptsPerSeat.Should().OnlyContain(n => n > 0, "both seats are asked things");
        // A seat cannot answer for the other.
        var foreign = await sessions[0].SubmitAsync(new PassPriorityCommand { PlayerId = sessions[1].ViewerId });
        foreign.Accepted.Should().BeFalse();
    }

    [Fact]
    public async Task TwoScriptedHumans_PlayAFullGame()
    {
        await using var host = GameHost.Start(TwoHumans(seed: 2));
        var sessions = new[] { host.SessionFor(Seat.Alice), host.SessionFor(Seat.Bob) };
        var answerers = new[] { new SimplePromptAnswerer(), new SimplePromptAnswerer() };
        var ended = new EndedMessage?[2];

        var silence = Stopwatch.StartNew();
        while (ended.Any(e => e == null))
        {
            silence.Elapsed.Should().BeLessThan(FullGameRunner.Silence, "the game must keep moving");
            var moved = false;
            for (var i = 0; i < 2; i++)
            {
                if (ended[i] != null || !sessions[i].TryDequeue(out var message)) continue;
                moved = true;
                switch (message)
                {
                    case PromptMessage { Prompt: var prompt }:
                        var result = await sessions[i].SubmitAsync(answerers[i].Answer(prompt, sessions[i].GetState()!));
                        result.Accepted.Should().BeTrue(result.RejectionReason);
                        break;
                    case EndedMessage e:
                        ended[i] = e;
                        break;
                }
            }
            if (moved) silence.Restart();
            else await Task.Delay(1);
        }

        ended[0]!.WinnerId.Should().Be(ended[1]!.WinnerId);
        ended.Should().OnlyContain(e => e!.Outcome != GameOutcome.Faulted);
        if (ended[0]!.WinnerId is { } winner)
        {
            var winnerSeat = winner == sessions[0].ViewerId ? 0 : 1;
            ended[winnerSeat]!.Outcome.Should().Be(GameOutcome.Won);
            ended[1 - winnerSeat]!.Outcome.Should().Be(GameOutcome.Lost);
        }
        else
        {
            ended.Should().OnlyContain(e => e!.Outcome == GameOutcome.Draw);
        }
    }

    [Fact]
    public async Task TwoHumanSeats_Concede_LosesForTheConcederAndWinsForTheOther()
    {
        await using var host = GameHost.Start(TwoHumans() with { FirstSeat = Seat.Alice });
        var alice = host.SessionFor(Seat.Alice);
        var bob = host.SessionFor(Seat.Bob);
        var aliceProbe = new SessionProbe(alice);
        aliceProbe.NextPrompt();

        await bob.ConcedeAsync();

        var bobEnd = new SessionProbe(bob).WaitFor<EndedMessage>(timeout: TimeSpan.FromSeconds(10));
        var aliceEnd = aliceProbe.WaitFor<EndedMessage>(timeout: TimeSpan.FromSeconds(10));
        bobEnd.Outcome.Should().Be(GameOutcome.Lost);
        aliceEnd.Outcome.Should().Be(GameOutcome.Won);
        aliceEnd.WinnerId.Should().Be(alice.ViewerId);
        bobEnd.WinnerId.Should().Be(alice.ViewerId);
        aliceProbe.Seen.OfType<EventMessage>().Where(e => e.Event.Type == "PlayerLostEvent")
            .Should().ContainSingle().Which.Event.Payload.GetProperty("playerId").GetGuid().Should().Be(bob.ViewerId);
        alice.GetState()!.Players.Single(p => p.Id == bob.ViewerId).HasLost.Should().BeTrue();
    }

    private static bool HasPrompt(IGameSession session)
    {
        while (session.TryDequeue(out var m))
            if (m is PromptMessage) return true;
        return false;
    }

    [Fact]
    public async Task SessionFor_ABotSeat_Throws()
    {
        await using var host = GameHost.Start(TwoHumans() with
        {
            Seats = [new SeatOptions("Ann", "Burn"), new SeatOptions("Bot", "Prowess", SeatController.Bot)],
        });
        FluentActions.Invoking(() => host.SessionFor(Seat.Bob)).Should().Throw<ArgumentException>();
        host.SessionFor(Seat.Alice).Should().BeSameAs(host.SessionFor(Seat.Alice));
    }
}
