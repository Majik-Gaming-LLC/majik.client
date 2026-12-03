using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Ui.Online;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Table;

/// <summary>Top centre of the match: "Connection lost. Reconnecting… 1:12" (guest) or "Sam
/// lost connection. Waiting 1:12" (host) while the link is down; hidden otherwise. It never
/// takes input; the board stays as it was.</summary>
public partial class ConnectionBanner : CenterContainer
{
    private readonly Label _text;
    private readonly PanelContainer _panel;

    public ConnectionBanner()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        OffsetTop = 12;
        _text = Label("", V.Sub, HorizontalAlignment.Center);
        _panel = Panel(V.Glass, Margin(_text, 20, 10, 20, 10));
        _panel.MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_panel);
        Visible = false;
    }

    public override void _Process(double delta)
    {
        var host = SessionHost.Instance;
        var link = host.Online;
        var text = link == null ? null
            : OnlineCopy.Banner(link.State, host.IsOnlineHost, link.OpponentName,
                link.GraceEndsAt is { } end ? end - link.Time.GetUtcNow() : TimeSpan.Zero);
        Visible = text != null;
        if (text != null && _text.Text != text) _text.Text = text;
    }
}
