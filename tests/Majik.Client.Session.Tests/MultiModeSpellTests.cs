using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>
/// A real "choose two" modal spell cast end to end through <see cref="SimplePromptAnswerer"/>:
/// EldraziRamp runs four Kozilek's Command ("Choose two", CR 700.2). Since engine 32f9bc0a the
/// modes arrive as one ChoiceCommand prompt (PickN) with ModeOptions and MinModes = MaxModes = 2.
/// </summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class MultiModeSpellTests
{
    [Fact]
    public async Task KozileksCommand_IsCastWithTwoModes_AndTheAnswerIsAccepted()
    {
        var answers = new List<(PromptDto Prompt, ChoiceCommand Command)>();
        for (var seed = 1; seed <= 12 && answers.Count == 0; seed++)
        {
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "EldraziRamp", "Burn", seed),
                new SimplePromptAnswerer(AnswerPolicy.Active),
                (prompt, command) =>
                {
                    if (prompt.ModeOptions is { Count: > 0 } && command is ChoiceCommand choice) answers.Add((prompt, choice));
                });
        }

        answers.Should().NotBeEmpty("an active EldraziRamp game casts Kozilek's Command within 12 seeds");
        var (p, c) = answers[0];
        (p.MinModes, p.MaxModes).Should().Be((2, 2));
        p.ModeOptions!.Should().HaveCount(4);
        c.SelectedInstanceIds.Should().HaveCount(2).And.OnlyHaveUniqueItems();
        c.SelectedInstanceIds.Should().BeSubsetOf(p.ChoiceOptions!.Select(o => o.Id));
    }
}
