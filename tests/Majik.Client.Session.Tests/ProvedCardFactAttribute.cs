namespace Majik.Client.Session.Tests;

/// <summary>A <see cref="FactAttribute"/> for a test that must cast <c>card</c> in a player's game,
/// which the engine refuses until the card is proved there (engine #4886). Skipped with that reason
/// while it is refused, naming the <c>issue</c> that tracks it, and run again, with no change here,
/// once the engine proves it.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ProvedCardFactAttribute : FactAttribute
{
    public ProvedCardFactAttribute(string card, string issue)
    {
        if (DeckSupport.Unsupported([card]).SingleOrDefault() is { } refused)
            Skip = $"{card} cannot be cast in a player's game yet ({refused.Why}). Tracked in {issue}.";
    }
}
