using System.Collections.Concurrent;
using Majik.Client.Session;

namespace Majik.Client.Presentation.Cards;

/// <summary>
/// <see cref="ICardInfoService"/> over the engine's embedded card pool (<c>EmbeddedCardRepository</c>,
/// shared with the session layer, so it is loaded once per process). The only place the
/// presentation layer touches a <c>Majik.Core</c> type, and only behind the interface.
/// <para>The first lookup loads the pool (about a second) if no game has started yet; call
/// <see cref="Preload"/> off the UI thread to avoid that hitch.</para>
/// </summary>
public sealed class CardInfoService : ICardInfoService
{
    private readonly ConcurrentDictionary<string, CardInfo?> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>One instance is enough for a process.</summary>
    public static CardInfoService Shared { get; } = new();

    /// <summary>Load the card pool now (blocking).</summary>
    public void Preload() => _ = CardPool.Value;

    /// <inheritdoc />
    public CardInfo? Get(string cardName)
    {
        if (string.IsNullOrWhiteSpace(cardName)) return null;
        return _cache.GetOrAdd(cardName, static name =>
            CardPool.Value.GetByName(name) is { } e
                ? new CardInfo(e.Name, e.ManaCost ?? "", e.TypeLine ?? "", e.OracleText ?? "", e.Power, e.Toughness)
                {
                    Colors = Letters(e.Colors),
                    ColorIdentity = Letters(e.ColorIdentity),
                    Loyalty = e.Loyalty,
                }
                : null);
    }

    // The pool stores colours as a JSON array (["U","R"]); keep the letters in W U B R G order.
    private static string Letters(string? json) =>
        new("WUBRG".Where(c => json?.Contains(c, StringComparison.Ordinal) == true).ToArray());
}
