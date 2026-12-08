using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Ui.Board;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Ui.Tests;

/// <summary>What a plate says about Commander (#187) and how the CR 903.9 question is answered.</summary>
public sealed class CommanderReadoutTests
{
    private static readonly Guid Isamaru = Guid.NewGuid(), Thrun = Guid.NewGuid();

    private static PlayerView Player(string tax = "{0}", params CommanderDamageView[] damage) =>
        Make.Player(Make.Me, "You") with
        {
            Commanders = [new CommanderView(Isamaru, "Isamaru, Hound of Konda", tax)],
            Command = [Make.Card("Isamaru, Hound of Konda", land: false, id: Isamaru)],
            CommanderDamage = damage,
        };

    [Fact]
    public void AGameWithoutCommanders_SaysNothing()
    {
        var player = Make.Player(Make.Me, "You");
        CommanderReadout.Applies(player).Should().BeFalse();
        CommanderReadout.Tax(player).Should().BeNull();
        CommanderReadout.Damage(player, 21).Should().BeNull();
    }

    [Fact]
    public void TheTax_IsShownOnceThereIsOne()
    {
        CommanderReadout.Tax(Player()).Should().BeNull();
        CommanderReadout.Tax(Player("{4}")).Should().Be("Tax 4");
        var pair = Player("{2}") with
        {
            Commanders = [new CommanderView(Isamaru, "Isamaru", "{2}"), new CommanderView(Thrun, "Thrun", "{0}")],
        };
        CommanderReadout.Tax(pair).Should().Be("Tax 2 / 0");
        CommanderReadout.ShortStatus(pair).Should().Be($"{pair.HandCount} in hand · tax 2 / 0");
    }

    [Fact]
    public void Damage_ListsEachCommanderThatDealtSome_TheMostFirst()
    {
        var player = Player("{0}", new CommanderDamageView(Isamaru, "Isamaru, Hound of Konda", 4),
            new CommanderDamageView(Thrun, "Thrun, the Last Troll", 21), new CommanderDamageView(Guid.NewGuid(), "Akroma", 0));
        CommanderReadout.Damage(player, 21).Should().Be("Commander damage: Thrun 21/21, Isamaru 4/21");
        CommanderReadout.Damage(player, 21, most: 1).Should().Be("Commander damage: Thrun 21/21, 1 more");
        CommanderReadout.MostDamage(player, 21).Should().Be("21/21 from Thrun");
        CommanderReadout.IsLethal(player, 21).Should().BeTrue();
        CommanderReadout.IsLethal(Player("{0}", new CommanderDamageView(Isamaru, "Isamaru", 20)), 21).Should().BeFalse();
    }

    // A partner pair (CR 702.124): only one is offered, and the other's note must not take its cost.
    [Fact]
    public void APartnersOffer_IsNotTheOtherCommandersCost()
    {
        var pair = Player() with
        {
            Command =
            [
                Make.Card("Isamaru, Hound of Konda", land: false, id: Isamaru),
                Make.Card("Thrun, the Last Troll", land: false, id: Thrun),
            ],
        };
        var prompt = (PriorityPrompt)PromptClassifier.Classify(Make.Dto(nameof(PassPriorityCommand)) with
        {
            LegalActions = new LegalActionsDto([], [Isamaru], [])
            {
                CastOptions = [new CastOptionDto("command", Isamaru, CommanderReadout.Zone, "Normal", "{W}", "Cast Isamaru")],
            },
        });
        CommanderReadout.OfferedCost(pair, prompt, Isamaru).Should().Be("{W}");
        CommanderReadout.OfferedCost(pair, prompt, Thrun).Should().BeNull();
    }

    [Fact]
    public void TheCostShown_IsTheOfferedOptions()
    {
        var prompt = (PriorityPrompt)PromptClassifier.Classify(Make.Dto(nameof(PassPriorityCommand)) with
        {
            LegalActions = new LegalActionsDto([], [Isamaru], [])
            {
                CastOptions = [new CastOptionDto("command", Isamaru, CommanderReadout.Zone, "Normal", "{2}{W}", "Cast Isamaru")],
            },
        });
        CommanderReadout.OfferedCost(Player("{2}"), prompt).Should().Be("{2}{W}");
        CommanderReadout.OfferedCost(Player("{2}") with { Id = Make.Bot }, prompt).Should().BeNull("the offer is yours");
        CommanderReadout.Note(Player("{2}"), Isamaru, "{2}{W}").Should().Be("Commander. Commander tax {2}. Costs {2}{W} to cast now");
        CommanderReadout.Note(Player(), Isamaru, null).Should().Be("Commander");
    }

    // CR 903.9a / 903.9b: each answer says where the card goes; a name with a comma stays whole.
    [Theory]
    [InlineData("from your graveyard", "Leave it in graveyard")]
    [InlineData("from exile", "Leave it in exile")]
    [InlineData("instead of your hand", "Put it in hand")]
    [InlineData("instead of your library", "Put it in library")]
    public void TheReturnQuestion_IsAnsweredWithWhereItGoes(string where, string no) =>
        OptionalChoice.Answers($"Put Isamaru, Hound of Konda into the command zone {where}?")
            .Should().Be(("To the command zone", no));

    [Fact]
    public void TheEnginesOwnLabels_StillWin() =>
        OptionalChoice.Answers("Put Isamaru, Hound of Konda into the command zone from exile?", "Command zone", "Exile")
            .Should().Be(("Command zone", "Exile"));
}
