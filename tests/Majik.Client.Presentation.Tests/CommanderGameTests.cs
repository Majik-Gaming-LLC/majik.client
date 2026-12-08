using System.Diagnostics;
using FluentAssertions;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Xunit;
using Xunit.Abstractions;

namespace Majik.Client.Presentation.Tests;

/// <summary>
/// A real Commander game through the view model (#187): what the match screen is given at each
/// step of casting the commander, losing it, taking it back (CR 903.9a), casting it again with the
/// tax (CR 903.8) and winning on 21 commander damage (CR 903.10a).
/// </summary>
[Trait("Category", "FullGame")]
public sealed class CommanderGameTests(ITestOutputHelper output)
{
    private const string Akroma = CommanderPosition.Commander;

    [Fact]
    public async Task TheViewCarriesTheCommanderThroughAWholeGame()
    {
        var (session, _) = CommanderPosition.Start(seed: 1);
        await using var disposing = session;
        await Task.Factory.StartNew(() => Play(session), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void Play(LocalGameSession session)
    {
        var vm = new MatchViewModel(session, CardInfoService.Shared);
        PromptModel? answered = null;
        var casts = new List<string>();
        var taxes = new List<string>();
        var damage = new List<int>();
        var questions = new List<string>();
        var killed = false;
        var landTurn = -1;
        var sw = Stopwatch.StartNew();
        while (vm.Ended == null)
        {
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(90), "the game should end");
            vm.Pump();
            if (vm.CurrentPrompt is not { } prompt || ReferenceEquals(prompt, answered))
            {
                Thread.Sleep(1);
                continue;
            }
            answered = prompt;
            var view = vm.View;
            var you = view.You;
            var other = view.Others.Single();
            var taken = other.CommanderDamage.Sum(d => d.Damage);
            if (taken > 0 && !damage.Contains(taken)) damage.Add(taken);
            GameCommand command;
            switch (prompt)
            {
                case MulliganPrompt:
                    you.Life.Should().Be(40);
                    you.Command.Should().ContainSingle().Which.IsCommander.Should().BeTrue();
                    other.Command.Should().ContainSingle().Which.Name.Should().Be(CommanderPosition.BotCommander);
                    view.LethalCommanderDamage.Should().Be(21);
                    command = Intents.Keep();
                    break;
                case YesNoPrompt q:
                    questions.Add(q.Question);
                    command = Intents.YesNo(true);
                    break;
                case PayManaPrompt:
                    command = Intents.AutoPayMana();
                    break;
                case TargetsPrompt:
                    command = Intents.Targets([you.Battlefield.Single(c => c.Name == Akroma).InstanceId]);
                    break;
                case AttackersPrompt:
                    command = Intents.Attack(((AttackersPrompt)prompt).EligibleAttackerIds, other.Id);
                    break;
                case PriorityPrompt p:
                    var main = view.IsYourTurn && view.Stack.Count == 0 && (view.Phase ?? "").Contains("Main", StringComparison.Ordinal);
                    var commander = you.Command.FirstOrDefault();
                    var removal = you.Hand.FirstOrDefault(c => c.Name == CommanderPosition.Removal);
                    var land = you.Hand.FirstOrDefault(c => p.PlayableLandIds.Contains(c.InstanceId));
                    if (main && commander != null && p.CastableCardIds.Contains(commander.InstanceId))
                    {
                        var option = p.OptionsFor(commander.InstanceId).Single();
                        option.Zone.Should().Be("Command");
                        casts.Add(option.ManaCost);
                        taxes.Add(you.Commanders.Single().Tax);
                        command = Intents.Cast(commander.InstanceId, option.Id);
                    }
                    else if (main && !killed && removal != null && p.CastableCardIds.Contains(removal.InstanceId)
                             && you.Battlefield.Any(c => c.Name == Akroma && c.IsCommander))
                    {
                        killed = true;
                        command = Intents.Cast(removal.InstanceId, p.OptionsFor(removal.InstanceId).FirstOrDefault()?.Id);
                    }
                    else if (main && land != null && landTurn != view.TurnNumber)
                    {
                        landTurn = view.TurnNumber;
                        command = Intents.PlayLand(land.InstanceId);
                    }
                    else command = Intents.Pass();
                    break;
                default:
                    throw new InvalidOperationException($"unexpected prompt {prompt.GetType().Name}: {prompt.Text}");
            }
            vm.Submit(command).Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            vm.LastRejection.Should().BeNull();
        }

        output.WriteLine(string.Join("\n", vm.Log.Where(l => !l.IsMinor).Select(l => l.Text)));
        damage.Should().Equal(6, 12, 18);
        vm.Log.Where(l => !l.IsMinor).Select(l => l.Text).Should()
            .Contain($"{Akroma} goes to the command zone")
            .And.Contain(t => t.StartsWith($"You cast {Akroma} for ", StringComparison.Ordinal))
            .And.NotContain(t => t.Contains("from command", StringComparison.Ordinal));
        casts.Should().Equal("{5}{W}{W}{W}", "{7}{W}{W}{W}");
        taxes.Should().Equal("{0}", "{2}");
        questions.Should().Equal($"Put {Akroma} into the command zone from your graveyard?");
        vm.Ended.Should().NotBeNull();
        vm.Ended!.Outcome.Should().Be(GameOutcome.Won);
        vm.Log.Should().Contain(l => l.Text.EndsWith($"24 commander damage from {Akroma}", StringComparison.Ordinal));
        var recap = vm.Recap(vm.Ended, vm.View, 200);
        recap.Ending.Should().Be(EndingKind.CommanderDamage);
    }
}
