using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Core.Api.Dtos;
using static Majik.Client.Presentation.Tests.Fixtures;

namespace Majik.Client.Presentation.Tests;

/// <summary>
/// #115: what is resolving while the viewer answers a choice (CR 608.2). The engine takes the object
/// off the stack before it resolves, and with the engine's auto-pass an ability can be activated and
/// start resolving with no priority prompt in between (the owner's Grist −2), so the view model
/// follows the stack through its events (StackObjectAddedEvent, AllPlayersPassedEvent, ...).
/// </summary>
public class ResolvingTests
{
    private static readonly Guid Me = Guid.NewGuid();
    private static readonly Guid Bot = Guid.NewGuid();
    private const string GristMinusTwo = "Grist, the Hunger Tide: You may sacrifice a creature. When you do, destroy target creature or planeswalker.";

    private readonly FakeSession _session = new(Me);
    private readonly MatchViewModel _vm;

    public ResolvingTests()
    {
        _session.State = State(Me, Player(Me, "Me"), Player(Bot, "Bot"));
        _vm = new MatchViewModel(_session, CardInfoService.Shared);
        _vm.Pump();
    }

    private static PromptDto YesNo(string question) =>
        new(Guid.NewGuid(), Me, ["ChooseYesNoCommand"]) { YesNoView = new YesNoViewDto(question) };

    private void Added(Guid stackId, Guid controller, string kind, string description) =>
        _session.Event("StackObjectAddedEvent", new { stackId, controllerId = controller, kind, description });

    [Fact]
    public void AnAbilityActivatedAndResolvingWithNoPromptBetween_IsWhatIsResolving()
    {
        // The owner's game: Grist's −2 activated, both players pass (the engine auto-passes for the
        // person), and its "you may" is asked while it resolves; the snapshot's stack is empty.
        var id = Guid.NewGuid();
        _session.Event("AbilityActivatedEvent", new { });
        Added(id, Me, "ActivatedAbility", GristMinusTwo);
        _session.Event("PriorityPassedEvent", new { });
        _session.Event("PriorityPassedEvent", new { });
        _session.Event("AllPlayersPassedEvent", new { });
        _session.Prompt(YesNo("Sacrifice a creature? When you do, destroy target creature or planeswalker (Grist, the Hunger Tide)"));
        _vm.Pump();

        _vm.Resolving.Should().NotBeNull();
        _vm.Resolving!.StackId.Should().Be(id);
        _vm.Resolving.ControllerId.Should().Be(Me);
        _vm.Resolving.Kind.Should().Be("ActivatedAbility");
        _vm.Resolving.Description.Should().Be(GristMinusTwo);
    }

    [Fact]
    public void AnObjectSeenOnlyInTheSnapshot_IsWhatResolves()
    {
        // The bot's spell was on the stack when the viewer last had priority.
        var bolt = new StackObjectDto(Guid.NewGuid(), "Spell", Bot, "Browbeat") { Targets = [] };
        _session.State = State(Me, Player(Me, "Me"), Player(Bot, "Bot"), stack: [bolt]);
        _session.Event("PriorityReceivedEvent", new { });
        _session.Prompt(new PromptDto(Guid.NewGuid(), Me, ["PassPriorityCommand"]));
        _vm.Pump();
        _vm.Resolving.Should().BeNull();

        _session.State = State(Me, Player(Me, "Me"), Player(Bot, "Bot"));
        _session.Event("PriorityPassedEvent", new { });
        _session.Event("AllPlayersPassedEvent", new { });
        _session.Prompt(YesNo("Take 5 damage?"));
        _vm.Pump();

        _vm.Resolving!.StackId.Should().Be(bolt.Id);
        _vm.Resolving.ControllerId.Should().Be(Bot);
        _vm.Resolving.Description.Should().Be("Browbeat");
    }

