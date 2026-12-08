using Majik.Core.Zones;

namespace Majik.Client.Session.Scripting;

/// <summary>
/// A real Commander game from a set starting position, for the click-driven scenarios (#187): the
/// real engine, its rules and prompts; only where the cards start is chosen. You play first with
/// <see cref="Commander"/> in the command zone (CR 903.6), <see cref="Lands"/> lands on the
/// battlefield and <see cref="Removal"/> in hand, so the commander can be cast, die, return (CR 903.9a)
/// and be cast again with its tax (CR 903.8) at once. The bot can cast nothing, so nothing but your
/// clicks decides the game, and it ends by commander damage (CR 903.10a).
/// </summary>
public static class CommanderPosition
{
    /// <summary>A 6/6 with flying and haste: four hits are 24, past the 21 that loses.</summary>
    public const string Commander = "Akroma, Angel of Wrath";

    /// <summary>"Destroy target creature, enchantment, or planeswalker": your own commander.</summary>
    public const string Removal = "Get Lost";

    public const string Land = "Plains";

    /// <summary>The bot's commander: its lands never pay for it, so it waits in the command zone.</summary>
    public const string BotCommander = "Griselbrand";

    /// <summary>Enough for the first cast, the removal and, a turn later, the taxed cast.</summary>
    public const int Lands = 11;

    public static (LocalGameSession Session, LocalGameOptions Options) Start(int seed)
    {
        var list = $"Commander\n1 {Commander}\n\nDeck\n1 {Removal}\n98 {Land}\n";
        var read = DeckImport.Check(list, MatchFormat.Commander);
        var deck = read.Deck ?? throw new InvalidOperationException("The engine refuses the scripted Commander deck: " +
            string.Join("; ", read.Problems.Concat(read.Unreadable).Concat(read.Unknown.Select(c => c.ToString()))
                .Concat(read.Refused.Select(c => c.ToString()))));
        var options = LocalGameOptions.With(deck, "You", BuiltInDecks.AllCommanderNames[0], seed)
            with { Format = MatchFormat.Commander, FirstSeat = 0 };
        var hooks = new SessionTestHooks(
            ConfigureFacade: facade =>
            {
                var you = facade.SeatsAsSetUp[0];
                void Place(string name, ZoneType zone) =>
                    facade.Place(you, you.Zones.Library.GetCards().First(c => c.Name == name), zone);
                for (var i = 0; i < Lands; i++) Place(Land, ZoneType.Battlefield);
                Place(Removal, ZoneType.Hand);
            },
            DeckCards: new Dictionary<int, IReadOnlyList<string>> { [1] = [BotCommander, .. Enumerable.Repeat(Land, 99)] },
            DeckCommanders: new Dictionary<int, string> { [1] = BotCommander });
        return (LocalGameSession.Start(options, hooks), options);
    }
}
