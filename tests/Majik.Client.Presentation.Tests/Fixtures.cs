using Majik.Core.Api.Dtos;

namespace Majik.Client.Presentation.Tests;

/// <summary>Hand-made DTOs for presentation tests.</summary>
internal static class Fixtures
{
    public static CardSnapshotDto Card(string name = "Card", params string[] types) =>
        new(Guid.NewGuid(), name, "{1}", types.Length == 0 ? ["Instant"] : types, null, null, false, false, []);

    public static CardSnapshotDto Creature(string name, int power, int toughness, bool tapped = false, bool sick = false) =>
        new(Guid.NewGuid(), name, "{1}{G}", ["Creature"], power, toughness, tapped, sick, []);

    public static CardSnapshotDto Land(string name = "Forest", bool tapped = false) =>
        new(Guid.NewGuid(), name, "", ["Land"], null, null, tapped, false, []);

    public static CardSnapshotDto Hidden() =>
        new(Guid.Empty, "(hidden)", "", [], null, null, false, false, []);

    public static ZoneDto Zone(params CardSnapshotDto[] cards) => new(cards);

    public static PlayerDto Player(Guid id, string name, int life = 20,
        ZoneDto? hand = null, ZoneDto? battlefield = null, ZoneDto? graveyard = null,
        ZoneDto? library = null, ZoneDto? exile = null, ManaPoolDto? mana = null, bool hasLost = false) =>
        new(id, name, life, hasLost, mana ?? ManaPoolDto.Empty,
            hand ?? Zone(), battlefield ?? Zone(), graveyard ?? Zone(), library ?? Zone(), exile ?? Zone());

    public static GameStateDto State(Guid viewer, PlayerDto me, PlayerDto opponent,
        IReadOnlyList<StackObjectDto>? stack = null, int turn = 3, string phase = "PreCombatMain", Guid? active = null) =>
        new(Guid.NewGuid(), turn, phase, active ?? viewer, [opponent, me], stack ?? [], viewer, Seq: 42);
}
