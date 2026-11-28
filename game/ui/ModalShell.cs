using Godot;
using Majik.Client.Game.Theme;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Ui;

/// <summary>
/// The modal shell: a scrim over the screen and one glass panel holding an eyebrow, a title,
/// a sub line, a body and a row of buttons (Modal.dc.html). Used for choices over hidden or
/// off-board cards and for settings, the deck list and the log. Clicks never fall through.
/// </summary>
public partial class ModalShell : Control
{
    private readonly Label _eyebrow;
    private readonly Label _title;
    private readonly Label _sub;
    private readonly HBoxContainer _buttons;
    private readonly PanelContainer _panel;

    public override void _Ready() => Majik.Client.Game.Debug.MotionTrace.Mark("modal-open", _panel, _title.Text);

    public ModalShell()
    {
        this.Full();
        MouseFilter = MouseFilterEnum.Stop;
        var scrim = _scrim = new ColorRect { Color = Tokens.Scrim, MouseFilter = MouseFilterEnum.Ignore }.Full();
        AddChild(scrim);

        Body = VBox(12);
        _eyebrow = Label("", V.Eyebrow);
        _title = Label("", V.ModalTitle, wrap: true);
        _sub = Label("", V.Sub, wrap: true);
        _buttons = HBox(12);
        _buttons.Alignment = BoxContainer.AlignmentMode.Center;
        var content = VBox(8, _eyebrow, _title, _sub, Body, _buttons);
        content.GetChild<Control>(4).SizeFlagsVertical = SizeFlags.ShrinkEnd;
        Body.SizeFlagsVertical = SizeFlags.ExpandFill;
        _panel = Panel(V.Glass, content);

        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore }.Full();
        center.AddChild(_panel);
        AddChild(center);
    }

    private readonly ColorRect _scrim;

    /// <summary>A full sheet (the opening hand): a near-opaque scrim and a panel across the window.</summary>
    public bool Sheet
    {
        set
        {
            _scrim.Color = value ? Tokens.SheetScrim : Tokens.Scrim;
            if (value) PanelWidth = Mathf.Min(1360, GetViewportRect().Size.X - 48);
        }
    }

    /// <summary>Where the modal's own content goes.</summary>
    public VBoxContainer Body { get; }

    /// <summary>The panel's width (its height follows its content).</summary>
    public float PanelWidth
    {
        get => _panel.CustomMinimumSize.X;
        set => _panel.CustomMinimumSize = new Vector2(value, _panel.CustomMinimumSize.Y);
    }

    public ModalShell Set(string eyebrow, string title, string sub = "")
    {
        _eyebrow.Text = eyebrow;
        _eyebrow.Visible = eyebrow.Length > 0;
        _title.Text = title;
        _sub.Text = sub;
        _sub.Visible = sub.Length > 0;
        return this;
    }

    public void ClearButtons()
    {
        foreach (var child in _buttons.GetChildren()) child.QueueFree();
    }

    public Button AddButton(string text, string variation, Action onPressed)
    {
        var b = Button(text, variation, onPressed, variation == V.Primary ? 56 : 52);
        b.CustomMinimumSize = new Vector2(Mathf.Max(b.CustomMinimumSize.X, 160), b.CustomMinimumSize.Y);
        _buttons.AddChild(b);
        return b;
    }

    public void ClearBody()
    {
        foreach (var child in Body.GetChildren()) child.QueueFree();
    }

    /// <summary>Focus the first button so Enter answers the modal.</summary>
    /// <summary>The focusable controls of the modal, in tree order (body rows and tiles, then buttons).</summary>
    private List<Control> Focusables() => FindChildren("*", nameof(Control), true, false).OfType<Control>()
        .Where(c => c.FocusMode == FocusModeEnum.All && c.IsVisibleInTree() && c is not BaseButton { Disabled: true } && !Freed(c))
        .ToList();

    private bool Freed(Node n)
    {
        for (var x = n; x != null && x != this; x = x.GetParent())
            if (x.IsQueuedForDeletion()) return true;
        return false;
    }

    /// <summary>Where focus was before a rebuild (index among the focusables), or -1.</summary>
    public int FocusIndex()
    {
        if (GetViewport()?.GuiGetFocusOwner() is not { } owner || !IsAncestorOf(owner)) return -1;
        return FindChildren("*", nameof(Control), true, false).OfType<Control>()
            .Where(c => c.FocusMode == FocusModeEnum.All && c.IsVisibleInTree() && c is not BaseButton { Disabled: true })
            .ToList().IndexOf(owner);
    }

    /// <summary>Keep keyboard focus inside the modal after it is built or rebuilt: back on the
    /// control at <paramref name="index"/> when there was one, else the first enabled button,
    /// else the first focusable row or tile.</summary>
    public void EnsureFocus(int index = -1) => Callable.From(() =>
    {
        if (!IsInsideTree() || IsQueuedForDeletion()) return;
        if (GetViewport().GuiGetFocusOwner() is { } owner && IsAncestorOf(owner) && !Freed(owner)) return;
        var all = Focusables();
        var target = index >= 0 && index < all.Count ? all[index]
            : _buttons.GetChildren().OfType<Button>().FirstOrDefault(b => !b.Disabled && b.Visible && !b.IsQueuedForDeletion())
              ?? all.FirstOrDefault();
        target?.GrabFocus();
    }).CallDeferred();

    /// <summary>Tab wrapped out of the modal: back to its first focusable control (its last for
    /// Shift+Tab), so keyboard focus stays inside an open modal.</summary>
    public void FocusWrap(bool forward)
    {
        var all = Focusables();
        if (all.Count == 0) return;
        (forward ? all[0] : all[^1]).GrabFocus();
    }

    public void FocusFirstButton()
    {
        foreach (var child in _buttons.GetChildren())
            if (child is Button { Disabled: false } b && !b.IsQueuedForDeletion())
            {
                b.CallDeferred(Control.MethodName.GrabFocus);
                return;
            }
    }
}
