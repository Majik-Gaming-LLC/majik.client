using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>
/// Split cards in a real game (CR 709.3, engine #3732): Fire // Ice is offered as two cast options
/// of kind <c>SplitHalf</c> ("Cast Fire", "Cast Ice") and no <c>Normal</c> one. The client asks
/// which (<see cref="CastChoice"/>, rows tagged by option id) and casts by the option's id.
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class SplitCardCastTests
{
    [Fact(Skip = "Parked: needs engine 3d0232a2 (#3732, split and adventure cast options); the client is tested on 7e1d2709. Unskip when the engine pin moves.")]
    public async Task FireIce_IsOfferedByHalf_AndCastByTheOptionsId()
    {
        var offered = new List<(PromptDto Prompt, GameCommand Command)>();
        foreach (var seed in new[] { 1, 2, 3, 4 })
        {
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Rhinos", "Burn", seed, MaxTurns: 12),
                new SimplePromptAnswerer(AnswerPolicy.Active),
                (prompt, command) =>
                {
                    if (prompt.LegalActions?.CastOptions?.Any(o => o.Kind == "SplitHalf") == true) offered.Add((prompt, command));
                });
            if (offered.Count > 0) break;
        }

        offered.Should().NotBeEmpty("Rhinos plays four Fire // Ice");
        var (p, _) = offered[0];
        var halves = p.LegalActions!.CastOptions!.Where(o => o.Kind == "SplitHalf").ToList();
        var card = halves[0].CardInstanceId;
        var forCard = p.LegalActions.CastOptions!.Where(o => o.CardInstanceId == card).ToList();
        forCard.Should().NotContain(o => o.Kind == "Normal", "a split card is cast by half");
        forCard.Select(o => o.Label).Should().Contain(l => l.StartsWith("Cast Fire", StringComparison.Ordinal) || l.StartsWith("Cast Ice", StringComparison.Ordinal));

        var model = PromptClassifier.Classify(p).Should().BeOfType<PriorityPrompt>().Subject;
        var choice = CastChoice.For(model, card);
        if (forCard.Count > 1)
            choice.Should().BeOfType<CastChoice.Ask>().Which.Options.Select(o => o.Id).Should().Equal(forCard.Select(o => o.Id));
        // The scripted player cast one half by its id at some point, and the engine took it.
        offered.Select(x => x.Command).OfType<CastSpellCommand>()
            .Should().Contain(c => c.CastOptionId == "split-left" || c.CastOptionId == "split-right");
    }
}
