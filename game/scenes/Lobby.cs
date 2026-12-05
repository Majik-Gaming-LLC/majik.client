using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Session.Online.Transport;
using Majik.Client.Ui.Online;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>
/// Waiting and joining, for both transports. Hosting through the lobby service: "Opening your
/// game…", then "Waiting for a player" (a public game is in the list; a private game shows its
/// invite with Copy). Hosting by Direct connect: the invite to copy (one per address, Tailscale
/// first), how a friend reaches this computer and the firewall note. Joining from the list or an
/// invite: "Connecting…", then the reason when it fails. Direct connect's join: paste the invite,
/// Join. The match starts from <see cref="SessionHost"/> once the game is running.
/// </summary>
public partial class Lobby : Control
{
    private SessionHost Host => SessionHost.Instance;
    private Label _status = null!;
    private LineEdit _invite = null!;
    private Button? _join;
    private OptionButton? _addresses;
    private VBoxContainer _column = null!;
    private Button _back = null!;
    private bool _built;

    /// <summary>For automation: the Copy invite button once shown, and the last text it copied
    /// (scripted runs never write the OS clipboard).</summary>
    public Button? Copy { get; private set; }
    public static string? Copied { get; private set; }

    /// <summary>The invite on screen (a hosted game's), or null.</summary>
    public string? InviteShown => Host.IsOnlineHost && _invite != null ? _invite.Text : null;

    public override void _Ready()
    {
        AddChild(new TableBackground(Tokens.TableCentre, 0.5f, 0.4f).Full());
        _status = Label("", V.Sub, wrap: true).MinSize(560, 0);
        _back = Button("Cancel", V.Secondary, Leave, 52);
        _column = VBox(14);
        var centre = new CenterContainer().Full();
        centre.AddChild(Panel(V.Glass, Margin(_column, 32, 28, 32, 28)).MinSize(680, 0));
        AddChild(centre);
        Build();
    }

    /// <summary>Builds the column once what it shows is known (a lobby being opened is not yet).</summary>
    private void Build()
    {
        if (Host.IsOnlineHost && Host.OpeningLobby)
        {
            if (_column.GetChildCount() == 0)
            {
                _column.AddChild(Label(Eyebrow(), V.Eyebrow));
                _column.AddChild(Label(OnlineCopy.Opening, V.Title));
                _column.AddChild(_back);
                _back.CallDeferred(Control.MethodName.GrabFocus);
            }
            return;
        }
        foreach (var c in _column.GetChildren()) { _column.RemoveChild(c); if (c != _back) c.QueueFree(); }
        _built = true;
        if (Host.IsOnlineHost)
        {
            if (Host.HostingVisibility is { } v) LobbyHostColumn(v);
            else HostColumn();
        }
        else if (Host.DirectJoinForm) GuestColumn();
        else JoiningColumn();
    }

    private string Eyebrow() => Host.HostingVisibility switch
    {
        LobbyVisibility.Public => "Host a public game",
        LobbyVisibility.Private => "Host a private game",
        _ => "Host a game",
    };

