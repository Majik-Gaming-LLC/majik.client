using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

public enum CardMotionKind { Attack, ToGraveyard, Exile, Shuffle }
public enum CardCueOnset { FirstStroke, FirstDrop, FirstFold, FirstEdgeSeparates, BoardUpdate }
public enum CueOrigin { Event, LocalTransition }

public readonly record struct CueIdentity(CueOrigin Origin, long Number);
public sealed record CardMotionMember(long Sequence, Guid? Card, Guid? Player, string From);
public sealed record CardMotionCue(CueIdentity Identity, CardMotionKind Kind, CardCueOnset Onset,
    IReadOnlyList<CardMotionMember> Members, CardCueSound? Sound = null);

/// <summary>One instance per match view. Consume projected events even when they have no cue.</summary>
public sealed class CardMotionCues
{
    private long _lastSequence;

    public void AdvanceTo(long sequence) => _lastSequence = Math.Max(_lastSequence, sequence);

    public IReadOnlyList<CardMotionCue> Consume(IReadOnlyList<EventDto> events) => Consume(events, out _);

    // Legacy feedback (damage numbers and trigger pulses) shares this live sequence boundary.
    public IReadOnlyList<CardMotionCue> Consume(IReadOnlyList<EventDto> events, out IReadOnlyList<EventDto> fresh)
    {
        var groups = new List<CardMotionCue>();
        var departures = new Dictionary<CardMotionKind, List<CardMotionMember>>();
        List<CardMotionMember>? shuffles = null;
        fresh = events.Where(e => e.Seq > _lastSequence).DistinctBy(e => e.Seq).OrderBy(e => e.Seq).ToArray();
        var lastMove = new Dictionary<Guid, long>();
        foreach (var e in fresh)
            if (e.Type == "CardMovedEvent" && !GameLog.Bool(e.Payload, "hidden")
                && GameLog.Id(e.Payload, "cardId") is Guid card)
                lastMove[card] = e.Seq;

        foreach (var e in fresh)
        {
            _lastSequence = e.Seq;
            var identity = new CueIdentity(CueOrigin.Event, e.Seq);
            var p = e.Payload;
            switch (e.Type)
            {
                case "AttackersDeclaredEvent":
                    var player = GameLog.Id(p, "attackingPlayerId");
                    var members = GameLog.Items(p, "attackers")
                        .Select(a => GameLog.Id(a, "attackerId"))
                        .OfType<Guid>()
                        .Distinct()
                        .Select(id => new CardMotionMember(e.Seq, id, player, "Battlefield"))
                        .ToArray();
                    if (members.Length > 0)
                        groups.Add(new(identity, CardMotionKind.Attack, CardCueOnset.FirstStroke, members));
                    break;
                case "CardMovedEvent" when GameLog.Str(p, "from") is { } from:
                    var to = GameLog.Str(p, "to");
                    if (from == to || !(to == "Exile" || (from == "Battlefield" && to == "Graveyard"))) break;
                    var card = GameLog.Bool(p, "hidden") ? null : GameLog.Id(p, "cardId");
                    if (card is Guid id && lastMove[id] != e.Seq) break;
                    var owner = GameLog.Id(p, "ownerId");
                    if (card == null && owner == null) break;
                    var exile = to == "Exile";
                    var kind = exile ? CardMotionKind.Exile : CardMotionKind.ToGraveyard;
                    if (!departures.TryGetValue(kind, out var leaving))
                    {
                        departures.Add(kind, leaving = []);
                        groups.Add(new(identity, kind, exile ? CardCueOnset.FirstFold : CardCueOnset.FirstDrop, leaving));
                    }
                    leaving.Add(new(e.Seq, card, owner, from));
                    break;
                case "LibraryShuffledEvent" when !GameLog.Bool(p, "hidden") && GameLog.Id(p, "playerId") is Guid shuffler:
                    if (shuffles == null)
                    {
                        shuffles = [];
                        groups.Add(new(identity, CardMotionKind.Shuffle, CardCueOnset.FirstEdgeSeparates,
                            shuffles, CardCueSound.Riffle));
                    }
                    shuffles.Add(new(e.Seq, null, shuffler, "Library"));
                    break;
            }
        }
        return groups;
    }
}
