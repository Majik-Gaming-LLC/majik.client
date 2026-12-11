using Majik.Client.Presentation.Match;

namespace Majik.Client.Presentation.Tests;

public class CardOverlayBudgetTests
{
    [Fact]
    public void BoardCannotConsumeTheReservedSlotAndDeparturesDisplaceTexture()
    {
        var pool = new CardOverlayBudget();
        var texture = Enumerable.Range(0, CardOverlayBudget.BoardSlots)
            .Select(_ => pool.Rent(Key(OverlayProperty.Shuffle), OverlayRank.Texture)!.Value).ToArray();
        texture.Select(lease => lease.Slot).Should().Equal(Enumerable.Range(0, CardOverlayBudget.BoardSlots));
        pool.Rent(Key(OverlayProperty.Shuffle), OverlayRank.Texture).Should().BeNull();
        pool.Capacity([], OverlayRank.Texture).Should().Be(0);
        pool.Capacity([], OverlayRank.Departure).Should().Be(8);
        var priority = pool.Rent(Key(OverlayProperty.Attention), OverlayRank.Attention)!.Value;
        priority.Slot.Should().Be(CardOverlayBudget.BoardSlots);
        var departure = pool.Rent(Key(OverlayProperty.Graveyard), OverlayRank.Departure)!.Value;
        departure.Slot.Should().Be(texture[0].Slot);
        pool.Release(texture[0]).Should().BeFalse();
        pool.Release(departure).Should().BeTrue();
        pool.Release(priority).Should().BeTrue();
    }

    [Fact]
    public void ReplacementReusesTheSameCardPropertyAndInvalidatesItsOldCompletion()
    {
        var pool = new CardOverlayBudget();
        var card = Key(OverlayProperty.Motion);
        var attack = pool.Rent(card, OverlayRank.Combat)!.Value;
        var damage = pool.Rent(card with { Property = OverlayProperty.Damage }, OverlayRank.Action)!.Value;
        var departure = pool.Rent(card, OverlayRank.Departure)!.Value;
        departure.Slot.Should().Be(attack.Slot).And.NotBe(damage.Slot);
        pool.Release(attack).Should().BeFalse();
        pool.Release(damage).Should().BeTrue();
        pool.Release(departure).Should().BeTrue();
    }

    private static OverlayTarget Key(OverlayProperty property) => new(Guid.NewGuid(), property);
}
