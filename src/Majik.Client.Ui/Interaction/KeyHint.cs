namespace Majik.Client.Ui.Interaction;

/// <summary>Button words name the action ("Pass", "Attack with 1"); the key that does it is a
/// small keycap beside them, never part of the label. Controllers write "Action  ·  Key".</summary>
public static class KeyHint
{
    private static readonly string[] Keys = ["Space", "Esc", "Enter"];

    public static (string Label, string? Key) Split(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var at = text.LastIndexOf('·');
        if (at < 0) return (text, null);
        var key = text[(at + 1)..].Trim();
        return Keys.Contains(key) ? (text[..at].TrimEnd(), key) : (text, null);
    }
}
