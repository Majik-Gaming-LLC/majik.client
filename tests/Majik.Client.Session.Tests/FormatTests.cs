using Majik.Core.Api;
using Majik.Core.Rules;

namespace Majik.Client.Session.Tests;

/// <summary>#183: a game has a format, and a deck the engine says is illegal in it starts no
/// game. Every verdict here is the engine's, over the real card pool.</summary>
[Collection(EngineSessionCollection.Name)]
public sealed class FormatTests
{
    private static MatchFormat Format(string id) => MatchFormat.Find(id)!;

    private static List<DeckListEntry> Entries(IEnumerable<string> names) =>
        names.GroupBy(n => n, StringComparer.Ordinal).Select(g => new DeckListEntry(g.Key, g.Count())).ToList();

    [Fact]
    public void TheFormatsOffered_AreTheEnginesFormats_ModernFirst()
    {
        MatchFormat.All.Select(f => f.Name).Should().Equal(Enum.GetValues<GameFormat>().Select(f => f.ToString()));
        MatchFormat.All[0].Should().Be(MatchFormat.Modern);
        MatchFormat.Find("legacy")!.Name.Should().Be("Legacy");
        MatchFormat.Find("commander").Should().Be(MatchFormat.Commander);
        foreach (var format in MatchFormat.All)
        {
            format.HasCommander.Should().Be(format.Engine.DeckRules().HasCommander);
            (format.WhyNoGame == null).Should().Be(!format.HasCommander, "the client seats no commander yet (#188)");
        }
        MatchFormat.Find("nonsense").Should().BeNull();
        MatchFormat.Find(null).Should().BeNull();
    }

    [Fact]
    public void Legality_IsTheEnginesDeckCheckWithoutWhatItCannotPlay()
    {
        // The guard that the client's legality is DeckCheck's, less NotImplemented / NotPlayable
        // (those keep today's behaviour: the card stays in the deck and can't be cast).
        foreach (var format in MatchFormat.All)
            foreach (var deck in BuiltInDecks.AllNames)
            {
                var engine = DeckCheck.Problems(Entries(BuiltInDecks.GetCardNames(deck)), Entries(BuiltInDecks.GetSideboardNames(deck)),
                        format.Engine, CardPool.Value)
                    .Where(p => p.Kind is not (DeckProblemKind.NotImplemented or DeckProblemKind.NotPlayable))
                    .Select(p => p.Message);
                DeckLegality.OfBuiltIn(deck, format).Should().Equal(engine, $"{deck} in {format.Name}");
            }
    }

    [Fact]
    public void EveryBuiltInDeck_IsLegalInModern()
    {
        foreach (var deck in BuiltInDecks.AllNames)
            DeckLegality.OfBuiltIn(deck, MatchFormat.Modern).Should().BeEmpty(deck);
    }

    [Theory]
    [InlineData("legacy", "Ancestral Recall", "Banned in Legacy")]
    [InlineData("vintage", "Ancestral Recall", "Restricted in Vintage")]
    [InlineData("modern", "Ancestral Recall", "Not legal in Modern")]
    [InlineData("modern", "Mountain", null)]
    [InlineData("modern", "Treasure Token That Is No Card", null)]
    public void ACard_SaysWhatTheFormatSaysOfIt(string format, string card, string? note) =>
        DeckLegality.CardNote(card, Format(format)).Should().Be(note);

    [Fact]
    public void EveryKindOfRefusal_IsReportedInTheEnginesWords()
    {
        var main = Enumerable.Repeat("Lightning Bolt", 5).Concat(["Ancestral Recall", "Ancestral Recall"]);
        DeckLegality.Problems(main, [], Format("vintage")).Should().Contain([
            "main deck has 7 cards; minimum 60",
            "Lightning Bolt: 5 copies combined main+side (max 4)",
            "Ancestral Recall: 2 copies combined main+side, restricted in Vintage (max 1)",
        ]);
        DeckLegality.Problems(main, [], MatchFormat.Modern).Should().Contain("Ancestral Recall: not legal in Modern");
        DeckLegality.Problems(main, [], Format("legacy")).Should().Contain("Ancestral Recall: banned in Legacy");
    }

