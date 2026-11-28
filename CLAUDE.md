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
Godot project (game/, later task)        renders view state, raises intents; main thread only
Majik.Client.Presentation                 view state, prompt models, intents (no Godot)
Majik.Client.Session                      IGameSession; LocalGameSession wraps GameFacade
Majik.Core.Api / Majik.Core / Majik.Bot   from ../majik.core
```

- `IGameSession` is the only thing the rest of the client knows about a game. Its names and
  signatures are fixed by the plan's "Shared interfaces" block; do not rename them.
- `LocalGameSession`: human = Alice (default `RemoteAgent`), bot = Bob (`BotPlayerAgent`).
  The engine runs inside `Task.Run`; engine callbacks (prompts, events) only enqueue onto a
  `ConcurrentQueue<SessionMessage>` that the UI thread drains with `TryDequeue`.
- Rejected commands (`InvalidOperationException` from `GameFacade.SubmitAsync`) come back as
  `SubmitResult(false, reason)`; `SubmitAsync` never throws for a rejection.
- Event-handler faults (`GameFacade.OnEventHandlerError`, process-wide static) are routed per
  game through `EngineFaultRouter` to that game's `EndedMessage(Faulted)`.

## Global constraints (from the plan)

- `net10.0` everywhere; nullable on; warnings are errors.
- The engine never runs on Godot's main thread. Session callbacks never touch Godot objects.
- No rules logic in the client: legality comes only from the prompt and state DTOs.
- No `Majik.Core` type other than `Majik.Core.Api` DTOs/commands in `Presentation`'s public
  API or in any Godot script. (`Session` may use engine types internally.)
- Godot scripts hold no game logic; gestures become commands in `Presentation`.
- Godot is fetched by `tools/get-godot.ps1` into `tools/godot/` (gitignored). No system
  installs; never open the Godot editor GUI.
- Licence Apache-2.0. No card images, no network calls at runtime.
- Cite Comprehensive Rules numbers where a rule decides behaviour.
- Commit after every task with a conventional message.

## Tests

xUnit + FluentAssertions. Session tests start real engine games, so they share the
`EngineSession` xUnit collection (no intra-collection parallelism). `FullGameTests` plays the
scripted human (`SimplePromptAnswerer`) against the bot; known engine defects that stop a
game are listed in `tests/Majik.Client.Session.Tests/KnownStuckGames.cs` and skipped with a
reason. The suite covers every ordered deck pair with seeds 1-3 (1,875 games), split over
eight `FullGameTests_ShardN` classes so xUnit runs them in parallel; about 25 s on 16 threads.
