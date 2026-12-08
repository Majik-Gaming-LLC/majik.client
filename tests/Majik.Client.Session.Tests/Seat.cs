namespace Majik.Client.Session.Tests;

/// <summary>The seat indices of a two-player test game (Commander design, section 4.8).</summary>
internal static class Seat
{
    public const int Alice = 0;
    public const int Bob = 1;

    /// <summary>Main decks handed to <see cref="SessionTestHooks.DeckCards"/>; a seat left null
    /// plays its named deck.</summary>
    public static IReadOnlyDictionary<int, IReadOnlyList<string>> Cards(IReadOnlyList<string>? alice = null,
                                                                      IReadOnlyList<string>? bob = null)
    {
        var cards = new Dictionary<int, IReadOnlyList<string>>();
        if (alice != null) cards[Alice] = alice;
        if (bob != null) cards[Bob] = bob;
        return cards;
    }
}
