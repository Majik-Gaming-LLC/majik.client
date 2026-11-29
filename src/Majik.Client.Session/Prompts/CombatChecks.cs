using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Prompts;

/// <summary>What is wrong with a combat declaration, read only from the prompt's own legality
/// fields (engine #3702: <see cref="PromptDto.AttackOptions"/>, <see cref="PromptDto.BlockOptions"/>,
/// <see cref="PromptDto.AttackerBlockRules"/>, <see cref="PromptDto.RequirementsToObey"/>). The
/// engine stays the judge: this only lets a screen keep its confirm button disabled with a reason,
/// and lets the scripted player send a declaration the engine will accept.</summary>
public enum CombatProblemKind
{
    /// <summary>The creature is not offered (not in the options, or not for that attacker / defender).</summary>
    NotOffered,

    /// <summary>CR 506.5: it can't attack alone and is the only attacker.</summary>
    CantAttackAlone,

    /// <summary>CR 508.1d: a creature that must attack is not attacking (fewer requirements obeyed than the prompt says).</summary>
    MustAttack,

    /// <summary>CR 506.5: it can't block alone and is the only blocker.</summary>
    CantBlockAlone,

    /// <summary>CR 509.1b: a blocked attacker has fewer blockers than its minimum (menace and the like).</summary>
    TooFewBlockers,

    /// <summary>CR 509.1c: fewer creatures block an attacker that all able creatures must block than the prompt says.</summary>
    MustBeBlocked,

    /// <summary>The count of requirements obeyed differs from the prompt's number in a way none of the above explains.</summary>
    Requirements,
}

/// <param name="Subject">The creature the problem is about (the attacker for <see cref="CombatProblemKind.TooFewBlockers"/>
/// and <see cref="CombatProblemKind.MustBeBlocked"/>).</param>
/// <param name="Count">The minimum number of blockers, for <see cref="CombatProblemKind.TooFewBlockers"/>.</param>
public sealed record CombatProblem(CombatProblemKind Kind, Guid Subject, int Count = 0);

