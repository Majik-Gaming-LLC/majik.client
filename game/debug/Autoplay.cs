using Godot;
using Majik.Client.Game.Autoload;
using Majik.Client.Game.Scenes;
using Majik.Client.Presentation.Match;
using Majik.Client.Presentation.Prompts;
using Majik.Client.Session;
using Majik.Client.Session.Scripting;

namespace Majik.Client.Game.Debug;

/// <summary>
/// Smoke path: <c>-- --autoplay [--seed=N] [--deck=Prowess] [--bot=Burn] [--policy=active|passive]
/// [--bind=loopback with --host] [--games=1] [--delay-ms=40] [--shots=dir] [--timeout-s=90] [--live[=dir] --turns=N]</c>.
/// <c>--policy=thorough</c> also uses each non-mana ability once per step. <c>--clicks[=mouse|keyboard]</c>
/// (#94): every answer is performed only by pressing its on-screen control (<see cref="UiDriver.Strict"/>);
/// a prompt or choice no control does is exit 2, naming them.
/// <c>--live</c>: play the human seat (rendering, not headless) for N turns and save one
/// screenshot, as it is (not staged), the first time each prompt kind comes up, into
/// <c>docs/screenshots/live/</c> (or dir), named deck-vs-bot-seed-kind.
/// Walks the real flow (menu, deck select, loading, match, game over), answers every prompt with
/// <see cref="SimplePromptAnswerer"/> through the real <see cref="MatchViewModel"/> while the real
/// scenes render, and exits 0. Exit codes: 1 exception, 2 unanswerable or unknown prompt,
/// 3 engine fault, 4 no progress, 5 refused too often.
/// </summary>
public partial class Autoplay : Node
{
    private SimplePromptAnswerer _answerer = null!;
    private int _gamesWanted;
    private int _gamesDone;
    private bool _dropped;
    private bool _announced;
    private double _delay;
    private double _sinceAnswer;
    private double _sinceProgress;
    private double _timeout;
    private double _sceneTime;
    private Node? _scene;
    private MatchViewModel? _watched;
    private PromptModel? _answered;
    private int _rejections;
    private bool _done;
    private Screenshots? _shots;
    private readonly HashSet<string> _prompted = new();
    private Screenshots? _live;
    private int _turns;
    private readonly HashSet<string> _liveSeen = new();

    public static bool Active { get; private set; }

    public override void _Ready()
    {
        Active = true;
        var a = SessionHost.Instance.Args;
        // The seed also decides which "up to" targets prompts get no target (#116).
        var seed = a.GetInt("seed", 1);
        _answerer = a.Get("policy") switch
        {
            "passive" => new SimplePromptAnswerer(AnswerPolicy.Passive, seed: seed),
            // As Active, and also uses each non-mana ability once per step (fetches, the Cauldron, loyalty).
            "thorough" => new SimplePromptAnswerer(AnswerPolicy.Thorough, new AnswerUsage(), seed),
            _ => new SimplePromptAnswerer(AnswerPolicy.Active, seed: seed),
        };
        _gamesWanted = a.GetInt("games", 1);
        _delay = a.GetInt("delay-ms", 40) / 1000.0;
        _timeout = a.GetInt("timeout-s", 90);
        if (a.Get("shots") is { Length: > 0 } dir) _shots = new Screenshots(dir);
        if (_shots != null) AddChild(_shots);
        if (a.Has("live"))
        {
            var liveDir = a.Get("live") is { Length: > 0 } d && d != "true" ? d
                : ProjectSettings.GlobalizePath("res://").TrimEnd('/') + "/../docs/screenshots/live";
            _live = new Screenshots(liveDir) { Settle = 0.5 };
            AddChild(_live);
            _turns = a.GetInt("turns", 6);
        }
        if (a.Has("clicks"))
        {
            // #94: the answer is picked as always, then done only by pressing the on-screen control.
            // A control missing or not doing it (or a board candidate with no node, #102) ends the run
            // with exit 2; nothing is submitted behind the screen's back.
            var input = a.Get("clicks") == "keyboard" ? DriveInput.Keyboard : DriveInput.Mouse;
            _reportDir = a.Get("audit") is { Length: > 0 } rd ? rd : ProjectSettings.GlobalizePath("user://clicks");
            _driver = new UiDriver(input, CaptureNow) { Strict = true, Unanswerable = why => Fail(2, $"unanswerable via the screen: {why}") };
            AddChild(_driver);
        }
        else if (a.Has("via-ui"))
        {
            var input = a.Get("via-ui") == "keyboard" ? DriveInput.Keyboard : DriveInput.Mouse;
            _reportDir = a.Get("audit") is { Length: > 0 } rd ? rd : ProjectSettings.GlobalizePath("user://via-ui");
            _driver = new UiDriver(input, CaptureNow);
            AddChild(_driver);
        }
        if (a.Has("audit-every") && a.Get("audit") is { Length: > 0 } auditDir)
        {
            _every = new Screenshots(System.IO.Path.Combine(auditDir, "img")) { Settle = 0.5 };
            AddChild(_every);
            _turns = a.GetInt("turns", 0);
        }
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Fail(1, $"unhandled exception: {e.ExceptionObject}");
        Log($"autoplay: policy={_answerer.Policy} games={_gamesWanted} seed={a.GetInt("seed", 1)}");
    }

