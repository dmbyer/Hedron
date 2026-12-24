# Single game loop

- **Status:** `planned`
- **Review path:** `full`
- **Actors:** System (loop, heartbeat, flush timer, listener), Player, Administrator (`reload`)
- **Module:** host infrastructure in `Server/`, plus `Core/Modules/Account/` and `Core/Modules/Session/`. Features: [time system](../features/world/time-system.md), [accounts](../features/accounts/accounts.md), [output](../features/output/output.md)

## Description

Commands, logins, disconnects, heartbeat ticks and saves run on different threads today, and all of them change the same unguarded component store. This slice puts every live-world access in the telnet server through one queue that runs one work item at a time. With one queue, a socket write to a stalled client would hold up everyone, so each telnet session also gets its own bounded outgoing queue.

**The guarantee.** A work item is awaited to completion before the next one starts. It is not thread affinity: continuations inside an item may resume on any pool thread. Code inside an item therefore needs no locks, and must not leave detached work behind that touches the world.

## Preconditions

- The world is loaded by the startup bootstraps before the loop, listener or heartbeat start.
- `Core/` starts no background work against a live world (true today: no `Task.Run`, timer or hosted service there; the sweep and simulation runners use isolated worlds).

## Postconditions

- **P1.** While the telnet server runs, no two work items overlap: commands, login world steps, session entry and exit, ticks and periodic flushes.
- **P2.** Items start in the order they were posted. A session has at most one command outstanding, and its commands run in typed order.
- **P3.** An item that throws faults only its caller. The loop runs the next item.
- **P4.** Posting from inside a running item throws `InvalidOperationException` at once, instead of deadlocking.
- **P5.** An item posted after the loop closes, or left queued when it stops, faults. No caller hangs.
- **P6.** An item that takes 200 ms or more logs a warning with its label and duration.
- **P7.** A client that stops reading delays no other session and no tick. When its queue is full it is disconnected through the normal leave path, and its character is saved.
- **P8.** Lines queued before a normal close are sent before the socket closes, waiting at most 2 seconds.
- **P9.** Two simultaneous registrations cannot take the same username or character name, or exceed the character limit.
- **P10.** Password hashing runs off the loop.
- **P11.** On shutdown every session leaves and is saved, queued items finish, and the final flush runs after the last world change. If the loop can't drain within 5 seconds, an error is logged and the final flush is best effort.
- **P12.** `reload` cannot interleave with a tick or another command, which closes the teardown and respawn race.
- **P13.** An old connection that ends after the same character has reconnected does not remove the new connection's session or announce a second departure. A closed connection leaves no output buffer behind.

## Main flow

1. The host runs the three bootstraps, then starts `GameLoop`, `PersistenceFlushTimer`, `TelnetServer` and `HeartbeatBackgroundService`, in that order.
2. A client connects. `LoginFlow` reads lines and writes prompts off the loop. It posts only its world steps, and hashes passwords between them.
3. `TelnetSession` posts `ISessionEntry.EnterWorldAsync`, then for each typed line posts `ICommandDispatcher.DispatchAsync` and awaits it before reading the next line.
4. The heartbeat awaits each timer tick, then posts one item that stamps the time and publishes `HeartbeatTickEvent`. It awaits that item, so ticks never pile up. On shutdown it stops waiting at once; the loop still owns the item.
5. The flush timer posts `FlushDirtyAsync` and awaits it. The snapshot and the SQLite write both run in that item. It stops waiting on shutdown the same way.
6. Output formatted inside an item goes to `TelnetSession.SendLineAsync`, which only enqueues. The session's writer task does the socket write.
7. When the read loop ends for any reason, the session posts `LeaveWorldAsync` (uncancellable), then drains its queue, closes and releases its output buffer. These run even if the leave post faults.
8. On shutdown the services stop in reverse order: heartbeat, listener and sessions, flush timer, loop, then the final flush in `PersistenceBootstrap.StopAsync`.

## Player-facing output

Only a lost race changes what a player sees. All wording exists today; the refusal now also appears after the password step.

```
Confirm password:                                   # A2 argument prompt
> hunter22
<error>That username is already taken.</error>      # existing refusal
Username:                                           # A2 argument prompt
```

Binding: a username taken during the password step gets the refusal, then the username prompt, and no account is created.

```
Enter a name for your character (2–16 letters):     # A2 argument prompt
> Mira
<error>That character name is already taken.</error>  # existing refusal
Enter a name for your character (2–16 letters):     # A2 argument prompt
```

