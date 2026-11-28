using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Ui.Interaction;

// The in-progress answers the player builds by clicking. Each only accepts ids the prompt
// offered and turns the result into an Intents call; the engine stays the judge of legality.

/// <summary>Choosing targets (CR 601.2c): toggle offered candidates, then confirm.
/// With no candidates offered the pick is free and the engine validates.</summary>
public sealed class TargetPick
{
    private readonly List<Guid> _selected = new();

    public TargetPick(TargetsPrompt prompt)
    {
        Prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        Candidates = prompt.CandidateIds.ToHashSet();
    }

    public TargetsPrompt Prompt { get; }

    public IReadOnlySet<Guid> Candidates { get; }

    /// <summary>No candidate list came with the prompt: any id may be tried.</summary>
    public bool IsFree => Candidates.Count == 0;

    public IReadOnlyList<Guid> Selected => _selected;

    public bool CanSelect(Guid id) => id != Guid.Empty && (IsFree || Candidates.Contains(id));

    /// <summary>Select or deselect <paramref name="id"/>; false when it is not offered.</summary>
    public bool Toggle(Guid id)
    {
        if (!CanSelect(id)) return false;
        if (!_selected.Remove(id)) _selected.Add(id);
        return true;
    }

    public bool CanConfirm => _selected.Count > 0;

    public GameCommand Command() => Intents.Targets(_selected);
}

/// <summary>Declaring attackers (CR 508.1): toggle eligible creatures; all attack the opponent.</summary>
public sealed class AttackPlan
{
    private readonly List<Guid> _attackers = new();

    public AttackPlan(AttackersPrompt prompt) =>
        Eligible = (prompt ?? throw new ArgumentNullException(nameof(prompt))).EligibleAttackerIds;

    public IReadOnlyList<Guid> Eligible { get; }

    public IReadOnlyList<Guid> Attackers => _attackers;

    public bool IsAttacking(Guid id) => _attackers.Contains(id);

    public bool Toggle(Guid id)
    {
        if (!Eligible.Contains(id)) return false;
        if (!_attackers.Remove(id)) _attackers.Add(id);
        return true;
    }

    public void All()
    {
        _attackers.Clear();
        _attackers.AddRange(Eligible);
    }

    public void Clear() => _attackers.Clear();

    /// <summary>Every chosen attacker attacks <paramref name="defenderId"/> (the opponent).</summary>
    public GameCommand Command(Guid defenderId) =>
        _attackers.Count == 0 ? Intents.NoAttack() : Intents.Attack(_attackers, defenderId);
}

/// <summary>Declaring blockers (CR 509.1): click one of your eligible creatures, then the
/// attacker it blocks. Clicking an assigned blocker again removes its block.</summary>
public sealed class BlockPlan
{
    private readonly Dictionary<Guid, Guid> _blocks = new();
    private readonly List<Guid> _order = new();

    public BlockPlan(BlockersPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        Eligible = prompt.EligibleBlockerIds;
        Attackers = prompt.AttackerIds;
    }

    public IReadOnlyList<Guid> Eligible { get; }

    public IReadOnlyList<Guid> Attackers { get; }

    /// <summary>The blocker waiting for its attacker, if any.</summary>
    public Guid? Armed { get; private set; }

    /// <summary>Blocker → attacker, in the order they were assigned.</summary>
    public IReadOnlyList<(Guid Blocker, Guid Attacker)> Blocks => _order.Select(b => (b, _blocks[b])).ToList();

    public Guid? AttackerOf(Guid blocker) => _blocks.TryGetValue(blocker, out var a) ? a : null;

    public bool IsBlocked(Guid attacker) => _blocks.ContainsValue(attacker);

    /// <summary>Handle a click on a creature. Returns false when the click means nothing here.</summary>
    public bool Click(Guid id)
    {
        if (Eligible.Contains(id))
        {
            if (_blocks.Remove(id))
            {
                _order.Remove(id);
                Armed = null;
                return true;
            }
            Armed = Armed == id ? null : id;
            return true;
        }
        if (Attackers.Contains(id) && Armed is Guid blocker)
        {
            _blocks[blocker] = id;
            _order.Remove(blocker);
            _order.Add(blocker);
            Armed = null;
            return true;
        }
        return false;
    }

    public void Clear()
    {
        _blocks.Clear();
        _order.Clear();
        Armed = null;
    }

    /// <summary>Blockers in assignment order (several on one attacker keep that order, CR 509.2).</summary>
    public GameCommand Command() => _order.Count == 0
        ? Intents.NoBlock()
        : Intents.Block(_order.Select(b => new BlockerDeclarationDto(b, _blocks[b])));
}

/// <summary>Picking between <see cref="Min"/> and <see cref="Max"/> of the offered ids, in click order.
/// With <see cref="Max"/> 1 a new pick replaces the old one.</summary>
public sealed class PickSet
{
    private readonly List<Guid> _picked = new();

