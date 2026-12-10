# Online play through Epic lobbies

Epic lobbies (`src/Majik.Client.Online.Eos`), the lobby screens and the online smoke run.

Moved from the client `CLAUDE.md`. A feature pull request edits this file, not `CLAUDE.md`.

- Builds only with Epic's C# SDK: `EOS_SDK_DIR` names the folder holding `SDK/Source` and `SDK/Bin`;
  the project and its tests are not in `Majik.Client.sln`, so CI and contributors build without it.
  Never commit SDK source, Epic binaries or credentials (`.gitignore` and a CI step refuse
  `eos-*.json`, `EosCredentials.g.cs` and any ClientSecret key in JSON). `EosCredentials` is generated into
  `obj/` from `EOS_CREDENTIALS` (default `<user profile>/.majik/eos-dev.json`); no file gives
  `EosRuntime.CredentialsAvailable` false. Never print ids or the secret.
- `EosRuntime`: one platform logged in with the OS user's device id (`FreshDevice` deletes it first,
  for two users on one PC in tests). Every Epic call is on the one process-wide EOS thread
  (`EosThread`: 2 ms tick, woken by queued work); Epic is initialised once per process, never shut down.
- `EosP2PStream`: writes split into 1170-byte packets (`PacketChunker`, in Session), reliable ordered on
  channel 0, `LimitExceeded` retried next tick; a link opens with a marker on channel 1; a closed or
  interrupted link ends the stream. `EosLobbyBackend` implements `ILobbyBackend` (a search result has
  no member list: its owner is the one known member).
- Who may affect a lobby (#122) is decided only in `Session/Online/Lobbies/LobbyHostTransport`: a link is
  let through from a current member, any other waits alone (2 s, at most 16) and is closed; `OnlineHost`
  starts a game only after `IHostTransport.TryAdmit`, which checks membership again; members have 10 s and
  5 joins a lobby. A backend judges no membership and never waits on one peer before yielding the next.
  Add no wait to a backend's accept stream. Guard: `LobbyMembershipTests` (every wire message from a
  non-member and from a member who left).
- The game references the project and defines `MAJIK_EOS` only when `EOS_SDK_DIR` is set at build
  time (`game/Majik.Client.Game.csproj`). `autoload/OnlineServices.GetBackendAsync()` signs in on
  first use (cache under `user://eos`) and returns null, with `UnavailableReason` (an `OnlineCopy` line: online play is not available), without `MAJIK_EOS`, without credentials or when sign-in fails; it
  remakes the backend when the name changed. Every Epic runtime forces relays (`ForceRelays`, #142; no setting, no direct path). Settings > "Forget my online id" (Epic builds only,
  `OnlineServices.ForgetOnlineIdAsync` > `Ui.Online.ForgetOnlineId`) leaves the lobbies, has Epic delete the
  device id (`EosRuntime.ForgetDeviceIdAsync`; the id is in Epic's per-OS-user store, not in `user://eos`) and
  deletes `user://eos`; the next sign-in is a new user. Godot loads game assemblies from memory,
  so it resolves Epic's native library itself (next to the program, in an export's `data_*` folder,
  in a project run's `.godot/mono/temp/bin/<config>`).
- Screens: Main menu > Play online (name) > deck select (`DeckSelectMode.Online`) > `scenes/PlayOnline`
  (public list from `Ui.Online.PublicGames`: oldest first, 5 s refresh plus Refresh, one search at a
  time; Host a public / private game; Join with an invite, `majik://eos/...` only: an address gets a plain refusal) >
  `scenes/Lobby` (waiting and joining). There is no play by address (#143): the game has no TCP transport. `SessionHost`:
  `StartHostingLobby`, `StartJoiningLobby`, `StartJoining(string)`; a joined game's
  `LobbyGuestTransport` is disposed after its session. Scripted runs never write the OS clipboard
  (`Lobby.Copied`). Autoplay: `--online=public|private`, `--fake-lobbies`, `--reach`,
  `--invite-file`, `--eos-fresh-device` (README).
- Tests (`Category=Eos`, real Dev sandbox, about 90 s) are opt-in because they open Epic's P2P sockets
  (Windows Firewall prompt, #124): without `MAJIK_EOS_TESTS=1` they skip with that reason
  (`EosOptIn`):
  `EOS_SDK_DIR=<sdk folder> MAJIK_EOS_TESTS=1 dotnet test tests/Majik.Client.Online.Eos.Tests`.
- Online smoke (`tools/online-smoke.ps1 -Exe <export>`): two copies of the export play one Epic private
  game (relay forced, guest as a second Epic user). Run it on the release export before publishing.