    private void Failed(string title)
    {
        _column.AddChild(Label(title, V.Title));
        _column.AddChild(Label(Host.OnlineError ?? "Could not start hosting.", V.Sub, wrap: true).MinSize(560, 0));
        _back.Text = "Back";
        _column.AddChild(_back);
        _back.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void LobbyHostColumn(LobbyVisibility v)
    {
        _column.AddChild(Label(Eyebrow(), V.Eyebrow));
        if (Host.Hosting?.Transport is not LobbyHostTransport lobby)
        {
            Failed("Could not open your game");
            return;
        }
        _column.AddChild(Label(OnlineCopy.WaitingForPlayer, V.Title));
        if (v == LobbyVisibility.Public)
        {
            _column.AddChild(Label(OnlineCopy.Listed, V.Sub, wrap: true).MinSize(560, 0));
            _column.AddChild(_status);
            _column.AddChild(_back);
            _back.CallDeferred(Control.MethodName.GrabFocus);
            return;
        }
        // Body type: a lobby invite is longer than an address one and must show whole.
        _invite = new LineEdit { Editable = false, Text = lobby.Invite.ToString() }.MinSize(560, 52);
        Copy = Button("Copy invite", V.Primary, CopyInvite, 52);
        _column.AddChild(Label("Send this invite to the player you want to play:", V.Muted));
        _column.AddChild(_invite);
        _column.AddChild(Copy);
        _column.AddChild(Label(OnlineCopy.PrivateNote, V.Small, wrap: true).MinSize(560, 0));
        _column.AddChild(_status);
        _column.AddChild(_back);
        Copy.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void HostColumn()
    {
        var hosting = Host.Hosting;
        _column.AddChild(Label("Direct connect", V.Eyebrow));
        if (hosting?.Transport is not TcpHostTransport tcp)
        {
            Failed(OnlineCopy.Waiting);
            return;
        }
        _column.AddChild(Label(OnlineCopy.Waiting, V.Title));
        var addresses = tcp.Addresses.Count > 0 ? tcp.Addresses : [new HostAddress("127.0.0.1", "This computer")];
        _invite = new LineEdit { Editable = false, Text = tcp.InviteFor(addresses[0], hosting.Code).ToString() }.MinSize(560, 52);
        _invite.ThemeTypeVariation = V.Numeral;
        _addresses = new OptionButton().MinSize(0, 44);
        foreach (var a in addresses) _addresses.AddItem($"{a.Label}: {a.Address}");
        _addresses.ItemSelected += i => _invite.Text = tcp.InviteFor(addresses[(int)i], hosting.Code).ToString();
        Copy = Button("Copy invite", V.Primary, CopyInvite, 52);
        _column.AddChild(Label("Send your friend this invite:", V.Muted));
        _column.AddChild(_invite);
        _column.AddChild(HBox(10, Copy, _addresses));
        _column.AddChild(Label(OnlineCopy.ReachNote(tcp.Port), V.Small, wrap: true).MinSize(560, 0));
        _column.AddChild(Label(OnlineCopy.FirewallNote, V.Small, wrap: true).MinSize(560, 0));
        _column.AddChild(_status);
        _column.AddChild(_back);
        Copy.CallDeferred(Control.MethodName.GrabFocus);
    }

    private void CopyInvite()
    {
        Copied = _invite.Text;
        if (!Debug.Autoplay.Active) DisplayServer.ClipboardSet(_invite.Text);
        _status.Text = "Invite copied. Send it to the other player.";
    }

    private void GuestColumn()
    {
        _invite = new LineEdit { PlaceholderText = "Paste the invite, e.g. 100.101.1.2:42420#K7FQ2M" }.MinSize(560, 52);
        _invite.TextSubmitted += _ => Join();
        _join = Button("Join", V.Primary, Join, 52);
        _invite.CallDeferred(Control.MethodName.GrabFocus);
        _column.AddChild(Label("Direct connect", V.Eyebrow));
        _column.AddChild(Label("Paste your friend's invite", V.Title));
        _column.AddChild(_invite);
        _column.AddChild(HBox(10, _join, _back));
        _column.AddChild(_status);
    }

    private void JoiningColumn()
    {
        _column.AddChild(Label("Join a game", V.Eyebrow));
        _column.AddChild(Label(Host.JoiningHostName is { } name ? $"Joining {name}'s game" : "Joining the game", V.Title));
        _status.Text = Host.OnlineError ?? OnlineCopy.Connecting;
        _column.AddChild(_status);
        _column.AddChild(_back);
        _back.CallDeferred(Control.MethodName.GrabFocus);
    }

    /// <summary>Direct connect's form: the pasted text may be either kind of invite.</summary>
    private void Join()
    {
        if (Host.Joining != null) return;
        if (Host.StartJoining(_invite.Text) is { } error)
        {
            _status.Text = error;
            return;
        }
        _status.Text = OnlineCopy.Connecting;
        _join!.Disabled = true;
    }

    public override void _Process(double delta)
    {
        if (!_built)
        {
            Build();
            if (!_built) return;
        }
        if (Host.IsOnlineHost)
        {
            // A lobby that could not be opened after the column was built is shown as a failure.
            if (Host.HostingVisibility != null && Host.Hosting == null && Host.OnlineError != null && Copy == null && _back.Text != "Back")
            {
                _built = false;
                Build();
            }
            return;
        }
        if (Host.Joining == null && Host.OnlineError is { } error)
        {
            if (_join is { Disabled: true })
            {
                _status.Text = error;
                _join.Disabled = false;
            }
            else if (_join == null && _status.Text != error)
            {
                _status.Text = error;
                _back.Text = "Back";
            }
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
        Host.GoTo(Screens.PlayOnline);
    }
}