/// <summary>Checks a declaration against the prompt's combat fields, as the engine documents them on
/// <see cref="PromptDto"/>. A prompt without the fields (an older engine) has nothing to check: every
/// declaration passes here and the engine decides.</summary>
public static class CombatChecks
{
    /// <summary>The first problem with attacking as <paramref name="declared"/>, or null.</summary>
    public static CombatProblem? Attack(IReadOnlyList<AttackOptionDto>? options, int? requirements,
        IReadOnlyList<AttackerDeclarationDto> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);
        if (options == null) return null;
        var byId = options.ToDictionary(o => o.AttackerId);
        foreach (var d in declared)
            if (!byId.TryGetValue(d.AttackerInstanceId, out var o) || !o.DefenderIds.Contains(d.DefenderId))
                return new CombatProblem(CombatProblemKind.NotOffered, d.AttackerInstanceId);
        if (declared.Count == 1 && byId[declared[0].AttackerInstanceId].CantAttackAlone)
            return new CombatProblem(CombatProblemKind.CantAttackAlone, declared[0].AttackerInstanceId);
        var attacking = declared.Select(d => d.AttackerInstanceId).ToHashSet();
        var obeyed = options.Count(o => o.MustAttack && attacking.Contains(o.AttackerId));
        var needed = requirements ?? 0;
        if (obeyed < needed && options.FirstOrDefault(o => o.MustAttack && !attacking.Contains(o.AttackerId)) is { } idle)
            return new CombatProblem(CombatProblemKind.MustAttack, idle.AttackerId);
        if (obeyed != needed)
            return new CombatProblem(CombatProblemKind.Requirements, declared.FirstOrDefault()?.AttackerInstanceId ?? Guid.Empty);
        return null;
    }

    /// <summary>The first problem with blocking as <paramref name="declared"/>, or null.</summary>
    public static CombatProblem? Block(IReadOnlyList<BlockOptionDto>? options, IReadOnlyList<AttackerBlockRuleDto>? rules,
        int? requirements, IReadOnlyList<BlockerDeclarationDto> declared)
    {
        ArgumentNullException.ThrowIfNull(declared);
        if (options == null) return null;
        var byId = options.ToDictionary(o => o.BlockerId);
        foreach (var d in declared)
            if (!byId.TryGetValue(d.BlockerInstanceId, out var o) || !o.AttackerIds.Contains(d.AttackerInstanceId))
                return new CombatProblem(CombatProblemKind.NotOffered, d.BlockerInstanceId);
        if (declared.Count == 1 && byId[declared[0].BlockerInstanceId].CantBlockAlone)
            return new CombatProblem(CombatProblemKind.CantBlockAlone, declared[0].BlockerInstanceId);
        var rule = (rules ?? []).ToDictionary(r => r.AttackerId);
        foreach (var group in declared.GroupBy(d => d.AttackerInstanceId))
            if (rule.TryGetValue(group.Key, out var r) && group.Count() < r.MinBlockers)
                return new CombatProblem(CombatProblemKind.TooFewBlockers, group.Key, r.MinBlockers);
        var obeyed = declared.Count(d => rule.TryGetValue(d.AttackerInstanceId, out var r) && r.MustBeBlockedByAllAble);
        var needed = requirements ?? 0;
        if (obeyed < needed && (rules ?? []).FirstOrDefault(r => r.MustBeBlockedByAllAble) is { } lure)
            return new CombatProblem(CombatProblemKind.MustBeBlocked, lure.AttackerId);
        if (obeyed != needed)
            return new CombatProblem(CombatProblemKind.Requirements, declared.FirstOrDefault()?.BlockerInstanceId ?? Guid.Empty);
        return null;
    }

    /// <summary>The defender an attacker attacks unless told otherwise: the defending player when
    /// offered, else the first defender listed.</summary>
    public static Guid DefaultDefender(AttackOptionDto option, Guid defendingPlayerId)
    {
        ArgumentNullException.ThrowIfNull(option);
        return option.DefenderIds.Contains(defendingPlayerId) || option.DefenderIds.Count == 0 ? defendingPlayerId : option.DefenderIds[0];
    }

    /// <summary>A legal attack (scripted player): the declaration closest to <paramref name="wanted"/>
    /// attackers (all of them first, then fewer), each at its default defender; with no fields, the
    /// wanted attackers as they are. Null when no declaration of the offered creatures is legal.</summary>
    public static IReadOnlyList<AttackerDeclarationDto>? LegalAttack(PromptDto prompt, Guid defendingPlayerId, IReadOnlyList<Guid> wanted)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(wanted);
        var options = prompt.AttackOptions;
        if (options == null) return wanted.Select(id => new AttackerDeclarationDto(id, defendingPlayerId)).ToList();
        var pool = options.Where(o => wanted.Contains(o.AttackerId)).Concat(options.Where(o => !wanted.Contains(o.AttackerId))).ToList();
        AttackerDeclarationDto Decl(AttackOptionDto o) => new(o.AttackerId, DefaultDefender(o, defendingPlayerId));
        bool Legal(IReadOnlyList<AttackerDeclarationDto> d) => Attack(options, prompt.RequirementsToObey, d) == null;
        var all = options.Where(o => wanted.Contains(o.AttackerId)).Select(Decl).ToList();
        if (Legal(all)) return all;
        // Smallest change first: subsets of the pool in order of how many creatures they leave out
        // of (or add to) the wanted set, bounded so a huge board stays quick.
        var n = Math.Min(pool.Count, 12);
        var best = (Cost: int.MaxValue, Decl: (IReadOnlyList<AttackerDeclarationDto>?)null);
        for (var mask = 0; mask < 1 << n; mask++)
        {
            var chosen = Enumerable.Range(0, n).Where(i => (mask & (1 << i)) != 0).Select(i => pool[i]).ToList();
            var cost = chosen.Count(o => !wanted.Contains(o.AttackerId)) + options.Count(o => wanted.Contains(o.AttackerId) && !chosen.Contains(o));
            if (cost >= best.Cost) continue;
            var d = chosen.Select(Decl).ToList();
            if (Legal(d)) best = (cost, d);
        }
        return best.Decl;
    }

    /// <summary>A legal block (scripted player): no blocks when that is legal, else the fewest
    /// blocks the prompt's fields accept (a bounded search). With no fields, no blocks. Null when
    /// nothing found is legal.</summary>
    public static IReadOnlyList<BlockerDeclarationDto>? LegalBlock(PromptDto prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        var options = prompt.BlockOptions;
        bool Legal(IReadOnlyList<BlockerDeclarationDto> d) => Block(options, prompt.AttackerBlockRules, prompt.RequirementsToObey, d) == null;
        if (options == null || Legal([])) return [];
        var current = new List<BlockerDeclarationDto>();
        IReadOnlyList<BlockerDeclarationDto>? found = null;
        var budget = 200_000;
        // Depth-first over blockers (each: no block, then each attacker it may block), the fewest
        // blocks first by trying "no block" first; stops at the first legal declaration.
        bool Search(int i)
        {
            if (--budget < 0) return false;
            if (i == options.Count)
            {
                if (!Legal(current)) return false;
                found = current.ToList();
                return true;
            }
            if (Search(i + 1)) return true;
            foreach (var attacker in options[i].AttackerIds)
            {
                current.Add(new BlockerDeclarationDto(options[i].BlockerId, attacker));
                if (Search(i + 1)) return true;
                current.RemoveAt(current.Count - 1);
            }
            return false;
        }
        Search(0);
        return found;
    }
}
