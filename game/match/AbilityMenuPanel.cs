using Godot;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Table.Prompts;
using Majik.Client.Ui.Interaction;
using Majik.Client.Ui.Layout;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>
/// A permanent's ability menu (#114), on the modal layer: a panel of <see cref="AbilityRowButton"/>s
/// placed beside the clicked card by <see cref="MenuPlacement"/> (its right side first, flipped or
/// moved to stay on screen). Hover highlights a row; a click, Enter / Space or the row's number key
/// (1-9) activates it; Esc or a click outside closes the menu and nothing happens. Greyed rows
/// can't be picked. The layer under the panel catches the outside click (it is not passed on).
/// </summary>
public partial class AbilityMenuPanel : Control
{
    private readonly PanelContainer _panel;
    private readonly VBoxContainer _rows;
    private readonly Func<Rect2> _anchor;
    private readonly Action<AbilityMenuRow> _pick;
    private bool _closed;

    /// <param name="anchor">The clicked card as drawn, in this layer's coordinates.</param>
    /// <param name="pick">Called with an enabled row the player picked (the menu is closed first).</param>
    public AbilityMenuPanel(IReadOnlyList<AbilityMenuRow> rows, Func<Rect2> anchor, Action<AbilityMenuRow> pick)
    {
        _anchor = anchor;
        _pick = pick;
        MouseFilter = MouseFilterEnum.Stop;
        SetAnchorsPreset(LayoutPreset.FullRect);
        _panel = new PanelContainer { ThemeTypeVariation = V.MenuPanel, MouseFilter = MouseFilterEnum.Stop };
        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 4);
        foreach (var row in rows)
        {
            var r = row;
            _rows.AddChild(ModalController.Tagged(new AbilityRowButton(r, () => Pick(r)), r.Tag));
        }
        _panel.AddChild(_rows);
        AddChild(_panel);
        _panel.Resized += Place;
        Resized += Place;
    }

    public IEnumerable<AbilityRowButton> Rows => _rows.GetChildren().OfType<AbilityRowButton>();

    public override void _Ready()
    {
        // Tab / Shift+Tab and the arrows go round the enabled rows and stay in the menu.
        var live = Rows.Where(r => !r.Disabled).ToList();
        for (var i = 0; i < live.Count; i++)
        {
            var next = live[(i + 1) % live.Count].GetPath();
            var prev = live[(i + live.Count - 1) % live.Count].GetPath();
            live[i].FocusNext = live[i].FocusNeighborBottom = next;
            live[i].FocusPrevious = live[i].FocusNeighborTop = prev;
        }
        Place();
        if (Rows.FirstOrDefault(r => !r.Disabled) is { } first) first.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void Place()
    {
        if (!IsInsideTree()) return;
        var a = _anchor();
        var size = _panel.GetCombinedMinimumSize();
        var (x, y) = MenuPlacement.Place(new Box(0, 0, Size.X, Size.Y), new Box(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y), size.X, size.Y);
        _panel.Position = new Vector2(Mathf.Round(x), Mathf.Round(y));
        _panel.Size = size;
    }

    /// <summary>The panel's rect (layout tests, captures).</summary>
    public Rect2 PanelRect => _panel.GetGlobalRect();

    private void Pick(AbilityMenuRow row)
    {
        if (_closed || !row.Enabled) return;
        Close();
        _pick(row);
    }

    public void Close()
    {
        if (_closed) return;
        _closed = true;
        GetParent()?.RemoveChild(this);
        QueueFree();
    }

    public override void _GuiInput(InputEvent e)
    {
        // A click outside the panel closes the menu.
        if (e is InputEventMouseButton { Pressed: true })
        {
            AcceptEvent();
            Close();
        }
    }

    public override void _Input(InputEvent e)
    {
        if (_closed || e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            Close();
            return;
        }
        var digit = key.Keycode is >= Key.Key1 and <= Key.Key9 ? (int)(key.Keycode - Key.Key0)
            : key.Keycode is >= Key.Kp1 and <= Key.Kp9 ? (int)(key.Keycode - Key.Kp0) : 0;
        if (digit == 0) return;
        if (Rows.Select(r => r.Row).FirstOrDefault(r => r.Key == digit) is { } row)
        {
            GetViewport().SetInputAsHandled();
            Pick(row);
        }
    }
}
