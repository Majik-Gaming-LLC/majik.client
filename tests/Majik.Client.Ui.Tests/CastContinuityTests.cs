using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Board;
using O = Majik.Client.Ui.Board.CastContinuity.Orphan;

namespace Majik.Client.Ui.Tests;

public sealed class CastContinuityTests
{
    private static StackItemView Casting(Guid card, Guid? controller = null) =>
        new(Guid.NewGuid(), "Spell", controller ?? Make.Me, "Lightning Bolt", false, [], IsBeingCast: true, SourceCardId: card);

    [Fact]
    public void TwoCopiesInHand_TheCastOneIsTheOneThatMoves()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var item = Casting(second);

        // Both Bolts are orphans only in a contrived diff; the pairing must still pick by id.
        var pairs = CastContinuity.Pair([new O(first, true, false, null), new O(second, true, false, null)], [item], [], Make.Me);

        pairs.Should().Equal(new Dictionary<Guid, Guid> { [item.Id] = second });
    }

    [Fact]
    public void ACancelledCast_GoesBackToTheSameCard()
    {
        var card = Guid.NewGuid();
        var stackId = Guid.NewGuid();
        var other = Guid.NewGuid();

        var pairs = CastContinuity.Pair([new O(stackId, false, true, card)], [], [other, card], Make.Me);

        pairs.Should().Equal(new Dictionary<Guid, Guid> { [card] = stackId });
    }

    [Fact]
    public void NoSourceId_TheBotsCast_OrAFinishedSpell_AreNotPaired()
    {
        var card = Guid.NewGuid();
        var hand = new O(card, true, false, null);

        CastContinuity.Pair([hand], [Casting(card) with { SourceCardId = null }], [], Make.Me).Should().BeEmpty();
        CastContinuity.Pair([hand], [Casting(card, Make.Bot)], [], Make.Me).Should().BeEmpty();
        CastContinuity.Pair([hand], [Casting(card) with { IsBeingCast = false }], [], Make.Me).Should().BeEmpty();
        CastContinuity.Pair([new O(Guid.NewGuid(), false, false, card)], [], [card], Make.Me).Should().BeEmpty();
    }
}
