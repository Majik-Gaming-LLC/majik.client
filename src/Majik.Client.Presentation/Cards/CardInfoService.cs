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

    /// <inheritdoc />
    public CardInfo? GetFace(string faceName)
    {
        if (string.IsNullOrWhiteSpace(faceName) || !Faces.Value.TryGetValue(faceName.Trim(), out var at)) return null;
        var (whole, index) = at;
        return FaceOf(Get(whole), faceName.Trim(), index);
    }

    // Every face name of a multi-face card ("Front // Back") to the card's name and the face's index.
    private static readonly Lazy<Dictionary<string, (string Whole, int Index)>> Faces = new(() =>
    {
        var map = new Dictionary<string, (string, int)>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in CardPool.Value.Search(null, implementedOnly: false, limit: int.MaxValue))
        {
            if (!e.Name.Contains(" // ", StringComparison.Ordinal)) continue;
            var parts = e.Name.Split(" // ");
            for (var i = 0; i < parts.Length; i++) map.TryAdd(parts[i], (e.Name, i));
        }
        return map;
    });

    /// <summary>Face <paramref name="index"/> of <paramref name="whole"/>: the matching part of the
    /// joined cost, type line and rules text ("{1}{R} // {W}", "Instant // Instant").</summary>
    public static CardInfo? FaceOf(CardInfo? whole, string faceName, int index)
    {
        if (whole == null) return null;
        static string Part(string joined, string separator, int i)
        {
            var parts = joined.Split(separator);
            return parts.Length > i ? parts[i].Trim() : i == 0 ? joined : "";
        }
        var type = Part(whole.TypeLine, " // ", index);
        var creature = type.Contains("Creature", StringComparison.Ordinal);
        return new CardInfo(faceName, Part(whole.ManaCost, " // ", index), type, Part(whole.OracleText, "\n//\n", index),
            creature ? whole.Power : null, creature ? whole.Toughness : null)
        {
            Colors = whole.Colors,
            ColorIdentity = whole.ColorIdentity,
        };
    }

    // The pool stores colours as a JSON array (["U","R"]); keep the letters in W U B R G order.
    private static string Letters(string? json) =>
        new("WUBRG".Where(c => json?.Contains(c, StringComparison.Ordinal) == true).ToArray());
}
