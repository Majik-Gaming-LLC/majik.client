using Majik.Client.Ui.Layout;
using Majik.Client.Ui.Scenario;

namespace Majik.Client.Ui.Tests;

public class ScenarioSelectorTests
{
    private static readonly Guid BoltId = Guid.NewGuid();

    private static ScreenNode Card(int h, string name, string zone, float x, Guid? id = null, string owner = "you", bool visible = true) =>
        new(h, ScreenNodeKind.Card, name) { Zone = zone, Owner = owner, Id = id ?? Guid.NewGuid(), Rect = new Box(x, 100, 80, 110), Visible = visible };

    private static readonly IReadOnlyList<ScreenNode> Screen =
    [
        Card(1, "Mountain", "hand", 300),
        Card(2, "Lightning Bolt", "hand", 100, BoltId),
        Card(3, "Mountain", "hand", 200),
        Card(4, "Goblin Guide", "battlefield", 400, owner: "opponent"),
        Card(5, "Mountain", "battlefield", 500),
        Card(9, "Ghost", "hand", 50, visible: false),
        new(6, ScreenNodeKind.Button, "Pass") { Role = "primary", Visible = true, Enabled = true },
        new(7, ScreenNodeKind.Button, "Cancel") { Role = "cancel", Visible = true, Enabled = true },
        new(8, ScreenNodeKind.Plate, "Bot") { Owner = "opponent", Visible = true },
        new(10, ScreenNodeKind.Row, "Destroy target artifact") { Tag = "mode:2", Visible = true },
    ];

    private static int Pick(Selector s) => SelectorResolver.Resolve(s, Screen).Handle;

    [Fact]
    public void ByName_TakesTheLeftmostFirst() => Pick(new Selector { Name = "Mountain", Zone = "hand" }).Should().Be(3);

    [Fact]
    public void ByNameAndIndex_CountsLeftToRight() => Pick(new Selector { Name = "mountain", Zone = "hand", Index = 1 }).Should().Be(1);

    [Fact]
    public void ByName_WithoutZone_PrefersNothing_ButOrdersByZoneThenX() =>
        Pick(new Selector { Name = "Mountain", Index = 2 }).Should().Be(5);

    [Fact]
    public void ById() => Pick(new Selector { Id = BoltId }).Should().Be(2);

    [Fact]
    public void ByZoneAndPosition() => Pick(new Selector { Zone = "hand", Position = 0 }).Should().Be(2);

    [Fact]
    public void ByOwner() => Pick(new Selector { Zone = "battlefield", Owner = "opponent", Position = 0 }).Should().Be(4);

    [Fact]
    public void ByButtonLabel_AndRole()
    {
        Pick(new Selector { Button = "cancel" }).Should().Be(7);
        Pick(new Selector { Role = "primary" }).Should().Be(6);
    }

    [Fact]
    public void ByButtonLabel_IgnoresTheKeyHint() =>
        SelectorResolver.Resolve(new Selector { Button = "Pay automatically" },
            [new ScreenNode(1, ScreenNodeKind.Button, "Pay automatically  ·  Space") { Visible = true }]).Handle.Should().Be(1);

    [Fact]
    public void ByButtonLabel_AndOwner_PicksThatPlayersPile()
    {
        ScreenNode Pile(int h, string owner) => new(h, ScreenNodeKind.Button, "Grave") { Owner = owner, Visible = true, Enabled = true };
        SelectorResolver.Resolve(new Selector { Button = "Grave", Owner = "you" }, [Pile(1, "opponent"), Pile(2, "you")]).Handle.Should().Be(2);
        SelectorResolver.Resolve(new Selector { Button = "Grave", Owner = "opponent" }, [Pile(1, "opponent"), Pile(2, "you")]).Handle.Should().Be(1);
    }

    [Fact]
    public void ByPlate_AndTag()
    {
        Pick(new Selector { Plate = "opponent" }).Should().Be(8);
        Pick(new Selector { Tag = "mode:2" }).Should().Be(10);
    }

    [Fact]
    public void HiddenNodes_AreNotMatched() =>
        FluentActions.Invoking(() => Pick(new Selector { Name = "Ghost" })).Should().Throw<SelectorException>();

    [Fact]
    public void NoMatch_ListsWhatIsOnScreen() =>
        FluentActions.Invoking(() => Pick(new Selector { Name = "Shock" })).Should().Throw<SelectorException>()
            .Which.Message.Should().Contain("card \"Shock\"").And.Contain("Lightning Bolt").And.Contain("[Pass]").And.NotContain("Ghost");

    [Fact]
    public void IndexPastTheEnd_SaysHowManyThereAre() =>
        FluentActions.Invoking(() => Pick(new Selector { Name = "Mountain", Zone = "hand", Index = 5 })).Should().Throw<SelectorException>()
            .Which.Message.Should().Contain("2 match");

    [Fact]
    public void Describe_ReadsLikeASentence() =>
        new Selector { Name = "Mountain", Zone = "hand", Index = 1 }.ToString().Should().Be("card \"Mountain\" #1 in hand");
}
