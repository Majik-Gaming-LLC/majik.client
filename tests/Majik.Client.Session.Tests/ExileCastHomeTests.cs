using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;

namespace Majik.Client.Session.Tests;

/// <summary>#153 with the real engine: Bonecrusher Giant cast as its adventure goes to exile and may
/// be cast from there (CR 715.3d). Whenever the priority prompt offers it, it must have a clickable
/// home (your lit Exile pile and the fan it opens into), and the engine must accept the cast from
/// there.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class ExileCastHomeTests
{
    [Fact]
    public async Task ACardCastableFromExile_HasALitPileHome_AndIsCastFromThere()
    {
        var deck = Enumerable.Repeat("Bonecrusher Giant", 24).Concat(Enumerable.Repeat("Mountain", 36)).ToList();
        var offered = new List<PickHome>();
        var unhomed = new List<string>();
        var cast = 0;
        for (var seed = 1; seed <= 6 && cast == 0; seed++)
        {
            var s = seed;
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Prowess", "Burn", seed, MaxTurns: 12),
                new SimplePromptAnswerer(AnswerPolicy.Thorough),
                answeredWithState: (prompt, command, state) =>
                {
                    var model = PromptClassifier.Classify(prompt);
                    var view = MatchViewBuilder.Build(state, prompt.PlayerId, model);
                    foreach (var h in PickHomes.Unhomed(model, view))
                        unhomed.Add($"seed {s}: {model.GetType().Name} \"{prompt.Label}\" candidate {view.FindCard(h.Id)?.Name ?? h.Id.ToString()}");
                    if (model is not PriorityPrompt) return;
                    offered.AddRange(PickHomes.InPile(model, view, view.You.Id, PickHomes.Exile).Select(id => PickHomes.HomeOf(id, model, view)));
                    if (command is CastSpellCommand c && view.You.Exile.Any(x => x.InstanceId == c.CardInstanceId)) cast++;
                },
                hooks: new SessionTestHooks(DeckCards: Seat.Cards(deck)));
        }

        unhomed.Should().BeEmpty("every legal candidate needs a clickable home on screen");
        offered.Should().NotBeEmpty("a Giant goes on its adventure within 6 seeds")
            .And.OnlyContain(h => h.Kind == PickHomeKind.Pile && h.Zone == PickHomes.Exile);
        cast.Should().BePositive("the Giant is cast from exile within 6 seeds");
    }
}