    private static void Log(string line) => GD.Print($"[autoplay] {line}");

    private void Fail(int code, string why)
    {
        if (_done) return;
        _done = true;
        if (_driver != null) WriteDriverReport();
        GD.PrintErr($"[autoplay] FAILED ({code}): {why}");
        SessionHost.Instance.Quit(code);
    }

    private void Succeed()
    {
        if (_done) return;
        if (_driver != null)
        {
            WriteDriverReport();
            if (_driver.Failures.Count > 0)
            {
                _done = true;
                GD.PrintErr($"[autoplay] FAILED (6): {_driver.Failures.Count} on-screen answer(s) did not work");
                SessionHost.Instance.Quit(6);
                return;
            }
        }
        _done = true;
        Log("done: exit 0");
        SessionHost.Instance.Quit(0);
    }

    private UiDriver? _driver;
    private int _driven;
    private string _reportDir = "";

    /// <summary>Save the screen now (a driver failure), returning the file.</summary>
    private string? CaptureNow(string name)
    {
        var dir = System.IO.Path.Combine(_reportDir, "img");
        System.IO.Directory.CreateDirectory(dir);
        var path = System.IO.Path.Combine(dir, name + ".png");
        return GetViewport().GetTexture().GetImage().SavePng(path) == Error.Ok ? path : null;
    }

    private void WriteDriverReport()
    {
        var o = SessionHost.Instance.Options;
        var name = $"{(_driver!.Strict ? "clicks" : "via-ui")}-{_driver.Input.ToString().ToLowerInvariant()}-{o?.PlayerDeck}-vs-{o?.OpponentDeck}-s{o?.Seed}".ToLowerInvariant();
        System.IO.Directory.CreateDirectory(_reportDir);
        var report = new { Input = _driver.Input.ToString(), Game = name, _driver.Exercised, _driver.AutoAnswered, _driver.Notices, _driver.Failures, NoOpCasts = _answerer.Findings };
        System.IO.File.WriteAllText(System.IO.Path.Combine(_reportDir, name + ".json"),
            System.Text.Json.JsonSerializer.Serialize(report, VisualRecorder.Json));
        Log($"via-ui: exercised {string.Join(", ", _driver.Exercised.Select(kv => $"{kv.Key} {kv.Value}"))}; failures {_driver.Failures.Count}");
        // What the client answered by itself (auto-pass), so not driven through a control.
        Log($"via-ui: answered by the client itself {(_driver.AutoAnswered.Count == 0 ? "none" : string.Join(", ", _driver.AutoAnswered.Select(kv => $"{kv.Key} {kv.Value}")))}");
        Log($"via-ui: casts taken back by the engine {_driver.Notices.Count}" + string.Concat(_driver.Notices.Select(n => $"\n  notice: {n}")));
        // A cast the engine accepted that changed nothing (offered again in the same step): a finding, never retried.
        Log($"via-ui: no-op casts {_answerer.Findings.Count}" + string.Concat(_answerer.Findings.Select(f => $"\n  finding: {f}")));
    }

