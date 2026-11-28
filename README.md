# majik.client

Desktop client for **Majik**, an open-source Magic: The Gathering rules engine. Runs the
engine in-process and plays against the built-in bot. Built with Godot 4 (.NET) on top of two
plain .NET libraries.

Status: M1 in progress. The session and presentation layers exist; the Godot project is
added by a later task.

## Layout

```
Majik.Client.sln
src/Majik.Client.Session/         IGameSession, GameHost (engine on a background task), LocalGameSession
src/Majik.Client.Presentation/    MatchViewModel (Pump), MatchView, prompt models, Intents, card text (no Godot)
tests/Majik.Client.Session.Tests/
tests/Majik.Client.Presentation.Tests/
```

## Prerequisites

- .NET SDK 10.0.104 or later feature band (see `global.json`).
- A checkout of [`majik.core`](https://github.com/bg9m9r/majik) **beside** this repo
  (`../majik.core`). The client references `Majik.Core`, `Majik.Core.Api` and `Majik.Bot`
  from it by `ProjectReference`. In the umbrella repo both are submodules, so this holds.

## Build and test

The only package source is nuget.org. `nuget.config` here supplies it for the client
projects, but the engine projects in `../majik.core` sit outside this repo and do not see it,
so always pass the source explicitly:

```powershell
dotnet restore Majik.Client.sln --source https://api.nuget.org/v3/index.json
dotnet build   Majik.Client.sln --no-restore
dotnet test    Majik.Client.sln --no-build
```

The full-game suite (`FullGameTests`) plays a scripted-human game for every ordered pair of
built-in decks with seeds 1, 2 and 3, under an active and a passive policy (3,750 games, about
80 s on a 16-thread machine). To skip it:

```powershell
dotnet test Majik.Client.sln --no-build --filter "Category!=FullGame"
```

## Licence

Apache-2.0. See `LICENSE` and `NOTICE`.
