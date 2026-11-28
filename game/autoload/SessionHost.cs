using Godot;
using Majik.Client.Game.Debug;
using Majik.Client.Game.Theme;
using Majik.Client.Presentation.Cards;
using Majik.Client.Presentation.Match;
using Majik.Client.Session;

namespace Majik.Client.Game.Autoload;

/// <summary>Screen scene paths.</summary>
public static class Screens
{
    public const string MainMenu = "res://scenes/MainMenu.tscn";
    public const string DeckSelect = "res://scenes/DeckSelect.tscn";
    public const string Loading = "res://scenes/Loading.tscn";
    public const string Match = "res://scenes/Match.tscn";
    public const string GameOver = "res://scenes/GameOver.tscn";
}

/// <summary>How a game ended, kept for the game-over screen after the session is gone.</summary>
/// <param name="SafetyNet">The engine's loop safety net ended the game (its message): a draw, but an engine fault.</param>
/// <param name="Recap">The final blow and the game's counts, from the events (#20).</param>
public sealed record MatchResult(EndedMessage Ended, MatchView FinalView, IReadOnlyList<LogEntry> Log, LocalGameOptions Options,
    string? SafetyNet = null, GameRecap? Recap = null);

/// <summary>
/// Autoload. Owns the one live game: starts it off the main thread behind the loading screen,
/// creates the <see cref="MatchViewModel"/> on the main thread (which then owns it), pumps it
/// every frame, and disposes the session when the match screen is left or the window closes.
/// </summary>
public partial class SessionHost : Node
{
    private readonly List<Task> _disposals = new();
    private Task<LocalGameSession>? _starting;
    private bool _abandonStart;
    private bool _quitting;

    public static SessionHost Instance { get; private set; } = null!;

    public CommandLine Args { get; private set; } = CommandLine.Parse([]);

    public ClientSettings Settings { get; private set; } = new();

    /// <summary>The live session, or null outside a match.</summary>
    public IGameSession? Session { get; private set; }

    /// <summary>The live view model (main-thread owned), or null outside a match.</summary>
    public MatchViewModel? ViewModel { get; private set; }

    /// <summary>Options of the current or last game.</summary>
    public LocalGameOptions? Options { get; private set; }

    /// <summary>Set when starting a game failed.</summary>
    public string? StartError { get; private set; }

    public bool IsStarting => _starting != null;

    /// <summary>The last finished game.</summary>
    public MatchResult? LastResult { get; private set; }

    /// <summary>Your deck choice on the deck-select screen (kept between visits).</summary>
    public string? ChosenDeck { get; set; }

    /// <summary>The bot's deck choice on the deck-select screen.</summary>
    public string? ChosenBotDeck { get; set; }

    /// <summary>The bot plays a random deck, picked when the game starts.</summary>
    public bool RandomBot { get; set; }

    /// <summary>Who plays first, as chosen on deck select (null = the coin flip, CR 103.1).</summary>
    public Seat? FirstSeat { get; set; }

    public override void _Ready()
    {
        Instance = this;
        Args = CommandLine.Parse(OS.GetCmdlineUserArgs());
        Settings = Args.Has("autoplay") || Args.Has("gallery") || Args.Has("scenario-host") ? new ClientSettings() : ClientSettings.Load();
        if (Args.Has("reduce-motion")) Settings.ReduceMotion = true;
        Table.CardNode.FreezeCues = Args.Has("freeze-cues");
        if (Args.Has("golden")) Golden();
#if DEBUG
        else if (Args.Has("scenario-host")) Steady(input: true);
#endif
        GetTree().Root.Theme = NightglassTheme.Build();
        GetTree().AutoAcceptQuit = false;
        GetTree().Root.MinSize = new Vector2I(1024, 640);
        // Space is the match screen's primary action; keep it from also pressing the focused button.
        foreach (var e in InputMap.ActionGetEvents("ui_accept"))
            if (e is InputEventKey { Keycode: Key.Space } or InputEventKey { PhysicalKeycode: Key.Space })
                InputMap.ActionEraseEvent("ui_accept", e);

        // The card pool is the slow part of the first game start; warm it while the menu shows.
        _ = Task.Run(() =>
        {
            try { CardInfoService.Shared.Preload(); }
            catch (Exception ex) { GD.PushWarning($"Card pool preload failed: {ex.Message}"); }
        });

        AddChild(new CardImages());
        if (Args.Has("autoplay")) AddChild(new Autoplay());
        if (Args.Has("gallery")) AddChild(new Gallery());
#if DEBUG
        if (Args.Has("scenario-host")) AddChild(new ScenarioHost());
#endif
        // Debug: --msaa=0|2|4|8 overrides the project's 2D MSAA (before/after anti-aliasing checks).
        if (Args.Get("msaa") is { } msaa && int.TryParse(msaa, out var samples))
            GetTree().Root.Msaa2D = samples switch { 2 => Viewport.Msaa.Msaa2X, 4 => Viewport.Msaa.Msaa4X, 8 => Viewport.Msaa.Msaa8X, _ => Viewport.Msaa.Disabled };
        Majik.Client.Game.Table.CardNode.BakeOff = Args.Has("no-bake");
        if (Args.Get("motion") is { Length: > 0 } motionDir) AddChild(new MotionRecorder(motionDir));
        if (Args.Get("audit") is { Length: > 0 } auditDir)
            AddChild(new VisualRecorder(auditDir, Args.Get("audit-layer") ?? (Args.Has("gallery") ? "gallery" : "live")));
        if (Args.Get("resolution") is { } res && res.Split('x') is [var w, var h]
            && int.TryParse(w, out var wi) && int.TryParse(h, out var hi))
            GetTree().Root.Size = new Vector2I(wi, hi);
        GetTree().Root.SizeChanged += FitBaseSize;
        FitBaseSize();
    }

