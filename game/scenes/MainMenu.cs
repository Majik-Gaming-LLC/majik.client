using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Ui;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>Main menu (End.dc.html, left half): play the bot, settings, quit.</summary>
public partial class MainMenu : Control
{
    private Button _play = null!;

    public override void _Ready()
    {
        AddChild(new TableBackground(Tokens.TableCentre, 0.5f, 0.4f).Full());

        _play = Button("Play against the bot", V.Primary, () => { SessionHost.Instance.DeckMode = DeckSelectMode.Bot; SessionHost.Instance.GoTo(Screens.DeckSelect); }, 64);
        var friend = Button("Play a friend", V.Secondary, () => AddChild(new PlayFriendModal()), 52);
        var builder = Button("Deck builder · coming later", V.Off, () => { }, 52);
        builder.Disabled = true;
        var settings = Button("Settings", V.Secondary, () => AddChild(new SettingsModal()), 52);
        var quit = Button("Quit", V.Secondary, () => SessionHost.Instance.Quit(0), 52);
        var buttons = VBox(12, _play, friend, builder, settings, quit).MinSize(340, 0);
        buttons.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;

        var column = VBox(0,
            Label("Open-source rules engine", V.Eyebrow),
            Label("Majik", V.Hero),
            Label("Play against the bot on this computer, or host a game for a friend. Nothing to sign in to.", V.Small, wrap: true).MinSize(330, 0),
            Spacer(),
            buttons,
            Label("Card images are downloaded once and kept on this computer.", V.Muted));
        column.GetChild<Control>(2).SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        column.GetChild<Control>(5).SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        AddChild(Margin(column, 80, 70, 80, 60).Full());
        _play.CallDeferred(Control.MethodName.GrabFocus);
    }
}

/// <summary>"Play a friend": the name the friend will see, then host or join; either goes to
/// deck select in that mode.</summary>
public partial class PlayFriendModal : ModalShell
{
    public PlayFriendModal()
    {
        var host = SessionHost.Instance;
        var name = new LineEdit { Text = host.Settings.OnlineName, PlaceholderText = "Your name", MaxLength = 24 }.MinSize(360, 44);
        var error = Label("", V.Muted, wrap: true);
        Set("Play a friend", "Host or join a game", "One of you hosts and shares the invite; the other joins with it.");
        Body.AddChild(VBox(8, Label("Your name", V.Muted), name, error));

        void Go(DeckSelectMode mode)
        {
            var clean = Majik.Client.Session.Online.Handshake.CleanName(name.Text);
            if (clean == null)
            {
                error.Text = Majik.Client.Ui.Online.OnlineCopy.NameNeeded;
                return;
            }
            host.Settings.OnlineName = clean;
            host.Settings.Save();
            host.DeckMode = mode;
            Close();
            host.GoTo(Screens.DeckSelect);
        }

        AddButton("Host a game", V.Primary, () => Go(DeckSelectMode.Host));
        AddButton("Join a game", V.Secondary, () => Go(DeckSelectMode.Join));
        AddButton("Cancel", V.Secondary, Close);
        name.CallDeferred(Control.MethodName.GrabFocus);
    }
}