    [Fact]
    public void TheTopObjectResolvesFirst()
    {
        var (lower, top) = (Guid.NewGuid(), Guid.NewGuid());
        Added(lower, Bot, "Spell", "Lightning Bolt");
        Added(top, Me, "TriggeredAbility", "Young Wolf trigger");
        _session.Event("AllPlayersPassedEvent", new { });
        _vm.Pump();
        _vm.Resolving!.StackId.Should().Be(top);

        _session.Event("StackObjectResolvedEvent", new { stackId = top, controllerId = Me, kind = "TriggeredAbility", description = "Young Wolf trigger" });
        _session.Event("PriorityReceivedEvent", new { });
        _session.Event("AllPlayersPassedEvent", new { });
        _vm.Pump();
        _vm.Resolving!.StackId.Should().Be(lower);
    }

    [Fact]
    public void ResolutionEnds_WhenTheObjectHasResolved_OrAPlayerGetsPriority()
    {
        var id = Guid.NewGuid();
        Added(id, Me, "ActivatedAbility", GristMinusTwo);
        _session.Event("AllPlayersPassedEvent", new { });
        _vm.Pump();
        _vm.Resolving.Should().NotBeNull();

        _session.Event("StackObjectResolvedEvent", new { stackId = id, controllerId = Me, kind = "ActivatedAbility", description = GristMinusTwo });
        _vm.Pump();
        _vm.Resolving.Should().BeNull();

        Added(id, Me, "ActivatedAbility", GristMinusTwo);
        _session.Event("AllPlayersPassedEvent", new { });
        _session.Event("PriorityReceivedEvent", new { });
        _vm.Pump();
        _vm.Resolving.Should().BeNull("after resolution a player receives priority (CR 117.3b)");
    }

    [Fact]
    public void ASnapshotBetweenPrompts_DoesNotBringBackAResolvedObject()
    {
        // While the bot acts, the published snapshot may still show a stack the events have moved past.
        var id = Guid.NewGuid();
        var stale = new StackObjectDto(id, "Spell", Bot, "Lightning Bolt") { Targets = [] };
        _session.State = State(Me, Player(Me, "Me"), Player(Bot, "Bot"), stack: [stale]);
        Added(id, Bot, "Spell", "Lightning Bolt");
        _session.Event("AllPlayersPassedEvent", new { });
        _session.Event("StackObjectResolvedEvent", new { stackId = id, controllerId = Bot, kind = "Spell", description = "Lightning Bolt" });
        _vm.Pump();

        _session.Event("AllPlayersPassedEvent", new { });
        _vm.Pump();
        _vm.Resolving.Should().BeNull();
    }

    [Fact]
    public void AllPassingOnAnEmptyStack_ResolvesNothing()
    {
        // The step ends (CR 500.2); a choice then (the cleanup discard) is not a resolution.
        _session.Event("AllPlayersPassedEvent", new { });
        _session.Event("StepStartedEvent", new { step = "Cleanup" });
        _vm.Pump();
        _vm.Resolving.Should().BeNull();
    }

    [Fact]
    public void AShockLandPlayedAtPriority_IsNotAResolution()
    {
        // A land is played as a special action (CR 116.2a, 305.1): its "pay 2 life?" resolves nothing.
        _session.Event("PriorityReceivedEvent", new { });
        _session.Prompt(YesNo("Pay 2 life for Overgrown Tomb to enter untapped?"));
        _vm.Pump();
        _vm.Resolving.Should().BeNull();
    }

    [Fact]
    public void ACounteredObject_LeavesTheStack()
    {
        var (spell, trigger) = (Guid.NewGuid(), Guid.NewGuid());
        Added(spell, Bot, "Spell", "Lightning Bolt");
        Added(trigger, Me, "TriggeredAbility", "Young Wolf trigger");
        _session.Event("TriggeredAbilityCounteredEvent", new { stackId = trigger });
        _session.Event("AllPlayersPassedEvent", new { });
        _vm.Pump();
        _vm.Resolving!.StackId.Should().Be(spell);
    }
}
