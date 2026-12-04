using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Transport;
using Majik.Client.Ui.Online;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>
/// Before an online game. Host: "Waiting for a friend", the invite to copy (one per address,
/// Tailscale first), how a friend reaches this computer and the firewall note. Guest: paste the
/// invite, Join, then "Connecting…" or the host's exact reason for refusing. The match starts
/// from <see cref="SessionHost"/> once the game is running.
/// </summary>
public partial class Lobby : Control
{
    private SessionHost Host => SessionHost.Instance;
    private Label _status = null!;
    private LineEdit _invite = null!;
    private Button _join = null!;
    private OptionButton? _addresses;

    public override void _Ready()
    {
        AddChild(new TableBackground(Tokens.TableCentre, 0.5f, 0.4f).Full());
        _status = Label("", V.Sub, wrap: true).MinSize(560, 0);
        var back = Button("Cancel", V.Secondary, Leave, 52);
        var column = Host.IsOnlineHost ? HostColumn(back) : GuestColumn(back);
        var centre = new CenterContainer().Full();
        centre.AddChild(Panel(V.Glass, Margin(column, 32, 28, 32, 28)).MinSize(680, 0));
        AddChild(centre);
    }

    private Control HostColumn(Button back)
    {
        var hosting = Host.Hosting;
        var column = VBox(14, Label("Host a game", V.Eyebrow), Label(OnlineCopy.Waiting, V.Title));
        if (hosting?.Transport is not TcpHostTransport tcp)
        {
            column.AddChild(Label(Host.OnlineError ?? "Could not start hosting.", V.Sub, wrap: true).MinSize(560, 0));
            column.AddChild(back);
            back.CallDeferred(Control.MethodName.GrabFocus);
            return column;
        }
        var addresses = tcp.Addresses.Count > 0 ? tcp.Addresses : [new HostAddress("127.0.0.1", "This computer")];
        _invite = new LineEdit { Editable = false, Text = tcp.InviteFor(addresses[0], hosting.Code).ToString() }.MinSize(560, 52);
        _invite.ThemeTypeVariation = V.Numeral;
        _addresses = new OptionButton().MinSize(0, 44);
        foreach (var a in addresses) _addresses.AddItem($"{a.Label}: {a.Address}");
        _addresses.ItemSelected += i => _invite.Text = tcp.InviteFor(addresses[(int)i], hosting.Code).ToString();
        var copy = Button("Copy invite", V.Primary, () =>
        {
            DisplayServer.ClipboardSet(_invite.Text);
            _status.Text = "Invite copied. Send it to your friend.";
        }, 52);
        column.AddChild(Label("Send your friend this invite:", V.Muted));
        column.AddChild(_invite);
        column.AddChild(HBox(10, copy, _addresses));
        column.AddChild(Label(OnlineCopy.ReachNote(tcp.Port), V.Small, wrap: true).MinSize(560, 0));
        column.AddChild(Label(OnlineCopy.FirewallNote, V.Small, wrap: true).MinSize(560, 0));
        column.AddChild(_status);
        column.AddChild(back);
        copy.CallDeferred(Control.MethodName.GrabFocus);
        return column;
    }

    private Control GuestColumn(Button back)
    {
        _invite = new LineEdit { PlaceholderText = "Paste the invite, e.g. 100.101.1.2:42420#K7FQ2M" }.MinSize(560, 52);
        _invite.TextSubmitted += _ => Join();
        _join = Button("Join", V.Primary, Join, 52);
        _invite.CallDeferred(Control.MethodName.GrabFocus);
        return VBox(14, Label("Join a friend's game", V.Eyebrow), Label("Paste your friend's invite", V.Title),
            _invite, HBox(10, _join, back), _status);
    }

    private void Join()
    {
        if (Host.Joining != null) return;
        if (!Invite.TryParse(_invite.Text, out var invite, out var error))
        {
            _status.Text = error!;
            return;
        }
        _status.Text = OnlineCopy.Connecting;
        _join.Disabled = true;
        Host.StartJoining(invite!);
    }

    public override void _Process(double delta)
    {
        if (!Host.IsOnlineHost && _join != null && Host.Joining == null && Host.OnlineError is { } error && _join.Disabled)
        {
            _status.Text = error;
            _join.Disabled = false;
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e.IsActionPressed("ui_cancel"))
        {
            Leave();
            GetViewport().SetInputAsHandled();
        }
    }

    private void Leave()
    {
        Host.CancelOnline();
        Host.GoTo(Screens.DeckSelect);
    }
}
