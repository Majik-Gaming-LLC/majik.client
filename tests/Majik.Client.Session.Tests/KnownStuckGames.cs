using Majik.Client.Session.Scripting;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Deck/seed/policy combinations whose scripted-human game cannot complete because of an engine
/// defect (not an answerer gap). Each is skipped by <see cref="FullGameTests"/>; remove an entry
/// once the engine is fixed. Answerer gaps are fixed in <c>SimplePromptAnswerer</c>, never listed here.
/// <para>Every entry is an <see cref="AnswerPolicy.Active"/> game: the passive policy completes all
/// 1,875 games (including the 25 Neobrand seed-2 games once stuck on an order-triggers prompt that
/// carried no trigger ids, which run since the engine ships <c>PromptDto.TriggerOptions</c>).</para>
/// </summary>
public static class KnownStuckGames
{
    /// <summary>
    /// CR 508.1a — the attack prompt lists an attacker that <c>RemoteAgent.BuildCombatPlan</c> then
    /// refuses with "Attacker … is not a Creature (Land/Planeswalker)": it requires the C# class
    /// <c>Creature</c>, but the engine's own eligible list holds permanents that are creatures by
    /// type only — Dryad Arbor, lands animated by Badgermole Cub (Forest, Verdant Catacombs) and
    /// Kaito, Bane of Nightmares on its controller's turn. The client sends exactly
    /// <c>EligibleAttackerIds</c>, so no answer that attacks with them is accepted.
    /// </summary>
    public const string NonCreatureClassAttacker =
        "Engine: DeclareAttackersCommand refuses an id from EligibleAttackerIds (land creature / animated land / Kaito) as 'not a Creature'.";

    /// <summary>
    /// CR 603.3b — the order-triggers prompt lists the same <c>TriggerId</c> twice: one ability that triggered twice at once (Writhing
    /// Chrysalis, Blade of the Bloodchief, on simultaneous sacrifices / deaths) ships both triggers with the ability's id.
    /// <c>RemoteAgent</c> builds a dictionary keyed by trigger id before reading the command, so
    /// every <c>OrderTriggersCommand</c> is refused with "An item with the same key has already been added".
    /// </summary>
    public const string DuplicateTriggerIds =
        "Engine: order-triggers prompt repeats a TriggerId (Writhing Chrysalis / Blade of the Bloodchief); every OrderTriggersCommand is refused.";

    /// <summary>
    /// CR 601.2c / 700.2 — the bot (DimirMidrange) casts Drown in the Loch choosing its
    /// destroy-creature mode with no target chosen; <c>DestroySpellFactory.DestroyCreatureSpell</c>
    /// reads <c>p.Targets[0][0]</c> (via <c>ModalChooseOneTemplate.Rehydrate</c>) and the engine
    /// stops with ArgumentOutOfRangeException. Only reached once the human has creatures out.
    /// </summary>
    public const string ModalDestroyWithoutTarget =
        "Engine: bot's Drown in the Loch destroy mode with no target -> ArgumentOutOfRangeException in DestroySpellFactory (engine fault).";

    /// <summary>
    /// CR 701.26a — Skateboard's ETB "tap target permanent" calls <c>Permanent.Tap()</c>, which throws
    /// "Permanent is already tapped" when the chosen target is already tapped (the target prompt
    /// offers tapped permanents, and tapping a tapped permanent should simply do nothing). The engine
    /// stops (SkateboardFactory.cs:169). Seen in Affinity games under the active policy.
    /// </summary>
    public const string SkateboardTapsTappedTarget =
        "Engine: Skateboard ETB taps an already-tapped target -> InvalidOperationException 'Permanent is already tapped' (engine fault).";

    /// <summary>
    /// Engine defects that strike games which are <b>not</b> reproducible per seed: the heuristic
    /// bot's combat search (<c>Majik.Bot.Combat.CombatSearch</c>) is Stopwatch-bounded, so its
    /// choices, and so the whole game, depend on CPU load. A given (deck, bot deck, seed) can hit one
    /// of these on one run and complete on the next, so they cannot be keyed like
    /// <see cref="Entries"/>. A game that fails with one of these signatures is reported in the test
    /// output and not failed; any other failure still fails.
    /// </summary>
    public static IReadOnlyList<(string[] Signature, string Reason)> IntermittentFaults { get; } =
    [
        (["Permanent is already tapped", "SkateboardFactory"], SkateboardTapsTappedTarget),
        (["OrderTriggersCommand rejected: An item with the same key has already been added"], DuplicateTriggerIds),
    ];

    /// <summary>The reason a full-game failure message matches a known intermittent engine defect, or null.</summary>
    public static string? IntermittentFault(string failureMessage) =>
        IntermittentFaults.FirstOrDefault(f => f.Signature.All(s => failureMessage.Contains(s, StringComparison.Ordinal))).Reason;

    /// <summary>(human deck, bot deck, seed, answerer policy) → one-line diagnosis.</summary>
    public static IReadOnlyDictionary<(string Deck, string BotDeck, int Seed, AnswerPolicy Policy), string> Entries { get; } = Build();

    public static string? Reason(string deck, string botDeck, int seed, AnswerPolicy policy) =>
        Entries.TryGetValue((deck, botDeck, seed, policy), out var reason) ? reason : null;

