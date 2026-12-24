# Single game loop (completed)

> Implemented on branch `claude/single-game-loop-impl-a32dd3`, 2026-12-24. Living docs: [threading model](../../architecture/04-pitfalls.md#threading-model--cross-thread-state), [time system](../../features/world/time-system.md), [login flow](../../features/accounts/login-flow.md), [output framework](../../features/output/output-framework.md).

## Outcome

The telnet server now runs every live-world access through one game loop, one work item at a time: commands, login world steps, session entry and exit, heartbeat ticks and periodic flushes. Each telnet session has its own bounded outgoing queue and writer, so a client that stops reading stalls only itself.

## Behavior digest

- **Preconditions:** the world is loaded before the loop, listener or heartbeat start; `Core/` starts no background work against a live world.
- No two work items overlap. Items start in posting order; a session has at most one command outstanding.
- A throwing item faults only its caller. Posting from inside an item throws at once. An item posted after the loop closes, or left queued when it stops, faults. An item of 200 ms or more logs a warning.
- A stalled client delays no other session and no tick; on a full queue it leaves through the normal path and is saved. Lines queued before a normal close are sent first, waiting at most 2 seconds.
- Simultaneous registrations cannot take the same username or character name, or exceed the character limit. Password hashing runs off the loop.
- On shutdown every session leaves and is saved, queued items finish, and the final flush runs after the last world change. Past the 5-second drain limit the flush is best effort and an error is logged.
- `reload` cannot interleave with a tick or another command.
- An old connection ending after the same character reconnected neither removes the new session nor announces a second departure.

## Shipped pieces

| Surface | Location |
|---|---|
| `IGameLoop`, `GameLoop`, `GameLoopClosedException` | `Server/GameLoop/` |
| Heartbeat and flush timer post to the loop | `Server/HeartbeatBackgroundService.cs`, `Server/PersistenceFlushTimer.cs` |
| Outgoing queue, session posting, session tracking on stop | `Server/Sessions/TelnetSession.cs`, `TelnetServer.cs` |
| `TelnetOptions` (`Server:Port` now honoured, `Server:BindAddress` new) | `Server/Sessions/TelnetOptions.cs` |
| Login world steps posted; hashing off the loop | `Server/Sessions/LoginFlow.cs` |
| `TryCreateAccount`, `FindCredentials` (replace `AuthenticateAsync` and `AuthResult`) | `Core/Modules/Account/Systems/` |
| Leave is a no-op unless the manager holds this session | `Core/Modules/Session/SessionEntry.cs` |

## Tests shipped

- `GameLoopTests` (loop ordering, faults, re-entrancy, cancellation, stop limit, slow-item warning) with a fake `TimeProvider`.
- `TelnetSessionTests` (stalled client, ordered flush, drain limit, faulting leave, reconnect) and a `SessionEntry` case.
- `GameHostTests` over the full host: concurrency, shutdown, login races, hashing off the loop. With the loop bypassed, the concurrency test failed 5 of 5 with "Two pieces of world work ran at once."
- Architecture guards: world access requires `IGameLoop`; no hosted service in `Core`. Account system tests for the new methods.
- **Bot check:** run and read `hub-smoke`, seed 1: completed after 61 of 200 steps; A1, A2, A5 and A8 passed, the rest out of scope.
- `dotnet test` green.

## Decisions

- **Marshal, not guard** (2026-12-23). Guarding the component store would still let two threads interleave inside one game action.
- **Slow clients are disconnected** by a bounded queue and own writer; output is never silently dropped.
- **Persistence stays on the loop**, both snapshot and SQLite write, with a slow-item warning.
- **`reload` runs wholly on the loop** as an ordinary command; the pause is accepted.
- **The seam lives in `Server/`, with no `Core` interface.** `Core` cannot reference `Server`, so a command or handler cannot enqueue and deadlock: the compiler prevents it. The runtime check covers `Server` code. Move the interface to `Core` only when a `Core` initiator needs it.
- **Startup and the final flush don't use the loop.** Each has the world to itself. `PersistenceBootstrap` is shared with playtest worlds and unchanged. If the drain expires, the flush still runs: skipping it would lose all progress since the last flush for certain.
- **Every service ahead of the final flush stops within a limit** (sessions and loop 5 seconds each), well inside the host's 30 seconds. Past that the flush would get a cancelled token and save nothing.
- **Hashing leaves the loop** because it is deliberately slow and anyone can trigger it before logging in.
- **Playtest and simulation stay confined**; a queue would add nothing to their determinism, and neither composes the loop.
- **Existing locks stay** (`EventBus`, `SpawnSystem`, `SessionOutputBuffer`, `SessionManager`, `TemplateRegistry`): cheap, and shared with other hosts. Only the telnet write lock went.
- **The replaced-connection leave fix is included** because this slice disconnects stalled clients on purpose, often after the player has reconnected.
- **Login refusals keep the error colour**; converting login output was not part of the slice.

## Deviations / Follow-ups

- The `Server/GameLoop/` types are in namespace `Hedron.Server` (a `.GameLoop` namespace would hide the type); the loop channel is not `SingleReader`, because `StopAsync` also drains it; a cancelled `StopAsync` token counts as an expired stop limit.
- `AuthResult` was removed with `AuthenticateAsync`; the character-limit check sits inside the create item, so it also covers the registration and empty-roster paths (with `Account:MaxCharactersPerAccount` below 1 those now re-prompt instead of creating).
- Follow-ups in [`../backlog.md`](../backlog.md): two editor tabs can Apply at once; a replaced connection can still send commands.
- Edge cases noted at review, left as they are:
  - On shutdown, if a slow item holds the loop past the session stop limit but it still drains, a queued leave can arrive after the loop closes. The character's state is still saved by the final flush; its logout time is not recorded.
  - If a second connection fills a brand-new account's character slots before the first names its character, `AccountCreatedEvent` is not published. Nothing subscribes to it.
