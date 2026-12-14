# Flow 34 — Playtest world journey (compose · boot · bot entry · step · observe)

> [Back to flows index](README.md). **Trigger:** a caller creates a world through `PlaytestWorldFactory.CreateAsync` (PT-1: tests only; PT-2 adds the `playtest` CLI run mode). Source: [`../../features/playtest/playtest.md`](../../features/playtest/playtest.md) (history: [`../../roadmap/completed/playtest-world-substrate.md`](../../roadmap/completed/playtest-world-substrate.md)) · program: [`../../implementation-plans/playtest-automation-program.md`](../../implementation-plans/playtest-automation-program.md).

## Summary

A playtest world is the real engine, booted as one isolated, headless, seeded container in a process that may hold many. The factory copies the source content to a scratch directory, opens a uniquely named in-memory SQLite database, and asks `IPlaytestEngineComposer` (implemented in `Server`) to compose the container from the shared `CompositionRoot.Register`, with a seeded `IRandom` and one `SteppedClock` as overrides, the world bootstraps only (`AddWorldBootstrapHostedServices` — no listener, wall-clock heartbeat or flush timer), and every gameplay subscription (`SubscribeGameplayHandlers`). Bots enter through `SessionEntry` on a `BotSession` (transport `playtest`) exactly as a telnet player does, act by queued command lines, and perceive only the `AgentOutputFormatter`'s one-line JSON observations. `PlaytestTickDriver`, the world's single writer, steps it: dispatch queued lines → advance the clock → publish `HeartbeatTickEvent` → tick-driven output flushes in the same step.

```mermaid
sequenceDiagram
    participant Caller
    participant F as PlaytestWorldFactory
    participant C as PlaytestEngineComposer
    participant W as PlaytestWorld
    participant SE as SessionEntry
    participant D as PlaytestTickDriver
    participant Disp as ICommandDispatcher
    participant Bus as IEventBus
    participant BS as BotSession

    Caller->>F: CreateAsync(options)
    F->>F: scratch copy + in-memory DB + overlay
    F->>C: ComposeAndBootAsync(base, overlay, overrides)
    C->>C: Register → overrides → AddWorldBootstrapHostedServices → build
    C->>Bus: SubscribeGameplayHandlers
    C->>C: construct every hosted service, then StartAsync in order
    F-->>Caller: PlaytestWorld
    Caller->>W: AddBotAsync(name)
    W->>SE: CreateCharacterAsync, then EnterWorldAsync(BotSession)
    SE->>Bus: PlayerConnectedEvent (room description + prompt → BS)
    Caller->>W: Enqueue(bot, line) · StepAsync()
    W->>D: StepAsync
    D->>Disp: DispatchAsync(bot, line) (flushes that bot)
    D->>D: SteppedClock.Advance(interval)
    D->>Bus: HeartbeatTickEvent(tick, now, interval) (catch-and-log)
    Bus->>BS: OutputFlushTickHandler (85) delivers tick-driven output
    Caller->>W: Drain(bot) → Observation(Tick, Seq, Json)
```

## Steps

