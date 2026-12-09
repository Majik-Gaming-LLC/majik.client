using System.Text.Json;
using Majik.Client.Session.Online;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;
using Xunit.Abstractions;

namespace Majik.Client.Session.Tests.Online;

/// <summary>
/// Every engine DTO a game produces must survive the wire unchanged: real seeded games (the
/// scripted human trying every way to cast and every ability) record each prompt, command, state
/// and event, and each must serialize, deserialize and serialize again to the same bytes. A DTO
/// that fails is an engine defect to file against Majik-Gaming-LLC/majik, never a client workaround.
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
[Trait("WholeBotGames", "Round-trips every DTO that whole games produce.")]
public sealed class WireFidelityTests(ITestOutputHelper output)
{
    public static TheoryData<string, string, int> Games() => new()
    {
        { "Yawg", "Burn", 1 },
        { "Burn", "Yawg", 2 },
        { "Prowess", "EldraziTron", 1 },
        { "EldraziTron", "Affinity", 2 },
        { "LivingEnd", "GoryoVengeance", 1 },
        { "GrixisReanimator", "DimirMidrange", 2 },
    };

    [Theory]
    [MemberData(nameof(Games))]
    public async Task EveryDtoOfARealGame_RoundTripsByteEqual(string deck, string otherDeck, int seed)
    {
        var failures = new List<string>();
        var largest = 0;
        var checkedCount = 0;

        void Check<T>(string what, T value)
        {
            checkedCount++;
            var first = JsonSerializer.SerializeToUtf8Bytes(value, WireJson.Options);
            T back;
            try
            {
                back = JsonSerializer.Deserialize<T>(first, WireJson.Options)!;
            }
            catch (Exception ex)
            {
                failures.Add($"{what}: does not deserialize: {ex.Message}");
                return;
            }
            var second = JsonSerializer.SerializeToUtf8Bytes(back, WireJson.Options);
            if (!first.AsSpan().SequenceEqual(second))
                failures.Add($"{what}: changes in a round trip\n  before: {Clip(first)}\n  after:  {Clip(second)}");
        }

        void Frame(PromptDto prompt, GameStateDto state)
        {
            var batch = WireJson.Serialize(new Batch(1, [new WirePrompt(prompt)], state));
            largest = Math.Max(largest, batch.Length);
        }

        await FullGameRunner.PlayAsync(
            new LocalGameOptions("Scripted human", deck, otherDeck, seed, MaxTurns: 30),
            new SimplePromptAnswerer(AnswerPolicy.Thorough),
            answeredWithState: (prompt, command, state) =>
            {
                Check($"PromptDto {string.Join("|", prompt.ExpectedKinds)}", prompt);
                Check($"GameCommand {command.GetType().Name}", command);
                Check<WireMessage>($"Submit {command.GetType().Name}", new Submit(Guid.NewGuid(), command));
                Check("GameStateDto", state);
                Frame(prompt, state);
            },
            onEvent: e => Check($"EventDto {e.Type}", e));

        output.WriteLine($"{deck} vs {otherDeck} seed {seed}: {checkedCount} DTOs checked; MAX FRAME {largest} bytes");
        largest.Should().BeLessThan(WireConstants.MaxFrameBytes / 4, "the frame cap must be at least four times the largest real frame");
        failures.Distinct().Should().BeEmpty();
    }

    private static string Clip(byte[] utf8)
    {
        var s = System.Text.Encoding.UTF8.GetString(utf8);
        return s.Length <= 600 ? s : s[..600] + "...";
    }
}
