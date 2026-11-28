using Godot;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Theme;

/// <summary>
/// A focusable list row whose text can hold mana pips ("Add {C}", "{R}: deal 1 damage"), and an
/// optional reason line beneath (why a disabled row can't be picked). It is a Button, so focus,
/// Enter / Space, toggle and disabled states behave like every other row; the text is drawn by a
/// child RichTextLabel that ignores the mouse.
/// </summary>
public partial class RichRow : Button
{
    private const float PadX = 14, PadY = 9;
    private readonly RichTextLabel _text;
    private readonly Label _reason;
    private readonly VBoxContainer _box;

    public RichRow(string text, Action onPressed, string? reason = null, int minHeight = 48)
    {
        ThemeTypeVariation = V.Row;
        FocusMode = FocusModeEnum.All;
        CustomMinimumSize = new Vector2(0, minHeight);
        _text = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            Text = ManaBbcode.Pips(text.Replace("[", "[lb]")),
        };
        _text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _reason = new Label
        {
            ThemeTypeVariation = V.Small,
            Text = reason ?? "",
            Visible = reason != null,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        _box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _box.AddThemeConstantOverride("separation", 2);
        _box.AddChild(_text);
        _box.AddChild(_reason);
        AddChild(_box);
        Pressed += onPressed;
        Resized += Relayout;
    }

    /// <summary>The visible text without markup (for tests and accessibility).</summary>
    public string PlainText => _text.GetParsedText();

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationReady) Relayout();
    }

    private void Relayout()
    {
        if (_box == null) return;
        _box.Position = new Vector2(PadX, PadY);
        _box.Size = new Vector2(Mathf.Max(0, Size.X - 2 * PadX), 0);
        // Dimmed text on a disabled row, like a disabled Button's label.
        _text.Modulate = Disabled ? new Color(1, 1, 1, 0.45f) : Colors.White;
        var h = _box.GetCombinedMinimumSize().Y + 2 * PadY;
        if (!Mathf.IsEqualApprox(CustomMinimumSize.Y, Mathf.Max(h, 40)))
            CallDeferred(Control.MethodName.SetCustomMinimumSize, new Vector2(0, Mathf.Max(h, 40)));
    }
}
