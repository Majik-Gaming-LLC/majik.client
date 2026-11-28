using Majik.Core.CardData;

namespace Majik.Client.Session;

/// <summary>The process-wide card pool (the engine's embedded Modern seed). Loading it is the
/// slow part of a first game start, so the session and the presentation layer share one.</summary>
internal static class CardPool
{
    private static readonly Lazy<EmbeddedCardRepository> Pool = new(() => new EmbeddedCardRepository());

    public static EmbeddedCardRepository Value => Pool.Value;
}