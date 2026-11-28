using Majik.Client.Presentation.Match;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Tests;

/// <summary>The damage cue (#22): one hit flash and one floating number per damaged card or player
/// per batch of events, summing simultaneous hits (combat damage is dealt at once, CR 510.2).</summary>
public class DamageCuesTests
{
    private static readonly Guid Bot = Guid.NewGuid();
    private static readonly Guid Bear = Guid.NewGuid();

    private static EventDto E(string type, object payload) =>
        new(Guid.NewGuid(), type, DateTime.UtcNow, System.Text.Json.JsonSerializer.SerializeToElement(payload,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)), 1);

    private static EventDto Hit(Guid target, int amount, bool player) =>
        E("CombatDamageDealtEvent", new { sourceInstanceId = Guid.NewGuid(), targetInstanceId = target, targetIsPlayer = player, amount, damageType = "Combat" });

    [Fact]
    public void SimultaneousHits_OnOneTarget_ShowOneSummedNumber()
    {
        var cues = DamageCues.From([Hit(Bot, 2, true), Hit(Bear, 3, false), Hit(Bot, 4, true)]);

        cues.Should().Equal(new DamageCue(Bot, true, 6), new DamageCue(Bear, false, 3));
    }

    [Fact]
    public void OtherEvents_ZeroDamage_AndMissingTargets_GiveNoCue()
    {
        var cues = DamageCues.From([
            E("LifeChangedEvent", new { playerId = Bot, previous = 5, current = 3 }),
            Hit(Bot, 0, true),
            E("SpellDamageDealtEvent", new { amount = 3, targetIsPlayer = true }),
        ]);

        cues.Should().BeEmpty();
    }

    [Fact]
    public void Text_IsAMinusSign_AndTheAmount() => new DamageCue(Bot, true, 3).Text.Should().Be("−3");
}
