using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Core.Api;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Majik.Core.CardData;
using Majik.Core.Cards;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>
/// A game that starts from a placed position (#241), so what happens does not depend on a shuffle or
/// on what the bot chooses: each seat's deck is the cards placed for it, filled to 60 with copies of
/// one filler card (so the top of a library is always that card), and the test answers each of the
/// human's prompts itself. The human (Alice) goes first. The game ends after
/// <c>maxTurns</c>, so a script that never reaches its goal fails instead of hanging.
/// </summary>
internal sealed class PlacedGame : IAsyncDisposable
{
    private readonly SimplePromptAnswerer _passive = new(AnswerPolicy.Passive);

    private PlacedGame(LocalGameSession session)
    {
        Session = session;
        Probe = new SessionProbe(session);
    }

    public LocalGameSession Session { get; }

    public SessionProbe Probe { get; }

    /// <summary>One prompt of the human's, with what the match screen would be given for it.</summary>
    internal sealed record Moment(PromptDto Prompt, PromptModel Model, MatchView View, GameStateDto State);

    public static PlacedGame Start(
        IReadOnlyList<(string Card, ZoneType Zone)> mine,
        IReadOnlyList<(string Card, ZoneType Zone)>? theirs = null,
        string myFiller = "Wastes",
        string theirFiller = "Wastes",
        int maxTurns = 2,
        Action<GameFacade>? also = null)
    {
        theirs ??= [];
        var hooks = new SessionTestHooks(
            ConfigureFacade: f =>
            {
                Place(f, Seat.Alice, mine);
                Place(f, Seat.Bob, theirs);
                also?.Invoke(f);
            },
            DeckCards: Seat.Cards(Deck(mine, myFiller), Deck(theirs, theirFiller)));
        return new PlacedGame(LocalGameSession.Start(
            new LocalGameOptions("Scripted human", "Burn", "Burn", 1, MaxTurns: maxTurns, FirstSeat: Seat.Alice), hooks));
    }

    public Moment Next()
    {
        var prompt = Probe.NextPrompt().Prompt;
        var state = Session.GetState()!;
        var model = PromptClassifier.Classify(prompt);
        return new Moment(prompt, model, MatchViewBuilder.Build(state, prompt.PlayerId, model), state);
    }

    /// <summary>Keep, pass, no attackers, no blockers: for the prompts a test is not about.</summary>
    public GameCommand Passive(Moment m) => _passive.Answer(m.Prompt, m.State);

    public async Task SubmitAsync(GameCommand command)
    {
        var result = await Session.SubmitAsync(command);
        result.Accepted.Should().BeTrue($"{command.GetType().Name}: {result.RejectionReason}");
    }

    public ValueTask DisposeAsync() => Session.DisposeAsync();

    private static List<string> Deck(IReadOnlyList<(string Card, ZoneType Zone)> placed, string filler) =>
        [.. placed.Select(p => p.Card), .. Enumerable.Repeat(filler, 60 - placed.Count)];

    // As if each card had got there on an earlier turn: nothing triggers and a permanent is not
    // summoning sick (GameFacade.Place). Placing is not casting, so a card the engine would refuse
    // to cast can still be part of a position.
    internal static void Place(GameFacade facade, int seat, IReadOnlyList<(string Card, ZoneType Zone)> cards)
    {
        var player = facade.SeatsAsSetUp[seat];
        foreach (var (name, zone) in cards)
        {
            // Seeded print definitions use the pool card's Oracle id as their key.
            var printKey = EmbeddedCardRepository.Shared.GetByName(name)?.OracleId;
            var card = player.Zones.Library.GetCards().First(c =>
                printKey != null && c is Card { PrintedDefinition: { } print }
                    ? print.DefinitionKey == printKey
                    : c.Name == name);
            facade.Place(player, card, zone);
        }
    }
}
