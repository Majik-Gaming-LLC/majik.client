namespace Majik.Client.Presentation.Cards;

/// <summary>Printed card text for display (the text frame and the zoom view). Not game state:
/// current power/toughness, counters and tapped state come from the snapshot.</summary>
/// <param name="Name">Card name as stored; a double-faced card is "Front // Back" (CR 712).</param>
/// <param name="ManaCost">Mana cost such as <c>{1}{R}</c>; empty for lands.</param>
/// <param name="TypeLine">Full type line, e.g. <c>Creature — Human Wizard</c>.</param>
/// <param name="OracleText">Rules text; empty when the card has none.</param>
/// <param name="Power">Printed power (may be <c>*</c>); null for non-creatures.</param>
/// <param name="Toughness">Printed toughness (may be <c>*</c>); null for non-creatures.</param>
public sealed record CardInfo(string Name, string ManaCost, string TypeLine, string OracleText,
                              string? Power, string? Toughness);

/// <summary>Resolves printed card text by name. Thread-safe.</summary>
public interface ICardInfoService
{
    /// <summary>The card named <paramref name="cardName"/> (front-face names of double-faced
    /// cards resolve too), or null for unknown names, tokens and hidden cards.</summary>
    CardInfo? Get(string cardName);
}