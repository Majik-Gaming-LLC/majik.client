using Majik.Client.Session.Scripting;
using Majik.Client.Session.Tests.Online;
using Majik.Core.Api.Dtos;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>
/// #53: since engine #4248 a choice that belongs to another player while a spell or ability
/// resolves is asked of that player's seat, so a seat gets prompts while the opponent holds
/// priority (Browbeat, Risk Factor, each-player searches, a target's controller searching).
/// In two-person games over every deck (seed 1), both seats answer every such prompt, every answer
/// is accepted and the games end.
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class OffPriorityPromptTests(ITestOutputHelper output)
{
    [Fact]
    public async Task PromptsWhileTheOpponentHoldsPriority_AreAskedOfTheRightSeat_AndAnswered()
    {
        var seen = new List<string>();
        foreach (var row in SeatAgnosticGameTests.Decks())
        {
            var (aliceDeck, bobDeck) = ((string)row[0], (string)row[1]);
            await using var host = TwoSeatGame.StartHost(aliceDeck, bobDeck, seed: 1, maxTurns: 60);
            SeatLog Play(Seat seat, out Task<SeatLog> task)
            {
                var session = host.SessionFor(seat);
                task = TwoSeatGame.PlaySeatAsync(session, new SimplePromptAnswerer(AnswerPolicy.Active), (p, s) =>
                {
                    // The opponent's turn, and a choice rather than priority or blocks.
                    var kinds = string.Join("/", p.ExpectedKinds);
                    if (s != null && s.TurnNumber > 0 && s.ActivePlayerId != session.ViewerId
                        && !p.ExpectedKinds.Any(k => k is "PassPriorityCommand" or "DeclareBlockersCommand" or "MulliganCommand" or "CancelCastCommand" or "CancelActivationCommand"))
                        lock (seen) seen.Add($"{aliceDeck} v {bobDeck}: {seat} {kinds} {p.Label} {p.YesNoView?.SourceCardName}");
                });
                return null!;
            }
            Play(Seat.Alice, out var a);
            Play(Seat.Bob, out var b);
            var (la, lb) = (await a, await b);
            la.Problems.Concat(lb.Problems).Should().BeEmpty($"{aliceDeck} v {bobDeck}");
            la.Ended!.Outcome.Should().NotBe(GameOutcome.Faulted, la.Ended.FaultText);
        }
        foreach (var line in seen.Distinct()) output.WriteLine(line);
        // Today's decks ask, among others: Sundering Eruption's "may search" of its target's
        // controller, Devourer of Destiny's yes/no, off-turn targets and scry.
        seen.Should().Contain(l => l.Contains("ChooseYesNoCommand"), "a yes/no is asked of the seat whose turn it is not");
        seen.Should().Contain(l => l.Contains("ChooseTargetsCommand"), "off-turn targets are chosen by their seat");
    }

}
