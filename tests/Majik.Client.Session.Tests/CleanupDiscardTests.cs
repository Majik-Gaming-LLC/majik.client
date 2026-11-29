using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Client.Ui.Interaction;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>
/// The cleanup discard (CR 514.1, engine #3714) in a real game: a passive scripted human never
/// plays a land, so its hand is over seven at its own cleanup. The engine asks with a PickN choice
/// over the hand ("Discard N card(s) (maximum hand size 7)"); the client picks it in the hand
/// (<see cref="HandPick"/>) and the answer is accepted.
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class CleanupDiscardTests
{
    [Fact]
    public async Task OverSeven_AtCleanup_IsAPickNOverTheHand_AnsweredInTheHand()
    {
        var asked = new List<(PromptDto Prompt, ChoiceCommand Command)>();
        await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Prowess", "Burn", 1, MaxTurns: 6),
            new SimplePromptAnswerer(AnswerPolicy.Passive),
            (prompt, command) =>
            {
                if (prompt.Label?.StartsWith("Discard", StringComparison.Ordinal) == true && command is ChoiceCommand choice) asked.Add((prompt, choice));
            });

        asked.Should().NotBeEmpty("a passive player's hand is over seven at its first cleanup after drawing");
        var (p, c) = asked[0];
        p.ExpectedKinds.Should().Equal("ChoiceCommand");
        p.ChoiceView.Should().NotBeNull();
        p.ChoiceView!.Kind.Should().Be("PickN");
        p.ChoiceView.Min.Should().Be(p.ChoiceView.Max).And.BePositive();
        p.Label.Should().MatchRegex(@"^Discard \d+ cards? \(maximum hand size 7\)$");
        var model = PromptClassifier.Classify(p).Should().BeOfType<ChoicePrompt>().Subject;
        model.Options.Should().HaveCount(p.Candidates!.Count).And.OnlyContain(o => o.Kind == "Card");
        HandPick.Applies(model, p.Candidates.Select(x => x.InstanceId)).Should().BeTrue();
        HandPick.Verb(model).Should().Be("Discard");
        c.SelectedInstanceIds.Should().HaveCount(p.ChoiceView.Min).And.OnlyHaveUniqueItems();
    }
}
