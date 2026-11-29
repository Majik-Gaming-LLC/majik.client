using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

/// <summary>
/// Which hand cards are revealed (CR 701.20; hands are hidden zones, CR 402.3 / 706), read only
/// from the engine's per-viewer state; the client never remembers a reveal from events.
/// <list type="bullet">
/// <item>Another player's hand: the engine masks every card the viewer may not see
/// (<c>InstanceId = Guid.Empty</c>). A card it sends in full, in its hand position, is one the
/// viewer may see now: it is revealed.</item>
/// <item>The viewer's own hand: revealed when another player can see it. The engine does not
/// report that yet (bg9m9r/majik#3637 adds <c>CardSnapshotDto.IsRevealed</c>); until it does,
/// no own card is marked.</item>
/// </list>
/// </summary>
public static class HandReveal
{
    public static bool IsRevealed(CardSnapshotDto card, bool ownHand)
    {
        ArgumentNullException.ThrowIfNull(card);
        // bg9m9r/majik#3637: read card.IsRevealed for the viewer's own hand once the engine sends it.
        return !ownHand && card.InstanceId != Guid.Empty;
    }
}
