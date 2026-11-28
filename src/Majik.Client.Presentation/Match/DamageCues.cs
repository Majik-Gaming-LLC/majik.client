using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

/// <summary>One damage cue (#22): a hit flash on <paramref name="Target"/> (a card, or a player's
/// life sphere) and the amount floating up from it.</summary>
public sealed record DamageCue(Guid Target, bool IsPlayer, int Amount)
{
    /// <summary>The floating number: a true minus sign and the amount.</summary>
    public string Text => "−" + Amount;
}

/// <summary>The damage cues for one batch of events, from the damage payloads only.</summary>
public static class DamageCues
{
    /// <summary>One cue per damaged target in <paramref name="events"/>, in first-hit order,
    /// summing simultaneous hits (combat damage is dealt at once, CR 510.2).</summary>
    public static IReadOnlyList<DamageCue> From(IEnumerable<EventDto> events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var cues = new List<DamageCue>();
        foreach (var e in events)
        {
            if (!e.Type.EndsWith("DamageDealtEvent", StringComparison.Ordinal)
                || e.Payload.ValueKind != System.Text.Json.JsonValueKind.Object) continue;
            if (GameLog.Id(e.Payload, "targetInstanceId") is not Guid target || target == Guid.Empty) continue;
            if (GameLog.Int(e.Payload, "amount") is not int amount || amount <= 0) continue;
            var at = cues.FindIndex(c => c.Target == target);
            if (at >= 0) cues[at] = cues[at] with { Amount = cues[at].Amount + amount };
            else cues.Add(new DamageCue(target, GameLog.Bool(e.Payload, "targetIsPlayer"), amount));
        }
        return cues;
    }
}
