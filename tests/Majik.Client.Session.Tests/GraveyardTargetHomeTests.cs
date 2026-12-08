using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>#92 with the real engine: Agatha's Soul Cauldron ("{T}: Exile target card from a
/// graveyard") against Burn. The bot's spells fill its graveyard; the scripted human activates the
/// Cauldron, and the engine's targets prompt offers cards in the bot's graveyard. Each of them must
/// have a clickable home: the bot's lit Grave pile (<see cref="PickHomes"/>), and every candidate of
/// every prompt of the game must have one.</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class GraveyardTargetHomeTests
{
    [Fact]
    public async Task CauldronTargetInTheBotsGraveyard_HasALitPileHome()
    {
        var deck = Enumerable.Repeat("Agatha's Soul Cauldron", 4).Concat(Enumerable.Repeat("Swamp", 56)).ToList();
        var inTheirGrave = new List<(TargetsPrompt Prompt, PickHome Home)>();
        var unhomed = new List<string>();
        for (var seed = 1; seed <= 6 && inTheirGrave.Count == 0; seed++)
        {
            var s = seed;
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Yawg", "Burn", seed, MaxTurns: 12),
                new SimplePromptAnswerer(AnswerPolicy.Thorough),
                answeredWithState: (prompt, _, state) =>
                {
                    var model = PromptClassifier.Classify(prompt);
                    var view = MatchViewBuilder.Build(state, prompt.PlayerId, model);
                    foreach (var h in PickHomes.Unhomed(model, view))
                        unhomed.Add($"seed {s}: {model.GetType().Name} \"{prompt.Label}\" candidate {view.FindCard(h.Id)?.Name ?? h.Id.ToString()}");
                    if (model is not TargetsPrompt t) return;
                    foreach (var id in t.CandidateIds)
                        if (view.Opponent.Graveyard.Any(c => c.InstanceId == id))
                            inTheirGrave.Add((t, PickHomes.HomeOf(id, t, view)));
                },
                hooks: new SessionTestHooks(DeckCards: Seat.Cards(deck)));
        }

        unhomed.Should().BeEmpty("every legal candidate needs a clickable home on screen");
        inTheirGrave.Should().NotBeEmpty("a Cauldron game against Burn targets a card in the bot's graveyard within 6 seeds");
        inTheirGrave.Should().OnlyContain(x => x.Home.Kind == PickHomeKind.Pile && x.Home.Zone == PickHomes.Graveyard
            && x.Home.OwnerId != x.Prompt.PlayerId);
    }
}
