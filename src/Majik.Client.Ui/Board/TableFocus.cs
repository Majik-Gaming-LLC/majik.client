using Majik.Client.Presentation.Match;

namespace Majik.Client.Ui.Board;

/// <summary>
/// Which other player's side of the table is drawn at full size across from the viewer's
/// (majik.client#190). The match view is a list of players; the layout takes "the viewer's side" and
/// "a shown player's side", and this is the one place that says who is shown. A two-player game
/// has one other player, who is always shown.
/// </summary>
public static class TableFocus
{
    /// <summary>The shown player: <paramref name="pinned"/> while that player is another player at
    /// the table, else the first other player in turn order who is still in the game, else the
    /// first other player. An empty player (id <see cref="Guid.Empty"/>) when the viewer sits alone
    /// (before the first snapshot).</summary>
    public static PlayerView Shown(MatchView view, Guid? pinned = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        var others = view.Others;
        if (pinned is Guid id && others.FirstOrDefault(p => p.Id == id) is { } kept) return kept;
        return others.FirstOrDefault(p => !p.HasLost) ?? others.FirstOrDefault() ?? PlayerView.Empty(Guid.Empty);
    }

    /// <summary>The table has more other players than the one shown, so the screen offers the choice.</summary>
    public static bool HasChoice(MatchView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Others.Count > 1;
    }
}
