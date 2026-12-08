using Majik.Core.Rules;

namespace Majik.Client.Session;

/// <summary>
/// The format a game is played in (#183), as the rest of the client knows it: the engine's
/// <see cref="GameFormat"/> behind a name and an id (screens use no engine type). The list is the
/// engine's own, so a new engine format is offered without a client change.
/// </summary>
public sealed class MatchFormat
{
    private MatchFormat(GameFormat engine) => Engine = engine;

    /// <summary>Every format a deck can be built in, Modern first (the engine's order).</summary>
    public static IReadOnlyList<MatchFormat> All { get; } =
        Enum.GetValues<GameFormat>().Select(f => new MatchFormat(f)).ToList();

    /// <summary>What a game is in unless said otherwise (the engine's default).</summary>
    public static MatchFormat Modern { get; } = All.Single(f => f.Engine == GameFormat.Modern);

    /// <summary>CR 903 (#186): what a list that names a commander is checked in.</summary>
    public static MatchFormat Commander { get; } = All.Single(f => f.Engine == GameFormat.Commander);

    /// <summary>A deck of this format marks its commander (CR 903.3): the engine's
    /// <c>DeckRules.HasCommander</c>.</summary>
    public bool HasCommander => Engine.DeckRules().HasCommander;

    /// <summary>Why no game can be started in this format, or null when one can. The client does
    /// not seat commanders yet (#188).</summary>
    public string? WhyNoGame => HasCommander ? $"{Name} games can't be started yet." : null;

    /// <summary>The offered format with this <see cref="Id"/>, or null.</summary>
    public static MatchFormat? Find(string? id) => All.FirstOrDefault(f => string.Equals(f.Id, id, StringComparison.Ordinal));

    internal GameFormat Engine { get; }

    /// <summary>The engine's key ("modern"): what the wire and a command line carry.</summary>
    public string Id => Engine.Key();

    /// <summary>"Modern", as the engine's own messages name it.</summary>
    public string Name => Engine.ToString();

    public override string ToString() => Name;
}