Binding: a name taken by a simultaneous creation gets the refusal, then the name prompt. If the character limit was reached meanwhile, the existing limit line is followed by the refreshed roster.

A client disconnected for overflow gets no message, because it isn't reading. The room sees the existing "has left the world" line. Deviation from the standard: these login refusals keep today's error colour, because converting login output is not part of this slice.

## Events fired

No new events. `HeartbeatTickEvent`, `PlayerConnectedEvent`, `PlayerDisconnectedEvent`, `AccountCreatedEvent` and `CharacterCreatedEvent` keep their payloads and are now published from loop items.

## Systems / handlers involved

**New (`Server/GameLoop/`)**

```csharp
public interface IGameLoop
{
    Task RunAsync(string label, Func<Task> work, CancellationToken ct = default);
    Task<T> RunAsync<T>(string label, Func<Task<T>> work, CancellationToken ct = default);
}
```

- **`GameLoop`** implements `IGameLoop` and `IHostedService` over an unbounded single-reader channel. Each caller has at most one item outstanding, so the queue is naturally small.
  - Results use `TaskCompletionSource` with `RunContinuationsAsynchronously`, so a caller's next step never runs on the loop.
  - `ct` cancels only an item that hasn't started. Once started, the returned task completes only when the item ends or the loop's stop limit faults it.
  - Re-entrancy: an **instance** `AsyncLocal` holds the current item's marker object, and `RunAsync` throws while that marker is active. The loop marks it finished when the item ends, so detached work that inherited the marker can post later.
  - `StopAsync` closes the queue, finishes accepted items for up to 5 seconds, then logs an error and faults whatever remains, the running item's caller included. After the limit it starts no further item, even if the running one later completes. If the loop never started, queued items fault.
  - A closed loop faults with `GameLoopClosedException` (new, `Server/GameLoop/`), so callers can tell shutdown from a failure.
  - Durations and the stop limit both use an injected `TimeProvider`.
- **`TelnetOptions`** (`Server` section): `Port` (4000) and `BindAddress` (`0.0.0.0`).

**Changed**

| Type | Change |
|---|---|
| `HeartbeatBackgroundService`, `PersistenceFlushTimer` | Take `IGameLoop`; post one item per tick and await it with `.WaitAsync(stoppingToken)`. The post and the work take no stopping token |
| `TelnetSession` | Posts dispatch, enter and leave; bounded outgoing queue with one writer; no write lock |
| `TelnetServer` | Reads `TelnetOptions`; tracks session tasks and awaits them on stop (at most 5 seconds); logs a session that faults, except with `GameLoopClosedException` during shutdown |
| `LoginFlow` | Takes `IGameLoop` and `IPasswordHasher`; posts world steps |
| `IAccountSystem` | Adds `uint? TryCreateAccount(string username, string passwordHash)` (null when taken) and `AccountCredentials? FindCredentials(string username)` (account id and stored hash). Removes `AuthenticateAsync`. `CreateAccountAsync` stays for playtest and tests: it hashes, calls `TryCreateAccount`, and throws when the name is taken |
| `SessionEntry.LeaveWorldAsync` | Does nothing unless the session manager holds **this** session for that character (P13). That also covers a character that never entered, or whose newer session already left |

`EventBus`, `CommandDispatcher`, handlers, `PersistenceSystem`, `PersistenceBootstrap` and `ReloadCommand` need no code change.

## Implementation plan — work packages

Build order: WP1, WP2, WP3. None are independent. The primary agent makes the doc changes at `sync-roadmap`.

### WP1 — The loop, heartbeat and flush timer

- **Files:** `Server/GameLoop/IGameLoop.cs`, `GameLoop.cs` and `GameLoopClosedException.cs` (new); `Server/HeartbeatBackgroundService.cs`; `Server/PersistenceFlushTimer.cs`; `Server/CompositionRoot.cs`; `Server/Server.csproj` (`InternalsVisibleTo` for `Hedron.Tests`); `Hedron.Tests/Server/GameLoopTests.cs` and a hand-written fake `TimeProvider` with timers (new; no package); `Hedron.Tests/Composition/HostCompositionTests.cs`.
- **Scope:** build `GameLoop` as specified above. Register one singleton as both `IGameLoop` and a hosted service in `AddGameplayHostedServices`, right after the world bootstraps. Do **not** register it in `Register` or `AddWorldBootstrapHostedServices`. The heartbeat computes `Timestamp` and `Elapsed` inside its item and keeps its catch-and-log.
- **Out of scope:** sessions and login.
- **Exit:** loop tests T3 pass. The composition test expects seven gameplay hosted services with the loop between the bootstraps and the flush timer, and neither the web host's nor the playtest composition contains `IGameLoop`. A factory registration has no `ImplementationType`, so adjust how that test names services.

