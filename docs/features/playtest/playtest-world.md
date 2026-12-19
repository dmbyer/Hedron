# Playtest world

> Design of the playtest substrate: one isolated, seeded, stepped engine world per instance, many per process. Feature: [`playtest.md`](playtest.md). Runtime path: [Flow 34](../../architecture/flows/flow-34-playtest-world.md). Code: [`Core/Modules/Playtest/`](../../../Core/Modules/Playtest/), [`Server/Playtest/PlaytestEngineComposer.cs`](../../../Server/Playtest/PlaytestEngineComposer.cs).

## Responsibilities

- **Isolate.** Every world owns its DI container, content (a scratch copy under `<temp>/hedron-playtest/<id>/content`), database (`file:hedron_playtest_<id>?mode=memory&cache=shared`, held open by a keeper connection) and session manager. Nothing writes the source content directory or the base configuration's database.
- **Reproduce.** Chance comes from `SeededRandom(seed)`; time from one `SteppedClock` that the driver advances by `Heartbeat:IntervalMs` per step. Template and content-file enumeration is ordinal, and every `BotSession.SessionId` is derived from its index (setup = 0, bots = 1…N), so flush order never depends on hashing or random GUIDs.
- **Confine.** `PlaytestWorld` is a single logical writer: every public member enters an `Interlocked` re-entrancy guard, so overlapping `StepAsync`, or `Enqueue`/`Drain` during a step, throws `InvalidOperationException` (INV-31). Separate worlds may run in parallel.
- **Perceive as a player (R4).** Bots and policies see only observations: `Observation(Tick, Seq, Json)`; `GetStatus` returns harness metadata (tick, game time, queue depth, in-world). The world exposes no entity, provider or system — except the **runner-only measurement surfaces** `Record`/`RecordSince`, `Probe`, `Info`, `SpawnStatus` and `RoomBlueprintId`, plus the write-only `AppendHarnessFact`, which carry entity ids for harness correlation only and are never handed to a bot or policy. Policies see a names-only `PolicyDefinition` projected from the probe, never the `DefinitionProbe` itself. Tests read world state through `CapturingEngineComposer`, never through a new accessor.

## The world API

`PlaytestWorldFactory.CreateAsync(PlaytestWorldOptions)` → `PlaytestWorld`:

| Member | Behavior |
|---|---|
| `AddBotAsync(name)` | Name rule via `IAccountSystem.ValidateCharacterName` (`ArgumentException`); a privileged name is refused (`InvalidOperationException`) — both before any entity exists. Account `bot_<name>`, fixed harness password, then `SessionEntry` create → bind → enter. |
| `RunSetupAsync(lines)` | The setup actor (default `Setup`, appended to the world's `Admin:PrivilegedNames`; its name is validated too) enters, dispatches each admin line, leaves, and returns its transcript. Bots see its arrival and departure — real and deterministic. |
| `Enqueue(bot, line)` / `StepAsync(steps)` / `Drain(bot)` | FIFO input; stepped advance; drain-and-clear of stamped observations. |
| `Tick`, `TickFaults`, `Label`, `Seed`, `ScratchDirectory` | Harness metadata. |
| `Record`, `RecordSince(seq)`, `Probe(blueprintId)`, `Info`, `SpawnStatus(roomEntityId)`, `RoomBlueprintId(entity)` | **Runner-only**: the recorder's `PlaytestFact` snapshot and its tail since a count (the stuck detector folds facts incrementally); a definition read (`DefinitionProbe`: kind, name, keyword, tier/band, a room's spawned entity id); the start room, tick interval, seed and the booted world's `PlaytestExpectations`; a room's spawn slots and whether each is refilling (`PlaytestSpawnSlot`); a room entity's blueprint id. |
| `AppendHarnessFact(fact)` | **Runner-only, write-only** (PT-3): appends a harness-authored `Stuck` fact to the recorder buffer. It accepts no other kind, so a bot cannot forge gameplay facts. |
| `DisposeAsync` | Bots leave (session-end save into the in-memory DB) → engine stops its bootstraps in reverse and disposes the provider → keeper closes → scratch deleted unless `KeepScratch`. |

