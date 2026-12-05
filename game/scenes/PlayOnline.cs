using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Ui;
using Majik.Client.Session.Online.Lobbies;
using Majik.Client.Ui.Online;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>
/// Play online (spec "Screens"): the public games of players on this version (host name, how long
/// they have waited, Join; refreshed every 5 s and by Refresh, one search at a time, never the
/// player's own game), Host a public game, Host a private game (the lobby screen shows its invite),
/// Join with an invite (either kind) and Direct connect (advanced: today's host-by-address and
/// paste-an-invite views). Without the lobby service only Direct connect shows, under a line
/// saying why (<see cref="OnlineServices.UnavailableReason"/>).
/// </summary>
public partial class PlayOnline : Control
{
    /// <summary>Rows the list shows before it scrolls.</summary>
    private const int VisibleRows = 3;
    /// <summary>A row's height: the 44 px Join button inside the well's padding.</summary>
    private const int RowHeight = 72;

    private SessionHost Host => SessionHost.Instance;
    private Task<ILobbyBackend?> _backend = null!;
    private PublicGames? _games;
    private Label _reason = null!;
    private Label _listStatus = null!;
    private VBoxContainer _rows = null!;
    private Control _lobbies = null!;
    private LineEdit _invite = null!;
    private Label _inviteError = null!;
    private Button _direct = null!;
    private bool _resolved;
    private double _sinceRedraw;

    /// <summary>For automation: the controls a player clicks, by what they do.</summary>
    public Button HostPublic { get; private set; } = null!;
    public Button HostPrivate { get; private set; } = null!;
    public Button Refresh { get; private set; } = null!;
    public Button JoinInvite { get; private set; } = null!;
    public Button DirectConnect => _direct;
    public LineEdit InviteBox => _invite;

    /// <summary>The Join button of each listed game, oldest first.</summary>
    public IReadOnlyList<(LobbyListing Game, Button Join)> JoinButtons => _joinButtons;
    private readonly List<(LobbyListing, Button)> _joinButtons = new();
    private readonly List<Control> _rowNodes = new();

    /// <summary>The lobby service answered (it is there, or <see cref="Unavailable"/>).</summary>
    public bool Resolved => _resolved;

    public bool Unavailable => _resolved && _games == null;

    /// <summary>The list has been searched at least once.</summary>
    public bool Listed => _games is { } g && g.Status != OnlineCopy.LookingForGames;

    public override void _Ready()
    {
        AddChild(new TableBackground(Tokens.TableCentre, 0.5f, 0.4f).Full());

        _reason = Label(OnlineCopy.SigningIn, V.Sub, wrap: true).MinSize(640, 0);

        Refresh = Button("Refresh", V.ChipSmall, () => _games?.Refresh(), 36);
        var header = HBox(10, Label("Public games", V.Heading).Expand(), Refresh);
        _rows = VBox(6);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, FollowFocus = true }
            .MinSize(640, VisibleRows * RowHeight + (VisibleRows - 1) * 6);
        scroll.AddChild(_rows.Expand());
        _listStatus = Label("", V.Muted, wrap: true);
        _rows.AddChild(_listStatus);

        HostPublic = Button("Host a public game", V.Primary, () => Host.StartHostingLobby(LobbyVisibility.Public), 52)
            .Tip("Anyone on this version of Majik can see it in their list and join.");
        HostPrivate = Button("Host a private game", V.Secondary, () => Host.StartHostingLobby(LobbyVisibility.Private), 52)
            .Tip("You get an invite to send; only someone with it can join.");
        HostPublic.SizeFlagsHorizontal = HostPrivate.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        _invite = new LineEdit { PlaceholderText = OnlineCopy.InvitePlaceholder }.MinSize(0, 52).Expand();
        _invite.TextSubmitted += _ => Join();
        JoinInvite = Button("Join", V.Secondary, Join, 52);
        _inviteError = Label("", V.Muted, wrap: true);
        _inviteError.Visible = false;

        _lobbies = VBox(14,
            header,
            scroll,
            HBox(12, HostPublic, HostPrivate),
            Label("Join with an invite", V.Muted),
            HBox(10, _invite, JoinInvite),
            _inviteError);
        _lobbies.Visible = false;

