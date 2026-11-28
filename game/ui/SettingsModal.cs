using Godot;
using Majik.Client.Game.Autoload;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Ui;

/// <summary>Settings: motion, mana payment, card images. Saved when closed.</summary>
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
        var status = Label("", V.Muted);
        var clear = Button("Clear image cache", V.Secondary, () =>
        {
            CardImages.Instance?.Clear();
            status.Text = "Image cache cleared.";
        }, 48);
        Body.AddChild(HBox(14, clear, status));
        status.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        AddButton("Done", V.Primary, Close);
        FocusFirstButton();
    }

    private static CheckButton Toggle(string text, bool on, Action<bool> set)
    {
        var t = new CheckButton { Text = text, ButtonPressed = on, FocusMode = FocusModeEnum.All };
        t.Toggled += v => set(v);
        return t;
    }

    private void Close()
    {
        SessionHost.Instance.Settings.Save();
        QueueFree();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            Close();
            GetViewport().SetInputAsHandled();
        }
    }
}
