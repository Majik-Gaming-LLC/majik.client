using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Session.Online;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Ui.Online;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>
/// Waiting and joining through the lobby service. Hosting: "Opening your
/// game…", then "Waiting for a player" (a public game is in the list; a private game shows its
/// invite with Copy). Joining from the list or an invite: "Connecting…", then the reason when it
/// fails. The match starts from <see cref="SessionHost"/> once the game is running.
/// </summary>
public partial class Lobby : Control
{
    private SessionHost Host => SessionHost.Instance;
    private Label _status = null!;
    private LineEdit _invite = null!;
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
        if (Host.IsOnlineHost && Host.HostingVisibility is { } v) LobbyHostColumn(v);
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
        _column.AddChild(Scrolling(Label(Host.OnlineError ?? "Could not start hosting.", V.Sub, wrap: true), 560, 320));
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

    private void CopyInvite()
    {
        Copied = _invite.Text;
        if (!Debug.Autoplay.Active) DisplayServer.ClipboardSet(_invite.Text);
        _status.Text = "Invite copied. Send it to the other player.";
    }

    private void JoiningColumn()
    {
        _column.AddChild(Label("Join a game", V.Eyebrow));
        _column.AddChild(Label(Host.JoiningHostName is { } name ? $"Joining {name}'s game" : "Joining the game", V.Title));
        _status.Text = Host.OnlineError ?? OnlineCopy.Connecting;
        _column.AddChild(Scrolling(_status, 560, 320)); // a refused deck lists its reasons
        _column.AddChild(_back);
        _back.CallDeferred(Control.MethodName.GrabFocus);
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
        if (Host.Joining == null && Host.OnlineError is { } error && _status.Text != error)
        {
            _status.Text = error;
            _back.Text = "Back";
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
