using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Match;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>The persistent game log at the far right, newest first. Bookkeeping lines (steps,
/// phases) are left out; player names are coloured.</summary>
public partial class LogPanel : PanelContainer
{
    private const int Shown = 80;
    private readonly RichTextLabel _text;
    private int _count = -1;

    public LogPanel()
    {
        ThemeTypeVariation = V.Log;
        _text = new RichTextLabel { BbcodeEnabled = true, SelectionEnabled = false, ScrollActive = true };
        _text.SizeFlagsVertical = SizeFlags.ExpandFill;
        _text.AddThemeConstantOverride("line_separation", 6);
        AddChild(VBox(8, Label("Log", V.Eyebrow), _text));
    }

    public void Render(IReadOnlyList<LogEntry> log, string you, string bot)
    {
        if (log.Count == _count) return;
        _count = log.Count;
        var lines = new List<string>(Shown);
        for (var i = log.Count - 1; i >= 0 && lines.Count < Shown; i--)
        {
            var e = log[i];
            if (e.IsMinor) continue;
            var text = Escape(e.Text).Replace("You's turn", "Your turn");
            if (e.EventType == "TurnStartedEvent") text = $"[color=#{Tokens.TextFaint.ToHtml(false)}]{text}[/color]";
            else if (e.EventType == "PromptDefect") text = $"[color=#{Tokens.Danger.ToHtml(false)}]{text}[/color]";
            text = Colour(text, bot, Tokens.BotName);
            text = Colour(text, you, Tokens.YouName);
            text = ManaBbcode.Pips(text);
            lines.Add(text);
        }
        _text.Text = string.Join("\n", lines);
    }

    private static string Escape(string s) => s.Replace("[", "[lb]");

    private static string Colour(string text, string name, Color colour) =>
        string.IsNullOrEmpty(name) ? text : text.Replace(name, $"[color=#{colour.ToHtml(false)}]{name}[/color]");
}

/// <summary>The enlarged card on hover, at the left.</summary>
public partial class PreviewPanel : Control
{
    private readonly CardNode _card = new() { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
    private readonly Label _hint;

    public PreviewPanel()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_card);
        _hint = Label("Hover any card to enlarge it", V.Muted, HorizontalAlignment.Center, wrap: true);
        AddChild(_hint);
        _note.Visible = false;
        AddChild(_note);
        Resized += Layout;
    }

    public void Show(Majik.Client.Ui.Board.CardFace? face)
    {
        // A face-down permanent: its controller looks at the real card (CR 708.6); anyone else
        // sees the back and what it is (a 2/2 creature), never more.
        _note.Visible = face is { IsFaceDown: true };
        _note.Text = face?.Peek != null ? "Face-down: only you can see this" : "Face-down permanent: a creature with no name";
        if (face?.Peek is { } peek) face = peek;
        if (face == null || (face.IsHidden && !face.IsFaceDown))
        {
            _card.Visible = false;
            _hint.Visible = true;
            _note.Visible = false;
            return;
        }
        _card.SetFace(face);
        _card.SetLook(Majik.Client.Ui.Board.CardGlow.None, false);
        _card.Visible = true;
        _hint.Visible = false;
        Layout();
    }

    private readonly Label _note = Label("", V.Small, HorizontalAlignment.Center, wrap: true);

    private void Layout()
    {
        var w = Mathf.Min(Size.X, Tokens.CardPreview.X);
        var h = w * CardNode.Canonical.Y / CardNode.Canonical.X;
        var room = Size.Y - 8 - (_note.Visible ? 46 : 0);
        if (h > room)
        {
            h = room;
            w = h * CardNode.Canonical.X / CardNode.Canonical.Y;
        }
        var x = (Size.X - w) / 2;
        var y = Mathf.Max(0, (Size.Y - h) / 2);
        _card.MoveTo(new Majik.Client.Ui.Layout.Placement(new Majik.Client.Ui.Layout.Box(x, y, w, h), 0, 0), false);
        // Under the card (two lines fit in the narrow column), else over its bottom edge.
        _note.Size = new Vector2(Size.X, 40);
        _note.Position = new Vector2(0, Mathf.Min(y + h + 6, Size.Y - 40));
        _hint.Position = new Vector2(0, y + h / 2 - 10);
        _hint.Size = new Vector2(Size.X, 20);
    }
}
