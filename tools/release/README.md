# Weekly alpha

One command runs the release gates; publishing stays a separate, explicit step that no script of
this folder takes for you. (`README.txt` here is the player's readme that goes inside the zip.)

```powershell
tools/release/weekly-alpha.ps1                    # all gates, then the report and the commands to publish
tools/release/weekly-alpha.ps1 -Gate click-games  # re-run one gate after a fix (no publish command: not every gate ran)
```

A full run takes about 25 minutes on the owner's PC (build under 1 minute, tests about 1, sweep under 1,
click-games 10 to 20 depending on `-Seeds`, default 5, visual check about 2); each gate's time is in the report.
`-Seeds N` and `-CommanderSeeds N` set the seeds the click-driven games play.

It needs the sibling engine checkout (`../majik.core`, detached at `origin/main`), Godot
(`tools/get-godot.ps1`) and a clean client checkout at `origin/main`. `-Rehearsal` lets the preflight
pass on a branch or a dirty tree to try the script itself; its report says it is not a release candidate.

## The gates, in order

| Gate | Runs | Stops the release when |
| --- | --- | --- |
| `preflight` | both checkouts at `origin/main` and clean; `game/export_presets.cfg` holds the version to release (alpha.N is `x.y.z.(N-1)`) | the checkouts drift, or the version bump is not merged |
| `build` | `dotnet restore` and `dotnet build Majik.Client.sln` against engine `main` | the build fails |
| `tests` | each test project of the solution, `Category!=FullGame` (what CI runs), through `../majik.core/tools/test-slot.ps1` | a test fails |
| `sweep` | `Category=FullGame` in `Majik.Client.Session.Tests` (through the slot wrapper): every deck pair played by the scripted player, every prompt checked against what the screen makes clickable (`PromptReach`) | a game fails or a prompt has no clickable answer |
| `click-games` | `tools/click-games.ps1`: games where every answer is pressed on screen, for each deck a player can pick (60-card and Commander, from `tools/ListDecks`) and one imported list | a game fails |
| `visual-quick` | `tools/visual-check.ps1 -Quick` | an audit or golden check fails |

The first failure stops the run and prints the gate, the reason and the command to re-run it. A failed
gate is a blocker: file it on the board with the report and the gate's log as evidence, and do not
publish. Never run tests outside the slot wrapper; the script does not.

Output is in `artifacts/weekly-alpha/<time>/` (ignored by git): `report.md` (engine and client commits,
each gate with its time, the decks a player can pick, what was driven through the real controls and
what was not), `release-notes-<tag>.md` (a draft for the release page) and `logs/<gate>.log`.
Screenshots of the visual check stay under `artifacts/` and are never attached anywhere (no card art
in a repository, an issue or a pull request).

## Weekly checklist

The weekday is Thursday (owner may change it). The main session does the steps; the owner confirms
the ones marked owner.

1. **Version bump.** One small pull request, as `#146` was: `chore: version 0.2.0.N for v0.2.0-alpha.(N+1)`,
   editing `application/file_version` and `application/product_version` in `game/export_presets.cfg`.
   Merge it. (The preflight refuses a release whose version is not in the repository.)
2. **Checkouts.** Client: a clean checkout of `origin/main`. Engine: `../majik.core` detached at
   `origin/main` (`git -C ../majik.core fetch origin main` then `git -C ../majik.core checkout --detach origin/main`).
3. **Run** `tools/release/weekly-alpha.ps1 -Summary "<what is new, a few words>"`. On a failure, file the
   blocker, fix on a branch, and start again from this step; do not publish around a failed gate.
4. **Package.** After a full pass, the report lists the next commands. Run them one by one:
   `tools/export-windows.ps1 -Eos`, `tools/release/pack-zip.ps1 -Version <v>`,
   `tools/online-smoke.ps1 -Exe dist/windows/Majik.exe`.
5. **Owner hand game (owner).** Before the build is called ready: the owner plays one short game against
   the bot from the exported zip (a person's eyes and hands; the gates cannot do that), reading the report's
   "not driven through the real controls" list for what to try. The owner says go.
6. **Publish (owner says go).** Run the `tools/release/publish-release.ps1 ...` command the report printed.
   It refuses a zip without the Wizards of the Coast trademark notice, adds it to the notes if missing and
   checks the published zip is the tested one. Edit the notes draft before if you want to.
7. **Umbrella pin bump.** In `Majik-Gaming/majik.project`, one pull request as `#99` was:
   `chore: bump pins for v0.2.0-alpha.N (engine <sha>, client <sha>)`, moving the `majik.client` and
   `majik.core` submodules to the commits in the report. Every client release is accompanied by one.
8. **Board.** Close the release's items; anything the hand game found becomes a new item with acceptance
   criteria, not a line in a report.

## Checks of the script

`pwsh -NoProfile -File tools/release/tests/WeeklyAlpha.Tests.ps1` runs the orchestration with fake gates
(stops at the first failure, the report's contents, no publish path: no parameter, command or call that
publishes). No Godot, `gh` or network needed.
