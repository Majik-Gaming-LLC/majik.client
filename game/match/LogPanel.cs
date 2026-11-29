using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Match;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>The persistent game log at the far right, oldest at the top and newest at the
/// bottom (<see cref="LogSections"/>): each turn's header is a separator above its lines. It
/// follows new lines unless the player has scrolled up; then "New entries" jumps back down.</summary>
public partial class LogPanel : PanelContainer
{
    private const int ShownTurns = 12;
    private readonly RichTextLabel _text;
    private readonly Button _newEntries;
    private int _count = -1;

    /// <summary>The widen button: widen or narrow the column.</summary>
    public event Action? WidthToggled;

    private readonly Button _widen;

    /// <summary>Wide (the widen button pressed) or compact (board E's narrow column).</summary>
    public bool Wide
    {
        set
        {
            _widen.TooltipText = value ? "Narrow the log" : "Widen the log";
            _widen.Text = value ? "›‹" : "‹›";
        }
    }

    /// <summary>The pointer is over a linked line (a trigger's AbilityId), or left it (null).</summary>
    public event Action<Guid?>? LinkHovered;
    // False only after the player scrolls away from the newest line (wheel, drag, keys).
    private bool _following = true;

    public LogPanel()
    {
        ThemeTypeVariation = V.Log;
        _text = new RichTextLabel { BbcodeEnabled = true, SelectionEnabled = false, ScrollActive = true, ScrollFollowing = true, MetaUnderlined = false };
        _text.MetaHoverStarted += meta => LinkHovered?.Invoke(Guid.TryParse(meta.AsString(), out var id) ? id : null);
        _text.MetaHoverEnded += _ => LinkHovered?.Invoke(null);
        _text.SizeFlagsVertical = SizeFlags.ExpandFill;
        _text.AddThemeConstantOverride("line_separation", Tokens.LogLineGap);
        _newEntries = Button("New entries ↓", V.ChipSmall, JumpToEnd);
        _newEntries.Visible = false;
        _newEntries.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        var bar = _text.GetVScrollBar();
        bar.ValueChanged += _ =>
        {
            if (!AtEnd) return;
            _following = true;
            _newEntries.Visible = false;
        };
        bar.Scrolling += () => _following = AtEnd;
        _text.GuiInput += e =>
        {
            if (e is InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } or InputEventKey or InputEventPanGesture)
                Callable.From(() => _following = AtEnd).CallDeferred();
        };
        _widen = Button("‹›", V.Icon, () => WidthToggled?.Invoke());
        _widen.TooltipText = "Widen the log";
        _widen.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
        var title = Label("Log", V.Eyebrow);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        AddChild(VBox(8, HBox(4, title, _widen), _text, _newEntries));
    }

    private bool AtEnd
    {
        get
        {
            var bar = _text.GetVScrollBar();
            return bar.Value + bar.Page >= bar.MaxValue - 4;
        }
    }

    private void JumpToEnd()
    {
        _text.ScrollToLine(Math.Max(0, _text.GetLineCount() - 1));
        _text.ScrollFollowing = true;
        _following = true;
        _newEntries.Visible = false;
    }

    public void Render(IReadOnlyList<LogEntry> log, string you, string bot)
    {
        if (log.Count == _count) return;
        _count = log.Count;
        var keep = _text.GetVScrollBar().Value;
        var lines = new List<string>();
        foreach (var section in LogSections.Of(log, ShownTurns))
        {
            if (section.Header != null)
            {
                var header = Colour(Colour(Escape(section.Header).Replace("You's turn", "Your turn"), bot, Tokens.BotName), you, Tokens.YouName);
                lines.Add($"[font_size={Tokens.FontSmall}][color=#{Tokens.TextFaint.ToHtml(false)}]{header}[/color][/font_size]");
            }
            foreach (var e in section.Lines)
            {
                var text = Escape(e.Text);
                if (e.EventType == "PromptDefect") text = $"[color=#{Tokens.Danger.ToHtml(false)}]{text}[/color]";
                text = Colour(text, bot, Tokens.BotName);
                text = Colour(text, you, Tokens.YouName);
                text = ManaBbcode.Pips(text);
                lines.Add(e.Link is Guid link ? $"[url={link}]{text}[/url]" : text);
            }
        }
        // Entries are short paragraphs with a small gap between them (mockup log).
        _text.Text = string.Join($"\n[font_size={Tokens.LogEntryGap}] [/font_size]\n", lines);
        if (_following) _text.ScrollFollowing = true;
        else
        {
            // The player scrolled up to read: stay there, and offer the way back down.
            _text.ScrollFollowing = false;
            Callable.From(() => _text.GetVScrollBar().Value = keep).CallDeferred();
            _newEntries.Visible = true;
        }
    }

    private static string Escape(string s) => s.Replace("[", "[lb]");

    private static string Colour(string text, string name, Color colour) =>
        string.IsNullOrEmpty(name) ? text : text.Replace(name, $"[color=#{colour.ToHtml(false)}]{name}[/color]");
}