A step (`PlaytestTickDriver.StepAsync`): dispatch up to `CommandsPerBotPerStep` (default 1) lines per bot in creation order (the dispatcher's `finally` flushes each) → `SteppedClock.Advance(interval)` → publish `HeartbeatTickEvent(tick + 1, now, interval)` inside a catch-and-log that counts `TickFaults` (as the live heartbeat does) → `OutputFlushTickHandler` (85) flushes tick output in the same step. Spawn timers, effect/cooldown/restock accumulators and regeneration therefore run exactly as live, in stepped time.

## Composition seam

Core cannot reference `Server`, where `CompositionRoot` lives, so `IPlaytestEngineComposer` is the inversion point. Only abstraction types cross it — in: `IConfiguration?`, an overlay dictionary, `Action<IServiceCollection>` overrides; out: `IPlaytestEngine` (`IServiceProvider Services` + `IAsyncDisposable`). Core takes no Hosting or concrete-container reference.

Boot mirrors the generic host: build configuration (base + overlay) → `AddLogging` (the caller's shared `ILoggerFactory` registered over it) → `Register` → overrides → `AddWorldBootstrapHostedServices` → build → `SubscribeGameplayHandlers` → **construct every hosted service** before starting any (`RegistryValidationBootstrap`'s constructor forces the balance-standards load) → `StartAsync` in registration order. If anything after boot fails, the engine is disposed before the keeper and scratch are cleaned up.

The simulation `SandboxWorldFactory` hand-builds ~12 systems for a fight; a content-booting world needs the whole graph (commands, dispatcher, handlers, loaders, persistence, output), and hand-building that would be the drifting second copy INV-19 forbids — so a playtest world is a full per-world container from the shared `Register`.

## Session-entry boundary

`SessionEntry` (shared with telnet) owns creation + the construction saves (character, then account; INV-22 category 1) + creation events, registration + `PlayerConnectedEvent` + first flush, and `PlayerDisconnectedEvent` + unregister. `IAccountSystem` owns the validation rules. `LoginFlow` keeps only the transport wizard; the transport keeps session binding. A bot therefore exercises exactly the creation → arrival code a telnet player does; only password authentication and stream prompts are not exercised.

## No process-global state

Many worlds in one process must share nothing mutable. `EcsManager` (a last-writer-wins static world accessor with no production reader) was deleted, and `AttributeSystem`'s mutable default `PoolsComponent` became an instance field. Everything else is per container (event bus, registries, session manager, `WorldConfiguration`, `EntityService`) or immutable (`JsonSerializerOptions`, `Regex`, never-written lookup tables, read-only records). The guard `No_mutable_static_state_in_engine_assemblies` fails on any new non-`readonly` static or any unreviewed `static readonly` of a non-immutable type; mutable class instances are never allowlisted. SQLite shared-cache names and scratch directories are unique per world.

## Bots and identifiability (R28)

- Bot names follow the character-name rule (2–16 letters, unique per world); usernames are derived. PBKDF2 hashing costs tens of milliseconds per bot — fine at dozens, worth noting for PT-3 sweeps.
- Sessions carry `TransportKey = "playtest"`; logs carry the `PlaytestWorld={Label} Seed={Seed}` scope (logging scopes flow per async context, so parallel worlds never mix). There is no live session listing a bot could appear in. An account-level automation marker for live-server bots is deferred ([backlog](../../roadmap/backlog.md)).

## Known limits

- Builder verbs mint ad-hoc blueprint ids from `Guid.NewGuid()`, so a world that runs them is not seed-replayable — must route through `IRandom` before PT-4 ([backlog](../../roadmap/backlog.md)).
- Cross-process determinism is observed by the process-level test `PlaytestCliDeterminismTests` (two `Server` processes, byte-identical reports; PT-2).
