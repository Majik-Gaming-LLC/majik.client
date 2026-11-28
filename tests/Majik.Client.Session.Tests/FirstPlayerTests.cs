using Majik.Client.Session.Scripting;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Who plays first (CR 103.1): the seed's coin flip by default, or a seat the players agreed on
/// (deck select's "Me" / "Bot"). The engine takes the starting seat as an argument.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public class FirstPlayerTests
{
    [Theory]
    [InlineData(null, 0, 0)]
    [InlineData(null, 1, 1)]
    [InlineData(Seat.Alice, 1, 0)]
    [InlineData(Seat.Bob, 0, 1)]
    public void StartingSlot_IsTheChosenSeat_ElseTheSeedsFlip(Seat? chosen, int flip, int expected)
    {
        var seed = Enumerable.Range(1, 100).First(s => GameHost.FirstPlayerSlot(s) == flip);
        GameHost.StartingSlot(chosen, seed).Should().Be(expected);
    }

    [Theory]
    [InlineData(Seat.Alice)]
    [InlineData(Seat.Bob)]
    public async Task ChosenSeat_TakesTheFirstTurn_WhateverTheSeedSays(Seat first)
    {
        // A seed whose coin flip picks the other seat, so only the choice can explain the result.
        var seed = Enumerable.Range(1, 100).First(s => GameHost.FirstPlayerSlot(s) != (int)first);
        await using var session = LocalGameSession.Start(
            new LocalGameOptions("Tester", "Burn", "Burn", seed, FirstSeat: first));
        var probe = new SessionProbe(session);
        var answerer = new SimplePromptAnswerer();
        for (var i = 0; i < 20; i++)
        {
            var prompt = probe.NextPrompt().Prompt;
            var state = session.GetState()!;
            // Past the mulligans (CR 103.5), at the first game prompt: odd turns are the first
            // player's (the bot's own decisions never reach this seat, so it may be turn 2).
            if (!prompt.ExpectedKinds.Any(k => k.Contains("Mulligan", StringComparison.Ordinal)) && state.TurnNumber >= 1)
            {
                var firstPlayersTurn = state.TurnNumber % 2 == 1;
                var you = state.ActivePlayerId == session.ViewerId;
                (you == firstPlayersTurn).Should().Be(first == Seat.Alice,
                    $"the chosen seat plays the odd turns (turn {state.TurnNumber})");
                return;
            }
            (await session.SubmitAsync(answerer.Answer(prompt, state))).Accepted.Should().BeTrue();
        }
        throw new InvalidOperationException("The first turn never started.");
    }
}
