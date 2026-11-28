using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;

namespace Majik.Client.Ui.Board;

/// <summary>
/// What the text-only card frame prints (the fallback while no image is cached) and the name
/// the image cache is asked for. Printed text comes from <see cref="ICardInfoService"/>; the
/// current power/toughness and counters come from the snapshot (<see cref="CardView"/>).
/// </summary>
/// <param name="ImageName">Name to look up an image by; null when no image exists (hidden cards, abilities).</param>
/// <param name="PowerToughness">Current P/T ("3/2") for creatures, else null.</param>
/// <param name="Counters">"+1/+1 ×2 · Charge ×1", or null.</param>
public sealed record CardFace(string Name, string ManaCost, string TypeLine, string RulesText,
    string? PowerToughness, string? Counters, string? ImageName, bool IsHidden)
{
    public static readonly CardFace Hidden = new("", "", "", "", null, null, null, true);

    /// <summary>A face-down permanent (CR 708.2): drawn as a card back with its P/T and counters.</summary>
    public bool IsFaceDown { get; init; }

    /// <summary>For the face-down permanent's controller only (CR 708.6): the real card, for the
    /// enlarged preview. Null for everyone else.</summary>
    public CardFace? Peek { get; init; }

    /// <summary>An ability on the stack: the card it comes from (drawn dimmed under the
    /// ability's own panel; its printed text in the enlarged preview). Null when unknown or hidden.</summary>
    public CardFace? Source { get; init; }

    public static CardFace From(CardView card, ICardInfoService cards)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(cards);
        if (card.IsHidden) return Hidden;
        if (card.IsFaceDown)
            // Never a name, cost or text the DTO does not give: a back, the current P/T, counters.
            return Hidden with
            {
                PowerToughness = card.Power is int fp && card.Toughness is int ft ? $"{fp}/{ft}" : null,
                Counters = CountersText(card.Counters),
                IsFaceDown = true,
                Peek = card.FaceDownCard is { } real ? From(real, cards) : null,
            };
        var info = cards.Get(card.Name);
        var pt = card.Power is int p && card.Toughness is int t ? $"{p}/{t}" : null;
        return new CardFace(
            card.Name,
            info?.ManaCost ?? card.ManaCost,
            info?.TypeLine ?? string.Join(' ', card.Types),
            info?.OracleText ?? "",
            pt,
            CountersText(card.Counters),
            card.Name,
            false);
    }

    /// <summary>A card known only by name (deck lists, modal pickers from snapshots).</summary>
    public static CardFace FromName(string name, ICardInfoService cards, int? power = null, int? toughness = null)
    {
        var info = cards.Get(name);
        var pt = power is int p && toughness is int t ? $"{p}/{t}"
            : info?.Power is { } ip && info.Toughness is { } it ? $"{ip}/{it}" : null;
        return new CardFace(name, info?.ManaCost ?? "", info?.TypeLine ?? "", info?.OracleText ?? "", pt, null, name, false);
    }

    /// <summary>A stack object: a spell shows its card; an ability shows its description on a plain frame.</summary>
    /// <param name="source">The ability's source card (<see cref="StackItemView.SourceCardId"/>), if the view has it.</param>
    public static CardFace ForStackItem(StackItemView item, ICardInfoService cards, CardView? source = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        var info = cards.Get(item.Description);
        if (info != null && item.Kind.Contains("Spell", StringComparison.OrdinalIgnoreCase))
            return FromName(item.Description, cards);
        // The description is the title (it stays when the small frame drops its rules text);
        // the kind is the type line.
        return new CardFace(item.Description, "", Humanize(item.Kind), item.RulesText ?? "", null, null, null, false)
        {
            Source = source is { IsHidden: false, IsFaceDown: false } ? From(source, cards) with { Counters = null, PowerToughness = null } : null,
        };
    }

    public static string? CountersText(IReadOnlyDictionary<string, int> counters) =>
        counters.Count == 0 ? null
            : string.Join(" · ", counters.Where(c => c.Value != 0).OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => $"{c.Key} ×{c.Value}"));

    /// <summary>"TriggeredAbility" → "Triggered ability".</summary>
    public static string Humanize(string pascal)
    {
        if (string.IsNullOrEmpty(pascal)) return pascal;
        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < pascal.Length; i++)
        {
            var c = pascal[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(pascal[i - 1])) sb.Append(' ').Append(char.ToLowerInvariant(c));
            else sb.Append(c);
        }
        return sb.ToString();
    }
}