    [Fact]
    public void AnIllegalDeck_StartsNoGame_AndEveryReasonIsGiven()
    {
        var standard = Format("standard");
        var reasons = DeckLegality.OfBuiltIn("Burn", standard);
        reasons.Count.Should().BeGreaterThan(1);

        var start = () => LocalGameSession.Start(new LocalGameOptions("You", "Burn", "Burn", 1) { Format = standard });

        var refused = start.Should().Throw<IllegalDeckException>().Which;
        refused.Format.Should().Be(standard);
        refused.Problems.Should().Equal(reasons);
        foreach (var reason in reasons) refused.Message.Should().Contain(reason);
        refused.Message.Should().StartWith("The Burn deck can't be played in Standard:");
    }

    [Fact]
    public void ACommanderGame_IsNotStartedYet()
    {
        var start = () => LocalGameSession.Start(new LocalGameOptions("You", "Burn", "Burn", 1) { Format = MatchFormat.Commander });
        start.Should().Throw<NotSupportedException>().WithMessage("Commander games can't be started yet.");
    }

    [Fact]
    public void TheOtherSeatsDeck_IsCheckedToo()
    {
        // Legacy bans a card of Prowess and nothing of Burn: the bot's deck stops the game.
        var start = () => LocalGameSession.Start(new LocalGameOptions("You", "Burn", "Prowess", 1) { Format = Format("legacy") });
        start.Should().Throw<IllegalDeckException>().WithMessage("The Prowess deck can't be played in Legacy:*Expressive Iteration: banned in Legacy*");
    }

    [Fact]
    public async Task TheGame_IsBuiltInTheChosenFormat_ModernUnlessSaid()
    {
        GameFormat? Seen(LocalGameOptions o, out LocalGameSession session)
        {
            GameFormat? seen = null;
            session = LocalGameSession.Start(o, new SessionTestHooks(ConfigureFacade: f => seen = f.Format));
            return seen;
        }
        Seen(new LocalGameOptions("You", "Burn", "Yawg", 1), out var plain).Should().Be(GameFormat.Modern);
        await plain.DisposeAsync();
        Seen(new LocalGameOptions("You", "Burn", "Yawg", 1) { Format = Format("vintage") }, out var vintage).Should().Be(GameFormat.Vintage);
        await vintage.DisposeAsync();
    }

    [Fact]
    public void BuiltInDecks_SayWhichAreIllegalInTheChosenFormat()
    {
        BuiltInDecks.Availabilities().Should().OnlyContain(d => d.Illegal == null);

        var legacy = BuiltInDecks.Availabilities(Format("legacy"));
        legacy.Single(d => d.Deck == "Burn").Illegal.Should().BeNull();
        var prowess = legacy.Single(d => d.Deck == "Prowess").Illegal!;
        prowess.Format.Should().Be("Legacy");
        prowess.Problems.Should().Contain("Expressive Iteration: banned in Legacy");
    }

    private static string SixtyMountainsAnd(string sideboard) => $"60 Mountain\n\nSideboard\n{sideboard}";

    [Fact]
    public void AnImportedList_IsCheckedInTheChosenFormat()
    {
        // Mountain and Lightning Bolt: cards a game plays today, so only the format differs.
        var text = SixtyMountainsAnd("4 Lightning Bolt");
        DeckImport.Check(text, Format("legacy")).Problems.Should().BeEmpty();
        var standard = DeckImport.Check(text, Format("standard"));
        standard.Problems.Should().Contain("Lightning Bolt: not legal in Standard");
        standard.Deck.Should().BeNull();
        DeckImport.Check(text).Problems.Should().BeEmpty("Modern unless said");
    }

    [Fact]
    public void AnImportedDeckThatIsIllegalInTheGamesFormat_StartsNoGame()
    {
        var deck = DeckImport.Check(SixtyMountainsAnd("4 Goblin Guide")).Deck!;
        var options = LocalGameOptions.With(deck, "You", "Burn", seed: 1) with { Format = Format("pauper") };
        var start = () => LocalGameSession.Start(options);
        start.Should().Throw<IllegalDeckException>().Which.Message.Should()
            .Be("Imported deck can't be played in Pauper:\nGoblin Guide: not legal in Pauper");
    }
}
