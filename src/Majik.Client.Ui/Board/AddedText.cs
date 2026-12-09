using Majik.Client.Presentation.Match;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Ui.Board;

/// <summary>
/// One keyword or ability a card has that is not native to it (#267): an effect added it (equipment,
/// an aura, an anthem, "gains ... until end of turn", a keyword counter, Agatha's Soul Cauldron).
/// Native means printed or copied (CR 707.2); the engine decides, never the client (#5351).
/// </summary>
/// <param name="Text">The words: "Flying", "Ward 2", "{1}, {T}: It deals 1 damage to any target."</param>
/// <param name="From">The card whose effect added it; null when the engine does not say (an effect with
/// no object, or a card the viewer may not look at).</param>
/// <param name="Count">How many identical lines this stands for (one source adding the same ability twice).</param>
public sealed record AddedLine(string Text, string? From, int Count = 1)
{
    /// <summary>The non-colour cue: a plus sign before every added line, so a player who can't tell
    /// blue from the printed ink still sees what was added.</summary>
    public const string Mark = "+";

    /// <summary>Where it came from, in words: "from Swiftfoot Boots", else "added by an effect".</summary>
    public string Origin => From != null ? $"from {From}" : "added by an effect";

    /// <summary>Just the provenance, for a row whose own text is the added thing: "+ from Agatha's Soul Cauldron".</summary>
    public string Tag => $"{Mark} {Origin}";

    /// <summary>The line as drawn: "+ Flying - from Swiftfoot Boots".</summary>
    public string Display => $"{Mark} {Text}{(Count > 1 ? $" ×{Count}" : "")} — {Origin}";
}

/// <summary>
/// The one place that decides what text a card has "added" and how it reads (#267). Every surface
/// that draws a card's abilities or keywords (the hover preview's note, the ability menu, the board
/// card's mark) takes its lines from here and draws them with the blue "added" ink
/// (<c>Tokens.Added</c>, theme variation <c>V.Added</c>). Display only.
/// </summary>
public static class AddedText
{
    /// <summary>The blue every added line is drawn in (<c>Tokens.Added</c>): light enough for 4.5:1 on every
    /// dark surface it sits on (<c>AddedTextTests</c>), and not the cyan of "selectable".</summary>
    public const int InkRgb = 0xa3cfff;

    /// <summary>The added keywords, then the added abilities, of <paramref name="card"/>; empty for a
    /// hidden or face-down card (never a line the DTO does not give).</summary>
    public static IReadOnlyList<AddedLine> For(CardView card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (card.IsHidden || card.IsFaceDown) return [];
        var lines = new List<AddedLine>();
        foreach (var k in card.KeywordDetails ?? [])
            if (k.Added) lines.Add(new AddedLine(k.Name, Name(k.AddedByCardName)));
        foreach (var a in card.Abilities)
            if (a.Added) lines.Add(new AddedLine(AbilityWords(a), Name(a.AddedByCardName)));
        return Merge(lines);
    }

    /// <summary>What an added ability says: a lent ability's own text; else the engine's label when it
    /// is text; else the kind ("Triggered ability"). The engine gives no rules text for an added
    /// triggered or static ability yet, so the kind is all there is to say.</summary>
    public static string AbilityWords(AbilityDto a)
    {
        ArgumentNullException.ThrowIfNull(a);
        if (!string.IsNullOrWhiteSpace(a.Text)) return a.Text!;
        if (a.Kind == "Loyalty") return $"Loyalty ability ({a.Description})";
        if (Readable(a.Description) && a.Kind == "Activated") return a.Description;
        return a.Kind switch
        {
            "Activated" => "Activated ability",
            "Triggered" => "Triggered ability",
            "Static" => "Static ability",
            var other => CardFace.Humanize(other),
        };
    }

    /// <summary>The lines as one block, a line each (the hover note).</summary>
    public static string Block(IReadOnlyList<AddedLine> lines) => string.Join("\n", lines.Select(l => l.Display));

    // A description is text, not a type name ("ActivatedAbility").
    private static bool Readable(string d) =>
        !string.IsNullOrWhiteSpace(d) && (d.Contains(' ', StringComparison.Ordinal) || d.Contains('{', StringComparison.Ordinal) || d.Contains(':', StringComparison.Ordinal));

    private static string? Name(string? name) => string.IsNullOrWhiteSpace(name) ? null : name;

    // The same words from the same card are one line with a count.
    private static IReadOnlyList<AddedLine> Merge(List<AddedLine> lines) =>
        lines.GroupBy(l => (l.Text, l.From)).Select(g => g.First() with { Count = g.Count() }).ToList();
}
