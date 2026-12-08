using Godot;

namespace Majik.Client.Game.Theme;

/// <summary>Small factory helpers so screens built in code stay short. They only set a
/// <see cref="Control.ThemeTypeVariation"/>; the look itself lives in <see cref="NightglassTheme"/>.</summary>
public static class UiKit
{
    public static Label Label(string text, string? variation = null, HorizontalAlignment align = HorizontalAlignment.Left, bool wrap = false)
    {
        var l = new Label { Text = text, HorizontalAlignment = align, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (variation != null) l.ThemeTypeVariation = variation;
        if (wrap) l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        return l;
    }

    public static Button Button(string text, string? variation, Action onPressed, int minHeight = 0)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.All };
        if (variation != null) b.ThemeTypeVariation = variation;
        if (minHeight > 0) b.CustomMinimumSize = new Vector2(0, minHeight);
        b.Pressed += onPressed;
        return b;
    }

    public static VBoxContainer VBox(int separation, params Control[] children)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", separation);
        foreach (var c in children) box.AddChild(c);
        return box;
    }

    public static HBoxContainer HBox(int separation, params Control[] children)
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", separation);
        foreach (var c in children) box.AddChild(c);
        return box;
    }

    /// <summary>An empty control that takes the remaining space.</summary>
    /// <summary>A wrapped label that grows to <paramref name="maxHeight"/> and then scrolls: a
    /// message with a line for every reason (a refused deck, #183) stays on the window.</summary>
    public static ScrollContainer Scrolling(Label label, float width, float maxHeight)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(width, 0) };
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        label.MinimumSizeChanged += () => scroll.CustomMinimumSize = new Vector2(width, Mathf.Min(label.GetMinimumSize().Y, maxHeight));
        scroll.AddChild(label);
        return scroll;
    }

    public static Control Spacer(bool vertical = true)
    {
        var c = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        if (vertical) c.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        else c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        return c;
    }

    public static MarginContainer Margin(Control child, int left, int top, int right, int bottom)
    {
        var m = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        m.AddThemeConstantOverride("margin_left", left);
        m.AddThemeConstantOverride("margin_top", top);
        m.AddThemeConstantOverride("margin_right", right);
        m.AddThemeConstantOverride("margin_bottom", bottom);
        m.AddChild(child);
        return m;
    }

    public static PanelContainer Panel(string variation, Control child)
    {
        var p = new PanelContainer { ThemeTypeVariation = variation };
        p.AddChild(child);
        return p;
    }

    /// <summary>Fill the parent.</summary>
    public static T Full<T>(this T c) where T : Control
    {
        c.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return c;
    }

    public static T Expand<T>(this T c, bool horizontal = true, bool vertical = false) where T : Control
    {
        if (horizontal) c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (vertical) c.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        return c;
    }

    public static T MinSize<T>(this T c, float w, float h) where T : Control
    {
        c.CustomMinimumSize = new Vector2(w, h);
        return c;
    }

    public static T Tip<T>(this T c, string tooltip) where T : Control
    {
        c.TooltipText = tooltip;
        return c;
    }
}

/// <summary>The teal-lit table falling to near-black at the edges.</summary>
public partial class TableBackground : TextureRect
{
    public TableBackground() : this(Tokens.TableCentre) { }

    public TableBackground(Color centre, float focusX = 0.46f, float focusY = 0.46f)
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.Scale;
        var gradient = new Gradient();
        gradient.SetColor(0, centre);
        gradient.SetOffset(0, 0f);
        gradient.SetColor(1, Tokens.TableEdge);
        gradient.SetOffset(1, 1f);
        gradient.AddPoint(0.38f, centre.Lerp(Tokens.TableMid, 0.85f).Darkened(0.05f));
        gradient.AddPoint(0.70f, Tokens.TableOuter);
        Texture = new GradientTexture2D
        {
            Gradient = gradient,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(focusX, focusY),
            FillTo = new Vector2(focusX + 0.62f, focusY),
            Width = 256,
            Height = 256,
        };
    }
}
