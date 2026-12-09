using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>#53 (engine #4248) from a placed position, two scripted people: on Alice's turn, Bob's
/// seat is asked for the target of their Protective Parents' death trigger (Alice kills them with
/// Lightning Bolt) and whether to search after Alice's Path to Exile on their Young Wolf. Both answers
/// are accepted and take effect.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class OffTurnPromptTests
{
    [Fact]
    public async Task OnTheOpponentsTurn_ASeatIsAskedItsOwnTargetsAndYesNo()
    {
        string[] mine = ["Lightning Bolt", "Path to Exile", "Mountain", "Plains"];
        string[] theirs = ["Protective Parents", "Young Wolf"];
        var hooks = new SessionTestHooks(
            ConfigureFacade: f =>
            {
                var alice = f.SeatsAsSetUp[Seat.Alice];
                foreach (var name in mine)
                    f.Place(alice, alice.Zones.Library.GetCards().First(c => c.Name == name),
                        name is "Mountain" or "Plains" ? ZoneType.Battlefield : ZoneType.Hand);
                var bob = f.SeatsAsSetUp[Seat.Bob];
                foreach (var name in theirs)
                    f.Place(bob, bob.Zones.Library.GetCards().First(c => c.Name == name), ZoneType.Battlefield);
            },
            DeckCards: Seat.Cards(
                [.. mine, .. Enumerable.Repeat("Wastes", 56)], [.. theirs, .. Enumerable.Repeat("Wastes", 58)]));
        await using var host = GameHost.Start(new GameHostOptions(
            [new SeatOptions("Alice", "Burn"), new SeatOptions("Bob", "Burn")], Seed: 1, MaxTurns: 2, FirstSeat: Seat.Alice), hooks);
        IGameSession[] sessions = [host.SessionFor(Seat.Alice), host.SessionFor(Seat.Bob)];
        var probes = sessions.Select(s => new SessionProbe(s)).ToArray();
        var read = new int[2];
        var passive = new SimplePromptAnswerer(AnswerPolicy.Passive);
        var asked = new List<string>();
        var hadRole = false;

        while (true)
        {
            var (seat, prompt) = NextPrompt(probes, read);
            var state = sessions[seat].GetState()!;
            var model = PromptClassifier.Classify(prompt);
            var view = MatchViewBuilder.Build(state, prompt.PlayerId, model);
            var command = passive.Answer(prompt, state);
            hadRole |= view.Players.Any(x => x.Battlefield.Any(c => c.Name == "Young Hero"));
            if (seat == Seat.Alice && model is PriorityPrompt p)
            {
                command = Intents.Pass();
                if (view.Stack.Count == 0 && (view.Phase ?? "").Contains("Main", StringComparison.Ordinal))
                {
                    if (view.You.Hand.FirstOrDefault(c => c.Name is "Lightning Bolt" or "Path to Exile") is not { } spell) break;
                    command = Intents.Cast(spell.InstanceId, p.OptionsFor(spell.InstanceId).FirstOrDefault()?.Id);
                }
            }
            else if (seat == Seat.Alice && model is TargetsPrompt)
            {
                var other = view.Others.Single().Battlefield;
                command = Intents.Targets([(other.FirstOrDefault(c => c.Name == "Protective Parents") ?? other.Single(c => c.Name == "Young Wolf")).InstanceId]);
            }
            else if (seat == Seat.Bob && model is TargetsPrompt or YesNoPrompt)
            {
                view.IsYourTurn.Should().BeFalse("it is Alice's turn");
                asked.Add($"{(model is TargetsPrompt ? "targets" : "yes/no")} {prompt.YesNoView?.SourceCardName}".TrimEnd());
                // "Up to one target creature you control": the Role goes on the Wolf.
                if (model is TargetsPrompt) command = Intents.Targets([view.You.Battlefield.Single(c => c.Name == "Young Wolf").InstanceId]);
            }
            var result = await sessions[seat].SubmitAsync(command);
            result.Accepted.Should().BeTrue($"seat {seat} {command.GetType().Name}: {result.RejectionReason}");
        }

        asked.Should().Equal("targets", "yes/no Path to Exile");
        var end = sessions[Seat.Alice].GetState()!.Players;
        hadRole.Should().BeTrue("the trigger put its Role on the creature Bob chose");
        end.SelectMany(x => x.Exile.Cards).Select(c => c.Name).Should().Equal(["Young Wolf"]);
    }

    private static (int Seat, PromptDto Prompt) NextPrompt(SessionProbe[] probes, int[] read)
    {
        for (var wait = 0; wait < 1200; wait++)
        {
            for (var seat = 0; seat < probes.Length; seat++)
            {
                probes[seat].Drain();
                while (read[seat] < probes[seat].Seen.Count)
                {
                    var message = probes[seat].Seen[read[seat]++];
                    if (message is PromptMessage p) return (seat, p.Prompt);
                    if (message is EndedMessage ended)
                        throw new InvalidOperationException($"the game ended first: {ended.Outcome} {ended.FaultText}");
                }
            }
            Thread.Sleep(50);
        }
        throw new TimeoutException("neither seat was asked anything");
    }
}
