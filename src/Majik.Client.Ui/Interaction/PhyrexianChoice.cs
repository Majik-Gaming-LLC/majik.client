namespace Majik.Client.Ui.Interaction;

/// <summary>
/// CR 107.4f: each Phyrexian pip of a cost ("{B/P}") is paid with one mana of its colour or 2 life,
/// the player's choice (the engine never spends life unasked, engine #4042). One toggle per pip, in
/// the cost's order; the chosen pips go to the engine by index (<c>PhyrexianLifePips</c>). Life can
/// be paid only by a player whose life total is at least the amount (CR 119.4).
/// </summary>
public sealed class PhyrexianChoice
{
    private readonly bool[] _life;

    /// <param name="pips">The cost's Phyrexian pips, as the engine sends them.</param>
    /// <param name="lifeFirst">Start with every pip on life: the engine said its mana cannot pay
    /// automatically, which for a Phyrexian cost means the pips need life.</param>
    public PhyrexianChoice(IReadOnlyList<string> pips, bool lifeFirst)
    {
        Pips = pips;
        _life = pips.Select(_ => lifeFirst).ToArray();
    }

    public IReadOnlyList<string> Pips { get; }

    public bool Any => Pips.Count > 0;

    public bool IsLife(int pip) => _life[pip];

    public void Toggle(int pip) => _life[pip] = !_life[pip];

    /// <summary>Indexes of the pips paid with life, or null for none (all paid with mana).</summary>
    public IReadOnlyList<int>? LifePips => _life.Any(l => l) ? Enumerable.Range(0, _life.Length).Where(i => _life[i]).ToList() : null;

    public int LifeCost => 2 * _life.Count(l => l);

    /// <summary>CR 119.4: the chosen life can be paid (unknown life: let the engine decide).</summary>
    public bool CanPay(int? lifeTotal) => lifeTotal is not { } life || LifeCost <= life;

    /// <summary>The toggle's words (a button draws no mana symbols): "Black: 2 life" or "Black: mana".</summary>
    public string Label(int pip) => $"{Colour(Pips[pip])}: {(_life[pip] ? "2 life" : "mana")}";

    /// <summary>"{B/P}" → "Black"; anything else as sent.</summary>
    public static string Colour(string pip) => pip.Trim('{', '}').Split('/')[0] switch
    {
        "W" => "White", "U" => "Blue", "B" => "Black", "R" => "Red", "G" => "Green",
        var other => other,
    };

    /// <summary>The info line: "Paying 4 life (you have 20)" or "Phyrexian pips paid with mana".</summary>
    public string Line(int? lifeTotal) => LifeCost == 0
        ? "Phyrexian pips paid with mana"
        : lifeTotal is { } life
            ? CanPay(life) ? $"Paying {LifeCost} life (you have {life})" : $"You have {life} life: not enough to pay {LifeCost}"
            : $"Paying {LifeCost} life";
}
