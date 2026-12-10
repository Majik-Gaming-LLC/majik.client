using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

public enum CardMotionKind { Attack, ToGraveyard, Exile }

public sealed record CardMotionCue(CardMotionKind Kind, Guid? Card, Guid? Player, string From);

/// <summary>One batch per pump. CR 508.1 declares the attackers together. A move reports its
/// zones and may omit the card's identity. Its cause is not part of the payload.</summary>
public static class CardMotionCues
{
    public static IReadOnlyList<CardMotionCue> From(IReadOnlyList<EventDto> events, bool reduceMotion)
    {
        if (reduceMotion || events.Count == 0) return [];
        var cues = new List<CardMotionCue>();
        foreach (var e in events)
        {
            var p = e.Payload;
            if (e.Type == "AttackersDeclaredEvent")
            {
                var player = GameLog.Id(p, "attackingPlayerId");
                foreach (var attacker in GameLog.Items(p, "attackers"))
                    if (GameLog.Id(attacker, "attackerId") is Guid id)
                        cues.Add(new(CardMotionKind.Attack, id, player, "Battlefield"));
            }
            else if (e.Type == "CardMovedEvent" && GameLog.Str(p, "from") is { } from)
            {
                var to = GameLog.Str(p, "to");
                if (from == to || !(to == "Exile" || (from == "Battlefield" && to == "Graveyard"))) continue;
                var card = GameLog.Id(p, "cardId");
                var owner = GameLog.Id(p, "ownerId");
                if (card != null || owner != null)
                    cues.Add(new(to == "Exile" ? CardMotionKind.Exile : CardMotionKind.ToGraveyard, card, owner, from));
            }
        }
        return cues;
    }
}
