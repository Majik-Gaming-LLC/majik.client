using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;

namespace Majik.Client.Ui.Board;

/// <summary>
/// What a player's plate says about Commander (#187): the command zone's caption and tax (CR 903.8)
/// and the commander damage taken (CR 903.10a). Display only, per player, from that player's own
/// view: every number and cost is the engine's. Nothing here adds a tax to a cost or knows that
/// 21 loses.
/// </summary>
public static class CommanderReadout
{
    /// <summary>The cast option's <c>Zone</c> for a commander in the command zone (engine #5084).</summary>
    public const string Zone = "Command";

    /// <summary>The slot's caption when no cast from it is offered.</summary>
    public const string Caption = "Command";

    /// <summary>A game with commanders: the player began with one (CR 903.3).</summary>
    public static bool Applies(PlayerView player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Commanders.Count > 0 || player.Command.Count > 0;
    }

    /// <summary>"Isamaru, Hound of Konda" → "Isamaru": a plate has no room for the title.</summary>
    public static string Short(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var cut = name.IndexOf(", ", StringComparison.Ordinal);
        return cut > 0 ? name[..cut] : name;
    }

    /// <summary>"{4}" → "4".</summary>
    private static string Amount(string tax) => tax.Replace("{", "", StringComparison.Ordinal).Replace("}", "", StringComparison.Ordinal);

    private static bool Taxed(CommanderView c) => Amount(c.Tax) is not ("" or "0");

    /// <summary>"Tax 2" ("Tax 2 / 0" for a partner pair), or null while no commander has a tax.</summary>
    public static string? Tax(PlayerView player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return player.Commanders.Any(Taxed) ? "Tax " + string.Join(" / ", player.Commanders.Select(c => Amount(c.Tax))) : null;
    }

    /// <summary>The total cost of casting from the command zone, as the priority prompt's option
    /// carries it (the tax included, CR 601.2f), when exactly one such cost is offered; else null.
    /// With <paramref name="cardId"/>, only that commander's options: a partner's cost is not its
    /// own.</summary>
    public static string? OfferedCost(PlayerView player, PromptModel? prompt, Guid? cardId = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (prompt is not PriorityPrompt p || prompt.PlayerId != player.Id) return null;
        var costs = player.Command
            .Where(c => cardId == null || c.InstanceId == cardId)
            .SelectMany(c => p.OptionsFor(c.InstanceId))
            .Where(o => o.Zone == Zone)
            .Select(o => o.ManaCost)
            .Distinct()
            .ToList();
        return costs.Count == 1 ? costs[0] : null;
    }

    /// <summary>A short plate's status: "2 in hand · tax 2". It has no command zone, so the tax goes
    /// beside the hand count and adds no line to a crowded column.</summary>
    public static string ShortStatus(PlayerView player)
    {
        ArgumentNullException.ThrowIfNull(player);
        var hand = $"{player.HandCount} in hand";
        return Tax(player) is { } tax ? $"{hand} · {char.ToLowerInvariant(tax[0])}{tax[1..]}" : hand;
    }

    /// <summary>The commanders by name, each with its tax (the short plate's tooltip).</summary>
    public static string Names(PlayerView player)
    {
        ArgumentNullException.ThrowIfNull(player);
        return string.Join("\n", player.Commanders.Select(c => $"{c.Name}: commander tax {c.Tax}"));
    }

    /// <summary>A short plate's one line of damage: the commander closest to the limit,
    /// "8/21 from Thrun"; null while none has dealt any.</summary>
    public static string? MostDamage(PlayerView player, int? lethal)
    {
        ArgumentNullException.ThrowIfNull(player);
        var most = player.CommanderDamage.Where(d => d.Damage > 0).OrderByDescending(d => d.Damage).FirstOrDefault();
        return most == null ? null : $"{most.Damage}{(lethal is int limit ? $"/{limit}" : "")} from {Short(most.CommanderName)}";
    }

    /// <summary>"Commander damage: Isamaru 6/21", one entry per commander that has dealt this player
    /// any, the one with the most first, the limit as the snapshot states it; null while none has.
    /// With <paramref name="most"/>, the rest of a long list is counted ("2 more"): a plate at a
    /// large table has room for two lines, and the tooltip lists all.</summary>
    public static string? Damage(PlayerView player, int? lethal, int most = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(player);
        var taken = player.CommanderDamage.Where(d => d.Damage > 0).OrderByDescending(d => d.Damage).ToList();
        if (taken.Count == 0) return null;
        var entries = taken.Take(most).Select(d => $"{Short(d.CommanderName)} {d.Damage}{(lethal is int limit ? $"/{limit}" : "")}").ToList();
        if (taken.Count > most) entries.Add($"{taken.Count - most} more");
        return "Commander damage: " + string.Join(", ", entries);
    }

    /// <summary>One commander has reached the limit against this player.</summary>
    public static bool IsLethal(PlayerView player, int? lethal)
    {
        ArgumentNullException.ThrowIfNull(player);
        return lethal is int limit && player.CommanderDamage.Any(d => d.Damage >= limit);
    }

    /// <summary>The preview's note on a card in the command zone: the tax, and the cost when offered.</summary>
    public static string Note(PlayerView player, Guid cardId, string? offeredCost)
    {
        ArgumentNullException.ThrowIfNull(player);
        var parts = new List<string> { "Commander" };
        if (player.Commanders.FirstOrDefault(c => c.CardId == cardId) is { } commander && Taxed(commander))
            parts.Add($"Commander tax {commander.Tax}");
        if (offeredCost != null) parts.Add($"Costs {offeredCost} to cast now");
        return string.Join(". ", parts);
    }
}