1. **Compose.** `PlaytestWorldFactory.CreateAsync(PlaytestWorldOptions)` copies `ContentSourceDirectory` to `<temp>/hedron-playtest/<worldId>/content`, opens a keeper connection to `file:hedron_playtest_<worldId>?mode=memory&cache=shared`, and builds the overlay: `Paths:DataDirectory` → the scratch root; `World:ContentDirectory` → the scratch content; `Persistence:DatabasePath` → the in-memory URI; `Balance:StandardsPath` → `content/balance/standards.yaml` under scratch (absent → compiled defaults); `Simulation:*` → scratch; the setup actor's name appended to `Admin:PrivilegedNames`; an optional `World:StartingRoomBlueprintId` fallback. The overrides register `SeededRandom(seed)`, the world's `SteppedClock`, and the caller's shared `ILoggerFactory`. The step size is the base configuration's `Heartbeat:IntervalMs` (default 2000 ms).
2. **Boot.** `PlaytestEngineComposer` layers the overlay over the base configuration, calls `Register`, applies the overrides, adds `AddWorldBootstrapHostedServices`, builds the provider, calls `SubscribeGameplayHandlers`, **constructs every hosted service** (forcing the balance-standards load, as [Flow 1](flow-01-server-startup.md) step 2), then starts `PersistenceBootstrap` (empty DB) → `WorldContentBootstrap` (load, spawn, starting room, `WorldContentReadyEvent`) → `RegistryValidationBootstrap` (fail-fast). A boot failure stops what started, disposes the provider, releases the DB and deletes scratch.
3. **Enter a bot.** `AddBotAsync(name)` applies `IAccountSystem.ValidateCharacterName` (invalid → `ArgumentException` with the validator text) and refuses a privileged name (`InvalidOperationException`), both before any entity exists. It then creates account `bot_<name>`, calls `SessionEntry.CreateCharacterAsync`, binds a `BotSession` (index 1…N, deterministic `SessionId`), and calls `SessionEntry.EnterWorldAsync` — the [Flow 2](flow-02-player-connection.md) arrival path: `PlayerSessionHandler` attaches `PlayerComponent`, announces arrival, sends the room description; the first flush delivers it and a prompt.
4. **Setup (optional, R6).** `RunSetupAsync(lines)` enters the setup session (index 0, name `PlaytestWorldOptions.SetupCharacterName`) the same way, dispatches each line through `ICommandDispatcher` — admin verbs pass the privilege gate by the overlay — then leaves through `LeaveWorldAsync` and returns its transcript. Builder verbs write under scratch only.
5. **Act.** `Enqueue(bot, line)` appends to the bot's FIFO.
6. **Step.** `PlaytestTickDriver.StepAsync`: (a) each bot in creation order dispatches up to `CommandsPerBotPerStep` lines (the dispatcher's `finally` flushes it); (b) `SteppedClock.Advance(interval)`; (c) publish `HeartbeatTickEvent(++tick, now, interval)` inside a catch-and-log that counts `TickFaults`, exactly as [Flow 16](flow-16-heartbeat-tick.md); `OutputFlushTickHandler` (85) delivers tick-driven output. Every line delivered during the step is stamped with that step's tick.
7. **Observe.** `BotSession.SendLineAsync` drops blank lines (the separator before the prompt) and keeps the rest as `Observation(Tick, Seq, Json)`. `Drain(bot)` returns and clears them; `GetStatus(bot)` returns harness metadata only (R4).
8. **Dispose.** Each bot leaves through `LeaveWorldAsync` (the session-end save lands in the in-memory DB), the bootstraps stop in reverse order, the provider is disposed, the keeper connection closes, and scratch is deleted unless `KeepScratch`.

**Confinement (INV-31).** Every public member of `PlaytestWorld` enters a re-entrancy guard; an overlapping call throws `InvalidOperationException`. Worlds share no mutable state: each has its own container, database and scratch directory, and engine assemblies hold no mutable statics. Steps 1–8 run inside a `PlaytestWorld={Label} Seed={Seed}` logging scope (R28).

## Where to look

- [`Core/Modules/Playtest/`](../../../Core/Modules/Playtest/) — factory, world, tick driver, `BotSession`, the composer seam
- [`Server/Playtest/PlaytestEngineComposer.cs`](../../../Server/Playtest/PlaytestEngineComposer.cs) — composition and boot
- [`Core/Output/AgentOutputFormatter.cs`](../../../Core/Output/AgentOutputFormatter.cs) — the JSON observation shape
- [`Core/Systems/SteppedClock.cs`](../../../Core/Systems/SteppedClock.cs) — stepped game time
- [`Core/Modules/Session/SessionEntry.cs`](../../../Core/Modules/Session/SessionEntry.cs) — create / enter / leave
- [`Hedron.Tests/Playtest/`](../../../Hedron.Tests/Playtest/) — the world tests, `PlaytestFixtureContent`, `CapturingEngineComposer`