        _direct = Button("Direct connect (advanced)", V.Secondary, () => AddChild(new DirectConnectModal()), 44)
            .Tip("Play over an address: on the same network, or when the online service is down.");
        var back = Button("Back", V.Secondary, Leave, 44);
        var column = VBox(14,
            Label($"Play online · {Host.OnlineDeck}", V.Eyebrow),
            Label("Play online", V.Title),
            _reason,
            _lobbies,
            HBox(10, _direct, back));
        var centre = new CenterContainer().Full();
        centre.AddChild(Panel(V.Glass, Margin(column, 32, 28, 32, 28)).MinSize(720, 0));
        AddChild(centre);

        _backend = OnlineServices.GetBackendAsync();
        _direct.CallDeferred(Control.MethodName.GrabFocus);
    }

    public override void _Process(double delta)
    {
        if (!_resolved && _backend.IsCompleted)
        {
            _resolved = true;
            var backend = _backend.IsCompletedSuccessfully ? _backend.Result : null;
            if (backend == null)
            {
                _reason.Text = OnlineServices.UnavailableReason ?? OnlineCopy.EpicUnreachable;
                _direct.ThemeTypeVariation = V.Primary;
                _direct.GrabFocus();
            }
            else
            {
                _reason.Visible = false;
                _lobbies.Visible = true;
                _games = new PublicGames(ct => LobbyBrowser.SearchAsync(backend, ct), TimeProvider.System);
                HostPublic.GrabFocus();
            }
        }
        if (_games == null) return;
        var changed = _games.Update();
        _sinceRedraw += delta;
        // The "waiting N min" lines move on by themselves.
        // Refresh stays enabled: pressed during a search, it searches again right after it.
        if (changed || _sinceRedraw > 15) ShowGames();
    }

    private void ShowGames()
    {
        _sinceRedraw = 0;
        var games = _games!;
        var now = new DateTimeOffset(SessionHost.Now).ToUniversalTime();
        // Keep the focused row's position when the list is rebuilt.
        var focusedId = _joinButtons.FirstOrDefault(j => j.Item2.HasFocus()).Item1?.LobbyId;
        foreach (var row in _rowNodes) row.QueueFree();
        _rowNodes.Clear();
        _joinButtons.Clear();
        _listStatus.Text = games.Status ?? "";
        _listStatus.Visible = games.Status != null;
        foreach (var game in games.Games)
        {
            var join = Button("Join", V.Secondary, () => Host.StartJoiningLobby(game), 44);
            join.SetMeta("lobby", game.HostName);
            var name = Label(game.HostName, V.DeckName).Expand();
            name.ClipText = true;
            var waited = Label(OnlineCopy.WaitingFor(now - game.Since), V.Muted);
            var row = Panel(V.Well, Margin(HBox(14, name, waited, join), 14, 0, 6, 0)).MinSize(0, RowHeight);
            name.SizeFlagsVertical = waited.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _rows.AddChild(row);
            _rowNodes.Add(row);
            _joinButtons.Add((game, join));
            if (game.LobbyId == focusedId) join.CallDeferred(Control.MethodName.GrabFocus);
        }
    }

    private void Join()
    {
        if (string.IsNullOrWhiteSpace(_invite.Text)) return;
        var error = Host.StartJoining(_invite.Text);
        _inviteError.Text = error ?? "";
        _inviteError.Visible = error != null;
    }

    public override void _ExitTree() => _games?.Stop();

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

/// <summary>Direct connect (advanced): host on this computer's address, or join with an
/// address invite (today's views on the lobby screen).</summary>
public partial class DirectConnectModal : ModalShell
{
    public DirectConnectModal()
    {
        var host = SessionHost.Instance;
        Set("Direct connect", "Play over an address",
            "For two computers on the same network, or when the online service is down. The other player must be able to reach the host's address.");
        AddButton("Host on this computer", V.Primary, () => { Close(); host.StartHosting(host.OnlineDeck!); });
        AddButton("Join with an address", V.Secondary, () => { Close(); host.PrepareJoining(host.OnlineDeck!); });
        AddButton("Cancel", V.Secondary, Close);
        FocusFirstButton();
    }
}
