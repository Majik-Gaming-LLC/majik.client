using Godot;
using Majik.Client.Game.Autoload;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Ui;

/// <summary>Settings: motion, mana payment, card images, forgetting your online id. Saved when closed.</summary>
public partial class SettingsModal : ModalShell
{
    /// <param name="epicBuild">Whether to show the Epic-only controls; null means this build's own
    /// (<see cref="OnlineServices.InBuild"/>). The gallery sets it to show both looks in any build.</param>
    public SettingsModal(bool? epicBuild = null)
    {
        var host = SessionHost.Instance;
        var s = host.Settings;
        PanelWidth = 560;
        Set("Settings", "Preferences", "Kept on this computer.");
        Body.AddChild(Toggle("Reduce motion (no card movement or glow pulses)", s.ReduceMotion, v => s.ReduceMotion = v));
        Body.AddChild(Toggle("Mute all sound", s.MasterMuted, v =>
        {
            s.MasterMuted = v;
            host.CueAudio.ApplyMasterMute();
        }));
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
        if (epicBuild ?? OnlineServices.InBuild)
        {
            var forgetStatus = Label("", V.Muted);
            forgetStatus.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            forgetStatus.CustomMinimumSize = new Vector2(PanelWidth - 80, 0);
            Button? forget = null;
            forget = Button(Majik.Client.Ui.Online.OnlineCopy.ForgetOnlineId, V.Secondary, async () =>
            {
                forget!.Disabled = true;
                host.CancelOnline(); // no lobby may be live while its sign-in is deleted
                forgetStatus.Text = "Working, please wait.";
                var line = await OnlineServices.ForgetOnlineIdAsync();
                if (!IsInstanceValid(this)) return;
                forgetStatus.Text = line;
                forget.Disabled = false;
            }, 48);
            Body.AddChild(forget);
            Body.AddChild(forgetStatus);
        }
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
