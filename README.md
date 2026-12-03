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
tools/run.ps1 -NoBuild -- --offline # no network: cards show as painted frames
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
| `--autoplay --host [--port=N] [--code=X] [--deck=D]` / `--autoplay --join=host:port#CODE [--deck=D] [--drop-at-turn=N]` | Online smoke: one process hosts (a fixed code only with `--autoplay`), another joins; each plays its seat with the scripted player. `--drop-at-turn` drops the guest's link once to exercise the resume. Exit 7: the connection never came up or the game ended on a lost link. `tools/online-smoke.ps1 [-Seed N] [-DropAtTurn N]` runs both over loopback and passes when one won and the other lost. |
| `--gallery --shots=dir [--only=name]` | Scripted boards for every modal and a stress board, captured as PNGs. |
| `--autoplay --live[=dir] --turns=N` | Renders a scripted game for N turns and saves the first screen of each prompt kind (not staged) into `docs/screenshots/live/` (never commit them: they show card art). |
| `--freeze-cues` | Holds every event cue (countered flash, trigger pulse, casting glow) at its peak, for screenshots. |
| `--image-dir=path` | Use another image cache folder (debug). |
| `--online` | Let autoplay / gallery download images (they are offline by default). |
| `--quit-after-s=N` | Close as if the window were closed. |
| `--audit=dir [--audit-layer=name]` | Run the layout audit on every saved screenshot and record it in `dir/frames-<layer>.json`. With `--autoplay --audit-every [--turns=N]`: capture and audit the screen at every prompt. |
| `--autoplay --via-ui[=mouse\|keyboard]` | Answer every prompt through the screen with real input events (visual check layer 2); exit 6 if an on-screen answer did not work. |
| `--gallery --golden` | Deterministic captures for the golden compare (refuses `--online`). |
| `--scenario-host` | Debug builds: serve the UI scenario tests on 127.0.0.1 (random port, printed). |

```powershell
$g = "tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
& $g --headless --path game -- --autoplay --seed=1        # smoke, no window
& $g --path game -- --gallery --shots=docs/screenshots    # screenshots
```

### Card images

