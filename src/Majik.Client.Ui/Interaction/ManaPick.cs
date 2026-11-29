namespace Majik.Client.Ui.Interaction;

/// <summary>
/// Words for picking mana sources by hand (CR 601.2g-h): what each chosen source can make, set
/// against the cost the engine reports, so the player can see when the cost is covered. The
/// client judges nothing here: it lists the colours each source's mana abilities can make
/// (<c>ProducedManaColors</c>, WUBRG then C) and the engine's remaining cost, and the engine
/// decides at payment.
/// </summary>
public static class ManaPick
{
    /// <summary>"{R}" for a source that makes one colour; "{W}/{U}/{B}/{R}/{G}" for one that
    /// makes any of several (one of them per activation).</summary>
    public static string Symbols(string producedColors) =>
        string.IsNullOrEmpty(producedColors) ? "" : string.Join("/", producedColors.Select(c => $"{{{c}}}"));

    /// <summary>The cluster's info line while sources are picked: "Chosen 2: Mountain {R},
    /// Treasure {W}/{U}/{B}/{R}/{G} · cost {1}{G}". Null with nothing chosen.</summary>
    public static string? ChosenLine(IReadOnlyList<(string Name, string ProducedColors)> chosen, string? remainingCost)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        if (chosen.Count == 0) return null;
        var sources = string.Join(", ", chosen.Select(c => $"{c.Name} {Symbols(c.ProducedColors)}".TrimEnd()));
        return $"Chosen {chosen.Count}: {sources}" + (string.IsNullOrEmpty(remainingCost) ? "" : $"  ·  cost {remainingCost}");
    }
}