    /// <summary>
    /// <c>--golden</c> (with <c>--gallery</c>): deterministic captures for the golden-image compare.
    /// Refuses to run online (baselines must never hold card art); every card is a text frame;
    /// no motion (pulses, tweens), cues frozen at their peak; the real mouse is ignored (no hover);
    /// 1440x900 unless <c>--resolution</c> says otherwise.
    /// </summary>
    public static bool IsGolden { get; private set; }

    /// <summary>The wall clock for anything drawn on screen (a fixed time in golden mode, so
    /// captures do not change with the time of day).</summary>
    public static DateTime Now => IsGolden ? new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Local) : DateTime.Now;

    private void Golden()
    {
        if (Args.Has("online"))
        {
            GD.PrintErr("[golden] refused: golden captures run offline only (baselines must never contain card art).");
            CallDeferred(MethodName.Quit, 2);
            return;
        }
        IsGolden = true;
        Steady(input: false);
    }

    /// <summary>The steady look of golden captures and UI scenario tests: text-only cards, no
    /// motion, cues frozen at their peak, a fixed window size; <paramref name="input"/> false also
    /// ignores the real mouse (no stray hover).</summary>
    private void Steady(bool input)
    {
        CardImages.TextOnly = true;
        Settings.ReduceMotion = true;
        Table.CardNode.FreezeCues = true;
        if (!input) GetTree().Root.GuiDisableInput = true;
        if (Args.Get("resolution") == null) GetTree().Root.Size = new Vector2I(1440, 900);
        GD.Print($"[steady] text-only cards, no motion{(input ? "" : ", input off")}; fonts: {(DirAccess.DirExistsAbsolute("res://assets/fonts") ? "project fonts" : "Godot's default font (project fonts absent)")}");
    }

    /// <summary>Keep text readable on small windows: when the 1440x900 base would be scaled
    /// below <see cref="Tokens.MinUiScale"/>, lay out at the smaller 1280x800 base instead.</summary>
    private void FitBaseSize()
    {
        var root = GetTree().Root;
        var size = root.Size;
        var scale = Mathf.Min(size.X / (float)Tokens.BaseSize.X, size.Y / (float)Tokens.BaseSize.Y);
        var target = scale < Tokens.MinUiScale ? Tokens.CompactBaseSize : Tokens.BaseSize;
        if (root.ContentScaleSize != target) root.ContentScaleSize = target;
    }

    public void GoTo(string scene) => CallDeferred(MethodName.ChangeScene, scene);

    private void ChangeScene(string scene)
    {
        var err = GetTree().ChangeSceneToFile(scene);
        if (err != Error.Ok) GD.PushError($"Could not open {scene}: {err}");
    }

    /// <summary>Start a local game against the bot; shows the loading screen, then the match.</summary>
    public void StartLocalGame(LocalGameOptions options)
    {
        EndMatch();
        Options = options;
        StartError = null;
        _abandonStart = false;
        _starting = Task.Run(() => LocalGameSession.Start(options));
        // Both decks' images, fetched while the engine starts; the match waits for them up to
        // ImageWait, then starts anyway and late images pop in as they arrive.
        ImageNames = BuiltInDecks.GetCardNames(options.PlayerDeck).Concat(BuiltInDecks.GetCardNames(options.BotDeck))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _images = CardImages.Instance?.Prefetch(ImageNames) ?? Task.CompletedTask;
        _imageDeadline = Time.GetTicksMsec() + (ulong)ImageWait.TotalMilliseconds;
        GoTo(Screens.Loading);
    }

    /// <summary>Use an already-built session (the debug gallery's scripted sessions).</summary>
    public void Attach(IGameSession session, LocalGameOptions options)
    {
        EndMatch();
        Options = options;
        Session = session;
        ViewModel = new MatchViewModel(session, CardInfoService.Shared);
        GoTo(Screens.Match);
    }

    /// <summary>How long the loading screen waits for card images; --await-images (design review)
    /// waits for all of them.</summary>
    public static TimeSpan ImageWait => Instance?.Args.Has("await-images") == true ? TimeSpan.FromSeconds(300) : TimeSpan.FromSeconds(12);

    /// <summary>The card names of the match being started (for the loading screen's progress).</summary>
    public IReadOnlyList<string> ImageNames { get; private set; } = [];

    private Task _images = Task.CompletedTask;
    private ulong _imageDeadline;
    private LocalGameSession? _ready;

    /// <summary>The engine is ready and the match waits for card images.</summary>
    public bool WaitingForImages => _ready != null;

    /// <summary>Leave the loading screen before the game is ready.</summary>
    public void AbandonStart() => _abandonStart = true;

    private double _uptime;

    public override void _Process(double delta)
    {
        // Debug: "--quit-after-s=N" takes the same path as closing the window.
        _uptime += delta;
        if (Args.Get("quit-after-s") is { } q && double.TryParse(q, System.Globalization.CultureInfo.InvariantCulture, out var limit) && _uptime > limit)
        {
            GD.Print($"[host] quit-after-s reached with a session {(Session == null ? "absent" : "live")}; closing.");
            Quit(0);
        }

        if (_starting is { IsCompleted: true } starting)
        {
            _starting = null;
            if (starting.IsFaulted || starting.IsCanceled)
            {
                StartError = starting.Exception?.GetBaseException().Message ?? "The game could not start.";
                GD.PushError($"Game start failed: {starting.Exception}");
            }
            else if (_abandonStart)
            {
                Track(starting.Result.DisposeAsync().AsTask());
            }
            else _ready = starting.Result;
        }
        if (_ready != null && (_abandonStart || _images.IsCompleted || Time.GetTicksMsec() >= _imageDeadline))
        {
            var ready = _ready;
            _ready = null;
            if (_abandonStart) Track(ready.DisposeAsync().AsTask());
            else
            {
                if (!_images.IsCompleted) GD.Print($"[images] starting the match before every image arrived ({CardImages.Instance?.Cached(ImageNames)})");
                Session = ready;
                // Constructed here, on the main thread, which from now on owns it.
                ViewModel = new MatchViewModel(Session, CardInfoService.Shared);
                GoTo(Screens.Match);
            }
        }

        ViewModel?.Pump();
    }

    /// <summary>The match screen saw the game end: keep the result, drop the session.</summary>
    public void FinishMatch(MatchResult result)
    {
        LastResult = result;
        EndMatch();
        GoTo(Screens.GameOver);
    }

    /// <summary>Dispose the live session (in the background) and forget the view model.</summary>
    public void EndMatch()
    {
        if (Session is not { } s) return;
        Session = null;
        ViewModel = null;
        Track(Task.Run(async () => await s.DisposeAsync().ConfigureAwait(false)));
    }

    private void Track(Task disposal)
    {
        _disposals.RemoveAll(t => t.IsCompleted);
        _disposals.Add(disposal.ContinueWith(t =>
        {
            if (t.Exception != null) GD.PushWarning($"Session dispose failed: {t.Exception.GetBaseException().Message}");
        }, TaskScheduler.Default));
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Quit(0);
    }

    /// <summary>End any game, wait briefly for the engine task to stop, then exit.</summary>
    public void Quit(int exitCode)
    {
        if (_quitting) return;
        _quitting = true;
        _abandonStart = true;
        EndMatch();
        if (_starting != null)
        {
            var pending = _starting;
            Track(pending.ContinueWith(t => t.IsCompletedSuccessfully ? t.Result.DisposeAsync().AsTask() : Task.CompletedTask,
                TaskScheduler.Default).Unwrap());
        }
        if (!Task.WaitAll(_disposals.ToArray(), TimeSpan.FromSeconds(5)))
            GD.PushWarning("A game session did not stop within 5 s; exiting anyway.");
        else if (_disposals.Count > 0)
            GD.Print("[host] game session disposed; engine task ended.");
        if (Majik.Client.Game.Table.CardNode.Bakes > 0)
            GD.Print($"[faces] {Majik.Client.Game.Table.CardNode.Bakes} bakes, {Majik.Client.Game.Table.CardNode.BakeMs / Majik.Client.Game.Table.CardNode.Bakes:0.00} ms each; "
                + $"peak {Majik.Client.Game.Table.CardNode.PeakAlive} baked faces, {Majik.Client.Game.Table.CardNode.PeakBytes / 1048576.0:0.0} MB");
        GetTree().Quit(exitCode);
    }
}

/// <summary>User command-line arguments (after <c>--</c>): <c>--flag</c> or <c>--key=value</c>.</summary>
public sealed class CommandLine
{
    private readonly Dictionary<string, string> _values;

    private CommandLine(Dictionary<string, string> values) => _values = values;

    public static CommandLine Parse(IEnumerable<string> args)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in args)
        {
            if (!raw.StartsWith("--", StringComparison.Ordinal)) continue;
            var body = raw[2..];
            var eq = body.IndexOf('=');
            if (eq < 0) values[body] = "";
            else values[body[..eq]] = body[(eq + 1)..];
        }
        return new CommandLine(values);
    }

    public bool Has(string key) => _values.ContainsKey(key);

    public string? Get(string key) => _values.TryGetValue(key, out var v) ? v : null;

    public int GetInt(string key, int fallback) => int.TryParse(Get(key), out var v) ? v : fallback;
}
