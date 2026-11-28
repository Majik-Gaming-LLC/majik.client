using System.Diagnostics;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session;
using Majik.Client.Session.Scripting;

namespace Majik.Client.Presentation.Tests;

/// <summary>The whole stack below Godot: a real local game, driven only through the view model
/// the way the Godot layer will drive it: one "UI" thread that pumps every frame and answers
/// <c>CurrentPrompt.Raw</c>.</summary>
public class ViewModelFullGameTests
{
    [Theory]
    [InlineData(AnswerPolicy.Active)]
    [InlineData(AnswerPolicy.Passive)]
    public async Task ViewModel_DrivenBySimpleAnswerer_PlaysAFullGame(AnswerPolicy policy)
    {
        await using var session = LocalGameSession.Start(new LocalGameOptions("Tester", "Burn", "Prowess", Seed: 1));
        // A dedicated thread plays the part of Godot's main thread.
        var result = await Task.Factory.StartNew(() => FrameLoop(session, policy),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

        result.Ended.Outcome.Should().BeOneOf(GameOutcome.Won, GameOutcome.Lost, GameOutcome.Draw);
        result.Vm.CurrentPrompt.Should().BeNull();
        result.Prompts.Should().BeGreaterThan(5);
        result.Changes.Should().BeGreaterThan(result.Prompts);
        result.SawBoard.Should().BeTrue();
        result.ChangedThreads.Should().ContainSingle("Changed is raised only on the pumping thread");
        result.Vm.Log.Should().Contain(l => l.EventType == "TurnStartedEvent");
        result.Vm.Log.Should().NotContain(l => l.EventType == "PromptDefect");
        result.Vm.View.ViewerId.Should().Be(session.ViewerId);
    }

    private sealed record Run(MatchViewModel Vm, EndedMessage Ended, int Prompts, int Changes, bool SawBoard, HashSet<int> ChangedThreads);

    private static Run FrameLoop(LocalGameSession session, AnswerPolicy policy)
    {
        var vm = new MatchViewModel(session, CardInfoService.Shared);
        var answerer = new SimplePromptAnswerer(policy);
        var prompts = 0;
        var changes = 0;
        var threads = new HashSet<int>();
        vm.Changed += () => { changes++; threads.Add(Environment.CurrentManagedThreadId); };
        PromptModel? answered = null;
        var sawBoard = false;

        var sw = Stopwatch.StartNew();
        while (vm.Ended == null)
        {
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(120), "the game should end");
            vm.Pump();
            sawBoard |= vm.View.You.Battlefield.Any() || vm.View.Opponent.Battlefield.Any();
            if (vm.CurrentPrompt is { } prompt && !ReferenceEquals(prompt, answered))
            {
                prompt.Should().NotBeOfType<UnknownPrompt>();
                prompt.PlayerId.Should().Be(vm.ViewerId);
                answered = prompt;
                prompts++;
                // The answerer sees only what the UI sees: the prompt and the masked snapshot.
                var submit = vm.Submit(answerer.Answer(prompt.Raw, session.GetState()!));
                submit.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
                vm.LastRejection.Should().BeNull();
            }
            else
            {
                Thread.Sleep(1); // next frame
            }
        }
        return new Run(vm, vm.Ended, prompts, changes, sawBoard, threads);
    }
}