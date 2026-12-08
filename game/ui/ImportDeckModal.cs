using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Session;
using Majik.Client.Ui.Decks;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Ui;

/// <summary>
/// Import a deck list (#185): paste it on the left, "Check list", and what was read and what keeps
/// it from being played shows on the right. "Use this deck" is on only for a list nothing refuses,
/// as it was checked: editing the text turns it off again. The check is
/// <see cref="DeckImport"/> (off the main thread); the words are <see cref="ImportReport"/>.
/// </summary>
public partial class ImportDeckModal : ModalShell
{
    /// <summary>Debug (gallery): the check a scripted screen shows instead of the engine's, so its
    /// picture does not change as cards are proved. Null = the engine's.</summary>
    public static Func<string, DeckImportResult>? ScriptedCheck { get; set; }

    private readonly VBoxContainer _report;
    private readonly Action<PlayableDeck> _used;
    private readonly MatchFormat _format;
    private Task<DeckImportResult>? _checking;
    private DeckImportResult? _result;
    private string _checkedText = "";

    /// <summary>The box the list is pasted into.</summary>
    public TextEdit TextBox { get; }

    public Button CheckButton { get; }

    public Button UseButton { get; }

    /// <summary>The text on screen has been checked and its report is shown.</summary>
    public bool Checked => _checking == null && _result != null && TextBox.Text == _checkedText;

    /// <summary>The report of the last check, in words (autoplay says why a list was refused).</summary>
    public ImportReport? Report => _result == null ? null : ImportReport.From(_result);

    /// <param name="format">The format the list is checked in (#183).</param>
    /// <param name="text">The text left from the last visit.</param>
    /// <param name="typed">Told every change of the text, so it is kept.</param>
    /// <param name="used">The player takes the checked deck.</param>
    public ImportDeckModal(Vector2 screen, MatchFormat format, string text, Action<string> typed, Action<PlayableDeck> used)
    {
        _used = used;
        _format = format;
        Set("Deck import", "Import a deck list", format == MatchFormat.Modern
            ? "Paste a list from MTGO, Moxfield or Archidekt, then check it."
            : $"Paste a list from MTGO, Moxfield or Archidekt, then check it for {format.Name}.");
        PanelWidth = Mathf.Min(Tokens.ImportWidth, screen.X - 64);
        var height = Mathf.Min(Tokens.ImportHeight, screen.Y - Tokens.ImportChrome);

        TextBox = new TextEdit
        {
            Text = text,
            PlaceholderText = "4 Lightning Bolt\n4 Goblin Guide\n...\n\nSideboard\n2 Smash to Smithereens",
            WrapMode = TextEdit.LineWrappingMode.Boundary,
        }.MinSize(Tokens.ImportBoxWidth, height).Expand(true, true);
        // A text box keeps Tab for itself; here it moves on, as everywhere else.
        TextBox.GuiInput += e =>
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Tab } tab) return;
            TextBox.AcceptEvent();
            (tab.ShiftPressed ? TextBox.FindPrevValidFocus() : TextBox.FindNextValidFocus())?.GrabFocus();
        };
        TextBox.TextChanged += () =>
        {
            typed(TextBox.Text);
            Enable();
        };

        _report = VBox(10).Expand();
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }
            .MinSize(0, height).Expand(true, true);
        scroll.AddChild(Margin(_report, 4, 0, 12, 0).Expand());
        Body.AddChild(HBox(16, TextBox, scroll));

        AddButton("Cancel", V.Secondary, Close);
        CheckButton = AddButton("Check list", V.Secondary, Check);
        UseButton = AddButton("Use this deck", V.Primary, Use);
        Say("The cards that were read and anything that stops the deck show here.");
        Enable();
    }

    public override void _Ready()
    {
        base._Ready();
        TextBox.CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>Check the text as it stands.</summary>
    public void Check()
    {
        if (_checking != null || string.IsNullOrWhiteSpace(TextBox.Text)) return;
        var text = _checkedText = TextBox.Text;
        var scripted = ScriptedCheck;
        var format = _format;
        _result = null;
        _checking = Task.Run(() => scripted?.Invoke(text) ?? DeckImport.Check(text, format));
        Say("Checking the list...");
        Enable();
    }

    private void Use()
    {
        if (!Checked || _result!.Deck is not { } deck) return;
        _used(deck);
        Close();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (_checking is not { IsCompleted: true } done) return;
        _checking = null;
        if (!done.IsCompletedSuccessfully)
        {
            GD.PushError($"[import] the list could not be checked: {done.Exception}");
            Say("The list could not be checked.");
        }
        else
        {
            _result = done.Result;
            Show(ImportReport.From(_result));
        }
        Enable();
    }

    private void Enable()
    {
        CheckButton.Disabled = _checking != null || string.IsNullOrWhiteSpace(TextBox.Text);
        UseButton.Disabled = !(Checked && _result!.Deck != null);
    }

    private void Clear()
    {
        foreach (var child in _report.GetChildren())
        {
            _report.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void Say(string line)
    {
        Clear();
        _report.AddChild(Label(line, V.Sub, wrap: true));
    }

    private void Show(ImportReport report)
    {
        Clear();
        var verdict = Label(report.Verdict, report.CanUse ? null : V.Warning, wrap: true);
        verdict.SetMeta("import_verdict", report.CanUse);
        _report.AddChild(VBox(4, Label(report.Counts, V.Muted), verdict));
        foreach (var section in report.Sections)
            _report.AddChild(VBox(2, Label(section.Heading, null, wrap: true), Label(section.Text, V.Sub, wrap: true)));
        foreach (var note in report.Notes) _report.AddChild(Label(note, V.Muted, wrap: true));
    }
}
