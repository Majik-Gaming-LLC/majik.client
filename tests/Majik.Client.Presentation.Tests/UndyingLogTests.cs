using System.Diagnostics;
using System.Text.Json;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Session;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Dtos;
using Xunit.Abstractions;

namespace Majik.Client.Presentation.Tests;

/// <summary>Since engine a57cd061 every move into a graveyard is announced once, sacrifices and
/// token deaths included (more <c>CardMovedEvent</c>s). Real Yawg games (Young Wolf's undying,
/// Yawgmoth's sacrifices) through the view model: no move is announced twice, no event makes two
/// log lines; an undying return is listed with its log lines (or as unannounced when no move says so).</summary>
public class UndyingLogTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Category", "FullGame")]
    public async Task UndyingReturns_AreLoggedOnce_AndNoMoveShowsTwice()
    {
        const int games = 30;
        var duplicateMoves = new List<string>();
        var unannounced = new List<string>();
        var twoLines = new List<string>();
        var returns = new List<string>();
        var moves = 0;
        for (var seed = 1; seed <= games; seed++)
        {
            await using var session = LocalGameSession.Start(new LocalGameOptions("Tester", "Yawg", "Burn", Seed: seed, MaxTurns: 16));
            var (vm, events) = await Task.Factory.StartNew(() => FrameLoop(session),
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

            // Each card's moves in order. The same move twice with no other event about the card
            // between is a double announcement; with events between (an undying trigger resolving),
            // the card came back without a move being announced.
            var lastMove = new Dictionary<string, (string From, string To, long Seq)>();
            var diedAt = new Dictionary<string, long>();
            foreach (var e in events.Where(e => e.Type == "CardMovedEvent"))
            {
                moves++;
                var id = Str(e.Payload, "cardId") ?? "";
                var name = Str(e.Payload, "cardName") ?? "?";
                var (from, to) = (Str(e.Payload, "from") ?? "", Str(e.Payload, "to") ?? "");
                if (id.Length > 0 && lastMove.TryGetValue(id, out var prev) && prev.From == from && prev.To == to)
                {
                    var between = events.Where(o => o.Seq > prev.Seq && o.Seq < e.Seq && o.Payload.ToString().Contains(id, StringComparison.OrdinalIgnoreCase))
                        .Select(o => o.Type).Distinct().ToList();
                    (between.Count == 0 ? duplicateMoves : unannounced).Add(
                        $"seed {seed}: {name} {from} -> {to} at {prev.Seq} and {e.Seq}" + (between.Count == 0 ? "" : $" (between: {string.Join(", ", between)})"));
                }
                if (id.Length > 0) lastMove[id] = (from, to, e.Seq);
                if (from == "Battlefield" && to == "Graveyard") diedAt[id] = e.Seq;
                else if (from == "Graveyard" && to == "Battlefield" && diedAt.TryGetValue(id, out var died))
                {
                    var lines = vm.Log.Where(l => !l.IsMinor && l.Seq >= died && l.Seq <= e.Seq && l.Text.Contains(name, StringComparison.Ordinal))
                        .Select(l => l.Text).ToList();
                    returns.Add($"seed {seed}: {name}: {string.Join(" | ", lines)}");
                }
            }
            foreach (var g in vm.Log.Where(l => !l.IsMinor && l.Seq > 0).GroupBy(l => l.Seq).Where(g => g.Count() > 1))
                twoLines.Add($"seed {seed}: event {g.Key}: {string.Join(" | ", g.Select(l => l.Text))}");
        }

        output.WriteLine($"{moves} card moves in {games} games; {returns.Count} announced returns from the graveyard");
        foreach (var r in returns) output.WriteLine($"RETURN {r}");
        // An engine gap, reported (not failed): the client shows only announced moves.
        foreach (var u in unannounced) output.WriteLine($"UNANNOUNCED RETURN {u}");
        foreach (var d in duplicateMoves) output.WriteLine($"DUPLICATE {d}");
        foreach (var t in twoLines) output.WriteLine($"TWO LINES {t}");
        duplicateMoves.Should().BeEmpty("the engine announces each move once (a57cd061)");
        twoLines.Should().BeEmpty("one event is at most one visible log line");
    }

    private static (MatchViewModel Vm, List<EventDto> Events) FrameLoop(LocalGameSession session)
    {
        var vm = new MatchViewModel(session, CardInfoService.Shared);
        var answerer = new SimplePromptAnswerer(AnswerPolicy.Thorough);
        var events = new List<EventDto>();
        object? answered = null;
        object? seenRejection = null;
        IReadOnlyList<EventDto>? lastBatch = null;
        var sw = Stopwatch.StartNew();
        while (vm.Ended == null)
        {
            sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(180), "the game should end");
            vm.Pump();
            // LastEvents keeps the last pump's batch until the next change: take each batch once.
            if (!ReferenceEquals(vm.LastEvents, lastBatch)) events.AddRange(lastBatch = vm.LastEvents);
            // A refused answer keeps the same prompt: answer it again (the answerer moves on).
            if (vm.LastRejection is { } refused && !ReferenceEquals(refused, seenRejection)) (seenRejection, answered) = (refused, null);
            if (vm.CurrentPrompt is { } prompt && !ReferenceEquals(prompt, answered))
            {
                answered = prompt;
                vm.Submit(answerer.Answer(prompt.Raw, session.GetState()!)).Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
            }
            else Thread.Sleep(1);
        }
        return (vm, events);
    }

    private static string? Str(JsonElement p, string name) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
