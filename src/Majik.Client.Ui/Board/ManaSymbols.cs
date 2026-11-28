using System.Text.RegularExpressions;

namespace Majik.Client.Ui.Board;

/// <summary>What a mana symbol is drawn as (CR 107.4): its colour(s) decide the pip's fill.</summary>
/// <param name="Text">The symbol without braces: "R", "2", "U/R", "B/P", "X", "C", "S", "T".</param>
/// <param name="Colours">Its colours, WUBRG letters in order; empty for generic, X, colourless, snow, tap.</param>
/// <param name="Label">What to print on the pip: the number or letter ("2", "X", "P"); empty for a plain coloured pip.</param>
public sealed record ManaSymbol(string Text, string Colours, string Label);

/// <summary>A run of plain text or one mana symbol, for rendering text with pips inline.</summary>
public readonly record struct ManaSegment(string? Text, ManaSymbol? Symbol);

/// <summary>Reads mana-cost notation ("{2}{U}{R/G}") into symbols. Display only: it never
/// interprets a cost for payment.</summary>
public static partial class ManaSymbols
{
    [GeneratedRegex(@"\{([^{}]{1,5})\}")]
    private static partial Regex Braced();

    private const string Wubrg = "WUBRG";

    /// <summary>One symbol from its braced text ("U/R").</summary>
    public static ManaSymbol Symbol(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var upper = text.ToUpperInvariant();
        var parts = upper.Split('/');
        var colours = string.Concat(Wubrg.Where(c => parts.Any(p => p.Length == 1 && p[0] == c)));
        // Generic, X, C, S, T print their text; Phyrexian prints "P"; a generic hybrid ("2/W")
        // prints its number; a coloured symbol is a plain coloured pip.
        var label = colours.Length == 0 ? upper
            : parts.Contains("P") ? "P"
            : parts.FirstOrDefault(p => p.Length > 0 && p.All(char.IsDigit)) ?? "";
        return new ManaSymbol(text, colours, label);
    }

    /// <summary>Every symbol of a cost, in order; anything that is not a braced symbol is skipped.</summary>
    public static IReadOnlyList<ManaSymbol> Parse(string? cost) =>
        string.IsNullOrEmpty(cost) ? [] : Braced().Matches(cost).Select(m => Symbol(m.Groups[1].Value)).ToList();

    /// <summary>Text split into plain runs and symbols ("Add {R}." gives "Add ", R, ".").</summary>
    public static IReadOnlyList<ManaSegment> Segments(string? text)
    {
        var result = new List<ManaSegment>();
        if (string.IsNullOrEmpty(text)) return result;
        var at = 0;
        foreach (Match m in Braced().Matches(text))
        {
            if (m.Index > at) result.Add(new ManaSegment(text[at..m.Index], null));
            result.Add(new ManaSegment(null, Symbol(m.Groups[1].Value)));
            at = m.Index + m.Length;
        }
        if (at < text.Length) result.Add(new ManaSegment(text[at..], null));
        return result;
    }
}
