using System.Text.Json;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

/// <summary>One line of the game log.</summary>
/// <param name="Seq">The event's <see cref="EventDto.Seq"/> (for a prompt defect: the seq of the last event seen).</param>
/// <param name="EventType">Engine event type name (e.g. <c>SpellCastEvent</c>), or <see cref="GameLog.PromptDefect"/>.</param>
/// <param name="Text">Human-readable line.</param>
/// <param name="IsMinor">Bookkeeping a UI may hide by default (steps, phases, priority passes, layer effects, shuffles).</param>
public sealed record LogEntry(long Seq, string EventType, string Text, bool IsMinor);

/// <summary>Event → log line. Names come from the payload, else from the snapshots seen so far.</summary>
internal static class GameLog
{
    /// <summary><see cref="LogEntry.EventType"/> of a line reporting an unknown or empty-required prompt.</summary>
    public const string PromptDefect = "PromptDefect";

    private static readonly HashSet<string> Minor = new(StringComparer.Ordinal)
    {
        "StepStartedEvent", "PhaseStateChangedEvent", "GameStateChangedEvent", "TurnEndedEvent",
        "ContinuousEffectAddedEvent", "ContinuousEffectRemovedEvent", "LibraryShuffledEvent",
        "StackObjectAddedEvent", "GameStartedEvent", "ExtraPhaseAddedEvent",
        // Priority bookkeeping (CR 117): every step produces several of these.
        "PriorityReceivedEvent", "PriorityPassedEvent", "AllPlayersPassedEvent", "OpeningHandCheckEvent",
    };

    /// <summary>Remember the card name an event reveals (a spell on the stack is in no zone of the snapshot).</summary>
    public static void Learn(EventDto e, IDictionary<Guid, string> names)
    {
        if (Id(e.Payload, "cardId") is Guid id && Str(e.Payload, "cardName") is { Length: > 0 } name) names[id] = name;
    }

    public static LogEntry Format(EventDto e, Func<Guid, string?> nameOf)
    {
        var p = e.Payload;
        string Name(string idProp, string? nameProp = null) =>
            (nameProp != null ? Str(p, nameProp) : null)
            ?? (Id(p, idProp) is Guid id ? nameOf(id) : null)
            ?? "?";

        var text = e.Type switch
        {
            "TurnStartedEvent" => $"Turn {Int(p, "turn")}: {Name("playerId")}'s turn",
            "TurnEndedEvent" => $"{Name("playerId")}'s turn ends",
            "StepStartedEvent" => Humanize(Str(p, "step") ?? "step"),
            "PhaseStateChangedEvent" => Humanize(Str(p, "to") ?? "phase"),
            "GameStateChangedEvent" => $"Game: {Str(p, "to")}",
            "CardDrawnEvent" => Bool(p, "hidden")
                ? $"{Name("playerId")} draws a card"
                : $"{Name("playerId")} draws {Str(p, "cardName") ?? "a card"}",
            "CardMovedEvent" => Moved(p, Name),
            "CardRevealedEvent" => $"{Name("playerId")} reveals {Str(p, "cardName")}",
            "LifeChangedEvent" => $"{Name("playerId")}: life {Int(p, "previous")} → {Int(p, "current")}",
            "PlayerLostEvent" => $"{Name("playerId")} loses the game",
            "SpellCastEvent" => $"{Name("controllerId")} casts {Str(p, "cardName") ?? Str(p, "description")}",
            "StackObjectAddedEvent" => $"{Str(p, "description")} goes on the stack",
            "StackObjectResolvedEvent" => $"{Str(p, "description")} resolves",
            "AbilityActivatedEvent" => $"{Name("controllerId")} activates {(Str(p, "sourceName") is { Length: > 0 } s ? s : "an ability")}",
            "DamageDealtEvent" => $"{Name("sourceInstanceId")} deals {Int(p, "amount")} damage to {Name("targetInstanceId")}",
            "CounterAddedEvent" => $"{Name("targetInstanceId")} gets {Int(p, "amount")} {Str(p, "counterType")} counter{(Int(p, "amount") == 1 ? "" : "s")}",
            "ContinuousEffectAddedEvent" => $"{Str(p, "sourceName")}: {Str(p, "description")}",
            "ContinuousEffectRemovedEvent" => $"{Str(p, "sourceName")}: {Str(p, "description")} ends",
            _ => Humanize(e.Type.EndsWith("Event", StringComparison.Ordinal) ? e.Type[..^"Event".Length] : e.Type),
        };
        return new LogEntry(e.Seq, e.Type, text, Minor.Contains(e.Type));
    }

    private static string Moved(JsonElement p, Func<string, string?, string> name)
    {
        var from = Str(p, "from") ?? "?";
        var to = Str(p, "to") ?? "?";
        if (Bool(p, "hidden")) return $"{name("ownerId", null)} moves a card from {Zone(from)} to {Zone(to)}";
        var card = name("cardId", "cardName");
        return to switch
        {
            "Battlefield" => $"{card} enters the battlefield",
            "Graveyard" => $"{card} is put into a graveyard from {Zone(from)}",
            "Exile" => $"{card} is exiled from {Zone(from)}",
            "Hand" => $"{card} is put into a hand from {Zone(from)}",
            _ => $"{card} moves from {Zone(from)} to {Zone(to)}",
        };
    }

    private static string Zone(string zone) => zone.ToLowerInvariant() switch
    {
        "battlefield" => "the battlefield",
        "stack" => "the stack",
        "exile" => "exile",
        var z => z,
    };

    /// <summary>"PreCombatMain" → "Pre combat main".</summary>
    internal static string Humanize(string pascal)
    {
        if (string.IsNullOrEmpty(pascal)) return pascal;
        var sb = new System.Text.StringBuilder(pascal.Length + 8);
        for (var i = 0; i < pascal.Length; i++)
        {
            var c = pascal[i];
            if (i > 0 && char.IsUpper(c) && !char.IsUpper(pascal[i - 1])) sb.Append(' ').Append(char.ToLowerInvariant(c));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static JsonElement? Prop(JsonElement payload, string name)
    {
        if (payload.ValueKind != JsonValueKind.Object) return null;
        foreach (var p in payload.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind != JsonValueKind.Null)
                return p.Value;
        return null;
    }

    private static string? Str(JsonElement p, string name) =>
        Prop(p, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : Prop(p, name)?.ToString();

    private static int? Int(JsonElement p, string name) =>
        Prop(p, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out var n) ? n : null;

    private static Guid? Id(JsonElement p, string name) =>
        Prop(p, name) is { ValueKind: JsonValueKind.String } v && v.TryGetGuid(out var g) && g != Guid.Empty ? g : null;

    private static bool Bool(JsonElement p, string name) =>
        Prop(p, name) is { ValueKind: JsonValueKind.True };
}
