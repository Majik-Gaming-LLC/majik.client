using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Scripting;

/// <summary>
/// The scripted human: answers any prompt the engine raises with a legal, minimal choice taken
/// only from the prompt and state DTOs (the same information a UI has). Passive policy: keep
/// the opening hand, always pass priority, never attack or block, take the first candidate(s)
/// up to the minimum, say "no" to optional choices, auto-pay mana, split divided damage evenly,
/// order triggers as shown, choose the smallest X and the first mode the engine offers.
/// <para>A prompt whose shape is unknown, or which lacks what a legal answer needs, throws
/// <see cref="UnanswerablePromptException"/>; it is a gap in the prompt surface (or here),
/// never something to guess around.</para>
/// </summary>
public sealed class SimplePromptAnswerer
{
    /// <summary>Answer <paramref name="prompt"/>. The command carries the prompt's player id.</summary>
    /// <exception cref="UnanswerablePromptException">Unknown shape or missing data.</exception>
    public GameCommand Answer(PromptDto prompt, GameStateDto state)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(state);
        var kinds = prompt.ExpectedKinds;
        bool Has(string kind) => kinds.Contains(kind);

        GameCommand command =
            Has(nameof(MulliganCommand)) ? new MulliganCommand(Keep: true)
            : Has(nameof(ChooseCardsToBottomCommand)) ? Bottom(prompt, state)
            // Priority: PassPriorityCommand plus any of land / cast / activate (CR 117.3d — passing is always legal).
            : Has(nameof(PassPriorityCommand)) ? new PassPriorityCommand()
            // Empty source list = engine auto-pay (ManaPaymentResolver.TryAutoSelectSources).
            : Has(nameof(ChooseManaCommand)) ? new ChooseManaCommand([])
            : Has(nameof(ChooseTargetsCommand)) ? Targets(prompt)
            // CR 107.3 — the engine's smallest legal X (0 when it sends none).
            : Has(nameof(ChooseXCommand)) ? new ChooseXCommand(prompt.MinX ?? 0)
            : Has(nameof(ChooseModeCommand)) ? Mode(prompt)
            : Has(nameof(OrderTriggersCommand)) ? OrderTriggers(prompt)
            // CR 508.1 / 509.1 — declaring no attackers / no blockers is always legal.
            : Has(nameof(DeclareAttackersCommand)) ? new DeclareAttackersCommand([])
            : Has(nameof(DeclareBlockersCommand)) ? new DeclareBlockersCommand([])
            : Has(nameof(ChooseScryCommand)) ? Scry(prompt)
            : Has(nameof(ChooseSurveilCommand)) ? Surveil(prompt)
            : Has(nameof(ChooseLibraryPickCommand)) ? new ChooseLibraryPickCommand(prompt.Candidates?.FirstOrDefault()?.InstanceId)
            : Has(nameof(ChooseFromRevealedCommand)) ? Revealed(prompt)
            : Has(nameof(ChooseYesNoCommand)) ? new ChooseYesNoCommand(false)
            : Has(nameof(ChoiceCommand)) ? Choice(prompt)
            : Has(nameof(ChooseDamageDivisionCommand)) ? DamageDivision(prompt)
            : throw new UnanswerablePromptException(prompt, "no answer for these command kinds");

