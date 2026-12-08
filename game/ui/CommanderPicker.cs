using Godot;
using Majik.Client.Game.Table.Prompts;
using Majik.Client.Game.Theme;
using Majik.Client.Session;
using Majik.Client.Ui.Decks;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Ui;

/// <summary>
/// A deck's commander (#186), shown first wherever the deck is: its names and colour identity and,
/// under them, every legendary card of the list as a button that marks or unmarks it. The words
/// are <see cref="CommanderCopy"/>; whether the marks are legal is the engine's check, which the
/// owner of this block runs again after each click.
/// </summary>
public partial class CommanderPicker : VBoxContainer
{
    private readonly List<Button> _cards = new();

    /// <param name="mark">The player marked these.</param>
    public CommanderPicker(DeckImportResult deck, Action<IReadOnlyList<string>, string> mark)
    {
        AddThemeConstantOverride("separation", 6);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(Label(CommanderCopy.Heading(deck), null, wrap: true));
        if (deck.Commanders.Count > 0)
        {
            var names = Label(CommanderCopy.Names(deck), V.DeckName, wrap: true);
            names.SetMeta("commander_names", CommanderCopy.Names(deck));
            AddChild(names);
            var pips = new ManaPips { PipSize = Tokens.DeckPip };
            pips.SetCost(CommanderCopy.Pips(deck.CommanderColours));
            pips.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            AddChild(HBox(10, Label("Colour identity", V.Muted), pips));
        }
        if (deck.Candidates.Count == 0) return;
        AddChild(Label(CommanderCopy.HowToMark, V.Muted, wrap: true));
        var flow = new HFlowContainer().Expand();
        flow.AddThemeConstantOverride("h_separation", 8);
        flow.AddThemeConstantOverride("v_separation", 8);
        foreach (var card in deck.Candidates)
        {
            var name = card.Name;
            var button = Button(name, V.Chip, () => mark(CommanderCopy.Toggle(deck.Commanders, name), name), 44);
            button.ToggleMode = true;
            button.SetPressedNoSignal(deck.Commanders.Any(c => c.Name == name));
            button.SetMeta(ModalController.AnswerMeta, $"commander:{name}");
            _cards.Add(button);
            flow.AddChild(button);
        }
        AddChild(flow);
    }

    /// <summary>No second click while the last one is being checked.</summary>
    public void Busy()
    {
        foreach (var b in _cards) b.Disabled = true;
    }

    /// <summary>Put the keyboard focus back on a card after the block was built again.</summary>
    public void FocusCard(string name) =>
        _cards.FirstOrDefault(b => (string)b.GetMeta(ModalController.AnswerMeta) == $"commander:{name}")
            ?.CallDeferred(Control.MethodName.GrabFocus);
}
