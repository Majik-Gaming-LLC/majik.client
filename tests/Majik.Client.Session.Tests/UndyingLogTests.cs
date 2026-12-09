using System.Text.Json;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Core.Api.Dtos;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>Since engine a57cd061 every move into a graveyard is announced once, sacrifices
/// included. Yawgmoth sacrifices Young Wolf, which undying returns (CR 702.93a), with the view model
/// reading the game: each of the Wolf's two moves is announced once, no event makes two log lines,
/// and the return is in the log.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class UndyingLogTests
{
    private const string Yawgmoth = "Yawgmoth, Thran Physician";
    private const string Wolf = "Young Wolf";

    [Fact]
    public async Task AnUndyingReturn_IsAnnouncedOnce_AndLogged()
    {
        await using var game = PlacedGame.Start([(Yawgmoth, ZoneType.Battlefield), (Wolf, ZoneType.Battlefield)]);
        // The view model belongs to the thread that makes it, so the whole script runs on one.
        await Task.Factory.StartNew(() => Script(game), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private static void Script(PlacedGame game)
    {
        // The view model is the queue's only reader here, so the prompts come from it too.
        var vm = new MatchViewModel(game.Session, CardInfoService.Shared);
        var events = new List<EventDto>();
        IReadOnlyList<EventDto>? lastBatch = null;
        PromptModel? answered = null;
        Guid? wolf = null;
        var done = false;
        var quiet = 0;

        while (!done)
        {
            // A hang bound only: a game that stops asking fails here instead of looping for ever.
            if (!game.Session.HumanSeat.WaitForMessage(TimeSpan.FromMilliseconds(100)))
                (++quiet).Should().BeLessThan(600, "the game keeps asking until the script is done");
            vm.Pump();
            // LastEvents keeps the last pump's batch until the next change: take each batch once.
            if (!ReferenceEquals(vm.LastEvents, lastBatch)) events.AddRange(lastBatch = vm.LastEvents);
            vm.Ended.Should().BeNull("the script finishes inside the game");
            if (vm.CurrentPrompt is not { } prompt || ReferenceEquals(prompt, answered)) continue;
            answered = prompt;
            var state = game.Session.GetState()!;
            var command = game.Passive(new PlacedGame.Moment(prompt.Raw, prompt, vm.View, state));
            switch (prompt)
            {
                case PriorityPrompt p when wolf == null:
                    wolf = vm.View.You.Battlefield.Single(c => c.Name == Wolf).InstanceId;
                    var yawgmoth = vm.View.You.Battlefield.Single(c => c.Name == Yawgmoth).InstanceId;
                    // Its other ability costs mana, and there is none.
                    command = Intents.Activate(p.AbilitiesOf(yawgmoth).Single());
                    break;
                case PriorityPrompt when vm.View.Stack.Count == 0:
                    done = true;
                    continue;
                case PriorityPrompt:
                    command = Intents.Pass();
                    break;
                case TargetsPrompt { MinTargets: 0 }:
                    command = Intents.Targets([]);
                    break;
            }
            vm.Submit(command).Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            vm.LastRejection.Should().BeNull();
        }

        var moves = events.Where(e => e.Type == "CardMovedEvent" && Str(e.Payload, "cardId") == wolf.ToString())
            .Select(e => (From: Str(e.Payload, "from"), To: Str(e.Payload, "to"), e.Seq)).ToList();
        moves.Select(x => (x.From, x.To)).Should().Equal(("Battlefield", "Graveyard"), ("Graveyard", "Battlefield"));
        vm.Log.Where(l => !l.IsMinor && l.Seq > 0).Select(l => l.Seq).Should().OnlyHaveUniqueItems("one event is at most one log line");
        vm.Log.Where(l => !l.IsMinor && l.Seq == moves[1].Seq).Select(l => l.Text)
            .Should().Equal([$"{Wolf} enters the battlefield"], "the return has its own log line");
    }

    private static string? Str(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
