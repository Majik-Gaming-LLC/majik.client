using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Zones;

namespace Majik.Client.Session.Tests;

/// <summary>
/// A real "choose two" modal spell (CR 700.2) cast end to end through
/// <see cref="SimplePromptAnswerer"/>: Kozilek's Command. Since engine 32f9bc0a the modes arrive as
/// one ChoiceCommand prompt (PickN) with ModeOptions and MinModes = MaxModes = 2. Skipped while the
/// engine refuses the card: no "choose two" card can be cast in a player's game then.
/// </summary>
[Collection(EngineSessionCollection.Name)]
public sealed class MultiModeSpellTests
{
    private const string Command = "Kozilek's Command";

    [ProvedCardFact(Command, "Majik-Gaming/majik.client#248")]
    public async Task KozileksCommand_IsCastWithTwoModes_AndTheAnswerIsAccepted()
    {
        await using var game = PlacedGame.Start(
            [(Command, ZoneType.Hand), .. Enumerable.Repeat(("Wastes", ZoneType.Battlefield), 4)]);
        var player = new SimplePromptAnswerer(AnswerPolicy.Active);
        Guid? card = null;
        var modes = 0;

        while (true)
        {
            var m = game.Next();
            if (card != null && m.Model is PriorityPrompt && m.View.Stack.Count == 0) break;
            var command = player.Answer(m.Prompt, m.State);
            if (m.Model is PriorityPrompt p)
            {
                command = Intents.Pass();
                if (card == null)
                {
                    card = m.View.You.Hand.Single(c => c.Name == Command).InstanceId;
                    command = Intents.Cast(card.Value, p.OptionsFor(card.Value).FirstOrDefault()?.Id);
                }
            }
            else if (m.Prompt.ModeOptions is { Count: > 0 })
            {
                (m.Prompt.MinModes, m.Prompt.MaxModes).Should().Be((2, 2));
                m.Prompt.ModeOptions.Should().HaveCount(4);
                var chosen = command.Should().BeOfType<ChoiceCommand>().Subject.SelectedInstanceIds;
                chosen.Should().HaveCount(2).And.OnlyHaveUniqueItems().And.BeSubsetOf(m.Prompt.ChoiceOptions!.Select(o => o.Id));
                modes++;
            }
            await game.SubmitAsync(command);
        }

        modes.Should().Be(1, "both modes are chosen in one prompt");
        game.Session.GetState()!.Players.SelectMany(s => s.Graveyard.Cards).Select(c => c.InstanceId).Should().Contain(card!.Value);
    }
}