### WP2 — Outgoing queue, session posting, shutdown

- **Depends on** WP1.
- **Files:** `Server/Sessions/TelnetSession.cs`, `Server/Sessions/TelnetServer.cs`, `Server/Sessions/TelnetOptions.cs` (new), `Server/CompositionRoot.cs`, `Server/appsettings.json`, `Core/Modules/Session/SessionEntry.cs`, `Hedron.Tests/Server/TelnetSessionTests.cs` (new), `Hedron.Tests/Session/SessionEntryTests.cs`.
- **Scope:**
  - `SendLineAsync` enqueues into a bounded channel of 1,024 entries and never waits or throws. A full queue marks the session aborted, logs a warning and ends the read loop. Signal it with `CancelAsync`, so no session code runs inline on the loop. Sends after close are ignored. One lock covers the closed check, the abort signal and disposal of its token source, so a late send can't signal a disposed source.
  - Normal close: finish the queue, wait up to 2 seconds for the writer, then dispose. Abort or timeout: close the socket **first**, because disposing the `StreamWriter` flushes and could block on the stalled client. A failed socket write also ends the session.
  - Command and leave posts pass no cancellation token. Skip the leave post when no character is bound.
  - After the leave step, whatever its outcome, drain, close, then call `ISessionBufferRegistry.Release(SessionId)`. `PlayerSessionHandler` keeps its own release, and a second one is harmless. This covers skipped leaves and logins that never bind a character.
  - `TelnetServer` exposes its bound endpoint to tests through an internal task, so they can listen on port 0.
  - Label items by kind and verb only, never the full input line.
  - Add an internal constructor taking a `Stream`, a close action, a queue capacity and a `TimeProvider`, for tests. The 2-second drain limit uses that provider.
  - `LeaveWorldAsync` gets the P13 check.
- **Out of scope:** `LoginFlow` internals.
- **Exit:** T4 and T5 pass.

### WP3 — Login steps, whole-host tests, guard

- **Depends on** WP2.
- **Files:** `Server/Sessions/LoginFlow.cs`, `TelnetSession.cs` and `TelnetServer.cs` (constructor wiring only), `Core/Modules/Account/Systems/IAccountSystem.cs` and `AccountSystem.cs`, `Hedron.Tests/Account/AccountSystemTests.cs`, `Hedron.Tests/Session/SessionEntryTests.cs` (fake), `Hedron.Tests/Server/GameHostTests.cs` and its harness (new), `Hedron.Tests/Architecture/ArchitectureGuardTests.cs`.
- **Scope:** the login items are:

| Step | On the loop | Off the loop |
|---|---|---|
| Username prompt | `UsernameExists` | `ValidateUsername` |
| Register | `TryCreateAccount` | `Hash`, before it |
| Log in | `FindCredentials` | `Verify`, after it |
| Roster | `GetCharacterList` | rendering |
| Create character | one item: `ValidateCharacterName`, the limit check on a fresh roster, `ISessionEntry.CreateCharacterAsync` | the refusal text |

- **Exit:** T1, T2, T6 and T7 pass, and `dotnet test Hedron.sln` is green.

## Content tooling impact

None: no gameplay state, content schema, admin command or template. `Server:Port` is documented but ignored today (the port is a constant); it now works. `Server:BindAddress` is new.

## Cross-cutting surfaces stressed

| Surface | Class | Note |
|---|---|---|
| Sessions | Gap exposed, closed here | Outgoing queue, session tracking, shutdown |
| Time, persistence | Gap exposed, closed here | Both initiators post to the loop. No `[Persistent]` change, no new save site (INV-22): existing saves only move onto the loop |
| Event bus, ECS, broadcast, commands | Adequate | Called inside items; unchanged |
| Output | Adequate | Login writes flush off the loop, but no character is bound then and `GetPrompt(0)` returns before reading the world. The buffer keeps its lock |
| Configuration | Adequate | Two operational keys. Loop and queue limits are constants, since no operator needs them yet |
| Modules, content templates | Adequate | Untouched |
| Web host | Acknowledged debt | Two editor tabs can run Apply at once on the preview world. This exists today, affects no player or saved data, and is fixed by applying again. Add a backlog entry on ship |