Images come from [Scryfall](https://scryfall.com) on first sight and are cached forever under
the Godot user folder (`%APPDATA%/Majik/cache/cards` on Windows). Requests carry only the
card name, a `MajikClient/0.1` User-Agent and an Accept header, at most 10 a second. With no
network every card shows as a painted Nightglass frame (colour-identity gradient, name bar
with pips, art window, P/T plaque).

### Fonts

The theme uses Inter for body text and Marcellus / Marcellus SC for names, numbers, life
totals, headlines and labels. They ship in `game/assets/fonts/` under the SIL Open Font
License 1.1 (licence texts beside them: `OFL-Inter.txt`, `OFL-Marcellus.txt`,
`OFL-MarcellusSC.txt`) and are exported with the game.

### Export

`tools/export-windows.ps1` builds Release and exports `dist/windows/Majik.exe` with the
`Windows Desktop` preset. It needs the Godot 4.7.2 .NET export templates in
`tools/godot/Godot_v4.7.2-stable_mono_win64/editor_data/export_templates/4.7.2.stable.mono/`
(from `Godot_v4.7.2-stable_mono_export_templates.tpz`); the script does not download them.

## Play a friend

One player hosts, the other joins; the host's client runs the game (player-hosted, no server).
Design: `../docs/superpowers/specs/2026-12-03-m2-player-hosted-online-play-design.md`.

- **Both** need the same build (the handshake compares the client version and a fingerprint of the
  engine and card pool, and refuses a mismatch with a readable reason).
- **Host:** Play a friend > Host a game > a deck. The lobby shows an invite per address
  (`100.101.1.2:42420#K7FQ2M`: address, port, a random six-character code), Tailscale first.
- **Join:** Play a friend > Join a game > a deck > paste the invite.
- **Reaching each other:** easiest is Tailscale (or ZeroTier) on both computers, using the host's
  Tailscale address. Otherwise forward TCP port 42420 (Settings: `online.port`) on the host's router.
  Windows Firewall asks the host once; allow private networks.
- **Drops:** a lost link waits 90 s for the player to reconnect (the banner counts down); past that
  the missing player loses. A player who quits ends the game at once.
- **Trust:** the host's computer holds the whole game. Play with people you trust.

## Visual check

`tools/visual-check.ps1` renders the client and checks it by machine, so a person does not have
to look at every screenshot. It is a periodic check, not part of the inner loop: nothing in it
runs under `dotnet test Majik.Client.sln` (the UI scenario tests skip unless
`MAJIK_UI_SCENARIOS=1`), and there is no per-push CI gate.

| When | Command | Time (16 threads) |
| --- | --- | --- |
| After a UI change | `tools/visual-check.ps1` (= `-Quick`): layout audit over the gallery + golden compare at 1440x900 and 1280x720 | about 1.5 min |
| A few scenes only | `tools/visual-check.ps1 -Scenes 33` (gallery scenes whose name contains it) | under 1 min |
| Before a milestone, after a larger feature | `tools/visual-check.ps1 -Full`: also builds and runs the Ui/Presentation tests, plays 3 deck pairs x seeds 1-2 by mouse and by keyboard through the screen (audited at every prompt), runs the UI scenario tests, and writes the review pack | see the run times below |
| Some scenario tests | `tools/visual-check.ps1 -Tests "FullyQualifiedName~BoardScenarios"` | |
| Accept the current look | `tools/visual-check.ps1 -UpdateGolden` (rewrites `tests/golden/`; never touched otherwise) | as Quick |
| Design review (online, real card images) | `tools/visual-check.ps1 -DesignReview`: every gallery scene plus two via-UI playthroughs (Prowess vs Burn, Dimir Midrange vs Azorius Control; the first screen of each prompt kind and the board every third turn from turn 6) at 1440x900 and 1280x720, all images fetched before any capture; a JSON sidecar per frame and contact sheets, in `artifacts/visual-check/design-review/` | several minutes |
| Motion (also in `-Full`) | `tools/visual-check.ps1 -Motion`: Godot's movie writer over a short via-UI game (Prowess vs Burn, seed 1, offline): `motion/prowess-vs-burn-s1.avi` (30 fps, 3 turns, to watch) and a 15 fps PNG sequence for 2 turns with contact sheets in `motion/1440x900/` | about 40 s |
| Compare with the Nightglass mockups | render the mockups to PNG, shoot the gallery's mockup scenes (`--gallery --only=mock`), then `dotnet run --project tools/VisualCheck -- fidelity --mock <mockup pngs> --build <shots> --out artifacts/visual-check/fidelity/offline --pairs "Nightglass=90-mock-respond-to-bolt,Attack=91-mock-attack,..."` | |

Output goes to `artifacts/visual-check/` (gitignored): `report.html` (open it), `report.json`,
`golden/` (captures, diff images, `golden.json`), `audit/` (frame records), `review/`. A run
clears the folder except `fidelity/`, `design-review/` and `motion/` (other commands write those). The exit
code is 0 only when every hard check passed. `-ChangedOnly` packages only frames whose golden
changed or that have audit findings.

What each layer catches, and what it does not:

1. **Layout audit** (`game/debug/LayoutAudit.cs`, rules in `Majik.Client.Ui.Audit`): controls
   off screen or clipped, unintended overlaps, text under the size floor or below contrast
   4.5:1 (3:1 at 24 px and up; from the theme colours, composited over the table gradient), a
   prompt with no enabled answer control or an unlabelled primary button, a modal with no
   focused control, highlights that do not match the prompt, a dimmed card that is clickable,
   a glow colour off the fixed mapping, engine-defect text on screen (outside the scene made to
   show it), the stack and log columns intersecting or a column's banner leaving it, nodes at
   (0,0), outside their region, still moving after
   the screen settled, or duplicated. It does not judge taste (spacing, hierarchy), images, or
   anything drawn without a Control (arrows).
2. **Via-UI play** (`--autoplay --via-ui[=mouse|keyboard]`, `game/debug/UiDriver.cs`): the
   scripted answerer decides what to answer; the driver finds the on-screen control and sends
   real input (mouse with a hit test; or Tab / Enter / Space / Esc only). A missing, hidden,
   covered or dead control, or a click that sends nothing (or something else), fails with a
   screenshot. It does not cover prompts the games never reach (the report lists them; the
   gallery and the scenario tests cover those).
3. **Golden images** (`--gallery --golden`, `tools/VisualCheck`): every gallery scene at both
   sizes against `tests/golden/<size>/`; a pixel counts as changed when a channel differs by
   more than 24/255, and a scene fails above 0.1% changed. Golden mode is deterministic (painted
   frames, no motion, cues frozen, real mouse ignored, a fixed clock, 1440x900 default) and
   refuses `--online`. It catches any visual change, wanted or not; it says nothing about
   whether the new look is right. If the project fonts are absent the default font is used in
   both baseline and capture (the log says which).
4. **Review pack** (`artifacts/visual-check/review/`): each frame with a JSON sidecar (purpose,
   prompt, expected headline / buttons / glows, audit findings, golden change and diff),
   `contact-sheet-N.png` (12 labelled thumbnails each) and `rubric.md` for a vision reviewer
   (checks against the Nightglass mockups; output: a JSON list of scene, severity, region,
   issue, fix). Nothing scores it automatically.
5. **UI scenario tests** (`tests/Majik.Client.UiScenarios`): xUnit tests that drive the client
   like a player through `--scenario-host` (see below).

**Updating goldens.** Look at the diff images in `artifacts/visual-check/golden/diff/` (or the
review pack). If every change is intended, run `tools/visual-check.ps1 -UpdateGolden` and commit
`tests/golden/`. Baselines: 64 PNGs, about 14 MB (if this passes about 15 MB, drop the 1280x720
set or downscale captures before compare).

**Adding an allowed overlap.** Overlaps the design intends are listed in
`LayoutAuditRules.AllowedOverlaps` (`src/Majik.Client.Ui/Audit/LayoutAuditRules.cs`), each with
its reason: add a rule there (and a test in `AuditTests.cs`), never silence the audit in the
Godot code. Cards that are meant to overlap as a group share `AuditNode.Group`.

**CI notes (not set up).** The capture steps need a real renderer and a window; they are not
headless. On a CI runner without a GPU, Godot's `--rendering-driver opengl3` with a software
OpenGL (Mesa llvmpipe, e.g. `opengl32.dll` from mesa-dist-win beside the exe) is the usual way;
this was not verified here, and software rendering may shift anti-aliasing enough to need its
own baselines.

### Writing a UI scenario test

A scenario test launches the real client (one Godot process per test class, tests in series)
with `--scenario-host`: windowed, fixed size, offline, no motion, cues frozen, listening on
127.0.0.1 at a random port (debug builds only; compiled out of exports). Every action is a real
mouse or key event; reads come from the view model and the screen. No request calls `Intents` or
the session to play.

```csharp
public sealed class MyScenarios(ClientProcess client, ITestOutputHelper output) : ScenarioTest(client, output)
{
    [UiScenarioFact]
    public void BoltTheBot()
    {
        using var app = Launch(new ScenarioOptions { Deck = "Prowess", BotDeck = "Burn", Seed = 1 });
        app.Mulligan.Keep();
        var bolt = PlayUntilPlayable(app, c => c.Name == "Lightning Bolt");
        app.Hand.Card(bolt.Id).Click();
        app.WaitForPrompt("Targets");
        app.Prompt.Should().BeTargets();
        app.Plate("opponent").Click();
        app.WaitUntilStackEmpty();
        app.State.Opponent.Life.Should().Be(17);          // functional
        app.Log.Should().ContainLine("Lightning Bolt");    // structural
        app.Layout.ShouldBeClean();                        // audit
    }
}
```

- **Launch**: `ScenarioOptions { Deck, BotDeck, Seed }` starts a real seeded game (the bot gets
  a combat-search budget it never exhausts, so a seed replays the same) — use these for flows.
  `ScenarioOptions { Board = Boards.X }` shows a scripted gallery board — deterministic, use
  these for exact assertions and pixel goldens; read what the screen sent with
  `app.State.Commands`. `AutoPayMana = false` for manual payment, `Size = "1280x720"`.
- **Find**: `app.Hand.Card("Mountain", index)`, `app.Board` / `app.OpponentBoard` /
  `app.Stack` / `app.Modal.Card(...)`, `.Card(id)`, `.At(position)`, `app.Modal.Row("mode:1")`
  (a row's answer tag), `app.Button("Keep hand")` (label without the key hint), `app.Primary`,
  `app.Cancel`, `app.Plate("you" | "opponent")`. A selector that matches nothing fails with a
  list of what is on screen.
- **Act**: `.Click()`, `.RightClick()`, `.Hover()`, `.Focus()` (Tab until focused), and
  `app.Keyboard.Tab() / ShiftTab() / Enter() / Space() / Escape()`.
- **Wait**: `WaitForPrompt(kind)`, `WaitForKind(kind)`, `WaitUntilIdle()`,
  `WaitUntilStackEmpty()`, `WaitForScreen("GameOver")`; a timeout fails with a screenshot.
- **Assert**: `app.Prompt.Should().BeTargets().WithHeadline(..).WithPrimary(..)`,
  `element.Should().Glow(Glow.Target)` / `BeDimmed()` / `BeDisabled()` / `HaveFocus()`,
  `app.State...` (life, zones, stack, commands), `app.Log.Should().ContainLine(..)`,
  `app.Screen.ShouldMatchGolden("name")` / `RegionShouldMatchGolden("name", element)` (baselines
  in `tests/golden/scenarios/`), `app.Layout.ShouldBeClean()`. Give each test a functional
  assertion, a structural one, and a golden or `Layout.ShouldBeClean()`.
- On a failure (and after every test) `artifacts/ui-scenarios/<Class.Test>/` gets the
  screenshot, the audit, the prompt, the last log lines, the last UI actions and the client's
  last output.
- Run: `tools/visual-check.ps1 -Tests "FullyQualifiedName~MyScenarios"` (add `-UpdateGolden` to
  write new goldens), or `$env:MAJIK_UI_SCENARIOS=1; dotnet test tests/Majik.Client.UiScenarios`
  after a build.

## Licence

Apache-2.0. See `LICENSE` and `NOTICE`.
