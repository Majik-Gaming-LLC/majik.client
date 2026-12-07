using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Ui.Tests;

/// <summary>majik.client#190: the Ui layer reads players from the view's list by id. With three and
/// four seats every other player is reachable: as a target, as the owner of a pile, by name.</summary>
public class TableOfPlayersTests
{
    private static readonly Guid Ann = Guid.NewGuid(), Cy = Guid.NewGuid();

    private static MatchView Three() => Make.Table(Make.Player(Make.Bot, "Bot — Burn"), Make.Player(Ann, "Ann"));

    private static MatchView Four() => Make.Table(Make.Player(Make.Bot, "Bot — Burn"), Make.Player(Ann, "Ann"), Make.Player(Cy, "Cy"));

    private static TargetsPrompt Targets(IEnumerable<PlayerView> players, params CardSnapshotDto[] cards) =>
        (TargetsPrompt)PromptClassifier.Classify(Make.Dto(nameof(ChooseTargetsCommand)) with
        {
            Candidates = cards,
            PlayerCandidates = players.Select(p => new PlayerCandidateDto(p.Id, p.Name, p.Life)).ToList(),
        });

    // ── Which player's side is drawn ─────────────────────────────────────

    [Fact]
    public void TwoSeats_TheOneOtherPlayerIsShown_AndThereIsNoChoice()
    {
        var view = Make.View();
        TableFocus.Shown(view).Id.Should().Be(Make.Bot);
        TableFocus.Shown(view, pinned: Guid.NewGuid()).Id.Should().Be(Make.Bot, "a pin on no player of the table is ignored");
        TableFocus.HasChoice(view).Should().BeFalse();
    }

    [Fact]
    public void ALargerTable_ShowsTheFirstOtherPlayerInTurnOrder_UntilOneIsPicked()
    {
        var view = Four();
        TableFocus.HasChoice(view).Should().BeTrue();
        TableFocus.Shown(view).Id.Should().Be(Make.Bot);
        TableFocus.Shown(view, pinned: Cy).Id.Should().Be(Cy);
        TableFocus.Shown(view, pinned: Make.Me).Id.Should().Be(Make.Bot, "the viewer is never the shown player");
    }

    [Fact]
    public void APlayerWhoLost_IsPassedOver_UnlessPicked()
    {
        var view = Four().WithPlayer(Make.Bot, p => p with { HasLost = true });
        TableFocus.Shown(view).Id.Should().Be(Ann);
        TableFocus.Shown(view, pinned: Make.Bot).Id.Should().Be(Make.Bot);
        // Everyone else lost (the game is over): still a player to draw.
        var over = Three().WithPlayer(Make.Bot, p => p with { HasLost = true }).WithPlayer(Ann, p => p with { HasLost = true });
        TableFocus.Shown(over).Id.Should().Be(Make.Bot);
    }

    [Fact]
    public void BeforeTheFirstSnapshot_TheShownPlayerIsEmpty()
    {
        var shown = TableFocus.Shown(MatchView.Empty(Make.Me));
        shown.Id.Should().Be(Guid.Empty);
        shown.Battlefield.Should().BeEmpty();
    }

    // ── A prompt that names players offers every one of them ─────────────

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void ATargetAPlayerPrompt_HomesEveryOtherPlayerOnTheBoard(int seats)
    {
        var view = seats == 3 ? Three() : Four();
        var prompt = Targets(view.Others);
        view = view with { Players = view.Players.Select(p => p with { IsSelectable = prompt.CandidateIds.Contains(p.Id) }).ToList() };

        prompt.CandidateIds.Should().BeEquivalentTo(view.Others.Select(p => p.Id));
        foreach (var other in view.Others)
            PickHomes.HomeOf(other.Id, prompt, view).Kind.Should().Be(PickHomeKind.Board, $"{other.Name}'s plate is on the table");
        PickHomes.Unhomed(prompt, view).Should().BeEmpty();
        PromptReach.Check(prompt, view).Should().BeEmpty("every offered player can be clicked");
    }

