# majik.client

Desktop client for **Majik**, an open-source Magic: The Gathering rules engine. Runs the
engine in-process and plays against the built-in bot. Built with Godot 4 (.NET) on top of two
plain .NET libraries.

Status: M1. Play against the heuristic bot: menu, deck select, match, game over. Every
prompt the engine raises has a screen.

## Layout

```
Majik.Client.sln
src/Majik.Client.Session/         IGameSession, GameHost (engine on a background task), LocalGameSession
src/Majik.Client.Presentation/    MatchViewModel (Pump), MatchView, prompt models, Intents, card text,
                                  ScryfallImageCache (no Godot)
src/Majik.Client.Ui/              Godot-free UI logic: layouts, card faces, selections, auto-pass
game/                             Godot 4.7.2 .NET project (scenes, theme, match screen, debug tools)
tests/Majik.Client.Session.Tests/
tests/Majik.Client.Presentation.Tests/
tests/Majik.Client.Ui.Tests/
tools/                            get-godot.ps1, run.ps1, export-windows.ps1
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

## Run the game

Godot is portable and lives in `tools/godot/` (gitignored). `tools/get-godot.ps1 -From <dir>`
links an existing Godot 4.7.2 .NET folder; without `-From` it downloads the official zip.

```powershell
tools/run.ps1                       # build, then open the game window
tools/run.ps1 -NoBuild -- --offline # no network: cards show as text frames
```

Keys: Space = the big button (pass, attack, confirm), Esc = cancel / clear / close, L = hide or
show the log. Tab or an
arrow key focuses the first card you can act on (else the first card in hand); Tab / Shift+Tab
and the arrows then move focus (shown by a pale ring, and the card is enlarged), and Enter acts
on the focused card like a click. Focus covers cards in hand, glowing cards and modal card tiles.
Settings (menu): reduce motion (every move, pulse, flash and fade becomes instant), pay mana
automatically, download card images.

The stack column shows a spell you or the bot are still casting as the top entry, marked
"Casting...", with its target arrows appearing as targets are chosen. While you wait, the
action panel says what the engine is doing ("Bot is deciding...", "Resolving Lightning Bolt"),
and the plate of the player whose priority decision the engine awaits says "Has priority". The
log is written from event payloads ("Bot taps Mountain for {R}", "Goblin Guide attacks you").

Command-line switches (after `--`):

| Switch | Effect |
| --- | --- |
| `--offline` | Never contact Scryfall; cached images only. |
| `--resolution=WxH` | Window size, e.g. `1280x720`. |
| `--autoplay [--seed=N] [--deck=Prowess] [--bot=Burn] [--policy=active\|passive] [--games=N] [--delay-ms=40] [--timeout-s=90] [--shots=dir]` | Smoke run: walks menu, deck select, match and game over, answering every prompt with `SimplePromptAnswerer` through the real view model and scenes. Exit 0 on success; 1 exception, 2 unanswerable prompt, 3 engine fault, 4 no progress, 5 refused answers. |
| `--gallery --shots=dir [--only=name]` | Scripted boards for every modal and a stress board, captured as PNGs. |
| `--autoplay --live[=dir] --turns=N` | Renders a scripted game for N turns and saves the first screen of each prompt kind (not staged) into `docs/screenshots/live/` (never commit them: they show card art). |
| `--freeze-cues` | Holds every event cue (countered flash, trigger pulse, casting glow) at its peak, for screenshots. |
| `--image-dir=path` | Use another image cache folder (debug). |
| `--online` | Let autoplay / gallery download images (they are offline by default). |
| `--quit-after-s=N` | Close as if the window were closed. |

```powershell
$g = "tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
& $g --headless --path game -- --autoplay --seed=1        # smoke, no window
& $g --path game -- --gallery --shots=docs/screenshots    # screenshots
```

### Card images

Images come from [Scryfall](https://scryfall.com) on first sight and are cached forever under
the Godot user folder (`%APPDATA%/Majik/cache/cards` on Windows). Requests carry only the
card name, a `MajikClient/0.1` User-Agent and an Accept header, at most 10 a second. With no
network every card shows as a text frame.

### Fonts

The theme uses Inter for UI text and Marcellus / Marcellus SC for titles and life totals when
they are present, and Godot's default font otherwise. Nothing is downloaded. To use them, put
these files (SIL Open Font License) in `game/assets/fonts/`:

- `Inter-Regular.ttf`, `Inter-SemiBold.ttf`
- `Marcellus-Regular.ttf`, `MarcellusSC-Regular.ttf`

### Export

`tools/export-windows.ps1` builds Release and exports `dist/windows/Majik.exe` with the
`Windows Desktop` preset. It needs the Godot 4.7.2 .NET export templates in
`tools/godot/Godot_v4.7.2-stable_mono_win64/editor_data/export_templates/4.7.2.stable.mono/`
(from `Godot_v4.7.2-stable_mono_export_templates.tpz`); the script does not download them.

## Licence

Apache-2.0. See `LICENSE` and `NOTICE`.
