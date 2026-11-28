using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Theme;
using Majik.Client.Game.Ui;
using Majik.Client.Presentation.Cards;
using Majik.Client.Session;
using Majik.Client.Ui.Decks;
using static Majik.Client.Game.Theme.UiKit;
using V = Majik.Client.Game.Theme.NightglassTheme.V;

namespace Majik.Client.Game.Scenes;

/// <summary>
/// Deck select (Decks.dc.html): your deck from <see cref="BuiltInDecks.Names"/> with a search
/// box, the bot's deck, an optional seed, Start. Only facts from the deck lists are shown.
/// </summary>
public partial class DeckSelect : Control
{
    private readonly Dictionary<string, Button> _tiles = new();
    private readonly Dictionary<string, DeckSummary> _summaries = new();
    private GridContainer _grid = null!;
    private Label _showing = null!;
    private Label _yourDeck = null!;
    private Label _yourCounts = null!;
    private Label _botDeck = null!;
    private LineEdit _seed = null!;
    private Button _start = null!;
    private Task<Dictionary<string, DeckSummary>>? _loading;

    private static SessionHost Host => SessionHost.Instance;

    public override void _Ready()
    {
        var names = BuiltInDecks.Names;
        Host.ChosenDeck ??= names.Contains("Prowess") ? "Prowess" : names[0];
        Host.ChosenBotDeck ??= names.Contains("Burn") ? "Burn" : names[^1];

        AddChild(new TableBackground(Tokens.TableCentre, 0.5f, 0.4f).Full());

        // ── Left: your deck ─────────────────────────────────────────────
        var search = new LineEdit { PlaceholderText = $"Search {names.Count} decks", ClearButtonEnabled = true }.MinSize(0, 44);
        search.TextChanged += Filter;
        _grid = new GridContainer { Columns = 2 };
        _grid.AddThemeConstantOverride("h_separation", 16);
        _grid.AddThemeConstantOverride("v_separation", 16);
        _grid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var name in names)
        {
            var tile = Button(name, V.Tile, () => Choose(name), 96);
            tile.ToggleMode = true;
            tile.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            tile.Alignment = HorizontalAlignment.Left;
            tile.ButtonPressed = name == Host.ChosenDeck;
            _tiles[name] = tile;
            _grid.AddChild(tile);
        }
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }.Expand(true, true);
        // Room for the selected tile's glow, which the scroll container would otherwise clip.
        var pad = Margin(_grid, 20, 20, 20, 20);
        pad.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(pad);
        _showing = Label("", V.Muted);
        var left = VBox(22,
            VBox(6, Label("Play against the bot", V.Eyebrow), Label("Choose your deck", V.Title)),
            search, scroll, _showing).Expand(true, true);

        // ── Right: your match ───────────────────────────────────────────
        _yourDeck = Label("", V.ModalTitle);
        _yourCounts = Label("Reading the deck list...", V.Sub, wrap: true);
        var viewList = Button("View deck list", null, () => ShowDeckList(Host.ChosenDeck!), 44);
        viewList.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _botDeck = Label("", V.ModalTitle);
        var change = Button("Change", null, ChangeBotDeck, 44);
        var random = Button("Random", null, () => SetBotDeck(names[System.Random.Shared.Next(names.Count)]), 44);
        _seed = new LineEdit { PlaceholderText = "Random", MaxLength = 9 }.MinSize(0, 44);
        _start = Button("Start game", V.Primary, StartGame, 76);
        var back = Button("Back to menu", null, () => Host.GoTo(Screens.MainMenu), 44);
        var right = VBox(18,
            Label("Your match", V.Eyebrow),
            VBox(4, Label("You play", V.Muted), _yourDeck, _yourCounts, viewList),
            Divider(),
            VBox(4, Label("The bot plays", V.Muted), _botDeck, HBox(8, change, random)),
            Divider(),
            VBox(8, Label("Seed (optional; the same seed and decks replay the same shuffle)", V.Muted, wrap: true), _seed),
            Spacer(),
            VBox(10, _start, back));
        foreach (var b in new Control[] { change, random }) b.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var panel = Panel(V.Log, Margin(right, 12, 12, 12, 12)).MinSize(360, 0);

        var columns = HBox(40, left, panel);
        AddChild(Margin(columns, 56, 40, 56, 40).Full());

        Refresh();
        Filter("");
        _loading = Task.Run(() => names.ToDictionary(n => n, n => DeckSummary.From(n, BuiltInDecks.GetCardNames(n), CardInfoService.Shared)));
        _start.CallDeferred(Control.MethodName.GrabFocus);
    }

    public override void _Process(double delta)
    {
        if (_loading is { IsCompleted: true } done)
        {
            _loading = null;
            if (done.IsCompletedSuccessfully)
            {
                foreach (var (k, v) in done.Result) _summaries[k] = v;
                foreach (var (name, tile) in _tiles)
                    if (_summaries.TryGetValue(name, out var s))
                        tile.Text = $"{name}\n{ColourWords(s.Colours)} · {s.CardCount} cards";
                Refresh();
            }
            else
            {
                _yourCounts.Text = "The deck list could not be read.";
            }
        }
    }

    private static Control Divider() => new ColorRect { Color = new Color(1f, 0.886f, 0.667f, 0.22f), CustomMinimumSize = new Vector2(0, 1) };

    private static string ColourWords(string colours) => colours.Length == 0 ? "Colourless"
        : string.Join("/", colours.Select(c => c switch { 'W' => "White", 'U' => "Blue", 'B' => "Black", 'R' => "Red", 'G' => "Green", _ => "" }));

    private void Filter(string text)
    {
        var shown = 0;
        foreach (var (name, tile) in _tiles)
        {
            tile.Visible = text.Length == 0 || name.Contains(text, StringComparison.OrdinalIgnoreCase);
            if (tile.Visible) shown++;
        }
        _showing.Text = $"Showing {shown} of {_tiles.Count}";
    }

    public void Choose(string deck)
    {
        Host.ChosenDeck = deck;
        foreach (var (name, tile) in _tiles) tile.SetPressedNoSignal(name == deck);
        Refresh();
    }

    public void SetBotDeck(string deck)
    {
        Host.ChosenBotDeck = deck;
        Refresh();
    }

    private void Refresh()
    {
        _yourDeck.Text = Host.ChosenDeck;
        _botDeck.Text = Host.ChosenBotDeck;
        _yourCounts.Text = _summaries.TryGetValue(Host.ChosenDeck!, out var s) ? s.CountsLine : "Reading the deck list...";
    }

    private void ChangeBotDeck()
    {
        var modal = new ModalShell().Set("The bot plays", "Choose the bot's deck");
        modal.PanelWidth = 640;
        var grid = new GridContainer { Columns = 3 };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        foreach (var name in BuiltInDecks.Names)
        {
            var b = Button(name, V.Chip, () => { SetBotDeck(name); modal.QueueFree(); }, 44);
            b.ToggleMode = true;
            b.ButtonPressed = name == Host.ChosenBotDeck;
            b.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            grid.AddChild(b);
        }
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }.MinSize(0, 420);
        grid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(grid);
        modal.Body.AddChild(scroll);
        modal.AddButton("Cancel", V.Secondary, modal.QueueFree);
        AddChild(modal);
    }

    private void ShowDeckList(string deck)
    {
        var modal = new ModalShell();
        modal.PanelWidth = 560;
        var summary = _summaries.TryGetValue(deck, out var s) ? s : null;
        modal.Set("Deck list", deck, summary?.CountsLine ?? "");
        var text = new RichTextLabel { BbcodeEnabled = false, FitContent = true, SelectionEnabled = true };
        var lines = summary?.Entries.Select(e => $"{e.Count}  {e.Name}") ?? BuiltInDecks.GetCardNames(deck).GroupBy(n => n).Select(g => $"{g.Count()}  {g.Key}");
        text.Text = string.Join("\n", lines);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled }.MinSize(0, 460);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.AddChild(text);
        modal.Body.AddChild(scroll);
        modal.AddButton("Close", V.Secondary, modal.QueueFree);
        AddChild(modal);
        modal.FocusFirstButton();
    }

    /// <summary>Start with the chosen decks and seed (random when the box is empty).</summary>
    public void StartGame()
    {
        var seed = int.TryParse(_seed.Text.Trim(), out var n) ? n : System.Random.Shared.Next(1, 1_000_000);
        CardImages.Instance?.Prefetch(BuiltInDecks.GetCardNames(Host.ChosenDeck!).Concat(BuiltInDecks.GetCardNames(Host.ChosenBotDeck!)));
        Host.StartLocalGame(new LocalGameOptions("You", Host.ChosenDeck!, Host.ChosenBotDeck!, seed));
    }

    /// <summary>Debug/autoplay: start with an explicit seed.</summary>
    public void StartGame(int seed)
    {
        _seed.Text = seed.ToString(System.Globalization.CultureInfo.InvariantCulture);
        StartGame();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && GetChildren().OfType<ModalShell>().LastOrDefault() is { } modal)
        {
            modal.QueueFree();
            GetViewport().SetInputAsHandled();
        }
    }
}
