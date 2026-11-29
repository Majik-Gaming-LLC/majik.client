using System.Text.Json;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests;

/// <summary>
/// The owner's two decks (Yawg and Burn) played by the scripted player (<see cref="AnswerPolicy.Thorough"/>:
/// it also activates every ability offered) in both seats: every prompt
/// it meets is one the client classifies (never <see cref="UnknownPrompt"/>), and the test output
/// is a census of what the games reached (prompt kinds, cast options by card and kind, abilities
/// activated, choice labels), so a reviewer can see which of the decks' mechanics a game exercised.
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class DeckPromptCensusTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("Yawg", "Burn")]
    [InlineData("Burn", "Yawg")]
    public async Task EveryPrompt_IsOneTheClientClassifies(string deck, string botDeck)
    {
        var census = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var unknown = new List<string>();
        void Count(string key) => census[key] = census.GetValueOrDefault(key) + 1;

        for (var seed = 1; seed <= 20; seed++)
        {
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", deck, botDeck, seed, MaxTurns: 20),
                new SimplePromptAnswerer(AnswerPolicy.Thorough),
                answeredWithState: (prompt, command, state) =>
                {
                    var names = Names(state);
                    string Name(Guid id) => names.GetValueOrDefault(id, "?");
                    var model = PromptClassifier.Classify(prompt);
                    if (model is UnknownPrompt) unknown.Add($"seed {seed}: {string.Join("/", prompt.ExpectedKinds)} {prompt.Label}");
                    Count($"prompt  {model.GetType().Name} [{string.Join("/", prompt.ExpectedKinds)}]");
                    foreach (var id in (prompt.LegalActions?.CastableCardIds ?? []).Distinct())
                        Count($"castable {Name(id)}");
                    foreach (var o in prompt.LegalActions?.CastOptions ?? [])
                        if (o.Kind != "Normal") Count($"offer   {o.Kind}: {Name(o.CardInstanceId)}");
                    foreach (var a in prompt.LegalActions?.ActivatableAbilities ?? [])
                        Count($"offer   ability {a.Kind}: {Name(a.PermanentInstanceId)}");
                    if (prompt.ChoiceView is { } cv)
                        Count($"choice  {cv.Kind} {cv.Min}-{cv.Max}: {prompt.Label}");
                    if (prompt.YesNoView is { } yn) Count($"yes/no  {yn.Question}");
                    if (prompt.Notice is { } notice) Count($"notice  {notice}");
                    if (prompt.ManaPayment is { AutoPayAvailable: false } pay) Count($"mana    no auto-pay: {pay.SourceName} {pay.TotalCost}");
                    if (model is ChoicePrompt cp && cp.Options.Count > 0)
                        Count($"options {cp.Kind}: {string.Join(", ", cp.Options.Select(o => o.Kind).Distinct())}");
                    switch (command)
                    {
                        case CastSpellCommand c:
                            Count($"cast    {Name(c.CardInstanceId)} ({c.CastOptionId ?? "normal"}){(c.XValue is int x ? $" X={x}" : "")}");
                            break;
                        case ActivateAbilityCommand c:
                            Count($"ability {Name(c.PermanentInstanceId)}");
                            break;
                        case ActivateLoyaltyAbilityCommand c:
                            Count($"loyalty {Name(c.PermanentInstanceId)}");
                            break;
                        case ChooseModeCommand m:
                            Count($"mode    {prompt.ModeOptions?.FirstOrDefault(o => o.Index == m.ModeIndex)?.Text ?? m.ModeIndex.ToString()}");
                            break;
                        case ChoiceCommand:
                            Count($"answer  choice: {prompt.Label}");
                            break;
                        case ChooseTargetsCommand t:
                            Count($"targets {prompt.Label}: {string.Join(", ", t.TargetInstanceIds.Select(Name))}");
                            break;
                    }
                });
        }

        foreach (var (key, n) in census) output.WriteLine($"{n,5}  {key}");
        unknown.Should().BeEmpty("every prompt the decks reach must be one the client can show");
    }

    // Instance id to name for every card the state shows (any zone, nested or not).
    private static Dictionary<Guid, string> Names(GameStateDto state)
    {
        var map = new Dictionary<Guid, string>();
        void Walk(JsonElement e)
        {
            if (e.ValueKind == JsonValueKind.Object)
            {
                if (e.TryGetProperty("instanceId", out var id) && id.TryGetGuid(out var g) && g != Guid.Empty
                    && e.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String)
                    map.TryAdd(g, n.GetString()!);
                foreach (var p in e.EnumerateObject()) Walk(p.Value);
            }
            else if (e.ValueKind == JsonValueKind.Array)
                foreach (var x in e.EnumerateArray()) Walk(x);
        }
        Walk(JsonSerializer.SerializeToElement(state, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        return map;
    }
}
