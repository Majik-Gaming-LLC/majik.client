namespace Majik.Client.Ui.Board;

/// <summary>
/// Stack entries looked up by the card they come from. One source can have several entries at
/// once (CR 113.2c, 405: a permanent's ability can be activated again, a trigger can fire twice),
/// so a source id is never a unique key over the stack.
/// </summary>
public static class StackSources
{
    /// <summary>One entry per source card: the first of each source, in the order given. Entries
    /// without a source are left out. Never throws on two entries from one source.</summary>
    public static IReadOnlyDictionary<Guid, T> FirstBySource<T>(IEnumerable<T> entries, Func<T, Guid?> sourceOf)
    {
        var result = new Dictionary<Guid, T>();
        foreach (var entry in entries)
            if (sourceOf(entry) is Guid source)
                result.TryAdd(source, entry);
        return result;
    }
}
