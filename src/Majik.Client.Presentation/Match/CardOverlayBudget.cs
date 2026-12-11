namespace Majik.Client.Presentation.Match;

public enum OverlayProperty { Motion, AttackSeat, Graveyard, Exile, Shuffle, Damage, Turn, Attention }
public enum OverlayRank { Texture = 1, Action, Combat, Departure, Attention }
public readonly record struct OverlayTarget(Guid Id, OverlayProperty Property);
public readonly record struct OverlayLease(int Slot, long Generation);

/// <summary>Board slots share one cap. The last slot belongs exclusively to local attention.</summary>
public sealed class CardOverlayBudget
{
    public const int BoardSlots = 8;
    public const int Slots = BoardSlots + 1;

    private readonly (OverlayTarget Target, OverlayRank Rank, long Generation)[] _slots = new (OverlayTarget, OverlayRank, long)[Slots];
    private long _generation;

    public int Capacity(IEnumerable<OverlayTarget> replacing, OverlayRank rank)
    {
        var keys = replacing.ToHashSet();
        return _slots.Take(BoardSlots).Count(slot => slot.Rank < rank || keys.Contains(slot.Target));
    }

    public OverlayLease? Rent(OverlayTarget target, OverlayRank rank)
    {
        var index = rank == OverlayRank.Attention ? BoardSlots : FindBoardSlot(target, rank);
        if (index < 0) return null;
        _slots[index] = (target, rank, ++_generation);
        return new(index, _generation);
    }

    private int FindBoardSlot(OverlayTarget target, OverlayRank rank)
    {
        var victim = -1;
        for (var i = 0; i < BoardSlots; i++)
        {
            var slot = _slots[i];
            if (slot.Rank != 0 && slot.Target == target) return i;
            if (slot.Rank < rank && (victim < 0 || slot.Rank < _slots[victim].Rank))
                victim = i;
        }
        return victim;
    }

    public bool Release(OverlayLease lease)
    {
        if (_slots[lease.Slot].Generation != lease.Generation) return false;
        _slots[lease.Slot] = default;
        return true;
    }
}