**Concurrency posture (INV-31):** live world, confined to the loop. Loop queue and outgoing queues, guarded by their channels. Session task tracking, guarded by `TelnetServer`.

## Flows introduced or modified

- [Flow 1 — Server startup](../architecture/flows/flow-01-server-startup.md) **(modified)**: loop start position, shutdown order
- [Flow 3 — Command journey](../architecture/flows/flow-03-player-command-lifecycle.md) **(modified)**: the post to the loop, the outgoing queue
- [Flow 4 — Persistence flush cycle](../architecture/flows/flow-04-persistence-flush-cycle.md) **(modified)**: runs as a loop item
- [Flow 5 — Content reload](../architecture/flows/flow-05-content-reload.md) **(modified)**: the race note goes
- [Flow 16 — Heartbeat tick](../architecture/flows/flow-16-heartbeat-tick.md) **(modified)**: posting, and the overrun note
- [Flow 17 — Combat](../architecture/flows/flow-17-kill-mob-combat-initiation.md) **(unchanged)**

## Test plan / Verification

Tests wait on signals, never on sleeps. Every wait has a timeout, so a hang fails the test.

**Real composition** (`GameHostTests`): the full `Register`, `SubscribeGameplayHandlers` and `AddGameplayHostedServices` host, on loopback with port 0, a temp database, the playtest fixture world and a short heartbeat. The playtest world can't prove this slice, because it is confined to one writer by design.

- **T1 — Concurrency (P1, P2).** From the 2026-12-23 stress case: eight clients log in and each send a fixed list of move, `kill`, `flee`, `get` and `drop` lines while ticks run. A probe handler on `CommandExecutedEvent`, `HeartbeatTickEvent`, `PlayerConnectedEvent`, `PlayerDisconnectedEvent` and `CharacterCreatedEvent`, and a wrapper around `IPersistenceSystem`'s flush, share one overlap counter. Each counts entries, yields, then leaves. Assert that it never sees two at once, every command is observed in order per player, at least one tick ran, and nothing logged an error. Once, before merge, bypass the loop locally and confirm the test fails; record the result in the PR.
- **T2 — Shutdown (P11).** Stop the host with players connected. All sessions leave, stopping completes, and a second host on the same database loads the final character state. Second case: stop while a tick is blocked past the loop's limit. The heartbeat and flush timer stop without waiting for it, and the final flush receives a token that isn't cancelled.

**Targeted**

- **T3 — `GameLoop` (P1–P6):** no overlap across `await`; order; a throwing item; nested posting throws, and detached work may post after its item ends; cancelled before start; posted after stop; stopped before start. With a fake `TimeProvider`: the slow-item warning, and an expired stop limit, which faults the running and queued callers and starts nothing more after the running item is released.
- **T4 — Stalled client (P7).** A session whose stream never completes a write shares a room with a normal one. The normal session's commands and a tick complete. At a small capacity the stalled session overflows, leaves once, and its character row is saved.
- **T5 — Close and reconnect (P8, P13).** Lines queued before close reach the stream in order, including the final "Too many failed attempts" line. A drain that never finishes still closes once the fake clock passes the limit, and so does a session whose leave post faults. An old session leaving after a reconnect keeps the new one registered. If the new session has already left, the old one's end publishes no second `PlayerDisconnectedEvent`. The buffer registry holds nothing for either afterwards.
- **T6 — Login races (P9, P10).** Hold two registrations at the password step with the same username: one account results, and the other client gets the refusal, then the username prompt. The same for a character name, and for the last free character slot. A blocked fake hasher doesn't stop a tick.
- **T7 — Guard.** In the `Server` assembly, a type whose constructor takes `EntityService`, `IEventBus`, `ICommandDispatcher`, `ISessionEntry`, `IAccountSystem`, `IPersistenceSystem`, `IWorldContentLoader`, `ISessionManager`, `IOutputWriterFactory` or `IServiceProvider` must also take `IGameLoop`, or be on an allowlist with a reason (such as the startup bootstraps). No `Core` type implements `IHostedService`.

**Skipped:** exact prose, OS socket behaviour, and `reload` interleaving on its own, since T1 and T3 prove no item can interleave.

**Bot check:** `run and read` — `hub-smoke` — session entry code changes, though nothing the scenario walks does. Its golden also runs in `dotnet test`.

