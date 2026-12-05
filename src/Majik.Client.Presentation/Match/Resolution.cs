using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Match;

/// <summary>A spell or ability that is resolving (CR 608.2), as the stack showed it.</summary>
/// <param name="Kind">The stack's kind: "Spell", "ActivatedAbility", "TriggeredAbility", ...</param>
/// <param name="Description">The stack entry's words: a spell's name, "Grist, the Hunger Tide: You may
/// sacrifice a creature. ...", "Young Wolf trigger".</param>
public sealed record ResolvingObject(Guid StackId, Guid? ControllerId, string Kind, string Description)
{
    public bool IsSpell => Kind == "Spell";
}

/// <summary>
/// #115: what is resolving while the viewer answers a choice. The engine takes an object off the
/// stack before it resolves (the snapshot's stack no longer has it), and with the engine's auto-pass
/// an ability can be activated and start resolving with no priority prompt for the viewer in between,
/// so this follows the stack through its events: an object is added on top
/// (<c>StackObjectAddedEvent</c>, the engine's "append this stack item"), and when all players pass in
/// succession with objects on the stack the top one resolves (CR 117.4, 608.1). Resolution is over when
/// the engine says it resolved, the object left the stack (countered), a player receives priority
/// (CR 117.3b) or a step starts. Between pumps the stack is re-read from the snapshot. Not a rule
/// the client applies: it only names what the engine is doing.
/// </summary>
public sealed class Resolution
{
    // Top first, as the snapshot lists it.
    private readonly List<ResolvingObject> _stack = new();

    /// <summary>The object resolving now, or null.</summary>
    public ResolvingObject? Current { get; private set; }

    /// <summary>Follow one event, in order.</summary>
    public void See(EventDto e)
    {
        ArgumentNullException.ThrowIfNull(e);
        var p = e.Payload;
        switch (e.Type)
        {
            case "StackObjectAddedEvent" when GameLog.Id(p, "stackId") is Guid id:
                _stack.RemoveAll(o => o.StackId == id);
                _stack.Insert(0, new ResolvingObject(id, GameLog.Id(p, "controllerId"), GameLog.Str(p, "kind") ?? "",
                    GameLog.Str(p, "description") ?? GameLog.Str(p, "cardName") ?? ""));
                break;
            case "AllPlayersPassedEvent":
                // With an empty stack the step ends instead (CR 500.2).
                Current = _stack.Count > 0 ? _stack[0] : null;
                if (_stack.Count > 0) _stack.RemoveAt(0);
                break;
            case "StackObjectResolvedEvent" or "SpellCounteredEvent" or "TriggeredAbilityCounteredEvent" or "AbilityCounteredEvent":
                if (GameLog.Id(p, "stackId") is Guid gone)
                {
                    _stack.RemoveAll(o => o.StackId == gone);
                    if (Current?.StackId == gone || e.Type == "StackObjectResolvedEvent") Current = null;
                }
                else if (e.Type == "StackObjectResolvedEvent") Current = null;
                break;
            case "PriorityReceivedEvent" or "StepStartedEvent" or "TurnStartedEvent":
                Current = null;
                break;
        }
    }

    /// <summary>Re-read the stack from a snapshot (top first) once the events up to it are seen.</summary>
    public void Sync(IReadOnlyList<StackItemView> stack)
    {
        ArgumentNullException.ThrowIfNull(stack);
        _stack.Clear();
        // A spell still being cast is not on the stack yet as far as passing goes (CR 601.2a-i).
        foreach (var s in stack.Where(s => !s.IsBeingCast))
            _stack.Add(new ResolvingObject(s.Id, s.ControllerId, s.Kind, s.Description));
    }
}
