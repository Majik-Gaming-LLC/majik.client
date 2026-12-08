namespace Majik.Client.Presentation.Match;

/// <summary>
/// The commander whose combat damage has reached the game's limit against a player (CR 903.10a,
/// 704.6c), read from the snapshot's totals and the limit it states (never a number of the client's
/// own). The engine's <c>PlayerLostEvent</c> gives no reason, so the log and the game-over screen ask
/// this.
/// </summary>
public sealed record CommanderLoss(string CommanderName, int Damage)
{
    /// <summary>The commander that has dealt <paramref name="playerId"/> a lethal total, or null.</summary>
    public static CommanderLoss? Of(MatchView view, Guid playerId)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.LethalCommanderDamage is not int lethal || view.Player(playerId) is not { } player) return null;
        var worst = player.CommanderDamage.Where(d => d.Damage >= lethal).MaxBy(d => d.Damage);
        return worst == null ? null : new CommanderLoss(worst.CommanderName, worst.Damage);
    }
}
