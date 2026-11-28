# CLAUDE.md

Guidance for Claude Code working in **majik.client**, the desktop client for the Majik
MTG rules engine.

Design: `../docs/superpowers/specs/2026-11-27-godot-desktop-client-design.md` (umbrella repo).
Plan: `../docs/superpowers/plans/2026-11-27-godot-desktop-client-m1.md`.

## Build and test

The engine is referenced from the sibling checkout `../majik.core`. Those projects do not see
this repo's `nuget.config`, so always pass the nuget.org source:

```powershell
dotnet restore Majik.Client.sln --source https://api.nuget.org/v3/index.json
dotnet build   Majik.Client.sln --no-restore
dotnet test    Majik.Client.sln --no-build
dotnet test    Majik.Client.sln --no-build --filter "Category!=FullGame"   # skip the full-game suite
```

Never change user- or machine-level NuGet config. Never edit `../majik.core` from a client
task; engine changes are separate PRs on that repo.

## Layers

```
Godot project (game/)                     renders view state, raises intents; main thread only
Majik.Client.Ui                           Godot-free UI logic: layouts, selections, auto-pass (tested)
Majik.Client.Presentation                 view state, prompt models, intents, image cache (no Godot)
Majik.Client.Session                      IGameSession; LocalGameSession wraps GameFacade
Majik.Core.Api / Majik.Core / Majik.Bot   from ../majik.core
```

- `IGameSession` is the only thing the rest of the client knows about a game. Its names and
  signatures are fixed by the plan's "Shared interfaces" block; do not rename them.
- `GameHost` owns one engine game (facade, engine task, fault routing, disposal) and is
  seat-agnostic: each seat (`Seat.Alice` / `Seat.Bob`) is `SeatController.Human` (default
  `RemoteAgent`, driven through `host.SessionFor(seat)`) or `SeatController.Bot`
  (`BotPlayerAgent`, `BotPolicy.Heuristic` by default; never make MCTS the default). Nothing may
  assume one human seat or that the viewer is Alice.
- `LocalGameSession` is a thin wrapper: human = Alice, bot = Bob. Disposing it disposes the host.
- The engine runs inside `Task.Run`; engine callbacks (prompts, events) only enqueue onto each
  seat session's `ConcurrentQueue<SessionMessage>`, which the UI thread drains with `TryDequeue`.
- A refused answer comes back as `SubmitResult.Rejected(reason)` and the same prompt stays
  pending (the engine raises no new prompt); `SubmitAsync` never throws for a rejection.
- `GetState()` off the engine thread returns the engine's published snapshot (exact at a prompt).
- `ConcedeAsync` calls `GameFacade.ConcedeAsync`: `Lost` for the conceder, `Won` for the other seat.
- Event-handler faults (`GameFacade.OnEventHandlerError`, process-wide static) are routed per
  game through `EngineFaultRouter` to that game's `EndedMessage(Faulted)`.

## Presentation

- `Prompts/PromptClassifier.Classify(PromptDto)` → one `PromptModel` record per prompt kind;
  a prompt it cannot read (or a required view missing) becomes `UnknownPrompt`.
- `Match/MatchViewBuilder.Build(state, viewerId, prompt)` → immutable `MatchView` (stack top
  first; highlights only from ids the viewer's prompt carries).
- `Match/MatchViewModel` is owned by the thread that constructs it. Call `Pump()` every frame;
  it drains the session, re-snapshots once and raises `Changed` once. `Submit` never throws:
  a refusal sets `LastRejection` and keeps `CurrentPrompt`.
- `Match/Intents` builds every `GameCommand`; Godot scripts never construct commands.
- `Cards/CardInfoService` reads printed card text from the embedded pool.
- `Cards/ScryfallImageCache` (`ICardImageCache`) fetches card images. Scryfall's rules, which
  it enforces: a generic `User-Agent` (`MajikClient/0.1`) and an `Accept` header on every
  request; at most 10 requests a second (at least 100 ms apart); honour 429 / Retry-After;
  cache forever and never re-download. Only the card name is sent. Tests use a fake
  `HttpMessageHandler`; automated tests never touch the network.

## Godot project (game/)

- `autoload/SessionHost` owns the session and the `MatchViewModel` (created on the main
  thread) and calls `Pump()` every frame. Screens: `scenes/` MainMenu, DeckSelect, Loading,
  Match, GameOver.
- Theme: every colour and size is in `theme/Tokens.cs`; `theme/NightglassTheme.cs` builds the
  one `Theme` (type variations in `NightglassTheme.V`). No per-node colour overrides outside
  the card scene, plates and arrows. Fonts load from `game/assets/fonts/` when present.
- Colour meaning is fixed: gold = playable, cyan = selectable / target, ember = attacking or
  on the stack, green = assigned blocker, dimmed = not actionable.
- `match/BoardView` keeps one `CardNode` per instance id; positions come from region
  controls plus `Majik.Client.Ui.Layout`. `match/prompts/` has one controller per prompt
  family (`PromptController.For`), each turning clicks into an `Intents` call.
- Client pass preference: `AutoPass` passes a priority window whose only actions are mana
  abilities unless Full control or a phase stop (bot's turn) says otherwise. It decides no
  legality.
- Debug: `--autoplay` (smoke) and `--gallery` (scripted boards, `debug/Gallery.cs`) are
  offline unless `--online`. See README for switches.
- Never open the editor GUI. An export runs Godot in editor mode, which writes `*.cs.uid`
  (ignored) and would upgrade the csproj if it lacked an explicit `TargetFramework`.

## Global constraints (from the plan)

- `net10.0` everywhere; nullable on; warnings are errors.
- The engine never runs on Godot's main thread. Session callbacks never touch Godot objects.
- No rules logic in the client: legality comes only from the prompt and state DTOs.
- No `Majik.Core` type other than `Majik.Core.Api` DTOs/commands in `Presentation`'s public
  API or in any Godot script. (`Session` may use engine types internally.)
- Godot scripts hold no game logic; gestures become commands in `Presentation`.
- Godot is fetched by `tools/get-godot.ps1` into `tools/godot/` (gitignored). No system
  installs; never open the Godot editor GUI.
- Licence Apache-2.0. The only runtime network use is the Scryfall image cache (can be turned
  off: setting or `--offline`). Card images are never committed.
- Cite Comprehensive Rules numbers where a rule decides behaviour.
- Commit after every task with a conventional message.

## Godot commands

```powershell
$g = "tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
dotnet build Majik.Client.sln
& $g --headless --path game -- --autoplay --seed=1     # smoke; exit 0 = pass
& $g --path game -- --gallery --shots=docs/screenshots # every modal + stress board
tools/export-windows.ps1                               # needs export templates (not downloaded)
```

## Tests

xUnit + FluentAssertions. Session tests start real engine games, so they share the
`EngineSession` xUnit collection (no intra-collection parallelism). `FullGameTests` plays the
scripted human (`SimplePromptAnswerer`) against the bot under both `AnswerPolicy.Active`
(plays lands, casts, attacks with everything eligible) and `AnswerPolicy.Passive`: every
ordered deck pair x seeds 1-3 x both policies (3,750 games), split over eight
`FullGameTests_ShardN` classes so xUnit runs them in parallel; about 80 s on 16 threads. Known
engine defects that stop a game are listed in `tests/Majik.Client.Session.Tests/KnownStuckGames.cs`
and skipped with a reason. Games are not reproducible per seed (the heuristic bot's combat
search is wall-clock bounded), so defects that strike only some runs are matched by failure
signature (`KnownStuckGames.IntermittentFaults`) and written to the test output, not failed.