    public PickSet(IEnumerable<Guid> eligible, int min, int max)
    {
        Eligible = eligible.ToHashSet();
        Min = Math.Max(0, min);
        Max = Math.Max(Min, max);
    }

    public IReadOnlySet<Guid> Eligible { get; }
    public int Min { get; }
    public int Max { get; }
    public IReadOnlyList<Guid> Picked => _picked;

    public bool IsPicked(Guid id) => _picked.Contains(id);

    public bool Toggle(Guid id)
    {
        if (!Eligible.Contains(id)) return false;
        if (_picked.Remove(id)) return true;
        if (Max == 1) _picked.Clear();
        else if (_picked.Count >= Max) return false;
        _picked.Add(id);
        return true;
    }

    public bool CanConfirm => _picked.Count >= Min && _picked.Count <= Max;
}

/// <summary>Two piles: scry (top / bottom, CR 701.20), surveil (top / graveyard, CR 701.42), or
/// split into piles. Pile one keeps its order (first = new top of library).</summary>
public sealed class PileSort
{
    private readonly List<Guid> _one;
    private readonly List<Guid> _two = new();

    public PileSort(IEnumerable<Guid> ids, int startInPileOne = int.MaxValue)
    {
        var all = ids.ToList();
        _one = all.Take(startInPileOne).ToList();
        _two.AddRange(all.Skip(startInPileOne));
    }

    public IReadOnlyList<Guid> PileOne => _one;
    public IReadOnlyList<Guid> PileTwo => _two;

    public bool InPileOne(Guid id) => _one.Contains(id);

    public bool Move(Guid id)
    {
        if (_one.Remove(id)) { _two.Add(id); return true; }
        if (_two.Remove(id)) { _one.Add(id); return true; }
        return false;
    }

    /// <summary>Move a pile-one card one place earlier (towards the top).</summary>
    public bool Earlier(Guid id)
    {
        var i = _one.IndexOf(id);
        if (i <= 0) return false;
        (_one[i - 1], _one[i]) = (_one[i], _one[i - 1]);
        return true;
    }

    public GameCommand Scry() => Intents.Scry(_two, _one);

    public GameCommand Surveil() => Intents.Surveil(_two, _one);

    /// <summary>SplitIntoPiles: the picked subset is pile one (the rest is pile two).</summary>
    public GameCommand Split(ChoicePrompt prompt) => Intents.Choose(prompt, _one);
}

/// <summary>Order every item (trigger order, CR 603.3b; choice kind Order).</summary>
public sealed class OrderList
{
    private readonly List<Guid> _items;

    public OrderList(IEnumerable<Guid> items) => _items = items.ToList();

    public IReadOnlyList<Guid> Items => _items;

    public bool MoveUp(int index)
    {
        if (index <= 0 || index >= _items.Count) return false;
        (_items[index - 1], _items[index]) = (_items[index], _items[index - 1]);
        return true;
    }

    public bool MoveDown(int index) => MoveUp(index + 1);
}

/// <summary>Dividing damage (CR 601.2d): at least 1 to each target, summing to the total.</summary>
public sealed class DamageSplit
{
    private readonly int[] _amounts;

    public DamageSplit(DamageDivisionPrompt prompt)
    {
        Prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));
        var n = prompt.Targets.Count;
        _amounts = new int[n];
        if (n == 0) return;
        // Start from an even split, the remainder to the first targets.
        for (var i = 0; i < n; i++) _amounts[i] = prompt.TotalDamage / n + (i < prompt.TotalDamage % n ? 1 : 0);
    }

    public DamageDivisionPrompt Prompt { get; }
    public IReadOnlyList<int> Amounts => _amounts;
    public int Total => Prompt.TotalDamage;
    public int Assigned => _amounts.Sum();
    public int Remaining => Total - Assigned;

    public bool Increase(int i)
    {
        if (i < 0 || i >= _amounts.Length || Remaining <= 0) return false;
        _amounts[i]++;
        return true;
    }

    public bool Decrease(int i)
    {
        if (i < 0 || i >= _amounts.Length || _amounts[i] <= 1) return false;
        _amounts[i]--;
        return true;
    }

    public bool CanConfirm => _amounts.Length > 0 && Remaining == 0 && _amounts.All(a => a >= 1);

    public GameCommand Command() =>
        Intents.DivideDamage(Prompt.Targets.Select((t, i) => new DamageDivisionAllocationDto(t.TargetId, _amounts[i])));
}

/// <summary>A number between <see cref="Min"/> and an optional <see cref="Max"/> (X, CR 107.3).</summary>
public sealed class NumberEntry
{
    public NumberEntry(int min, int? max, int? start = null)
    {
        Min = min;
        Max = max is int m && m >= min ? m : null;
        Value = Math.Clamp(start ?? min, Min, Max ?? int.MaxValue);
    }

    public int Min { get; }
    public int? Max { get; }
    public int Value { get; private set; }

    public void Set(int value) => Value = Math.Clamp(value, Min, Max ?? int.MaxValue);
    public void Increase() => Set(Value + 1);
    public void Decrease() => Set(Value - 1);
}
