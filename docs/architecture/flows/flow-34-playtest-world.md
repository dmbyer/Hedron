# Flow 34 — Playtest run journey (compose · boot · probe · setup · loop · stuck · record · grade · report · sweep)

> [Back to flows index](README.md). **Trigger:** `dotnet run --project Server -- playtest --scenario <path> [--seeds A-B] [--bots N] [--parallel N]` (the run journey, PT-2; sweeps and findings, PT-3); tests also create worlds directly through `PlaytestWorldFactory.CreateAsync`. Source: [`../../features/playtest/playtest.md`](../../features/playtest/playtest.md) (history: [`../../roadmap/completed/playtest-world-substrate.md`](../../roadmap/completed/playtest-world-substrate.md)) · program: [`../../implementation-plans/playtest-automation-program.md`](../../implementation-plans/playtest-automation-program.md).

## Summary

A playtest world is the real engine, booted as one isolated, headless, seeded container in a process that may hold many. The factory copies the source content to a scratch directory, opens a uniquely named in-memory SQLite database, and asks `IPlaytestEngineComposer` (implemented in `Server`) to compose the container from the shared `CompositionRoot.Register`, with a seeded `IRandom` and one `SteppedClock` as overrides, the world bootstraps only (`AddWorldBootstrapHostedServices` — no listener, wall-clock heartbeat or flush timer), and every gameplay subscription (`SubscribeGameplayHandlers`). Bots enter through `SessionEntry` on a `BotSession` (transport `playtest`) exactly as a telnet player does, act by queued command lines, and perceive only the `AgentOutputFormatter`'s one-line JSON observations. `PlaytestTickDriver`, the world's single writer, steps it: dispatch queued lines → advance the clock → publish `HeartbeatTickEvent` → tick-driven output flushes in the same step. The `playtest` run mode wraps this in a run: load a scenario, probe the content it names, let a bot policy decide each bot's next line from its observations, record gameplay events about bots as facts (`PlaytestRecorder`, playtest worlds only), then compute metrics, grade and write a report ([playtest run](../../features/playtest/playtest-run.md)).

```mermaid
sequenceDiagram
    participant RM as PlaytestRunMode / PlaytestRunner
    participant SW as PlaytestSweepRunner
    participant W as PlaytestWorld
    participant D as PlaytestTickDriver
    participant Bus as IEventBus
    participant Rec as PlaytestRecorder
    participant P as IBotPolicyRun
    participant Det as IPlaytestStuckDetector
    participant G as Metrics · Grader · Writer

    RM->>RM: Load scenario (fail-fast) · check world + standards file
    opt --seeds A-B
        RM->>SW: RunAsync(range, parallel): validate once, then one run per seed
        SW->>RM: PlaytestRunner.RunWithFindingsAsync per seed (each owns one world)
    end
    RM->>W: PlaytestWorldFactory.CreateAsync (compose · boot, steps 1–2)
    RM->>W: Probe(every id the plan names) — a miss stops here (exit 2)
    RM->>W: RunSetupAsync(setup) · AddBotAsync per bot (registered as a bot first)
    loop until every bot is Done or maxTicks steps
        RM->>W: Drain(bot)
        RM->>P: Next(observations) → Command / Wait / Done
        opt recoverFromDeath, unplanned respawn
            P->>P: interrupt the phase · recover (rest, stand, replay trail) · resume
        end
        RM->>W: Enqueue(bot, line) [expectation recorded]
        RM->>W: StepAsync()
        W->>D: dispatch → advance clock → HeartbeatTickEvent
        D->>Bus: CommandExecutedEvent + effect events, tick-driven events
        Bus->>Rec: (HandlerPriority.Ai) PlaytestFact stamped with the step tick
        RM->>Det: Fold(facts this tick) → Judge(bot)
        RM->>W: AppendHarnessFact(Stuck) · P.EndCurrentPhase(Stuck) on a verdict
    end
    RM->>W: Record · Info
    RM->>G: Compute → Grade → Build report → Build findings
    RM->>W: DisposeAsync
    RM->>G: WriteAsync(report, findings) → .json + .summary.md + .findings.json
    RM->>G: sweep only: Aggregate(runs by seed) → sweep.json + sweep.summary.md
```

The world-level detail (compose, boot, bot entry, step, observe, dispose) is steps 1–8 below; the run adds steps 9–13.

## Steps

