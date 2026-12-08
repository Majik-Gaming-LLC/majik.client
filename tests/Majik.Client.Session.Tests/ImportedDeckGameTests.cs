using Majik.Core.Api.Commands;

namespace Majik.Client.Session.Tests;

/// <summary>A game against the bot dealt from an imported list (#185).</summary>
[Collection(EngineSessionCollection.Name)]
public class ImportedDeckGameTests
{
    private static PlayableDeck Imported()
    {
        var names = BuiltInDecks.GetCardNames(BuiltInDecks.Names[0]);
        var text = "About\nName Test list\n\nDeck\n"
            + string.Join('\n', names.GroupBy(n => n).Select(g => $"{g.Count()} {g.Key}"));
        return DeckImport.Check(text).Deck!;
    }

    [Fact]
    public void TheOptions_SayWhatTheImportedDeckIsCalledAndHolds()
    {
        var deck = Imported();

        var options = LocalGameOptions.With(deck, "You", BuiltInDecks.Names[0], seed: 1);

        options.PlayerList.Should().BeSameAs(deck);
        options.PlayerDeckLabel.Should().Be("Test list");
        options.PlayerCardNames.Should().Equal(deck.Main);
    }

    [Fact]
    public void ABuiltInDeck_KeepsItsLabelAndCards()
    {
        var name = BuiltInDecks.Names[0];
        var options = new LocalGameOptions("You", name, name, 1);

        options.PlayerDeckLabel.Should().Be(BuiltInDecks.Label(name));
        options.PlayerCardNames.Should().Equal(BuiltInDecks.GetCardNames(name));
    }

    [Fact]
    public async Task TheGame_IsDealtTheImportedCards()
    {
        var deck = Imported();
        await using var session = LocalGameSession.Start(
            LocalGameOptions.With(deck, "You", BuiltInDecks.Names[0], seed: 7));

        var probe = new SessionProbe(session);
        probe.NextPrompt();
        (await session.SubmitAsync(new MulliganCommand(Keep: true))).Accepted.Should().BeTrue();
        probe.NextPrompt(); // by now the opening hands exist
        var state = session.GetState();
        var me = state!.Players.Single(p => p.Id == session.ViewerId);
        (me.Hand.Cards.Count + me.Library.Cards.Count).Should().Be(deck.Main.Count);
        deck.Main.Should().Contain(me.Hand.Cards.Select(c => c.Name));
    }
}
