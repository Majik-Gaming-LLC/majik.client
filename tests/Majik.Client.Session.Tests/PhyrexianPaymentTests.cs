using Majik.Client.Session.Scripting;
using Majik.Core.Api.Commands;
using Majik.Core.Api.Dtos;

namespace Majik.Client.Session.Tests;

/// <summary>CR 107.4f, engine #4042: auto-pay never spends life, so a Phyrexian pip the deck's
/// mana cannot pay (Prowess's Mutagenic Growth, {G/P}, in a red deck) is paid only when the
/// client names it. The scripted player pays a cost of Phyrexian pips only with life; the engine
/// accepts it (the runner fails on any refused answer).</summary>
[Collection(EngineSessionCollection.Name)]
[Trait("Category", "FullGame")]
public sealed class PhyrexianPaymentTests
{
    [Fact]
    public async Task MutagenicGrowth_IsPaidWithLife_AndTheEngineAcceptsIt()
    {
        var paid = new List<(PromptDto Prompt, ChooseManaCommand Command)>();
        for (var seed = 1; seed <= 12 && paid.Count == 0; seed++)
        {
            await FullGameRunner.PlayAsync(new LocalGameOptions("Scripted human", "Prowess", "Burn", seed),
                new SimplePromptAnswerer(AnswerPolicy.Active),
                (prompt, command) =>
                {
                    if (command is ChooseManaCommand { PhyrexianLifePips.Count: > 0 } c) paid.Add((prompt, c));
                });
        }

        paid.Should().NotBeEmpty("an active Prowess game casts Mutagenic Growth within 12 seeds");
        var (p, cmd) = paid[0];
        p.ManaPayment!.PhyrexianPips.Should().Equal("{G/P}");
        p.ManaPayment.AutoPayAvailable.Should().BeFalse("a red deck's mana cannot pay {G/P}");
        cmd.PhyrexianLifePips.Should().Equal(0);
        cmd.SourceInstanceIds.Should().BeEmpty();
    }
}
