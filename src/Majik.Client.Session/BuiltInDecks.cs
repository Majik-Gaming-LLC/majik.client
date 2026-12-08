using Majik.Bot.Decks;
using Majik.Core.CardData;
using Majik.Core.Cards;
using Majik.Core.Rules;

namespace Majik.Client.Session;

/// <summary>
/// The built-in decks: the bot archetypes in <see cref="BotDeckCatalog"/>. A deck name doubles
/// as the bot archetype when the bot plays it.
/// </summary>
public static class BuiltInDecks
{
    /// <summary>The decks a game is dealt, in catalog order: the engine's
    /// <see cref="BotDeckCatalog.Archetypes"/>, only the decks a game plays in full (engine #4886).
    /// Everything that starts a game takes its deck from here.</summary>
    public static IReadOnlyList<string> Names { get; } = BotDeckCatalog.Archetypes.ToList();

    /// <summary>Every built-in deck list, in catalog order, the ones a game does not play yet
    /// included (<see cref="BotDeckCatalog.AllArchetypes"/>). For listing only (deck select shows
    /// the others greyed with the reason, #205): never deal a deck that is not in <see cref="Names"/>.</summary>
    public static IReadOnlyList<string> AllNames { get; } = BotDeckCatalog.AllArchetypes.ToList();

    /// <summary>The deck's name for people ("Boros Energy" for <c>BorosEnergy</c>).</summary>
    public static string Label(string deckName) => BotDeckCatalog.Label(deckName);

    /// <summary>Card names of the main deck (one entry per copy).</summary>
    /// <exception cref="ArgumentException">Unknown deck name.</exception>
    public static IReadOnlyList<string> GetCardNames(string deckName) => BotDeckCatalog.Get(deckName);

    /// <summary>Card names of the deck's sideboard (wishboard); empty when it defines none.</summary>
    public static IReadOnlyList<string> GetSideboardNames(string deckName) => BotDeckCatalog.GetSideboard(deckName);

    /// <summary>What the engine says is left of the deck once refused cards are taken out
    /// (engine #4886), computed once per deck.</summary>
    /// <exception cref="ArgumentException">Unknown deck name.</exception>
    public static DeckAvailability Availability(string deckName)
    {
        var a = BotDeckAvailability.Of(deckName);
        return new DeckAvailability(a.Archetype, a.MainDeckCards, a.PlayableCards, a.IsAvailable,
            a.Refused.Select(r => new RefusedDeckCard(r.Name, r.Copies, r.Reason, r.NotProved)).ToList());
    }

    /// <summary>Every built-in deck's <see cref="Availability"/> (<see cref="AllNames"/>), in
    /// catalog order. No deck is left out: one the engine marks not available is listed as such, and
    /// so is one that is illegal in <paramref name="format"/> (Modern when null).</summary>
    public static IReadOnlyList<DeckAvailability> Availabilities(MatchFormat? format = null)
    {
        var chosen = format ?? MatchFormat.Modern;
        return AllNames.Select(name => Availability(name) with
        {
            Illegal = IllegalInFormat.Of(chosen, DeckLegality.OfBuiltIn(name, chosen)),
        }).ToList();
    }

    /// <summary>
    /// Build the main deck's card shells (name → <see cref="ICardRepository.GetByName"/> →
    /// <see cref="DeckCardShellBuilder.Build"/>) and check it is a legal Constructed size
    /// (CR 100.2a: at least 60 cards).
    /// </summary>
    internal static IReadOnlyList<ICard> BuildMain(ICardRepository repo, string deckName)
    {
        var cards = BuildCards(repo, deckName, GetCardNames(deckName));
        if (cards.Count < DeckValidator.ConstructedMinimum)
        {
            throw new InvalidOperationException(
                $"Deck '{deckName}' has {cards.Count} cards; at least {DeckValidator.ConstructedMinimum} are required (CR 100.2a).");
        }
        return cards;
    }

    internal static IReadOnlyList<ICard> BuildSideboard(ICardRepository repo, string deckName)
        => BuildCards(repo, deckName, GetSideboardNames(deckName));

    internal static List<ICard> BuildCards(ICardRepository repo, string deckName, IReadOnlyList<string> names)
        => names.Select(n => DeckCardShellBuilder.Build(
                repo.GetByName(n)
                ?? throw new InvalidOperationException($"Deck '{deckName}': card '{n}' is not in the card pool.")))
            .ToList();
}
