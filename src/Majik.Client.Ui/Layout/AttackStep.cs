namespace Majik.Client.Ui.Layout;

/// <summary>A declared attacker steps forward toward the combat line (Nightglass attack board),
/// so the attack reads at a glance without a line across the board.</summary>
public static class AttackStep
{
    /// <param name="yours">The viewer's creature (below the combat line); else the opponent's (above it).</param>
    public static Box Apply(Box card, bool attacking, bool yours, float step) =>
        attacking ? card with { Y = card.Y + (yours ? -step : step) } : card;
}