## Design notes

### Resolved decisions

1. **Marshal, not guard** (2026-12-23). All live-world access is serialized onto one loop.
2. **Slow clients are disconnected.** Bounded queue and own writer per telnet session; on overflow the session leaves normally. Output is never silently dropped.
3. **Persistence stays on the loop**, both snapshot and SQLite write, with a slow-item warning.
4. **`reload` runs wholly on the loop** as an ordinary command. The pause is accepted.

### Why this shape

- **The seam lives in `Server/`, with no Core interface.** Only host entry points post. `Core` can't reference `Server`, so a command or handler can't enqueue and deadlock: the compiler prevents it. The runtime check covers `Server` code. Move the interface to `Core` only when a Core initiator needs it.
- **Startup and the final flush don't use the loop.** The bootstraps finish before it starts, and the flush runs after it has drained, so each has the world to itself. `PersistenceBootstrap` is shared with playtest worlds and stays unchanged. If the 5-second drain expires, the flush still runs as best effort. It overlaps the stuck item, so it can fail or save that item's partial change; the logged error says so. Skipping it would lose all progress since the last flush for certain.
- **Every service ahead of the final flush stops within a limit.** The heartbeat and flush timer stop waiting at once, and sessions and the loop get 5 seconds each. That is well inside the host's 30-second default. Past it, `PersistenceBootstrap` would get a cancelled token and `FlushAllAsync` would save nothing.
- **Hashing leaves the loop** because PBKDF2 with 100,000 iterations is deliberately slow, and anyone can trigger it before logging in.
- **Playtest and simulation stay confined.** `PlaytestWorld` already has one writer and a re-entrancy guard, and a queue would add nothing to its determinism. `PlaytestEngineComposer` never composes the gameplay hosted services, so it can't pick up a loop that never runs. The same holds for the web host.
- **Existing locks stay** (`EventBus`, `SpawnSystem`, `SessionOutputBuffer`, `SessionManager`, `TemplateRegistry`). They are cheap, and other hosts share them. Only the `TelnetSession` write lock goes, replaced by the single writer.
- **P13 is included** because this slice disconnects stalled clients on purpose, often after the player has already reconnected. Today the old connection's exit would remove the new session.

### Docs owed on ship

- **INV-31 and [04-pitfalls](../architecture/04-pitfalls.md#threading-model--cross-thread-state):** the telnet host's live world is confined to the game loop. New initiators post to `IGameLoop`; code on the loop never posts and never leaves detached world work. Startup and the post-drain flush are the two exclusive phases outside it; the flush loses that exclusivity only when the drain limit expires, which logs an error. Other shared state is still guarded or confined. The acknowledged-debt text goes. CLAUDE.md rule 12 follows.
- **Agent tooling (INV-20):** `add-domain-system` (concurrency step) and `bug-reviewer` (thread list).
- **Architecture and design:** `01-layers` (heartbeat constraint 3), `05-configuration` (`Server:BindAddress`), `06-persistence` (the shutdown snapshot is complete only if the loop drains), `07-testing` (guard row, host harness), `08-blazor` (live suites post to the loop), `client-tier` (blocker lifted), `docker` (the port is configurable as `Server:Port`).
- **Features:** time system, spawn system, output framework, account system, login flow, accounts.
- **Code comments:** the concurrency remarks in `SpawnSystem`.
- **Roadmap:** remove the backlog's threading entry, add the web Apply entry, add an entry for a replaced connection that can still send commands (it exists today, and closing it is a player-visible choice), and update the two program plans that wait on this slice.

## Related

- [Backlog: world-state threading model](../roadmap/backlog.md#-world-state-threading-model-ecs-component-storage) · [INV-31](../architecture/checklist.md) · [Persistence](../architecture/06-persistence.md)
- [Playtest world](../features/playtest/playtest-world.md) · [Playtest automation program](playtest-automation-program.md) · [Tiered overworld program](tiered-overworld-program.md)

## Deviations

- WP1: the `Server/GameLoop/` types are in namespace `Hedron.Server` (a `.GameLoop` namespace would hide the type); the loop channel is not `SingleReader`, because `StopAsync` also drains it; a cancelled `StopAsync` token counts as an expired stop limit.
- WP3: `AuthResult` removed with `AuthenticateAsync`; the character-limit check sits inside the create item, so it also covers the registration and empty-roster paths (with `MaxCharactersPerAccount` below 1 those now re-prompt instead of creating).
