using Godot;
using Majik.Client.Game.Autoload;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Ui;

/// <summary>Settings: motion, mana payment, card images, hiding your address online. Saved when closed.</summary>
public partial class SettingsModal : ModalShell
{
    public SettingsModal()
    {
        var host = SessionHost.Instance;
        var s = host.Settings;
        PanelWidth = 560;
        Set("Settings", "Preferences", "Kept on this computer.");
        Body.AddChild(Toggle("Reduce motion (no card movement or glow pulses)", s.ReduceMotion, v => s.ReduceMotion = v));
        Body.AddChild(Toggle("Pay mana automatically", s.AutoPayMana, v => s.AutoPayMana = v));
        Body.AddChild(Toggle("Download card images from Scryfall", s.DownloadImages, v =>
        {
            s.DownloadImages = v;
            CardImages.Instance?.SetOnline(v);
        }));
        Body.AddChild(Toggle(Majik.Client.Ui.Online.OnlineCopy.HideIp, s.HideIp, v => s.HideIp = v));
        var status = Label("", V.Muted);
        var clear = Button("Clear image cache", V.Secondary, () =>
        {
            CardImages.Instance?.Clear();
            status.Text = "Image cache cleared.";
        }, 48);
        Body.AddChild(HBox(14, clear, status));
        status.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddButton("Done", V.Primary, Done);
        FocusFirstButton();
    }

    private static CheckButton Toggle(string text, bool on, Action<bool> set)
    {
        var t = new CheckButton { Text = text, ButtonPressed = on, FocusMode = FocusModeEnum.All };
        t.Toggled += v => set(v);
        return t;
    }

    private void Done()
    {
        SessionHost.Instance.Settings.Save();
        Close();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            Done();
            GetViewport().SetInputAsHandled();
        }
    }
}
