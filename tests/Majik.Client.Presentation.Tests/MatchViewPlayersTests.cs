using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using static Majik.Client.Presentation.Tests.Fixtures;

namespace Majik.Client.Presentation.Tests;

/// <summary>majik.client#190: the match view is a list of players in seat order, the viewer among
/// them. Nothing is kept once per "the other player": three and four seats read the same way as two.</summary>
public class MatchViewPlayersTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), D = Guid.NewGuid();

    private static PromptDto Prompt(Guid player, params string[] kinds) => new(Guid.NewGuid(), player, kinds);

    private static GameStateDto Table(Guid viewer, Guid active, params PlayerDto[] seats) =>
        new(Guid.NewGuid(), 4, "PreCombatMain", active, seats, [], viewer, Seq: 7);

    private static PlayerDto[] Four() =>
    [
        Player(A, "Ann", 40, hand: Zone(Hidden(), Hidden()), battlefield: Zone(Land("Plains")), library: Zone(Hidden())),
        Player(B, "Bot — Burn", 31, hand: Zone(Hidden()), graveyard: Zone(Card("Shock")), exile: Zone(Card("Exiled"))),
        Player(C, "Cy", 22, hand: Zone(Card("Lightning Bolt"), Land("Mountain")), battlefield: Zone(Creature("Elf", 1, 1)),
            mana: new ManaPoolDto(0, 0, 0, 1, 0, 0, 0)),
        Player(D, "Di", 13, hand: Zone(Hidden(), Hidden(), Hidden()), battlefield: Zone(Creature("Ogre", 3, 3))),
    ];

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void EverySeatIsAPlayerOfTheList_InSeatOrder_WithTheViewerMarked(int seats)
    {
        var players = Four().Take(seats).ToArray();
        var view = MatchViewBuilder.Build(Table(viewer: C, active: B, players), C, null);

        view.Players.Select(p => p.Id).Should().Equal(players.Select(p => p.Id), "the list is the seat order");
        view.ViewerId.Should().Be(C);
        view.You.Id.Should().Be(C);
        view.You.Should().BeSameAs(view.Players[2]);
        view.Seat(C).Should().Be(2);
        // Every per-player value is the snapshot's, for every seat.
        foreach (var dto in players)
        {
            var p = view.Player(dto.Id)!;
            p.Name.Should().Be(dto.Name);
            p.Life.Should().Be(dto.Life);
            p.HandCount.Should().Be(dto.Hand.Cards.Count);
            p.LibraryCount.Should().Be(dto.Library.Cards.Count);
            p.GraveyardCount.Should().Be(dto.Graveyard.Cards.Count);
            p.ExileCount.Should().Be(dto.Exile.Cards.Count);
            p.Battlefield.Should().HaveCount(dto.Battlefield.Cards.Count);
            p.Mana.Should().Be(dto.Mana);
            p.IsActive.Should().Be(dto.Id == B);
        }
        view.Player(Guid.NewGuid()).Should().BeNull();
    }

    [Fact]
    public void Others_AreEveryOtherPlayer_InTurnOrderFromTheViewersSeat()
    {
        var view = MatchViewBuilder.Build(Table(viewer: C, active: C, Four()), C, null);
        // Seats A B C D, viewer C: D plays next, then A, then B (CR 101.4).
        view.Others.Select(p => p.Id).Should().Equal(D, A, B);

        MatchViewBuilder.Build(Table(viewer: A, active: A, Four()), A, null).Others.Select(p => p.Id).Should().Equal(B, C, D);
        MatchViewBuilder.Build(Table(viewer: D, active: A, Four().Take(3).Append(Player(D, "Di")).ToArray()), D, null)
            .Others.Select(p => p.Id).Should().Equal(A, B, C);
    }

    [Fact]
    public void TwoSeats_AreAListOfTwo()
    {
        var view = MatchViewBuilder.Build(Table(viewer: B, active: A, Four().Take(2).ToArray()), B, null);
        view.Players.Should().HaveCount(2);
        view.Others.Should().ContainSingle().Which.Id.Should().Be(A);
        view.OtherName(A).Should().Be("Ann");
        view.OtherName(B).Should().BeNull("the viewer is not another player");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void APromptNamingPlayers_MarksEveryPlayerItOffers(int seats)
    {
        var players = Four().Take(seats).ToArray();
        var others = players.Where(p => p.Id != C).ToList();
        // "Any target": every player, the viewer too.
        var any = PromptClassifier.Classify(Prompt(C, nameof(ChooseTargetsCommand)) with
        {
            PlayerCandidates = players.Select(p => new PlayerCandidateDto(p.Id, p.Name, p.Life)).ToList(),
        });
        var view = MatchViewBuilder.Build(Table(C, C, players), C, any);
        view.Players.Should().OnlyContain(p => p.IsSelectable);

        // "Target opponent": every other player, and only them.
        var opponents = PromptClassifier.Classify(Prompt(C, nameof(ChooseTargetsCommand)) with
        {
            PlayerCandidates = others.Select(p => new PlayerCandidateDto(p.Id, p.Name, p.Life)).ToList(),
        });
        view = MatchViewBuilder.Build(Table(C, C, players), C, opponents);
        view.Others.Should().HaveCount(seats - 1).And.OnlyContain(p => p.IsSelectable);
        view.You.IsSelectable.Should().BeFalse();

        // One of them only: the rest are not offered.
        var one = PromptClassifier.Classify(Prompt(C, nameof(ChooseTargetsCommand)) with
        {
            PlayerCandidates = [new PlayerCandidateDto(A, "Ann", 40)],
        });
        view = MatchViewBuilder.Build(Table(C, C, players), C, one);
        view.Players.Where(p => p.IsSelectable).Select(p => p.Id).Should().Equal(A);
    }

    [Fact]
    public void Cards_AreFoundInAnyPlayersZones_WithTheirHolder()
    {
        var players = Four();
        var view = MatchViewBuilder.Build(Table(C, C, players), C, null);
        var ogre = players[3].Battlefield.Cards[0].InstanceId;
        var shock = players[1].Graveyard.Cards[0].InstanceId;
        view.FindCard(ogre)!.Name.Should().Be("Ogre");
        view.HolderOf(ogre)!.Id.Should().Be(D);
        view.HolderOf(shock)!.Id.Should().Be(B);
        view.HolderOf(Guid.NewGuid()).Should().BeNull();
    }

    [Fact]
    public void TheWaitingLine_NamesWhoeverHoldsPriorityOrIsCasting()
    {
        var players = Four();
        var holderIsDi = MatchViewBuilder.Build(Table(C, D, players) with { PriorityPlayerId = D }, C, null);
        EngineActivity.Waiting(holderIsDi, null, null)!.Value.Title.Should().Be("Di is deciding…");

        var casting = new StackObjectDto(Guid.NewGuid(), "Spell", B, "Lava Spike") { IsBeingCast = true };
        var botCasts = MatchViewBuilder.Build(Table(C, B, players) with { Stack = [casting], PriorityPlayerId = null }, C, null);
        EngineActivity.Waiting(botCasts, null, null)!.Value.Title.Should().Be("Bot is casting Lava Spike");
    }

    [Fact]
    public void WithPlayer_ChangesOneSeatOnly()
    {
        var view = MatchViewBuilder.Build(Table(C, C, Four()), C, null);
        var changed = view.WithPlayer(D, p => p with { Life = 1 });
        changed.Player(D)!.Life.Should().Be(1);
        changed.Players.Where(p => p.Id != D).Should().Equal(view.Players.Where(p => p.Id != D));
    }

    [Fact]
    public void TheRecap_NamesTheOtherPlayerWhoseLossEndedTheGame()
    {
        // Ann was beaten earlier; Di's loss is the one that ends the game (CR 104.2a).
        var library = Zone(Hidden(), Hidden());
        var session = new FakeSession(C)
        {
            State = Table(C, C,
                Player(A, "Ann", 0, library: library, hasLost: true), Player(C, "Cy", 9, library: library),
                Player(D, "Di", 0, library: library, hasLost: true)),
        };
        var vm = new MatchViewModel(session, Cards.CardInfoService.Shared);
        void Hit(Guid target, int amount, string source) => session.Event("CombatDamageDealtEvent",
            new { sourceInstanceId = Guid.NewGuid(), targetInstanceId = target, targetIsPlayer = true, amount, damageType = "Combat", sourceName = source });
        Hit(A, 5, "Elf");
        session.Event("LifeChangedEvent", new { playerId = A, previous = 5, current = 0 });
        session.Event("PlayerLostEvent", new { playerId = A });
        Hit(D, 3, "Ogre");
        session.Event("LifeChangedEvent", new { playerId = D, previous = 3, current = 0 });
        session.Event("PlayerLostEvent", new { playerId = D });
        session.End(Majik.Client.Session.GameOutcome.Won, C);
        vm.Pump();

        var recap = vm.Recap(200)!;

        recap.Ending.Should().Be(EndingKind.Damage);
        recap.Line.Should().Be("Ogre attacked for 3.");
        recap.DamageDealt.Should().Be(8, "damage to every other player counts");
    }
}
