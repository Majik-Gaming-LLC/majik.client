using System.Text.Json;
using Majik.Client.Presentation.Match;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Tests;

public class CardMotionCuesTests
{
    private static EventDto E(string type, object payload) =>
        new(Guid.NewGuid(), type, DateTime.UnixEpoch, JsonSerializer.SerializeToElement(payload), 1);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeclarationAndWrathUseOneBatch(bool reduceMotion)
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var player = Guid.NewGuid();
        var cues = CardMotionCues.From([
            E("AttackersDeclaredEvent", new { attackingPlayerId = player, attackers = new[] { new { attackerId = first }, new { attackerId = second } } }),
            E("PermanentSacrificedEvent", new { cardId = first }),
            E("CardMovedEvent", new { cardId = first, ownerId = player, from = "Battlefield", to = "Graveyard" }),
            E("CardMovedEvent", new { cardId = second, ownerId = player, from = "Battlefield", to = "Graveyard" }),
        ], reduceMotion);

        if (reduceMotion) cues.Should().BeEmpty();
        else cues.Should().Equal(
            new CardMotionCue(CardMotionKind.Attack, first, player, "Battlefield"),
            new CardMotionCue(CardMotionKind.Attack, second, player, "Battlefield"),
            new CardMotionCue(CardMotionKind.ToGraveyard, first, player, "Battlefield"),
            new CardMotionCue(CardMotionKind.ToGraveyard, second, player, "Battlefield"));
    }

    [Theory]
    [InlineData("Hand")]
    [InlineData("Library")]
    [InlineData("Battlefield")]
    [InlineData("Stack")]
    [InlineData("Graveyard")]
    [InlineData("Command")]
    [InlineData("Sideboard")]
    public void ExileFromAnyZoneIncludesVisibleAndAnonymousMoves(string from)
    {
        var card = Guid.NewGuid();
        var player = Guid.NewGuid();
        EventDto[] batch = [
            E("CardMovedEvent", new { cardId = card, ownerId = player, from, to = "Exile" }),
            E("CardMovedEvent", new { ownerId = player, hidden = true, from, to = "Exile" }),
        ];

        CardMotionCues.From(batch, false).Should().Equal(
            new CardMotionCue(CardMotionKind.Exile, card, player, from),
            new CardMotionCue(CardMotionKind.Exile, null, player, from));
        CardMotionCues.From(batch, true).Should().BeEmpty();
    }

    [Fact]
    public void BounceDiscardReturnAndAnEmptyDeclarationGiveNoCue()
    {
        var cardId = Guid.NewGuid();
        CardMotionCues.From([
            E("CardMovedEvent", new { cardId, from = "Battlefield", to = "Hand" }),
            E("CardMovedEvent", new { cardId, from = "Hand", to = "Graveyard" }),
            E("CardMovedEvent", new { cardId, from = "Exile", to = "Battlefield" }),
            E("AttackersDeclaredEvent", new { attackers = Array.Empty<object>() }),
        ], false).Should().BeEmpty();
    }
}