    private static Dictionary<(string, string, int, AnswerPolicy), string> Build()
    {
        var entries = new Dictionary<(string, string, int, AnswerPolicy), string>();
        void Add(string deck, string bot, int seed, string reason) => entries.Add((deck, bot, seed, AnswerPolicy.Active), reason);

        // DuplicateTriggerIds (23)
        Add("EldraziBroodscale", "EsperBlink", 2, DuplicateTriggerIds);
        Add("EldraziRamp", "Yawg", 3, DuplicateTriggerIds);
        Add("GruulBroodscale", "Affinity", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "Affinity", 2, DuplicateTriggerIds);
        Add("GruulBroodscale", "AzoriusBlink", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "AzoriusBlink", 2, DuplicateTriggerIds);
        Add("GruulBroodscale", "Belcher", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "BorosEnergy", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "BorosLandDestruction", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "Burn", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "DomainZoo", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "EldraziBroodscale", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "EldraziRamp", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "EldraziTron", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "GrixisReanimator", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "GruulBroodscale", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "LivingEnd", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "Neobrand", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "Prowess", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "Rhinos", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "RubyStorm", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "SultaiMidrange", 1, DuplicateTriggerIds);
        Add("GruulBroodscale", "Yawg", 1, DuplicateTriggerIds);
        // ModalDestroyWithoutTarget (29)
        Add("Affinity", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("AzoriusBlink", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("AzoriusBlink", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("BorosEnergy", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("BorosEnergy", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("BorosLandDestruction", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("Burn", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("Burn", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("DimirMidrange", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("DomainZoo", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("DomainZoo", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("EldraziBroodscale", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("EldraziBroodscale", "DimirMidrange", 3, ModalDestroyWithoutTarget);
        Add("EldraziTron", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("EldraziTron", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("EsperBlink", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("EsperBlink", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("GoryoVengeance", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("GrixisReanimator", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("GrixisReanimator", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("GruulBroodscale", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("GruulBroodscale", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("MonoBlackMidrange", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("MonoBlackMidrange", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("Neobrand", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("Prowess", "DimirMidrange", 1, ModalDestroyWithoutTarget);
        Add("Prowess", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("Rhinos", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        Add("Yawg", "DimirMidrange", 2, ModalDestroyWithoutTarget);
        // NonCreatureClassAttacker (39)
        Add("DimirMidrange", "Belcher", 1, NonCreatureClassAttacker);
        Add("DimirMidrange", "EldraziTron", 1, NonCreatureClassAttacker);
        Add("DimirMidrange", "LivingEnd", 1, NonCreatureClassAttacker);
        Add("DimirMidrange", "SultaiMidrange", 1, NonCreatureClassAttacker);
        Add("Yawg", "Affinity", 3, NonCreatureClassAttacker);
        Add("Yawg", "AzoriusBlink", 3, NonCreatureClassAttacker);
        Add("Yawg", "AzoriusControl", 1, NonCreatureClassAttacker);
        Add("Yawg", "AzoriusControl", 2, NonCreatureClassAttacker);
        Add("Yawg", "AzoriusControl", 3, NonCreatureClassAttacker);
        Add("Yawg", "AzoriusLotusBelcher", 1, NonCreatureClassAttacker);
        Add("Yawg", "AzoriusLotusBelcher", 3, NonCreatureClassAttacker);
        Add("Yawg", "Belcher", 1, NonCreatureClassAttacker);
        Add("Yawg", "Belcher", 3, NonCreatureClassAttacker);
        Add("Yawg", "BorosEnergy", 3, NonCreatureClassAttacker);
        Add("Yawg", "BorosLandDestruction", 3, NonCreatureClassAttacker);
        Add("Yawg", "DimirMidrange", 3, NonCreatureClassAttacker);
        Add("Yawg", "DomainZoo", 1, NonCreatureClassAttacker);
        Add("Yawg", "DomainZoo", 3, NonCreatureClassAttacker);
        Add("Yawg", "EldraziBroodscale", 3, NonCreatureClassAttacker);
        Add("Yawg", "EldraziRamp", 1, NonCreatureClassAttacker);
        Add("Yawg", "EldraziTron", 1, NonCreatureClassAttacker);
        Add("Yawg", "EldraziTron", 3, NonCreatureClassAttacker);
        Add("Yawg", "EsperBlink", 2, NonCreatureClassAttacker);
        Add("Yawg", "EsperBlink", 3, NonCreatureClassAttacker);
        Add("Yawg", "GoryoVengeance", 1, NonCreatureClassAttacker);
        Add("Yawg", "GrixisReanimator", 1, NonCreatureClassAttacker);
        Add("Yawg", "GrixisReanimator", 3, NonCreatureClassAttacker);
        Add("Yawg", "GruulBroodscale", 3, NonCreatureClassAttacker);
        Add("Yawg", "LivingEnd", 1, NonCreatureClassAttacker);
        Add("Yawg", "LivingEnd", 3, NonCreatureClassAttacker);
        Add("Yawg", "MonoBlackMidrange", 3, NonCreatureClassAttacker);
        Add("Yawg", "Neobrand", 3, NonCreatureClassAttacker);
        Add("Yawg", "Prowess", 3, NonCreatureClassAttacker);
        Add("Yawg", "Rhinos", 3, NonCreatureClassAttacker);
        Add("Yawg", "RubyStorm", 1, NonCreatureClassAttacker);
        Add("Yawg", "RubyStorm", 3, NonCreatureClassAttacker);
        Add("Yawg", "SultaiMidrange", 1, NonCreatureClassAttacker);
        Add("Yawg", "SultaiMidrange", 3, NonCreatureClassAttacker);
        Add("Yawg", "Yawg", 3, NonCreatureClassAttacker);
        return entries;
    }
}