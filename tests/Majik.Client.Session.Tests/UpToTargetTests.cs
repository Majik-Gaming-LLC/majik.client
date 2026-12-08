using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>#116 with the real engine (engine #4356): Yawgmoth, Thran Physician's "Pay 1 life,
/// Sacrifice another creature: Put a -1/-1 counter on up to one target creature and draw a card"
/// asks for its target with a minimum of 0 (CR 115.1b). The screen confirms it with "No target"
/// (<see cref="TargetPick"/>), the scripted player answers it with no target, the engine accepts
/// that, and the rest of the ability resolves: the player draws, and no -1/-1 counter is put.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class UpToTargetTests(ITestOutputHelper output)
{
    private const string Yawgmoth = "Yawgmoth, Thran Physician";

    [Fact]
    public async Task YawgmothsAbility_AnsweredWithNoTarget_IsAccepted_AndStillDraws()
    {
        // Yawgmoth and cheap creatures to sacrifice, on lands that cast them.
        var deck = Enumerable.Repeat(Yawgmoth, 8).Concat(Enumerable.Repeat("Young Wolf", 16))
            .Concat(Enumerable.Repeat("Swamp", 20)).Concat(Enumerable.Repeat("Forest", 16)).ToList();
        var none = new List<(int Seed, bool Drew, bool Counter, string Primary)>();
        for (var seed = 1; seed <= 6 && none.Count == 0; seed++)
        {
            var s = seed;
            Guid human = Guid.Empty;
            string? lastActivated = null;
            // After a no-target answer to Yawgmoth's ability: what happens until Yawgmoth's ability resolves.
            (bool Watching, bool Drew, bool Counter, string Primary) window = (false, false, false, "");
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Yawg", "Burn", seed, MaxTurns: 14),
                new SimplePromptAnswerer(AnswerPolicy.Thorough),
                answeredWithState: (prompt, command, state) =>
                {
                    human = prompt.PlayerId;
                    if (command is ActivateAbilityCommand a)
                        lastActivated = state.Players.SelectMany(p => p.Battlefield.Cards).FirstOrDefault(c => c.InstanceId == a.PermanentInstanceId)?.Name;
                    if (PromptClassifier.Classify(prompt) is not TargetsPrompt { MinTargets: 0 } t || lastActivated != Yawgmoth
                        || command is not ChooseTargetsCommand { TargetInstanceIds.Count: 0 } || none.Any(n => n.Seed == s) || window.Watching) return;
                    window = (true, false, false, new TargetPick(t).PrimaryLabel(_ => "?"));
                },
                onEvent: e =>
                {
                    if (!window.Watching) return;
                    if (e.Type == "CardDrawnEvent" && e.Payload.TryGetProperty("playerId", out var p) && p.GetGuid() == human) window.Drew = true;
                    if (e.Type == "CounterAddedEvent") window.Counter = true;
                    if (e.Type == "StackObjectResolvedEvent" && e.Payload.TryGetProperty("description", out var d) && d.GetString()?.Contains("Yawgmoth", StringComparison.Ordinal) == true)
                    {
                        none.Add((s, window.Drew, window.Counter, window.Primary));
                        window = (false, false, false, "");
                    }
                },
                hooks: new SessionTestHooks(DeckCards: Seat.Cards(deck)));
        }

        foreach (var n in none) output.WriteLine($"Yawg vs Burn seed {n.Seed}: no target ({n.Primary}), drew {n.Drew}, -1/-1 counter {n.Counter}");
        none.Should().NotBeEmpty("a Yawgmoth game activates its ability within 6 seeds, and the first \"up to\" prompt is answered with none");
        none.Should().OnlyContain(n => n.Primary == TargetPick.NoTarget, "the screen offers \"No target\" for it");
        none.Should().OnlyContain(n => n.Drew, "the rest of the ability resolves: draw a card");
        none.Should().OnlyContain(n => !n.Counter, "no target, so no -1/-1 counter");
    }
}
