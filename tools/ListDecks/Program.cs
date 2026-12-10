using System.Text.Json;
using Majik.Client.Session;

// The built-in decks a game is dealt (60-card and Commander) and the ones deck select lists but
// refuses, with the engine's reason. One JSON object on stdout.
static object NotPlayable(DeckAvailability a) => new
{
    name = a.Deck,
    why = a.Refused.Count == 0 ? "not available" : $"{a.Refused.Count} main-deck card(s) refused, e.g. {a.Refused[0].Name}",
};

var dealt = BuiltInDecks.Names.Concat(BuiltInDecks.CommanderNames).ToHashSet(StringComparer.Ordinal);
var report = new
{
    decks = BuiltInDecks.Names,
    commanderDecks = BuiltInDecks.CommanderNames,
    notPlayable = BuiltInDecks.AllNames.Concat(BuiltInDecks.AllCommanderNames)
        .Where(n => !dealt.Contains(n)).Select(n => NotPlayable(BuiltInDecks.Availability(n))).ToList(),
};
Console.WriteLine(JsonSerializer.Serialize(report));