    [Fact]
    public void ACardOnAnyPlayersBattlefield_IsOnTheBoard()
    {
        var ogre = Make.Card("Ogre", land: false);
        var view = Four().WithPlayer(Cy, p => p with { NonLands = [ogre] });
        var prompt = Targets([], Make.Snapshot("Ogre", ogre.InstanceId));
        PickHomes.HomeOf(ogre.InstanceId, prompt, view).Kind.Should().Be(PickHomeKind.Board);
    }

    // ── Piles belong to a player of the list ─────────────────────────────

    [Fact]
    public void ACandidateInAThirdPlayersGraveyard_LightsThatPlayersPile_ByName()
    {
        var shock = Make.Card("Shock", land: false);
        var view = Four().WithPlayer(Cy, p => p with { Graveyard = [shock] });
        var prompt = Targets([], Make.Snapshot("Shock", shock.InstanceId) with { Zone = PickHomes.Graveyard, OwnerId = Cy });

        var home = PickHomes.HomeOf(shock.InstanceId, prompt, view);
        home.Kind.Should().Be(PickHomeKind.Pile);
        home.OwnerId.Should().Be(Cy);
        PickHomes.LitPiles(prompt, view).Should().Equal((Cy, PickHomes.Graveyard, 1));
        PickHomes.PileNames(PickHomes.LitPiles(prompt, view), view).Should().Be("Cy's Grave pile");
        ZoneFan.Label(view, new PileRef(Cy, PickHomes.Graveyard)).Should().Be("Cy's graveyard");
        ZoneFan.For(prompt, view)!.Groups.Should().ContainSingle().Which.Pile.OwnerId.Should().Be(Cy);
    }

    [Fact]
    public void PilesOfSeveralPlayers_AreListedYoursFirst_ThenInTurnOrder()
    {
        var mine = Make.Card("Bolt", land: false);
        var anns = Make.Card("Shock", land: false);
        var cys = Make.Card("Spike", land: false);
        var view = Four().WithPlayer(Make.Me, p => p with { Graveyard = [mine] })
            .WithPlayer(Ann, p => p with { Graveyard = [anns] }).WithPlayer(Cy, p => p with { Graveyard = [cys] });
        var prompt = Targets([],
            Make.Snapshot("Spike", cys.InstanceId) with { Zone = PickHomes.Graveyard, OwnerId = Cy },
            Make.Snapshot("Bolt", mine.InstanceId) with { Zone = PickHomes.Graveyard, OwnerId = Make.Me },
            Make.Snapshot("Shock", anns.InstanceId) with { Zone = PickHomes.Graveyard, OwnerId = Ann });

        PickHomes.LitPiles(prompt, view).Select(p => p.OwnerId).Should().Equal(Make.Me, Ann, Cy);
        ZoneFan.For(prompt, view)!.Groups.Select(g => g.Pile.OwnerId).Should().Equal(Make.Me, Ann, Cy);
    }

    // ── Words name the right player ──────────────────────────────────────

    [Fact]
    public void PriorityWords_NameTheControllerAndTheActivePlayer_ByTheirId()
    {
        var annsSpell = new StackItemView(Guid.NewGuid(), "Spell", Ann, "Lava Spike", false);
        var view = Four() with { Stack = [annsSpell], ActivePlayerId = Ann };
        PriorityCopy.Heading(Make.Priority(), view).Should().Be("Ann's Lava Spike will resolve if you pass");

        var mineOnTop = new StackItemView(Guid.NewGuid(), "Spell", Make.Me, "Lightning Bolt", false);
        PriorityCopy.Heading(Make.Priority(), Four() with { Stack = [mineOnTop] })
            .Should().Be("Your Lightning Bolt resolves if everyone else passes too");
        // Two seats: the one other player by name, as before.
        PriorityCopy.Heading(Make.Priority(), Make.View(stack: [mineOnTop]))
            .Should().Be("Your Lightning Bolt resolves if Bot passes too");

        PriorityCopy.Heading(Make.Priority(), Four() with { ActivePlayerId = Cy, Phase = "Upkeep" }).Should().StartWith("Cy's turn: ");
    }
}
