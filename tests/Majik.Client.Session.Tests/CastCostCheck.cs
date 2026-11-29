using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Engine #3833 (CR 601.2f): the cost a cast option shows is the true total, so the mana prompt that
/// follows the cast asks for exactly that. Feed it every answered prompt; it pairs each cast with
/// the first mana prompt for the same card and records whether the two costs agree. An option
/// whose cost has an X is skipped (X is chosen after the option is shown).
/// </summary>
internal sealed class CastCostCheck
{
    private readonly Dictionary<Guid, (string Name, string Shown, string Printed)> _pending = new();

    /// <summary>Pairs whose costs differed: "Lightning Bolt: option {1}{R}, mana prompt {R}".</summary>
    public List<string> Mismatches { get; } = [];

    /// <summary>Pairs that agreed, as "card: cost (printed …)" lines, with how often.</summary>
    public SortedDictionary<string, int> Matches { get; } = new(StringComparer.Ordinal);

    /// <summary>Agreeing pairs whose total differs from the card's printed cost (a tax or a reduction applied).</summary>
    public int Taxed { get; private set; }

    public void Saw(PromptDto prompt, GameCommand command, GameStateDto state, Func<Guid, string> name)
    {
        if (prompt.ManaPayment is { StackEntryId: not null } pay && _pending.Remove(pay.SourceCardId, out var cast))
        {
            if (pay.TotalCost != cast.Shown) Mismatches.Add($"{cast.Name}: option {cast.Shown}, mana prompt {pay.TotalCost}");
            else
            {
                var key = $"{cast.Name}: {cast.Shown} (printed {(cast.Printed.Length == 0 ? "{0}" : cast.Printed)})";
                Matches[key] = Matches.GetValueOrDefault(key) + 1;
                if (cast.Printed != "?" && Symbols(cast.Shown) != Symbols(cast.Printed.Length == 0 ? "{0}" : cast.Printed)) Taxed++;
            }
        }
        if (command is not CastSpellCommand c) return;
        var options = prompt.LegalActions?.CastOptions ?? [];
        var option = options.FirstOrDefault(o => o.CardInstanceId == c.CardInstanceId && o.Id == c.CastOptionId)
            ?? (c.CastOptionId is null ? options.FirstOrDefault(o => o.CardInstanceId == c.CardInstanceId && o.Kind == "Normal") : null);
        if (option is null || option.ManaCost.Contains('X', StringComparison.Ordinal)) return;
        // Only a normal cast has its printed cost to compare with (the card's snapshot).
        var printed = option.Kind == "Normal"
            ? state.Players.SelectMany(p => new[] { p.Hand, p.Graveyard, p.Exile }.SelectMany(z => z.Cards))
                .FirstOrDefault(x => x.InstanceId == c.CardInstanceId)?.ManaCost ?? "?"
            : "?";
        _pending[c.CardInstanceId] = (name(c.CardInstanceId) + (option.Kind == "Normal" ? "" : $" ({option.Kind})"), option.ManaCost.Length == 0 ? "{0}" : option.ManaCost, printed);
    }

    // The same symbols in any order ("{W}{R}" and the printed "{R}{W}" are one cost).
    private static string Symbols(string cost) =>
        string.Concat(cost.Split('}', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
}
