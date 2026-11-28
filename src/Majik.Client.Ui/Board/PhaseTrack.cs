namespace Majik.Client.Ui.Board;

/// <summary>
/// The six segments of the phase track above the action button (Upkeep, Draw, Main, Combat,
/// Main 2, End) and which engine step labels each covers (CR 500.1: beginning, precombat main,
/// combat, postcombat main and ending phases).
/// </summary>
public static class PhaseTrack
{
    public static readonly IReadOnlyList<string> Segments = ["Upkeep", "Draw", "Main", "Combat", "Main 2", "End"];

    /// <summary>The segment index of an engine phase/step label, or -1 (untap, mulligan, unknown).</summary>
    public static int SegmentOf(string? phase) => phase switch
    {
        "Upkeep" => 0,
        "Draw" => 1,
        "PreCombatMain" or "Main" or "Main1" => 2,
        "BeginningOfCombat" or "DeclareAttackers" or "DeclareBlockers" or "FirstStrikeDamage"
            or "CombatDamage" or "EndOfCombat" or "Combat" => 3,
        "PostCombatMain" or "Main2" => 4,
        "End" or "EndStep" or "Cleanup" => 5,
        _ => -1,
    };

    /// <summary>A readable step name for the prompt heading ("Declare attackers").</summary>
    public static string StepName(string? phase) => phase switch
    {
        null or "" => "",
        "PreCombatMain" => "Main phase",
        "PostCombatMain" => "Second main phase",
        "BeginningOfCombat" => "Beginning of combat",
        "EndOfCombat" => "End of combat",
        "End" => "End step",
        _ => CardFace.Humanize(phase),
    };
}
