using System.Text.Json;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

/// <summary>One line of the game log.</summary>
/// <param name="Seq">The event's <see cref="EventDto.Seq"/> (for a prompt defect: the seq of the last event seen).</param>
/// <param name="EventType">Engine event type name (e.g. <c>SpellCastEvent</c>), or <see cref="GameLog.PromptDefect"/>.</param>
/// <param name="Text">Human-readable line.</param>
/// <param name="IsMinor">A line a UI may hide by default: bookkeeping (steps, phases, priority passes,
/// layer effects, shuffles), events whose payload carries nothing to say, and lines with a name we
/// cannot resolve.</param>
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
        var unknownName = false;
        string Name(string idProp, string? nameProp = null)
        {
            var n = (nameProp != null ? Str(p, nameProp) : null) ?? (Id(p, idProp) is Guid id ? nameOf(id) : null);
            if (n is { Length: > 0 }) return n;
            unknownName = true;
            return "?";
        }
        // Damage of every kind (combat, spell, ability) shares one payload shape (CR 120).
        var type = e.Type.EndsWith("DamageDealtEvent", StringComparison.Ordinal) ? "DamageDealtEvent" : e.Type;
        var known = true;

        var text = type switch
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
            "StackObjectResolvedEvent" => Resolved(p),
            "AbilityActivatedEvent" => $"{Name("controllerId")} activates {(Str(p, "sourceName") is { Length: > 0 } s ? s : "an ability")}",
            "DamageDealtEvent" => $"{Name("sourceInstanceId")} deals {Int(p, "amount")} damage to {Name("targetInstanceId")}",
            "CounterAddedEvent" => $"{Name("targetInstanceId")} gets {Int(p, "amount")} {Str(p, "counterType")} counter{(Int(p, "amount") == 1 ? "" : "s")}",
            "ContinuousEffectAddedEvent" => $"{Str(p, "sourceName")}: {Str(p, "description")}",
            "ContinuousEffectRemovedEvent" => $"{Str(p, "sourceName")}: {Str(p, "description")} ends",
            _ => Unformatted(e.Type, out known),
        };
        // Hidden by default: bookkeeping; an event whose payload is empty (it would say nothing
        // useful, e.g. "Permanent tapped"); a line naming something we cannot name; and a spell
        // moving from hand to the stack (the cast line says it).
        var minor = Minor.Contains(type)
            || (!known && IsEmpty(p))
            || unknownName
            || (type == "CardMovedEvent" && Str(p, "from") == "Hand" && Str(p, "to") == "Stack");
        return new LogEntry(e.Seq, e.Type, text, minor);
    }

    private static string Unformatted(string type, out bool known)
    {
        known = false;
        return Humanize(type.EndsWith("Event", StringComparison.Ordinal) ? type[..^"Event".Length] : type);
    }

    private static bool IsEmpty(JsonElement p) =>
        p.ValueKind != JsonValueKind.Object || !p.EnumerateObject().Any(x => x.Value.ValueKind != JsonValueKind.Null);

    /// <summary>"Goblin Guide trigger" becomes "Goblin Guide's triggered ability resolves".</summary>
    private static string Resolved(JsonElement p)
    {
        var description = Str(p, "description") ?? "?";
        const string trigger = " trigger";
        if (Str(p, "kind") == "TriggeredAbility" && description.EndsWith(trigger, StringComparison.Ordinal))
            return $"{description[..^trigger.Length]}'s triggered ability resolves";
        return $"{description} resolves";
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
