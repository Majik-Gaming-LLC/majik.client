using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

/// <summary>
/// Which hand cards are revealed (CR 701.20; hands are hidden zones, CR 402.3 / 706), read only
/// from the engine's per-viewer state; the client never remembers a reveal from events.
/// <list type="bullet">
/// <item>Another player's hand: the engine masks every card the viewer may not see
/// (<c>InstanceId = Guid.Empty</c>). A card it sends in full, in its hand position, is one the
/// viewer may see now: it is revealed.</item>
/// <item>The viewer's own hand: revealed when another player can see it now
/// (<c>CardSnapshotDto.IsRevealed</c>, Majik-Gaming-LLC/majik#3660).</item>
/// </list>
/// </summary>
public static class HandReveal
{
    public static bool IsRevealed(CardSnapshotDto card, bool ownHand)
    {
        ArgumentNullException.ThrowIfNull(card);
        return ownHand ? card.IsRevealed : card.InstanceId != Guid.Empty || card.IsRevealed;
    }
}