    public override void _Process(double delta)
    {
        if (_done || _driver is { Busy: true } || _shots is { Busy: true } || _live is { Busy: true } || _every is { Busy: true }) return;
        var host = SessionHost.Instance;
        var scene = GetTree().CurrentScene;
        if (scene != _scene)
        {
            _scene = scene;
            _sceneTime = 0;
        }
        _sceneTime += delta;
        _sinceProgress += delta;
        if (_sinceProgress > _timeout) { Fail(4, $"no progress for {_timeout} s on {scene?.Name}"); return; }

        try
        {
            switch (scene)
            {
                case MainMenu when _sceneTime > 0.6:
                    if (Shot("01-main-menu")) return;
                    Progress();
                    // Online smoke: --host [--port=N --code=X] or --join=host:port#CODE.
                    host.DeckMode = host.Args.Has("host") ? DeckSelectMode.Host : host.Args.Get("join") != null ? DeckSelectMode.Join : DeckSelectMode.Bot;
                    if (host.DeckMode != DeckSelectMode.Bot) host.Settings.OnlineName = host.DeckMode == DeckSelectMode.Host ? "Host" : "Guest";
                    host.GoTo(Screens.DeckSelect);
                    _scene = null;
                    break;
                case DeckSelect when _sceneTime > 0.8 && host.DeckMode != DeckSelectMode.Bot:
                    Progress();
                    if (host.DeckMode == DeckSelectMode.Host) host.StartHosting(host.Args.Get("deck") ?? "Burn");
                    else host.PrepareJoining(host.Args.Get("deck") ?? "Prowess");
                    _scene = null;
                    break;
                case Lobby when _sceneTime > 0.8:
                    if (host.OnlineError is { } why) { Fail(7, $"online: {why}"); return; }
                    if (!host.IsOnlineHost && host.Joining == null)
                    {
                        if (Shot("03-lobby-join")) return;
                        if (!Majik.Client.Session.Online.Invite.TryParse(host.Args.Get("join"), out var invite, out var bad)) { Fail(7, $"bad --join: {bad}"); return; }
                        host.StartJoining(invite!);
                    }
                    else if (host.IsOnlineHost)
                    {
                        if (Shot("03-lobby-host")) return;
                        if (!_announced && host.Hosting is { } hosting) { _announced = true; Log($"hosting on port {((Majik.Client.Session.Online.Transport.TcpHostTransport)hosting.Transport).Port} code {hosting.Code} bound {((Majik.Client.Session.Online.Transport.TcpHostTransport)hosting.Transport).BoundAddress}"); }
                        Progress(); // waiting for the guest is not a stall
                    }
                    break;
                case DeckSelect deck when _sceneTime > 0.8:
                    var a = host.Args;
                    deck.Choose(a.Get("deck") ?? "Prowess");
                    deck.SetBotDeck(a.Get("bot") ?? "Burn");
                    if (Shot("02-deck-select")) return;
                    Progress();
                    deck.StartGame(a.GetInt("seed", 1));
                    _scene = null;
                    break;
                case Match:
                    if (host.Args.GetInt("drop-at-turn", 0) is var dropAt and > 0 && !_dropped && host.Session is Majik.Client.Session.Online.RemoteGameSession remote
                        && host.ViewModel?.View is { } v && v.TurnNumber >= dropAt)
                    {
                        _dropped = true;
                        Log($"dropping the link at turn {v.TurnNumber}");
                        _ = remote.DropLink().AsTask();
                    }
                    DriveMatch(host, delta);
                    break;
                case GameOver over when _sceneTime > 0.8:
                    var r = host.LastResult!;
                    Log($"game {_gamesDone + 1} over: {r.Ended.Outcome} turn {r.FinalView.TurnNumber} seed {r.Options.Seed}");
                    if (r.ConnectionText != null && r.Ended.Outcome == GameOutcome.Faulted) { Fail(7, $"online: {r.ConnectionText}"); return; }
                    if (r.Ended.Outcome == GameOutcome.Faulted) { Fail(3, $"engine fault: {r.Ended.FaultText}"); return; }
                    if (Shot($"90-game-over-{_gamesDone + 1}")) return;
                    _gamesDone++;
                    Progress();
                    if (_gamesDone >= _gamesWanted) Succeed();
                    else
                    {
                        over.PlayAgain();
                        _scene = null;
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            Fail(1, ex.ToString());
        }
    }

    private void Progress() => _sinceProgress = 0;

    /// <summary>Queue a screenshot (once per name); true while it is being taken.</summary>
    private bool Shot(string name) => _shots?.Take(name) ?? false;

    private void DriveMatch(SessionHost host, double delta)
    {
        var vm = host.ViewModel;
        if (vm == null) return;
        if (vm != _watched)
        {
            _watched = vm;
            _answered = null;
            vm.Changed += Progress;
        }
        if (vm.Ended != null || vm.IsSubmitting) return;
        if ((_live != null || (_every != null && _turns > 0)) && vm.View.TurnNumber > _turns)
        {
            Log($"live: {_turns} turns played");
            Succeed();
            return;
        }
        var prompt = vm.CurrentPrompt;
        if (prompt == null) return;
        if (prompt is UnknownPrompt u) { Fail(2, $"unknown prompt: {u.Reason}"); return; }
        if (prompt.IsEmptyRequired && prompt is not TargetsPrompt) { Fail(2, $"required pick with nothing offered: {prompt.Text}"); return; }

        if (ReferenceEquals(prompt, _answered))
        {
            // Same prompt still up: either it was refused (try again) or the reply is in flight.
            if (vm.LastRejection == null) return;
            if (++_rejections > 50) { Fail(5, $"refused {_rejections} times; last: {vm.LastRejection}"); return; }
            Log($"refused: {vm.LastRejection}");
        }

        _sinceAnswer += delta;
        if (_sinceAnswer < _delay) return;
        if (GetTree().CurrentScene is Match match && match.TryDebugShot(prompt, _shots, _prompted)) return;
        if (_live != null && LiveShot(host, vm, prompt)) return;
        if (_every != null && EveryShot(host, vm, prompt)) return;

        var state = host.Session?.GetState();
        if (state == null) return;
        GameCommandAnswer(vm, prompt, state);
    }

    private Screenshots? _every;
    private PromptModel? _everyShot;
    private int _everyCount;

    // --audit-every: capture (and so audit) the settled screen at every prompt for the viewer.
    private bool EveryShot(SessionHost host, MatchViewModel vm, PromptModel prompt)
    {
        if (ReferenceEquals(prompt, _everyShot)) return _every!.Busy;
        _everyShot = prompt;
        var o = host.Options!;
        var name = $"{o.PlayerDeck}-vs-{o.OpponentDeck}-s{o.Seed}-{++_everyCount:000}-{LiveKind(prompt, vm.View)}".ToLowerInvariant();
        return _every!.Take(name);
    }

    // The first time each prompt kind comes up, capture the screen as the player sees it.
    private bool LiveShot(SessionHost host, MatchViewModel vm, PromptModel prompt)
    {
        var kind = LiveKind(prompt, vm.View);
        // A developed board: the first prompt of every third turn from turn 6.
        var turn = vm.View.TurnNumber;
        if (turn >= 6 && turn % 3 == 0 && _liveSeen.Add($"board-t{turn:00}"))
        {
            var b = host.Options!;
            return _live!.Take($"{b.PlayerDeck}-vs-{b.OpponentDeck}-s{b.Seed}-board-t{turn:00}".ToLowerInvariant());
        }
        if (!_liveSeen.Add(kind)) return false;
        var o = host.Options!;
        var name = $"{o.PlayerDeck}-vs-{o.OpponentDeck}-s{o.Seed}-{kind}".ToLowerInvariant();
        Log($"live shot: {name} (turn {vm.View.TurnNumber}: {prompt.Text})");
        return _live!.Take(name);
    }

    private static string LiveKind(PromptModel prompt, MatchView view)
    {
        var kind = prompt.GetType().Name.Replace("Prompt", "").ToLowerInvariant();
        return prompt switch
        {
            PriorityPrompt when view.Stack.Count > 0 => kind + "-stack",
            PriorityPrompt when !view.IsYourTurn => kind + "-their-turn",
            ChoicePrompt { IsModes: true } => kind + "-modes",
            ChoicePrompt c => kind + "-" + c.Kind.ToLowerInvariant() + (c.Cards.Count > 0 ? "-cards" : ""),
            _ => kind,
        };
    }

    private void GameCommandAnswer(MatchViewModel vm, PromptModel prompt, Majik.Core.Api.Dtos.GameStateDto state)
    {
        Majik.Core.Api.Commands.GameCommand command;
        try
        {
            command = _answerer.Answer(prompt.Raw, state);
        }
        catch (UnanswerablePromptException ex)
        {
            Fail(2, $"unanswerable: {ex.Message}");
            return;
        }
        _answered = prompt;
        _sinceAnswer = 0;
        if (_driver != null && GetTree().CurrentScene is Match screen)
        {
            var o = SessionHost.Instance.Options!;
            _driver.Drive(screen, vm, prompt, command, $"{o.PlayerDeck}-vs-{o.OpponentDeck}-s{o.Seed}-t{vm.View.TurnNumber}-{++_driven:000}".ToLowerInvariant());
            return;
        }
        _ = vm.Submit(command);
    }
}