        return command with { PlayerId = prompt.PlayerId };
    }

    // CR 103.4 — put exactly BottomCount cards from hand on the bottom.
    private static ChooseCardsToBottomCommand Bottom(PromptDto prompt, GameStateDto state)
    {
        if (prompt.BottomCount is not int count)
            throw new UnanswerablePromptException(prompt, "bottom prompt without BottomCount");
        var hand = state.Players.FirstOrDefault(p => p.Id == prompt.PlayerId)?.Hand.Cards
            ?? throw new UnanswerablePromptException(prompt, "the prompted player is not in the state");
        if (hand.Count < count)
            throw new UnanswerablePromptException(prompt, $"must bottom {count} cards but the hand has {hand.Count}");
        return new ChooseCardsToBottomCommand(hand.Take(count).Select(c => c.InstanceId).ToList());
    }

    // The prompt does not say how many targets are required; one target is the common minimum
    // for a targeted spell or ability. Cards first, then players, then stack objects.
    private static ChooseTargetsCommand Targets(PromptDto prompt)
    {
        Guid? first = prompt.Candidates?.FirstOrDefault()?.InstanceId
                      ?? prompt.PlayerCandidates?.FirstOrDefault()?.Id
                      ?? prompt.StackCandidates?.FirstOrDefault()?.Id;
        return new ChooseTargetsCommand(first is Guid id ? [id] : []);
    }

    // CR 700.2 — the first mode the engine offers.
    private static ChooseModeCommand Mode(PromptDto prompt) =>
        prompt.ModeOptions is { Count: > 0 } modes
            ? new ChooseModeCommand(modes[0].Index)
            : throw new UnanswerablePromptException(prompt, "choose-mode prompt without ModeOptions");

    // CR 603.3b — every trigger exactly once, in the order shown (the engine's default order).
    private static OrderTriggersCommand OrderTriggers(PromptDto prompt) =>
        prompt.TriggerOptions is { } triggers
            ? new OrderTriggersCommand(triggers.Select(t => t.TriggerId).ToList())
            : throw new UnanswerablePromptException(prompt,
                "order-triggers prompt without TriggerOptions, and OrderTriggersCommand must list every trigger");

    // CR 701.20 — keep every peeked card on top, in the order shown.
    private static ChooseScryCommand Scry(PromptDto prompt) =>
        prompt.ScryView is { } view
            ? new ChooseScryCommand([], view.Select(c => c.InstanceId).ToList())
            : throw new UnanswerablePromptException(prompt, "scry prompt without ScryView");

    // CR 701.42 — keep every peeked card on top, in the order shown.
    private static ChooseSurveilCommand Surveil(PromptDto prompt) =>
        prompt.SurveilView is { } view
            ? new ChooseSurveilCommand([], view.Select(c => c.InstanceId).ToList())
            : throw new UnanswerablePromptException(prompt, "surveil prompt without SurveilView");

    // CR 701.15 — decline when allowed ("you may", or nothing eligible); otherwise the first
    // eligible card in reveal order.
    private static ChooseFromRevealedCommand Revealed(PromptDto prompt)
    {
        if (prompt.RevealView is not { } view)
            throw new UnanswerablePromptException(prompt, "reveal prompt without RevealView");
        if (view.Optional || view.EligibleInstanceIds.Count == 0) return new ChooseFromRevealedCommand(null);
        var pick = view.Revealed.FirstOrDefault(c => view.EligibleInstanceIds.Contains(c.InstanceId))?.InstanceId
                   ?? view.EligibleInstanceIds.First();
        return new ChooseFromRevealedCommand(pick);
    }

    private static ChoiceCommand Choice(PromptDto prompt)
    {
        if (prompt.ChoiceView is not { } view)
            throw new UnanswerablePromptException(prompt, "choice prompt without ChoiceView");

        if (string.Equals(view.Kind, "YesNo", StringComparison.OrdinalIgnoreCase))
            return new ChoiceCommand(view.Kind, [], YesNo: false);

        // ChoiceOptions lists every option (cards, players, spells, values) with the id the
        // engine accepts back; Candidates only carries the card snapshots.
        if (prompt.ChoiceOptions is not { } options)
            throw new UnanswerablePromptException(prompt, "choice prompt without ChoiceOptions");
        // "Order" ranks every option; everything else picks the first Min of them.
        var needed = string.Equals(view.Kind, "Order", StringComparison.OrdinalIgnoreCase)
            ? options.Count
            : Math.Max(0, view.Min);
        if (needed > options.Count)
            throw new UnanswerablePromptException(prompt,
                $"{view.Kind} needs at least {view.Min} pick(s) but the prompt offers {options.Count} option(s)");
        return new ChoiceCommand(view.Kind, options.Take(needed).Select(o => o.Id).ToList());
    }

    // CR 601.2d — at least 1 to each target, the rest spread as evenly as possible, first targets first.
    private static ChooseDamageDivisionCommand DamageDivision(PromptDto prompt)
    {
        if (prompt.DamageDivisionView is not { Targets.Count: > 0 } view)
            throw new UnanswerablePromptException(prompt, "damage-division prompt without targets");
        var n = view.Targets.Count;
        var allocations = view.Targets
            .Select((t, i) => new DamageDivisionAllocationDto(t.TargetId, view.TotalDamage / n + (i < view.TotalDamage % n ? 1 : 0)))
            .ToList();
        return new ChooseDamageDivisionCommand(allocations);
    }
}

/// <summary>The prompt's shape is unknown, or it lacks what a legal answer needs.</summary>
public sealed class UnanswerablePromptException(PromptDto prompt, string reason)
    : Exception($"Cannot answer prompt [{string.Join("/", prompt.ExpectedKinds)}]: {reason}")
{
    public PromptDto Prompt { get; } = prompt;
    public string Reason { get; } = reason;
}
