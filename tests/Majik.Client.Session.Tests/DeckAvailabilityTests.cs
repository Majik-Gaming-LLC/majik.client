using Majik.Bot.Decks;
using Majik.Client.Ui.Decks;

namespace Majik.Client.Session.Tests;

/// <summary>#205: the deck pickers read what the engine says is left of each built-in deck
/// (engine #4886, <see cref="BotDeckAvailability"/>). Nothing here names a deck: which decks are
/// available changes as cards are proved.</summary>
public class DeckAvailabilityTests
{
    private static readonly IReadOnlyList<DeckAvailability> Decks = BuiltInDecks.Availabilities();

    [Fact]
    public void EveryBuiltInDeckIsListed_AvailableOrNot()
    {
        Decks.Select(d => d.Deck).Should().Equal(BuiltInDecks.AllNames, "no deck is hidden: one that is not available is listed as such");
        BuiltInDecks.AllNames.Should().Contain(BuiltInDecks.Names);
    }

    /// <summary>The decks a game is dealt (<see cref="BuiltInDecks.Names"/>, the engine's
    /// <c>Archetypes</c>) are exactly the ones the pickers offer.</summary>
    [Fact]
    public void TheDecksAGameIsDealt_AreExactlyTheOnesOffered()
    {
        DeckOffer.Available(Decks).Should().Equal(BuiltInDecks.Names);
    }

    [Fact]
    public void EveryValueIsTheEngines()
    {
        foreach (var deck in Decks)
        {
            var engine = BotDeckAvailability.Of(deck.Deck);
            deck.IsAvailable.Should().Be(engine.IsAvailable, deck.Deck);
            deck.MainDeckCards.Should().Be(engine.MainDeckCards, deck.Deck);
            deck.PlayableCards.Should().Be(engine.PlayableCards, deck.Deck);
            deck.Refused.Select(r => (r.Name, r.Copies, r.Reason, r.NotProved))
                .Should().Equal(engine.Refused.Select(r => (r.Name, r.Copies, r.Reason, r.NotProved)), deck.Deck);
        }
    }

    [Fact]
    public void ADeckThatIsNotAvailable_SaysWhy_AndNamesTheCardsItWaitsOn()
    {
        foreach (var deck in Decks.Where(d => !d.IsAvailable))
        {
            DeckOffer.Reason(deck).Should().Be(
                $"Not available yet: {deck.PlayableCards} of {deck.MainDeckCards} cards are playable", deck.Deck);
            deck.Refused.Should().NotBeEmpty(deck.Deck);
            deck.Refused.Sum(r => r.Copies).Should().Be(deck.MainDeckCards - deck.PlayableCards, deck.Deck);
            deck.Refused.Should().OnlyContain(r => r.Reason.Length > 0, deck.Deck);
        }
    }

    [Fact]
    public void ADeckThatIsAvailable_HasNoReason()
    {
        foreach (var deck in Decks.Where(d => d.IsAvailable)) DeckOffer.Reason(deck).Should().BeEmpty(deck.Deck);
    }

    /// <summary>Whatever the engine marks available today (two decks, one or none), Start deals
    /// only available decks or says why there is no game.</summary>
    [Fact]
    public void Start_WithTheEnginesList_OnlyEverDealsAvailableDecks()
    {
        var available = DeckOffer.Available(Decks);
        foreach (var remembered in BuiltInDecks.AllNames)
        {
            // The screen's own steps: a remembered choice falls back, then Start plans the game.
            var player = DeckOffer.Choice(Decks, remembered, "Prowess");
            var bot = DeckOffer.Choice(Decks, remembered, "Burn");
            for (var seed = 1; seed <= 20; seed++)
            {
                foreach (var random in new[] { false, true })
                {
                    var plan = DeckOffer.Start(Decks, player, bot, random, seed, BuiltInDecks.Label);
                    if (available.Count == 0)
                    {
                        plan.CanStart.Should().BeFalse();
                        plan.Blocked.Should().Be(DeckOffer.NoneAvailable);
                        continue;
                    }
                    plan.CanStart.Should().BeTrue($"{remembered} seed {seed}");
                    BuiltInDecks.Names.Should().Contain(plan.PlayerDeck);
                    BuiltInDecks.Names.Should().Contain(plan.BotDeck);
                    (plan.Notice != null).Should().Be(available.Count == 1);
                }
            }
        }
    }

    /// <summary>Acceptance (#205): the client never switches the engine's refusal off. Only the
    /// engine's own test projects play unproved cards (<c>GameOptions.UnprovedCardsArePlayable</c>).</summary>
    [Fact]
    public void TheClient_NeverSetsUnprovedCardsPlayable()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "game"))) root = root.Parent;
        root.Should().NotBeNull("the repository root holds game/");
        var sep = Path.DirectorySeparatorChar;
        var offenders = new[] { "game", "src", "tests" }
            .SelectMany(d => Directory.EnumerateFiles(Path.Combine(root!.FullName, d), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}") && !f.Contains($"{sep}.godot{sep}"))
            .Where(f => Path.GetFileName(f) != "DeckAvailabilityTests.cs")
            .Where(f => File.ReadAllText(f).Contains("UnprovedCardsArePlayable", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root!.FullName, f))
            .ToList();

        offenders.Should().BeEmpty("a player's game refuses unproved cards (engine #4886); the client has no switch for it");
    }
}
