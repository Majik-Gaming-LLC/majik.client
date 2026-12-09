using Godot;
using Majik.Client.Ui.Interaction;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Theme;

/// <summary>
/// One row of a card's ability menu (#114, <see cref="AbilityMenuRow"/>): the cost in a fixed left
/// column (mana and {T} as pips, a loyalty cost on the loyalty shield, other costs in words), the
/// ability's whole text wrapped beside it, "from Walking Ballista" under a lent ability, the reason
/// under a greyed one, and its number key at the right. A Button (<see cref="V.Row"/>): hover,
/// focus, Enter / Space and disabled behave like every other row.
/// </summary>
public partial class AbilityRowButton : Button
{
    private const float PadX = 12, PadY = 8, Gap = 10;
    private readonly Control _cost;
    private readonly RichTextLabel _text;
    private readonly VBoxContainer _body;
    private readonly Label? _key;
    private readonly List<Label> _notes = [];

    public AbilityMenuRow Row { get; }

    public AbilityRowButton(AbilityMenuRow row, Action onPressed)
    {
        Row = row;
        ThemeTypeVariation = V.Row;
        // A greyed row can't be picked, so it takes no focus either (Tab skips it).
        FocusMode = row.Enabled ? FocusModeEnum.All : FocusModeEnum.None;
        Disabled = !row.Enabled;
        CustomMinimumSize = new Vector2(Tokens.AbilityMenuWidth, 44);
        if (row.IsLoyalty)
        {
            var badge = new PanelContainer { ThemeTypeVariation = V.LoyaltyPanel, MouseFilter = MouseFilterEnum.Ignore };
            badge.AddChild(new Label { Text = row.Cost, ThemeTypeVariation = V.Numeral, HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore });
            _cost = badge;
        }
        else
        {
            _cost = new RichTextLabel
            {
                BbcodeEnabled = true,
                FitContent = true,
                ScrollActive = false,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                MouseFilter = MouseFilterEnum.Ignore,
                Text = ManaBbcode.Pips(row.Cost.Replace("[", "[lb]"), Tokens.AbilityCostPip),
            };
        }
        AddChild(_cost);
        _text = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            Text = ManaBbcode.Pips(row.Text.Replace("[", "[lb]")),
        };
        // An ability an effect added (#267) is the shared blue, with the plus mark and the granting card's name.
        if (row.Added) _text.ThemeTypeVariation = V.AddedRich;
        _body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _body.AddThemeConstantOverride("separation", 2);
        _body.AddChild(_text);
        if (row.AddedNote is { } added) _notes.Add(Note(added.Tag, V.Added));
        if (row.From != null) _notes.Add(Note("from " + row.From));
        if (!row.Enabled && row.Reason != null) _notes.Add(Note(row.Reason));
        foreach (var n in _notes) _body.AddChild(n);
        AddChild(_body);
        if (row.Key is int k)
        {
            _key = new Label { Text = k.ToString(System.Globalization.CultureInfo.InvariantCulture), ThemeTypeVariation = V.Small, HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = MouseFilterEnum.Ignore };
            AddChild(_key);
        }
        Pressed += onPressed;
        Resized += Relayout;
    }

    private static Label Note(string text, string variation = V.Small) => new()
    {
        ThemeTypeVariation = variation,
        Text = text,
        AutowrapMode = TextServer.AutowrapMode.WordSmart,
        MouseFilter = MouseFilterEnum.Ignore,
    };

    /// <summary>The visible words without markup (tests, the UI driver's log).</summary>
    public string PlainText => _text.GetParsedText();

    public override void _Notification(int what)
    {
        if (what == NotificationThemeChanged || what == NotificationReady) Relayout();
    }

    private float BodyX => PadX + Tokens.AbilityCostColumn + Gap;
    private float BodyWidth => Mathf.Max(40, Size.X - BodyX - PadX - (_key != null ? Tokens.AbilityKeyColumn + Gap : 0));

    private void Relayout()
    {
        if (_body == null) return;
        _cost.Position = new Vector2(PadX, PadY);
        _cost.Size = new Vector2(Row.IsLoyalty ? _cost.GetCombinedMinimumSize().X : Tokens.AbilityCostColumn, 0);
        _body.Position = new Vector2(BodyX, PadY);
        _body.Size = new Vector2(BodyWidth, 0);
        // A greyed row's words are dimmed, like a disabled Button's label.
        var dim = Disabled ? new Color(1, 1, 1, 0.45f) : Colors.White;
        _text.Modulate = dim;
        _cost.Modulate = dim;
        Callable.From(Remeasure).CallDeferred();
    }

    private void Remeasure()
    {
        if (!IsInsideTree()) return;
        var costH = _cost is RichTextLabel r ? r.GetContentHeight() : _cost.GetCombinedMinimumSize().Y;
        var bodyH = _text.GetContentHeight() + _notes.Sum(n => n.GetCombinedMinimumSize().Y + 2);
        var h = Mathf.Max(Mathf.Max(costH, bodyH) + 2 * PadY, 44);
        if (Mathf.Abs(CustomMinimumSize.Y - h) > 0.5f) CustomMinimumSize = new Vector2(CustomMinimumSize.X, h);
        _body.Size = new Vector2(BodyWidth, bodyH);
        _body.Position = new Vector2(BodyX, Mathf.Max(PadY, (h - bodyH) / 2));
        _cost.Size = new Vector2(_cost.Size.X, costH);
        _cost.Position = new Vector2(PadX, Mathf.Max(PadY, (h - costH) / 2));
        if (_key != null)
        {
            var kh = _key.GetCombinedMinimumSize().Y;
            _key.Size = new Vector2(Tokens.AbilityKeyColumn, kh);
            _key.Position = new Vector2(Size.X - PadX - Tokens.AbilityKeyColumn, (h - kh) / 2);
        }
    }
}
