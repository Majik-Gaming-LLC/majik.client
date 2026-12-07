using Majik.Client.Presentation.Match;

namespace Majik.Client.Presentation.Tests;

/// <summary>The two-seat tests name the one other player of their game. The view itself has no
/// such member (majik.client#190): it is a list of players.</summary>
internal static class TwoSeats
{
    extension(MatchView view)
    {
        /// <summary>The one other player of a two-seat view.</summary>
        public PlayerView Opponent => view.Others.Single();
    }
}
