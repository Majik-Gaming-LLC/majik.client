namespace Majik.Client.Ui.Board;

/// <summary>How a card without an image is painted (Nightglass board E).</summary>
public enum FrameKind
{
    /// <summary>One colour.</summary>
    Mono,

    /// <summary>Two colours: a diagonal split.</summary>
    Pair,

    /// <summary>Three or more colours: gold.</summary>
    Gold,

    /// <summary>No colour (artifacts, Eldrazi): grey-brown.</summary>
    Colourless,

    /// <summary>A land, tinted by the colours of mana it makes (its printed colour identity).</summary>
    Land,
}

/// <summary>
/// The painted frame of an imageless card, from its printed colours (for a land, its printed
/// colour identity). Display only: the colours come from card data, never from game rules.
/// </summary>
/// <param name="Colours">The colours in W U B R G order (empty for colourless).</param>
public sealed record FrameTint(FrameKind Kind, string Colours)
{
    private const string Order = "WUBRG";

    /// <param name="colours">Any text holding the colour letters ("UR", <c>["U","R"]</c>).</param>
    public static FrameTint For(string? colours, bool isLand)
    {
        var set = new string(Order.Where(c => colours?.Contains(c, StringComparison.Ordinal) == true).ToArray());
        var kind = isLand ? FrameKind.Land
            : set.Length switch { 0 => FrameKind.Colourless, 1 => FrameKind.Mono, 2 => FrameKind.Pair, _ => FrameKind.Gold };
        return new FrameTint(kind, set);
    }
}