1. **Compose.** `PlaytestWorldFactory.CreateAsync(PlaytestWorldOptions)` copies `ContentSourceDirectory` to `<temp>/hedron-playtest/<worldId>/content`, opens a keeper connection to `file:hedron_playtest_<worldId>?mode=memory&cache=shared`, and builds the overlay: `Paths:DataDirectory` → the scratch root; `World:ContentDirectory` → the scratch content; `Persistence:DatabasePath` → the in-memory URI; `Balance:StandardsPath` → `content/balance/standards.yaml` under scratch, or the copied `standards.yaml` when `StandardsSourcePath` names one (absent → compiled defaults; the configured path is never read); `Simulation:*` → scratch; the setup actor's name appended to `Admin:PrivilegedNames`; an optional `World:StartingRoomBlueprintId` fallback. The overrides register `SeededRandom(seed)`, the world's `SteppedClock`, the caller's shared `ILoggerFactory`, and the recorder seams (`IPlaytestTickSource`, `IPlaytestBotRegistry`, `PlaytestRecordBuffer`, `PlaytestRecorder`). The step size is the base configuration's `Heartbeat:IntervalMs` (default 2000 ms).
2. **Boot.** `PlaytestEngineComposer` layers the overlay over the base configuration, calls `Register`, applies the overrides, adds `AddWorldBootstrapHostedServices`, builds the provider, calls `SubscribeGameplayHandlers` then `SubscribePlaytestObservers` (the recorder's 16 subscriptions at `Ai`), **constructs every hosted service** (forcing the balance-standards load, as [Flow 1](flow-01-server-startup.md) step 2), then starts `PersistenceBootstrap` (empty DB) → `WorldContentBootstrap` (load, spawn, starting room, `WorldContentReadyEvent`) → `RegistryValidationBootstrap` (fail-fast). A boot failure stops what started, disposes the provider, releases the DB and deletes scratch.
3. **Enter a bot.** `AddBotAsync(name)` applies `IAccountSystem.ValidateCharacterName` (invalid → `ArgumentException` with the validator text) and refuses a privileged name (`InvalidOperationException`), both before any entity exists. It then creates account `bot_<name>`, registers the character id in `IPlaytestBotRegistry` (before entry, so the recorder sees the bot's arrival), calls `SessionEntry.CreateCharacterAsync`, binds a `BotSession` (index 1…N, deterministic `SessionId`), and calls `SessionEntry.EnterWorldAsync` — the [Flow 2](flow-02-player-connection.md) arrival path: `PlayerSessionHandler` attaches `PlayerComponent`, announces arrival, sends the room description; the first flush delivers it and a prompt.
4. **Setup (optional, R6).** `RunSetupAsync(lines)` enters the setup session (index 0, name `PlaytestWorldOptions.SetupCharacterName`) the same way, dispatches each line through `ICommandDispatcher` — admin verbs pass the privilege gate by the overlay — then leaves through `LeaveWorldAsync` and returns its transcript. Builder verbs write under scratch only.
5. **Act.** `Enqueue(bot, line)` appends to the bot's FIFO.
6. **Step.** `PlaytestTickDriver.StepAsync`: (a) each bot in creation order dispatches up to `CommandsPerBotPerStep` lines (the dispatcher's `finally` flushes it); (b) `SteppedClock.Advance(interval)`; the step tick is written to `IPlaytestTickSource` before the first dispatch; (c) publish `HeartbeatTickEvent(++tick, now, interval)` inside a catch-and-log that counts `TickFaults`, exactly as [Flow 16](flow-16-heartbeat-tick.md); `OutputFlushTickHandler` (85) delivers tick-driven output. Every line delivered during the step is stamped with that step's tick.
7. **Observe.** `BotSession.SendLineAsync` drops blank lines (the separator before the prompt) and keeps the rest as `Observation(Tick, Seq, Json)`. `Drain(bot)` returns and clears them; `GetStatus(bot)` returns harness metadata only (R4).
8. **Dispose.** Each bot leaves through `LeaveWorldAsync` (the session-end save lands in the in-memory DB), the bootstraps stop in reverse order, the provider is disposed, the keeper connection closes, and scratch is deleted unless `KeepScratch`.

9. **Load and check (run mode).** `PlaytestRunMode` parses arguments (`RunModeArguments`), loads the scenario through `IPlaytestScenarioStore` (every error at once), resolves the world (`--content` > `world:` > `Playtest:DefaultWorld`) and the one standards file (the scenario's `standards:`, else `<world>/balance/standards.yaml`), validating it with `BalanceStandardsStore`. Any failure exits `2` before boot.
10. **Probe and enter (runner).** After boot, `PlaytestRunner` probes every id the plan names (`world.Probe`); misses and wrong kinds throw `PlaytestScenarioContentException` before any bot enters. Then `RunSetupAsync(setup)` and `AddBotAsync` per bot, and each bot's policy run starts with its spec and the probed definitions.
11. **Loop.** Per step, for each bot in creation order: `Drain` → `IBotPolicyRun.Next` (the acceptance walker's hunt phases consider-probe ordinals — `consider rat`, `consider 2.rat`, … — until a `considerNarration` names the target, then `kill` that ordinal) → `Enqueue` a command (recording its `expect` against the probed room id) or wait; the runner tracks phase spans from `CurrentPhase`. Then `StepAsync()`; the recorder appends a fact for each observed event whose subject is a bot. **Recovery.** For a bot with `recoverFromDeath`, the walker checks for a new respawn before it dispatches: an unplanned one interrupts the open phase and runs a generated `recover` phase (rest to full, stand, replay the bot's trail of `movedTo` steps) before resuming it, and a downed bot is given only waits. **Stuck judging (PT-3):** after the step the runner folds the tick's new facts (`RecordSince`) into each running bot's `IPlaytestStuckDetector` state and judges it; a bot with no progress for `stuckWindow` steps gets a harness `Stuck` fact (`AppendHarnessFact`) and its policy is told to end the current phase (`EndCurrentPhase(Stuck)`). `wait`/`rest`/`recover` phases and a hunt whose target is mid-refill (`SpawnStatus`) are exempt, and a respawn moves the detector's current room without counting as progress. The runner also reads each policy's ended phases (`TakeEndedPhases`) to give every phase span its visit and outcome. The loop ends when every bot is `Done` (`completed`) or after `maxTicks` steps (`budgetExhausted`).
12. **Grade and report.** `IPlaytestMetricsSystem.Compute` over the record (`stuckEvents` counts the `Stuck` facts; A8 is achieved iff there are none), phase spans, expectations and `Info` → `IPlaytestGrader.Grade` against the booted world's `PlaytestExpectations` and the scenario's criteria (a limit is graded only when a criterion linking it at that scope is in scope; `failedCommandRate` leaves refused polls out) → `PlaytestReportBuilder.Build` → `IPlaytestFindingsBuilder.Build(report, trace, context)` (scripted findings from the same facts, keyed on plan location, never on seed or tick); the world is disposed (step 8); `IPlaytestReportWriter.WriteAsync` writes the JSON, summary and findings under `Playtest:ReportDirectory`, and the run mode prints the summary and exits `0`.
13. **Sweep (`--seeds A-B`).** `PlaytestRunMode` expands `--bots N` (`IPlaytestScenarioStore.ExpandBots`, letter-suffixed copies), then `PlaytestSweepRunner.RunAsync` validates once (`PlaytestRunner.ValidateAsync`; a miss exits `2` before any run) and runs the seeds with `Parallel.ForEachAsync` bounded by `--parallel` (default `min(processors, 4)`). Each task calls `PlaytestRunner.RunWithFindingsAsync`, owns one world, and captures its own exception into its seed's slot, so a throwing seed is `failed` while the others complete. After the join, on the calling thread: each run's files are written into the sweep directory named by seed, `IPlaytestSweepAggregator.Aggregate` folds the runs (sorted by seed) into the summary, and `PlaytestSweepWriter` writes `sweep.json` and `sweep.summary.md`. The exit is `0` unless every run failed (`1`).

**Confinement (INV-31).** Every public member of `PlaytestWorld` enters a re-entrancy guard; an overlapping call throws `InvalidOperationException`. Worlds share no mutable state: each has its own container, database and scratch directory, and engine assemblies hold no mutable statics. Steps 1–8 run inside a `PlaytestWorld={Label} Seed={Seed}` logging scope (R28).

## Where to look

- [`Core/Modules/Playtest/`](../../../Core/Modules/Playtest/) — factory, world, tick driver, `BotSession`, the composer seam, runner, recorder, policies, metrics, grader, report
- [`Server/PlaytestRunMode.cs`](../../../Server/PlaytestRunMode.cs) — the `playtest` CLI (single run and sweep)
- [`Core/Modules/Playtest/PlaytestSweepRunner.cs`](../../../Core/Modules/Playtest/PlaytestSweepRunner.cs) — the per-seed loop · [`Systems/PlaytestStuckDetector.cs`](../../../Core/Modules/Playtest/Systems/PlaytestStuckDetector.cs) — A8 · [`Systems/PlaytestFindingsBuilder.cs`](../../../Core/Modules/Playtest/Systems/PlaytestFindingsBuilder.cs) · [`Systems/PlaytestSweepAggregator.cs`](../../../Core/Modules/Playtest/Systems/PlaytestSweepAggregator.cs)
- [`Server/Playtest/PlaytestEngineComposer.cs`](../../../Server/Playtest/PlaytestEngineComposer.cs) — composition and boot
- [`Core/Output/AgentOutputFormatter.cs`](../../../Core/Output/AgentOutputFormatter.cs) — the JSON observation shape
- [`Core/Systems/SteppedClock.cs`](../../../Core/Systems/SteppedClock.cs) — stepped game time
- [`Core/Modules/Session/SessionEntry.cs`](../../../Core/Modules/Session/SessionEntry.cs) — create / enter / leave
- [`Hedron.Tests/Playtest/`](../../../Hedron.Tests/Playtest/) — the world tests, `PlaytestFixtureContent`, `CapturingEngineComposer`
