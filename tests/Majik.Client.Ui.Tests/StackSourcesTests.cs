using Majik.Client.Presentation.Match;
using Majik.Client.Ui.Board;

namespace Majik.Client.Ui.Tests;

public sealed class StackSourcesTests
{
    private static StackItemView Entry(Guid? source) =>
        new(Guid.NewGuid(), "ActivatedAbility", Make.Me, "Grist ability", false, [], SourceCardId: source);

    [Fact]
    public void TwoEntriesFromOneSource_DoNotThrow_AndTheFirstStandsForTheCard()
    {
        // CR 113.2c, 405: one permanent can have several abilities on the stack at once.
        var grist = Guid.NewGuid();
        var first = Entry(grist);
        var second = Entry(grist);
        var other = Entry(Guid.NewGuid());

        var bySource = StackSources.FirstBySource([first, second, other], e => e.SourceCardId);

        bySource.Should().HaveCount(2);
        bySource[grist].Should().BeSameAs(first);
    }

    [Fact]
    public void EntriesWithoutASource_AreLeftOut()
    {
        StackSources.FirstBySource([Entry(null), Entry(null)], e => e.SourceCardId).Should().BeEmpty();
    }
}
