namespace Majik.Client.Ui.Interaction;

/// <summary>
/// Words for the X chooser (CR 107.3). X is usually mana, but some spells take X as another
/// cost: "As an additional cost to cast this spell, pay X life" (Toxic Deluge, CR 119.4, 601.2b).
/// The prompt does not say which, so the printed text of the spell being cast decides the words;
/// the client limits nothing (the engine refuses an X you cannot pay).
/// </summary>
public static class XCopy
{
    /// <summary>The modal's text and info line: for a pay-X-life spell, "X is the life you pay
    /// for Toxic Deluge" and "You have 17 life."; else the prompt's own text and the engine's
    /// mana bound, if any.</summary>
    public static (string Text, string Info) For(string promptText, int? max, string? spellName, string? spellRules, int life)
    {
        if (spellRules?.Contains("pay X life", StringComparison.OrdinalIgnoreCase) == true)
            return ($"X is the life you pay{(string.IsNullOrEmpty(spellName) ? "" : $" for {spellName}")}.", $"You have {life} life.");
        return (promptText, max is int m ? $"You can afford up to {m}." : "");
    }
}
