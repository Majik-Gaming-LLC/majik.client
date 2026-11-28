namespace Majik.Client.Ui.Board;

/// <summary>
/// A deck's colours for the arena's territories, from its cards' printed colour identity (card
/// data, display only; never a rules decision). Lands are left out (a dual land is not a colour
/// the deck plays), colourless spells do not dilute, and a colour counts when at least
/// <see cref="Share"/> of the coloured spells carry it, so a light splash does not repaint a deck.
/// </summary>
public static class DeckIdentity
{
    /// <summary>The smallest share of coloured spells that makes a colour part of the deck.</summary>
    public const double Share = 0.15;

    private const string Order = "WUBRG";

    /// <param name="cards">Each card's colour identity letters ("UR", null = unknown) and whether it is a land.</param>
    public static FrameTint Of(IEnumerable<(string? Identity, bool IsLand)> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var coloured = cards.Where(c => !c.IsLand && !string.IsNullOrEmpty(c.Identity)).Select(c => c.Identity!).ToList();
        var colours = coloured.Count == 0 ? ""
            : new string(Order.Where(letter => coloured.Count(i => i.Contains(letter, StringComparison.Ordinal)) >= Share * coloured.Count).ToArray());
        return FrameTint.For(colours, isLand: false);
    }
}
