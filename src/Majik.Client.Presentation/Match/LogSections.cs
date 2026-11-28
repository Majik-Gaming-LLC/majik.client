namespace Majik.Client.Presentation.Match;

/// <summary>One turn of the log: its header ("Turn 3 · Your turn"; null before the first turn)
/// and its lines, oldest first.</summary>
public sealed record LogSection(string? Header, IReadOnlyList<LogEntry> Lines);

/// <summary>The log as a reader sees it: chronological (oldest at the top), minor lines left out,
/// each turn's header above its lines.</summary>
public static class LogSections
{
    public static IReadOnlyList<LogSection> Of(IReadOnlyList<LogEntry> log, int lastSections = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(log);
        var sections = new List<LogSection>();
        string? header = null;
        var lines = new List<LogEntry>();
        foreach (var e in log)
        {
            if (e.IsMinor) continue;
            if (e.EventType == "TurnStartedEvent")
            {
                if (header != null || lines.Count > 0) sections.Add(new LogSection(header, lines));
                header = e.Text;
                lines = new List<LogEntry>();
                continue;
            }
            lines.Add(e);
        }
        if (header != null || lines.Count > 0) sections.Add(new LogSection(header, lines));
        return sections.Count > lastSections ? sections.Skip(sections.Count - lastSections).ToList() : sections;
    }
}
