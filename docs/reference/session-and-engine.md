# Session layer and the engine in-process

How `Majik.Client.Session` runs the engine and what the rest of the client may rely on. Layer rules: [`CLAUDE.md`](../../CLAUDE.md) "Layers".

Moved from the client `CLAUDE.md`. A feature pull request edits this file, not `CLAUDE.md`.

- `IGameSession` is the only thing the rest of the client knows about a game. Its names and
  signatures are fixed by the plan's "Shared interfaces" block; do not rename them.
- `GameHost` owns one engine game (facade, engine task, fault routing, disposal) and is
  seat-agnostic (#188): `GameHostOptions.Seats` is a list of 2 to 5 (`GameFacade.MaxSeats`), a seat
  is its index in it (the engine's setup order), and each is `SeatController.Human` (default
  `RemoteAgent`, driven through `host.SessionFor(seat)`) or `SeatController.Bot`
  (`BotPlayerAgent`, `BotPolicy.Heuristic` by default; never make MCTS the default). The game is
  built with `GameFacade.Create(GameSetup)`; `GameHost.DeckFor` is the one place that says what a seat
  is dealt, commanders included (CR 903.3). Nothing may assume two seats, one human seat or that the
  viewer is seat 0. The client uses none of the facade's two-seat members.
- `LocalGameSession` is a thin wrapper: human = seat 0, bots = seats 1 upward (`LocalGameOptions.
  OtherDecks`, in turn order; "Bot — Burn" alone, "Bot 2 — Burn" at a larger table). Disposing it
  disposes the host. `FirstSeat` null draws from the seed (CR 103.1; at two seats the same draw as
  the engine's `BotSeat.FirstPlayerSlot`).
- Online play is two seats of the same list: host 0, guest 1. `OnlineHost.Start` refuses a format
  outside `MatchFormat.Online` (Commander online is a later stage).
- The engine cannot yet play on without a player (CR 800.4, engine #4778): when the only person at a
  table of three or more concedes, the host reports their loss with no winner and stops the game.
- The engine runs inside `Task.Run`; engine callbacks (prompts, events) only enqueue onto each
  seat session's `ConcurrentQueue<SessionMessage>`, which the UI thread drains with `TryDequeue`.
- A refused answer comes back as `SubmitResult.Rejected(reason)` and the same prompt stays
  pending (the engine raises no new prompt); `SubmitAsync` never throws for a rejection.
- `GetState()` off the engine thread returns the engine's published snapshot (exact at a prompt).
- `ConcedeAsync` calls `GameFacade.ConcedeAsync`: `Lost` for the conceder, `Won` for the other seat.
  When two or more others stay in (CR 800.4) the conceder gets `Lost` at once and the call returns;
  the facade's task (done only after another player's open prompt is answered) is observed in the
  background and faults the game only on an engine failure, never on a deadline (#256).
- Event-handler faults (`GameFacade.OnEventHandlerError`, process-wide static) are routed per
  game through `EngineFaultRouter` to that game's `EndedMessage(Faulted)`.
- Bot seats are built in one place, `GameHost.CreateBot`: the engine's `BotSeat.Create(player,
  deck, seed, strategy)` (#45), the same bot the engine's full-game gate plays; who plays first
  when no one chose is `GameHost.FirstPlayerSlot(seed, seats)`.