/// <summary>The enlarged card on hover, at the left.</summary>
public partial class PreviewPanel : Control
{
    private readonly CardNode _card = new() { MouseFilter = MouseFilterEnum.Ignore, Visible = false, Preview = true };
    private readonly Label _hint;

    public PreviewPanel()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_card);
        _card.FrameHeightChanged += () => Callable.From(Layout).CallDeferred();
        _hint = Label("Hover any card to enlarge it", V.Muted, HorizontalAlignment.Center, wrap: true);
        AddChild(_hint);
        _note.Visible = false;
        AddChild(_note);
        Resized += Layout;
    }

    /// <summary>The card the preview shows (what an arrow must not cross).</summary>
    public Control Card => _card;

    /// <summary>Where the preview's visible text sits (the hint, the note under the card), global rects.</summary>
    public IEnumerable<Rect2> TextRects => new[] { _hint, _note }.Where(l => l.Visible).Select(l => l.GetGlobalRect());

    /// <summary>What the preview shows changed (its text may have moved).</summary>
    public event Action? Changed;

    /// <summary>The name the preview shows now, null when it shows none (scenario state).</summary>
    public string? ShownName => _card.Visible ? _card.Face.Name : null;

    public void Show(Majik.Client.Ui.Board.CardFace? face)
    {
        // A face-down permanent: its controller looks at the real card (CR 708.6); anyone else
        // sees the back and what it is (a 2/2 creature), never more.
        _note.Visible = face is { IsFaceDown: true };
        _note.Text = face?.Peek != null ? "Face-down: only you can see this" : "Face-down permanent: a creature with no name";
        if (face?.Peek is { } peek) face = peek;
        // An ability on the stack: its source card in full (the stack entry carries no ability
        // text of its own), and what is on the stack under it.
        // An ability on the stack: with its text, the ability itself over its card (all of the
        // text); without, its source card in full.
        _card.AbilityTextLines = 12;
        if (face?.Source is { } source)
        {
            _note.Visible = true;
            _note.Text = $"On the stack: {face.Name} ({face.TypeLine.ToLowerInvariant()})";
            if (face.RulesText.Length == 0) face = source;
        }
        if (face == null || (face.IsHidden && !face.IsFaceDown))
        {
            _card.Visible = false;
            _hint.Visible = true;
            _note.Visible = false;
            Changed?.Invoke();
            return;
        }
        // The frame may grow downward to the panel's room (canonical pixels at the preview's width).
        var w0 = Mathf.Min(Size.X, Tokens.CardPreview.X);
        var room0 = Size.Y - 8 - (_note.Visible ? 46 : 0);
        _card.PreviewMaxHeight = w0 > 0 ? room0 * CardNode.Canonical.X / w0 : CardNode.Canonical.Y;
        _card.SetFace(face);
        _card.SetLook(Majik.Client.Ui.Board.CardGlow.None, false);
        // Current values that differ from the printed card (the plaque shows the current P/T).
        if (!_note.Visible && face.PrintedPowerToughness is { } printed && face.PowerToughness is { } now && printed != now)
        {
            _note.Visible = true;
            _note.Text = $"Now {now} (printed {printed})";
        }
        _card.Visible = true;
        _hint.Visible = false;
        Layout();
        Changed?.Invoke();
    }

    private readonly Label _note = Label("", V.Small, HorizontalAlignment.Center, wrap: true);

    private void Layout()
    {
        var w = Mathf.Min(Size.X, Tokens.CardPreview.X);
        var h = w * _card.FrameHeight / CardNode.Canonical.X;
        var room = Size.Y - 8 - (_note.Visible ? 46 : 0);
        if (h > room)
        {
            h = room;
            w = h * CardNode.Canonical.X / _card.FrameHeight;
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
