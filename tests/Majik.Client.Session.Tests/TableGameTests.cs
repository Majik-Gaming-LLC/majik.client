using System.Collections.Concurrent;
using System.Diagnostics;
using Majik.Bot;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api;
using Majik.Core.Api.Dtos;
using Majik.Core.Game;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>
/// majik.client#190 with the real engine: a local game of three and of four seats, one scripted
/// person against bots (engine #4777 seats 2 to 5 players). These are Modern tables, which no screen
/// offers (<c>TableSeatTests</c> plays the Commander ones through the session layer), so the game is
/// started on the facade directly; everything the client reads
/// goes the way it does in a real game: the viewer's masked snapshot and prompt, through
/// <see cref="PromptClassifier"/> and <see cref="MatchViewBuilder"/>, into the same clickable-home
/// model the match screen draws (<see cref="PickHomes"/>, <see cref="PromptReach"/>).
/// <para>The person's deck is Mountains and Lightning Bolts ("any target", CR 115.4): its targets
/// prompt must offer every other player at the table, each on a plate of their own.</para>
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class TableGameTests(ITestOutputHelper output)
{
    private static readonly TimeSpan Silence = TimeSpan.FromSeconds(60);

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ALocalGameAgainstBots_IsAListOfPlayers_AndATargetedPlayerPromptOffersEveryOpponent(int seats)
    {
        const int seed = 3;
        var repo = CardPool.Value;
        var bolts = Enumerable.Repeat("Mountain", 24).Concat(Enumerable.Repeat("Lightning Bolt", 36)).ToList();
        var setup = new List<SeatSetup> { new("Tester", BuiltInDecks.BuildCards(repo, "(custom)", bolts)) };
        for (var i = 1; i < seats; i++) setup.Add(new SeatSetup($"Bot {i} — Burn", BuiltInDecks.BuildCards(repo, "Burn", BuiltInDecks.GetCardNames("Burn"))));

        using var facade = GameFacade.Create(new GameSetup(setup, repo, new GameOptions()));
        facade.Seats.Should().HaveCount(seats);
        var human = facade.Seats[0].Id;
        foreach (var bot in facade.Seats.Skip(1))
            facade.ReplaceAgent(bot.Id, BotSeat.Create(bot, "Burn", seed));

        var prompts = new ConcurrentQueue<PromptDto>();
        using var arrived = new SemaphoreSlim(0);
        using var subscription = facade.SubscribePrompts(p =>
        {
            if (p.PlayerId != human) return;
            prompts.Enqueue(p);
            arrived.Release();
        });
        using var cts = new CancellationTokenSource();
        var engine = Task.Run(async () =>
        {
            await facade.StartFullGameAsync(firstPlayerSlot: 0, maxTurns: 6 * seats, ct: cts.Token,
                rng: new Majik.Core.Random.GameRandom(seed), autoPassPrefsProvider: _ => AutoPassPrefs.Default);
            return await facade.FullGameTask!;
        });

        var answerer = new SimplePromptAnswerer(AnswerPolicy.Active, seed: seed);
        var seatOrder = facade.Seats.Select(p => p.Id).ToList();
        var others = seatOrder.Where(id => id != human).ToList();
        var playerTargets = new List<TargetsPrompt>();
        var kinds = new SortedDictionary<string, int>();
        var answeredCount = 0;
        var turn = 0;
        var silence = Stopwatch.StartNew();
        try
        {
            // Until the bolt has asked for its target and every seat has had two turns, or the game ends.
            while (!engine.IsCompleted && !(playerTargets.Count > 0 && turn > 2 * seats))
            {
                if (!await arrived.WaitAsync(TimeSpan.FromMilliseconds(250)))
                {
                    if (silence.Elapsed > Silence)
                        throw new FullGameFailure($"{seats} seats, turn {turn}, after {answeredCount} prompts: no prompt for {Silence.TotalSeconds:F0} s");
                    continue;
                }
                silence.Restart();
                if (!prompts.TryDequeue(out var prompt)) continue;
                var state = facade.GetStateFor(human) ?? throw new FullGameFailure("no state at a prompt");
                turn = state.TurnNumber;
                var model = PromptClassifier.Classify(prompt);
                var view = MatchViewBuilder.Build(state, human, model);
                var where = $"{seats} seats, turn {turn}, {model.GetType().Name} \"{prompt.Label}\"";
                kinds[model.GetType().Name] = kinds.GetValueOrDefault(model.GetType().Name) + 1;

                // The view is the table: every seat, in the engine's seat order, the viewer among them.
                view.Players.Select(p => p.Id).Should().Equal(seatOrder, where);
                view.You.Id.Should().Be(human, where);
                view.Others.Select(p => p.Id).Should().Equal(others, "seat 0 looks round the table in turn order; " + where);
                view.Players.Should().OnlyContain(p => p.Name.Length > 0 && p.LibraryCount + p.HandCount > 0, where);
                view.Others.Should().OnlyContain(p => p.Hand.All(c => c.IsHidden || c.IsRevealed), "another player's hand is masked; " + where);
                TableFocus.Shown(view).Id.Should().Be(view.Others.First(p => !p.HasLost).Id, where);
                foreach (var other in others)
                    TableFocus.Shown(view, pinned: other).Id.Should().Be(other, "any other player's side can be the one drawn; " + where);
                model.Should().NotBeOfType<UnknownPrompt>(where);

                // Every legal choice has a clickable home, as in a two-seat game (#92, #93).
                PickHomes.Unhomed(model, view).Should().BeEmpty(where);
                PromptReach.Check(model, view, state).Should().BeEmpty(where);

                if (model is TargetsPrompt targets && targets.CandidateIds.Any(id => view.Player(id) != null))
                {
                    playerTargets.Add(targets);
                    // "Any target" (CR 115.4): every other player is offered, lit, and on the table.
                    foreach (var other in view.Others)
                    {
                        targets.CandidateIds.Should().Contain(other.Id, $"{other.Name} is a legal target; {where}");
                        other.IsSelectable.Should().BeTrue($"{other.Name}'s plate lights; {where}");
                        PickHomes.HomeOf(other.Id, targets, view).Kind.Should().Be(PickHomeKind.Board, where);
                    }
                }

                var command = answerer.Answer(prompt, state);
                if (command.PlayerId == Guid.Empty) command = command with { PlayerId = human };
                var submitted = facade.SubmitAsync(command, CancellationToken.None);
                if (submitted.IsFaulted)
                    throw new FullGameFailure($"{where}: {command.GetType().Name} rejected: {submitted.Exception!.GetBaseException().Message}");
                _ = submitted.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                answeredCount++;
            }
            if (engine.IsFaulted) throw new FullGameFailure($"{seats} seats, turn {turn}: the engine stopped: {engine.Exception!.GetBaseException()}");
        }
        finally
        {
            await cts.CancelAsync();
            await Task.WhenAny(engine, Task.Delay(TimeSpan.FromSeconds(10)));
            _ = engine.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        }

        output.WriteLine($"{seats} seats: {answeredCount} prompts answered to turn {turn}: "
            + string.Join(", ", kinds.Select(k => $"{k.Key} x{k.Value}")) + $"; {playerTargets.Count} prompts offered players");
        playerTargets.Should().NotBeEmpty("a deck of Lightning Bolts asks for a target once it has a Mountain");
        answeredCount.Should().BeGreaterThan(seats, "the person played through several turns of the table");
    }
}
