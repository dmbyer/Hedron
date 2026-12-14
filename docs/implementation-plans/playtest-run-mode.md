# Playtest run mode (PT-2)

- **Status:** planned — **refreshed against code 2026-12-14** (after PT-1, Phase 5 slices 1–5, 5b–5e and drops B1–B2 shipped); the spec-mode `architecture-reviewer` gate passed on this revision (two passes; see the refresh log). What changed is listed in [Refresh log](#refresh-log-2026-12-14).
- **Actors:** Designer (authors scenarios and playtest expectations, runs `playtest`, reads reports), System (the `playtest` run mode, the runner, the recorder, the grader, CI), Player (simulated: the acceptance-walker bot), Administrator (simulated setup actor, R6, inherited from PT-1)
- **Module:**
  - `Core/Modules/Playtest/`: `AddPlaytestModule` (first DI consumer, per PT-1), scenario model + store, recorder handler, metrics system, grader, report builder/writer, runner, `IBotPolicy` + the acceptance walker (`Policies/`);
  - `Core/Modules/BalanceInspection/Standards/`: the `playtestExpectations` standards family;
  - `Core/Commands/`: `CommandOutcome.Rejected` + `CommandContext.RefuseAsync` + the per-dispatch `CommandOutcomeSink` (gap fix, see resolved decision 2);
  - `Core/Systems/Definitions/`: the shared YAML definition store (**consumed** as shipped by Phase 5 slice 4, WP1; no change to it);
  - `Server/PlaytestRunMode.cs`; `Hedron.Web/Components/Pages/Standards.razor` (expectations section) + `Hedron.Web/Services/StandardsForm.cs` (the extracted document↔form mapping);
  - `content/dev-world/playtest/` (the committed smoke scenario, resolved decision 7); `Hedron.Tests/Playtest/` (the golden tier).

  Feature home on ship: `docs/features/playtest/` (created by PT-1; this slice adds `playtest-run.md`).
- **Program:** slice PT-2 of [`playtest-automation-program.md`](playtest-automation-program.md#slice-decomposition). Covers **R1, R7 (acceptance walker only), R10–R14, R25**. Consumes Phase 5 **R26–R29** ([`phase-5-content-baseline-program.md`](phase-5-content-baseline-program.md#behavioral-requirements)). Depends on [PT-1](../roadmap/completed/playtest-world-substrate.md) and [Phase 5 slice 1](../roadmap/completed/dev-world-foundation.md).

## Description

PT-2 turns the PT-1 substrate into a designer tool and a CI gate. A designer writes a **playtest scenario** (YAML: world, seed, tick budget, setup lines, bots with their policy and plan, the A-criteria in scope, an optional standards file) and runs `dotnet run --project Server -- playtest --scenario <path> [--seed N]`. Scenarios for a committed world live beside it (`content/dev-world/playtest/*.yaml`, resolved decision 7); operator scenarios live under `Playtest:ScenarioDirectory` (`data/playtest/scenarios/`, gitignored) or anywhere `--scenario` can point. The run mode boots one playtest world (dev-world by default), adds the bots, and loops: drain each bot's observations → its **policy** decides the next command line → one tick step. A per-world **recorder** handler at `Ai` priority turns domain events into tick-stamped facts. After the run a pure **metrics system** derives the R10 metrics and the A1–A7 achievements, and a pure **grader** compares them against the new **`playtestExpectations`** family of the balance-standards document: a metric with a threshold gets pass/fail, a metric without one is reported descriptively. The run writes a JSON report plus a Markdown summary under `data/playtest/reports/` and exits. The first policy is the **acceptance walker**, a scripted executor of a scenario-declared phase plan (onboard, walk, hunt, collect, sell, buy, seek-death, wait). A seeded **smoke golden** runs on every PR in **≤ 10 s wall time** (resolved decision 1). It walks dev-world's onboarding loop from Hub Square to the Field, kills one field rat, picks up the old bone there and sells it at the General Store, and asserts A1, A2 and A5 pass (resolved decision 8). Scenario YAML rides the shared YAML definition store that Phase 5 `help-topics` shipped.

## Preconditions

- PT-1 is merged. This slice extends PT-1 types, never re-implements them: `PlaytestWorld`, `PlaytestWorldFactory`, `PlaytestWorldOptions`, `PlaytestTickDriver`, `BotSession`, `Observation`, `IPlaytestEngineComposer`/`PlaytestEngineComposer`, `AgentOutputFormatter`, the typed `NarrationMessage` subclasses and `CommandRefusalMessage`/`RefusalKind`, `SteppedClock`, `CompositionRoot.SubscribeGameplayHandlers`.
- Phase 5 slice 1 is merged: `content/dev-world/world.yaml` declares `room.hub.square`; the hub skeleton (`room.hub.square` / `.north` / `.south`, two-way exits) exists; `RunModeConfiguration.Build` layers `appsettings.{env}.json` for run modes.
- Verified in code (2026-10-30; **re-verified 2026-12-14**, every bullet below holds unless it says otherwise):
  - `CommandDispatcher` publishes `CommandExecutedEvent` **after** `ExecuteAsync` returns (`CommandDispatcher.cs:219`), so effect events a command publishes precede it. Business refusals (target not found, can't afford, no exit) all report `CommandOutcome.Success` today: the outcome taxonomy is `Success, ParseFailed, Unauthorized, Threw, Refused` (the last = incapacitated gate only).
  - `ICommand.ExecuteAsync(CommandContext)` returns `Task`; no command reports a result.
  - `PlayerDiedEvent` is published only by `DeathTickHandler` (bleed-out) with `KillerEntityId: 0`. `PlayerIncapacitatedEvent` and `CombatStartedEvent` carry no opponent blueprint. `MobDiedEvent` carries `BlueprintId` and `KillerEntityId`.
  - `MobTemplate.Tier`/`.Band` are template fields, readable through `ITemplateRegistry.TryGet`.
  - Every event stamps `OccurredAt = DateTime.UtcNow` and `EventId = Guid.NewGuid()` (PT-1's recorder constraint applies).
  - `CommandContext` is a positional `sealed record (Session, InvokerEntityId, Args, Output, Services)`, constructed once by the dispatcher (`CommandDispatcher.cs:214`) and directly by 23 test sites (~17 at first planning).
  - No test exercises the real `CommandDispatcher` (PT-1's `PlaytestTickDriverTests` uses a fake `ICommandDispatcher`): its outcome branches (`ParseFailed` ×4, `Refused`, `Unauthorized`, `Success`, `Threw`) are unpinned. The bare-ability-verb branch (`CommandDispatcher.cs:124–126`) also publishes `Success`; it writes no `CommandRefusalMessage`, so it is out of this slice.
  - `WorldContentLoader` (and the authoring `ContentDefinitionCatalog` / `ContentReferenceIndex`) read only the `areas/`, `rooms/`, `items/` and `mobs/` subdirectories of a content root, so a `playtest/` or `balance/` subdirectory beside them is never loaded as templates.
  - ~~Hand-rolled YAML stores~~ **Changed at refresh:** Phase 5 slice 4 (`help-topics`) shipped the shared store in `Core/Systems/Definitions/` (`YamlDocumentFile<TDto>`, `YamlDefinitionDirectory<TDto>`, `YamlReadResult<TDto>`, `YamlFileEntry`, `YamlCodec`, `YamlCodecOptions`, `DefinitionValidation`, `IContentReloadParticipant`) and migrated `BalanceStandardsStore`, `SimScenarioStore` and `WorldManifestStore` onto it. The only YamlDotNet builders left in `Core` are `YamlCodec` and the template (de)serializers/content writers, a separate family. WP1 is therefore **branch A only**.
  - `BalanceStandardsDocument` is a positional record, now `(Tunables, BandDriftTolerance, Outcomes, Cells, HuntingLadder? = null, GearSlotUnits? = null)` (slices 5c–5d added the two trailing optionals, normalized to defaults). `Standards.razor` rebuilds the whole document in `BuildDocument()` (now line 1009; `LoadForm` at line 688), so any field the page doesn't carry is **dropped on save**. Page-local form classes (`TunablesForm`, `CellForm`, `RungForm`) are nested in the page; `Hedron.Web/Services/` holds the `ProgressionSettingsForm`/`CombatantForm` precedents.
  - `data/balance/standards.yaml` is gitignored (`/data/*`), so CI always grades against the compiled defaults unless a scenario names a committed standards file (resolved decision 5). `content/` is committed, so world-local scenarios need no `.gitignore` change (resolved decision 7).
  - `SimulateRunMode` is the run-mode precedent: exit `0` clean run (whatever the verdicts), `1` engine failure, `2` usage or invalid scenario. `SimReportWriter` names files `<UTC timestamp>-<name>-<seed>.json`.
  - `Heartbeat:IntervalMs` defaults to 2000, so one step is 2 s of game time.
  - xUnit 2.9: `[Fact(Timeout)]` isn't reliable under parallel execution, so the golden's wall-time ceiling is asserted with a `Stopwatch` (Test plan G7).
  - **New since first planning (2026-12-14):**
    - **PT-1 shipped as planned**, with these shapes this slice builds on: `PlaytestWorldOptions(Seed, ContentSourceDirectory, Label, BaseConfiguration?, StartingRoomFallbackId?, CommandsPerBotPerStep = 1, KeepScratch, LoggerFactory?, SetupCharacterName = "Setup")`; `Observation(Tick, Seq, Json)`; `BotId(Index)`; `PlaytestTickDriver.StampTick` (the tick a line delivered now is stamped with) and `.Interval`. The driver is constructed inside `PlaytestWorld` (not resolved from DI), and the factory's overrides currently register only the seeded `IRandom`, the `SteppedClock` and the shared `ILoggerFactory`.
    - **The world already points `Balance:StandardsPath` at its own content copy** (`<scratch>/content/balance/standards.yaml`, `PlaytestWorldFactory.BuildOverlay`). `StandardsSourcePath` therefore *replaces* that content-local default (see the systems table), rather than replacing the base configuration's path.
    - `content/dev-world/balance/standards.yaml` does **not** exist yet; `appsettings.DevWorld.json` already pins `Balance:StandardsPath` to it, so the profile grades against the compiled defaults (resolved decision 5 unchanged; slice 9 authors it).
    - T18 is `PlaytestWorldSubscriptionTests.Playtest_world_subscriptions_equal_live_composition`, in `Hedron.Tests/Playtest/PlaytestWorldCompositionTests.cs` (not `ArchitectureGuardTests`). PT-1's T28a/T28b live in `CommandRefusalCharacterizationTests` / `PlaytestNarrationObservationTests`. The test fixture's ids are `room.fx.start`, `room.fx.yard`, `mob.fx.rat`, `mob.fx.keeper`, `item.fx.stick`, `item.fx.pebble` (`PlaytestFixtureContent`).
    - **All 24 typed refusal sites** are where the plan counted them: `KillCommand` 5, `FleeCommand` 1, `BuyCommand` 5, `SellCommand` 5, `ListCommand` 2, `WearCommand` 3, `GetCommand` 3. Typed narration the walker branches on exists with the planned wire names: `combatNarration` (`engaged|missed|hit|slain|fled|incapacitated`, `actorName`, `targetName`), `deathNarration` (`incapacitated|bleeding|died|respawned`), `commandRefusal` (`verb`, `kind`), `itemNarration`, `shopTransaction`, `shopListing`, `progressionNarration` (`xpAwarded|improved`), `currencyAwarded`, `considerNarration`.
    - **`MobConsideredEvent(PlayerEntityId, MobBlueprintId, DangerLabel)` shipped** with slice 5 and is published by `ConsiderCommand` when a label is shown; nothing subscribes to it. Resolved decision 4 reserved it for this recorder, so the recorder now subscribes it (16 events) and `consider` labels per band are **measured**, not `Unavailable` (see the refresh log).
    - Every recorded event's shape is unchanged from the [Events fired](#events-fired) table. `PlayerDiedEvent` is still published only by `DeathTickHandler` with `KillerEntityId: 0`. `MobTemplate.Tier`/`.Band` are `int` (0 = unbanded).
    - **dev-world is no longer a three-room skeleton** (drops B1, B2): a 9-room hub with a General Store (shopkeeper `mob.hub.shopkeeper`), the 10-room Band 1 Field (`area.b1`) and the 12-room Band 2 Woods. The onboarding loop runs Square → North → Training Yard → Outfitting Lane → General Store → Market Lane → Gate → Field Entrance. `room.b1.northwest` (Field Entrance, then north) spawns a field rat (`mob.b1.rat`, band 1, keyword `rat`, 3–6 copper) and an old bone (`item.b1.old_bone`, keyword `bone`, value 2).
    - **Measured at refresh** (temporary probe over dev-world, seed 1, one bot): boot + bot entry 0.45–1.0 s; 4,000 steps under 1 s. A fresh bot killed the Field Northwest rat in 41 steps and received coin and progression lines in the same step. Fighting rat after rat with short rests, it died on the third fight. Wall time does not bound the golden; the walker's lack of an HP-aware rest rule does (resolved decision 8).

## Postconditions

*(The coverage contract. ◆ = asserts internal state and maps to a named test in the Test plan.)*

1. ◆ **Shared YAML store.** The scenario store reads through the shared YAML definition store as shipped (`YamlDefinitionDirectory<TDto>`), constructs no YamlDotNet builder of its own (pinned by adding `PlaytestScenarioStore.cs` to the existing guard `YAML_definition_families_use_the_shared_store`), and changes nothing under `Core/Systems/Definitions/`.
2. ◆ **Scenario load is fail-fast and aggregated.** `IPlaytestScenarioStore.Load(path, seedOverride)` returns a `PlaytestScenario` or throws `InvalidOperationException` listing **every** structural error. Covered errors: unknown policy id (from the DI-collected `IBotPolicy` set), unknown criterion, unknown phase kind, unknown `expect` form, missing step `do`, duplicate or invalid bot names, `maxTicks ≤ 0`, zero bots, a hunt/seek-death phase without `target`, a buy/sell/collect phase without `item`. `seedOverride` replaces the file seed. The scenario's `world:` and `standards:` paths resolve **relative to the scenario file's directory** (so `content/dev-world/playtest/hub-smoke.yaml` writes `world: ..`) and are returned absolute; a missing `world:` stays `null` (the run mode falls back to `Playtest:DefaultWorld`). `List(string? directory = null)` lists `directory` (default `Playtest:ScenarioDirectory`), returns ordinal-sorted summaries and never throws.
3. ◆ **Missing content fails before the run.** After world boot and **before** any bot is added, every blueprint id the scenario names (room ids in `expect.movedTo`, hunt/seek-death `target` mobs, collect/sell/buy `item`s) is probed. Any miss throws a `PlaytestScenarioContentException` listing all misses; no bot enters, no step runs, no report file is written, and the CLI exits `2`.
4. ◆ **Expectations family.** The balance-standards document gains `PlaytestExpectations` (global thresholds keyed by metric, plus per-(Tier, Band) rows for band-scoped metrics). Each threshold is `{min?, max?}`. Absent section → `PlaytestExpectations.Empty`. Save → load round-trips. Validation errors: unknown metric id; neither bound set; `min > max`; a band row out of `[0, MaxTier] × [1, BandsPerTier]`; duplicate band row; a non-band-scoped metric inside a band row. `IBalanceStandardsRegistry.PlaytestExpectations` serves the loaded value. The Standards page's document↔form mapping lives in a plain `Hedron.Web/Services/StandardsForm` class (extracted from `Standards.razor`'s `LoadForm`/`BuildDocument`) that carries the section through load → edit → build, so saving any other field never drops it.
5. ◆ **Recorder.** Every playtest world subscribes `PlaytestRecorder` at `HandlerPriority.Ai` (95), for exactly the event set in [Events fired](#events-fired). The recorder:
   - appends a `PlaytestFact(Tick, Seq, BotId, Kind, …)` **only** for events whose subject or killer is a bot (the setup actor and all other entities are ignored);
   - stamps facts with the driver's current step tick, never `OccurredAt`/`EventId`;
   - resolves a killed or considered mob's `(Tier, Band)` from its template by the event's blueprint id (a definition read);
   - mutates nothing and writes no output.

   The live host subscribes no `Hedron.Core.Modules.Playtest` handler.
6. ◆ **Rejected outcome.** A command that refuses through `CommandContext.RefuseAsync(CommandRefusalMessage)` writes the message unchanged (telnet bytes identical) and marks the dispatch's `CommandOutcomeSink`; the dispatcher reads the sink after `ExecuteAsync` and publishes `CommandExecutedEvent(…, CommandOutcome.Rejected)`. The `CommandContext` record stays immutable: the sink is a dispatcher-owned per-dispatch object the context only references (a context built without one, as in direct command tests, just writes). Every PT-1 `CommandRefusalMessage` site (24) goes through `RefuseAsync`; no `CommandRefusalMessage` is written any other way (source guard). Commands that don't refuse still publish `Success`; a throw after `RefuseAsync` publishes `Threw`. The dispatcher's existing outcomes (`ParseFailed`, `Unauthorized`, `Refused`) are unchanged and now pinned by test.
7. ◆ **Metrics (R10).** `IPlaytestMetricsSystem.Compute` derives, per bot, from the facts + phase spans + expectations-of-steps + tick interval:
   - **global:** `gameTimeToFirstKill`, `gameTimeToFirstImprovement`, `killsToFirstImprovement`, `killsPerImprovement`, `xpPerHour`, `deathsPerHour`, `recoveryTime` (respawn → next engagement, mean), `coinEarned`, `coinSpent`, `coinToFirstUpgrade`, `roomsReached`, `failedCommandRate`;
   - **per (Tier, Band):** `fights`, `kills`, `losses`, `lossRate`, `deaths`, `deathsPerHour`;
   - **per (Tier, Band), descriptive only:** `considerLabels`, the distinct `RelativePowerLabel`s the bot was shown for mobs of that band, in first-seen order (from `Considered` facts; resolved decision 4 as refreshed). It is a list, not a number, so it is never thresholded or graded on its own; A7 reads it;
   - **reported unavailable** (value `null`, reason given, never graded): `stuckEvents` (PT-3, R8).

   All times are game time = ticks × `Heartbeat:IntervalMs`. "Per hour" divides by game hours (run total globally; band dwell time per band). Failed commands = outcomes other than `Success` **plus** walker steps whose declared `expect` went unmet, over all commands the bot issued. A metric whose denominator is zero is `null` ("no data"), not `0`.
8. ◆ **Achievements (A1–A7).** The same system derives each achievement as `Achieved | NotAchieved(reason)`. The definitions are in [Design notes → A-criteria](#a-criteria-as-built-definitions). A8 is always `Unavailable` in PT-2 (resolved decision 3).
9. ◆ **Grading (R12).** `IPlaytestGrader.Grade` returns one `PlaytestVerdict(Name, bool? Passed, Reason)` per (bot, metric with a stated threshold) and per (bot, criterion):
   - a metric with a threshold → pass/fail with the observed value and bound in `Reason`; a `null` value against a threshold → fail ("no data");
   - a metric with no threshold → **no verdict** (descriptive only);
   - an out-of-scope criterion → `Passed = null` ("not in scenario scope");
   - an in-scope criterion → `Passed = achievement ∧ every stated threshold on that criterion's linked metrics` ([linkage](#a-criteria-as-built-definitions));
   - an `Unavailable` achievement → `Passed = null`.

   The grader never fabricates a threshold. **Threshold source (resolved decision 9):** the thresholds come from the booted world's `IBalanceStandardsRegistry.PlaytestExpectations` (`PlaytestWorldInfo.Expectations`). That standards file is the scenario's `standards:` when it names one; otherwise it is `<world>/balance/standards.yaml`; otherwise the compiled defaults (no thresholds). A configured `Balance:StandardsPath` is never consulted.
10. ◆ **Report (R13, R3, R28).** `PlaytestReport` has `schemaVersion: 1`, `automated: true`, the scenario echo (name, seed, world label, `maxTicks`, criteria, bots), `status` (`completed` | `budgetExhausted`), `ticksRun`, `gameTime`, `tickFaults`, per-bot metrics/achievements/phase spans/action log, and verdicts. The body has **no wall-clock field**: two runs with the same scenario, seed and content serialize byte-identically. The writer names the file `<UTC>-<name>-<seed>.json` using a write time supplied by the run mode, and writes `<same stem>.summary.md` beside it, both via `AtomicFileWrite`. The per-bot action log serializes `(tick, verb, args, outcome)`, and every fact the report shows uses only that log, blueprint ids (mobs, items and rooms), amounts and aggregates, never entity ids or display names (the recorder reads no component, and the builder is pure), so byte-identity (F2, P1) does not rest on entity-id stability.
11. ◆ **Runner loop.** `PlaytestRunner.RunAsync` runs in this order: boot world → probe content (Post. 3) → `RunSetupAsync(setup)` → `AddBotAsync` per bot in file order → loop. Each loop step: for each bot in creation order, `Drain` → `policy.Next(observations)` → `Enqueue` (a command) or nothing (wait). Then `StepAsync()`. The loop ends when every policy is `Done` (`completed`) or `maxTicks` steps have run (`budgetExhausted`). It then grades, disposes the world and returns the report. A walker scenario runs with `CommandsPerBotPerStep = 1`, so `(bot, tick)` identifies at most one command (the correlation key for step expectations).
12. ◆ **Acceptance walker (R7).** Given a plan and observation batches, `AcceptanceWalkerPolicy` emits command lines per the [phase table](#acceptance-walker-phase-plan). It branches only on typed observation facts (`type`, `kind`, `actorName`/`targetName`, `refusal kind`), never on prose. Per PT-1's audience note, it keys combat hit/miss on `actorName`/`targetName`, not `perspective`. It reports its current phase (index, kind, tier/band) to the runner after each decision.
13. ◆ **CLI (R1, R25).** `playtest --scenario <path> [--seed N] [--content <dir>] [--keep-scratch]` runs and exits `0` (run completed or budget exhausted, any verdicts), `1` (engine failure), or `2` (usage error, invalid scenario, missing content). `--scenario` always takes a file path (cwd-relative or absolute), so a world-local scenario such as `content/dev-world/playtest/hub-smoke.yaml` runs as-is. `playtest --list [--dir <directory>]` prints the scenarios in `<directory>` (default `Playtest:ScenarioDirectory`; e.g. `--dir content/dev-world/playtest`). `playtest --validate --scenario <path> [--content <dir>]` loads, boots and probes without running (exit `0`, or `2` on an invalid scenario or a missing blueprint). Before boot, the run mode checks that the resolved world directory exists (from `--content`, the scenario's `world:`, or `Playtest:DefaultWorld`) and, when the scenario names one, that the resolved `standards:` file exists and passes `BalanceStandardsStore` validation (the world's own `balance/standards.yaml` is validated the same way when present); a miss or an invalid standards file exits `2` naming the path (and every validation error), writes no report, and never surfaces as an unhandled `DirectoryNotFoundException`/`FileNotFoundException` (exit `1`). The run mode's outer provider registers **no `IHostedService`** (no telnet listener, heartbeat service, flush timer or bootstrap); its service wiring is a public static `PlaytestRunMode.ConfigureServices(IServiceCollection, IConfiguration)` so a test can inspect it. Argument parsing goes through the shared `RunModeArguments` parser (resolved decision 10). `Playtest:` config paths follow the data-location rule (Main flow step 2).
14. ◆ **Smoke golden (R14, resolved decision 1).** `DevWorldHubSmokeGolden` runs the committed `content/dev-world/playtest/hub-smoke.yaml` (resolved decision 7) against a scratch copy of the repo's `content/dev-world/` at its pinned seed and asserts: `status == completed`; criteria `A1`, `A2` and `A5` `Passed == true`; `A3`, `A4`, `A6`, `A7`, `A8` `Passed == null` (not in scenario scope); **elapsed wall time ≤ 10 s** (boot through dispose). It asserts no metric value. *(Widened at the 2026-12-14 refresh from A1 only; resolved decision 8.)*
15. ◆ **Cross-process determinism (R3).** Two separate `Server` processes running the smoke scenario produce byte-identical report bodies. This closes the two-process check PT-1 deferred to PT-2.

## Main flow

1. **Invoke.** `Program.Main` → `PlaytestRunMode.Matches(args)` → configuration from `RunModeConfiguration.Build` (slice 1) + `HEDRON_` env vars → `PlaytestRunMode.ConfigureServices(services, configuration)` (`AddLogging` + `Register`; no hosted service) → build the outer provider.
2. **Load.** `IPlaytestScenarioStore.Load(path, seedOverride)` (fail-fast, Post. 2). World source = `--content` > the scenario's `world:` > `Playtest:DefaultWorld` (`content/dev-world`). **Path rules** (05-configuration's data-location rule): CLI path arguments (`--scenario`, `--content`, `--dir`) are cwd-relative, the `simulate --scenario` precedent; `Playtest:` config paths resolve against the Hedron root, never the cwd (`Server/DataPaths`, below); paths **inside** a scenario file resolve against the scenario file's directory, so a world-local scenario (`content/dev-world/playtest/hub-smoke.yaml` with `world: ..`) runs from any cwd. **One standards file plays and grades the run** (resolved decision 9): S = the scenario's `standards:` when named, otherwise the world's own `<world>/balance/standards.yaml` (PT-1's overlay default; absent → compiled defaults). The configured `Balance:StandardsPath` is never consulted for a playtest run. The run mode passes S as `StandardsSourcePath` only when the scenario names one, and the grader reads expectations from the **booted world's** `IBalanceStandardsRegistry.PlaytestExpectations` (surfaced on `PlaytestWorldInfo.Expectations`), never from a second load. The world path, and a named `standards:` path, are checked for existence before boot; a miss exits `2` (Post. 13).
3. **Boot.** `PlaytestRunner.RunAsync(scenario, runOptions)` → `PlaytestWorldFactory.CreateAsync(options)` with `Seed`, `ContentSourceDirectory`, `StandardsSourcePath` (new), `Label = scenario.Name`, `CommandsPerBotPerStep = 1`. The factory registers the recorder, `PlaytestRecordBuffer`, `IPlaytestTickSource` and `IPlaytestBotRegistry` in the world's overrides (beside PT-1's `IRandom`/`IClock`/`ILoggerFactory`), and hands the tick source and bot registry to the `PlaytestWorld` it constructs, so the driver and `AddBotAsync` write the same instances the recorder reads. `PlaytestEngineComposer` calls `SubscribeGameplayHandlers()` and then the new `SubscribePlaytestObservers()`.
4. **Probe.** For each referenced blueprint id: `world.Probe(id)` → `DefinitionProbe(Exists, Kind, Name, Keyword, Tier, Band, RoomEntityId)`. Misses throw (Post. 3). Hits resolve the walker's typed nouns (the target keyword) and the room entity ids for `movedTo` expectations.
5. **Setup and entry.** `world.RunSetupAsync(scenario.Setup)` (R6, admin verbs) → `world.AddBotAsync(name)` per bot. The world registers each bot's character id in `IPlaytestBotRegistry`, which is how the recorder filters.
6. **Loop.** Per step, for each bot: `obs = world.Drain(bot)` → `decision = run.Next(obs)`:
   - `Command(line, expect?)` → `world.Enqueue(bot, line)`, and the runner records `StepExpectation(bot, tick, expect)` when present;
   - `Wait` → nothing;
   - `Done` → the bot is finished.

   The runner records phase transitions from `run.CurrentPhase`. Then `world.StepAsync()`: dispatch → the `CommandExecutedEvent`/effect events → recorder facts stamped with the step tick → `HeartbeatTickEvent` → tick-driven events (combat rounds, bleed-out, respawn) → recorder → output flush (85) → observations.
7. **Grade.** `facts = world.Record` → `IPlaytestMetricsSystem.Compute(facts, phaseSpans, stepExpectations, worldInfo)` → `BotMeasurements` per bot → `IPlaytestGrader.Grade(measurements, expectations, scenario.Criteria)` → verdicts → `PlaytestReportBuilder.Build(…)`.
8. **Dispose.** `await world.DisposeAsync()` (bots leave; the in-memory DB and scratch directory go away, PT-1).
9. **Write.** `IPlaytestReportWriter.WriteAsync(report, writtenAtUtc)` → JSON + `.summary.md` under `Playtest:ReportDirectory` (`data/playtest/reports`). The console prints the summary; exit `0`.

## Events fired

**No new event types.** The recorder only observes. The one bus-facing change is the additive `CommandOutcome.Rejected` value on the existing `CommandExecutedEvent`.

| Event | Publisher | Subscribers (new in **bold**) | Fact recorded |
|---|---|---|---|
| `CommandExecutedEvent(Invoker, Verb, Args, Outcome)` | `CommandDispatcher` (now also `Rejected`) | `CommandLoggingHandler`, **`PlaytestRecorder`** | `Command(verb, args, outcome)` |
| `PlayerMovedEvent(Player, From, To, Direction)` | movement | existing, **recorder** | `Moved(from, to)` |
| `MobDiedEvent(Mob, BlueprintId, Killer)` | `CombatMobDeathHandler` | existing, **recorder** (killer = bot) | `Killed(blueprintId, tier, band)` |
| `ExperienceAwardedEvent(Entity, Track, Amount, Source)` | progression | existing, **recorder** | `XpAwarded(track, amount, source)` |
| `TrackImprovedEvent(Entity, Track, NewCount)` | progression | existing, **recorder** | `Improved(track, count)` |
| `CurrencyAwardedEvent(Recipient, Currency, Amount)` | economy | existing, **recorder** | `CoinAwarded(amount)` |
| `ItemPickedUpEvent(Player, Item, Room)` | items | existing, **recorder** | `PickedUp(itemEntity)` |
| `ItemEquippedEvent(Player, Item, Slots)` | items | existing, **recorder** | `Equipped(itemEntity)` |
| `ItemBoughtEvent(Player, Shop, Item, Room, Price, Currency)` | shopping | existing, **recorder** | `Bought(itemEntity, price)` |
| `ItemSoldEvent(Player, Shop, Item, Room, Price, Currency)` | shopping | existing, **recorder** | `Sold(itemEntity, price)` |
| `CombatStartedEvent(Attacker, Defender, Room)` | `KillCommand`, `AbilityInvocationPipeline` | existing, **recorder** | `Engaged` |
| `CombatEndedEvent(Attacker, Defender, Outcome, Room, …)` | combat | existing, **recorder** (bot is either party) | `FightEnded(outcome)` |
| `PlayerIncapacitatedEvent(Player, Room)` | combat/effects | existing, **recorder** | `Incapacitated` |
| `PlayerDiedEvent(Player, Room, Killer)` | `DeathTickHandler` | existing, **recorder** | `Died` |
| `PlayerRespawnedEvent(Player, RespawnRoom)` | `PlayerDeathHandler` | existing, **recorder** | `Respawned(room)` |
| `MobConsideredEvent(Player, MobBlueprintId, DangerLabel)` | `ConsiderCommand` (Initiator; slice 5) | **recorder** (its first subscriber; added at refresh) | `Considered(blueprintId, tier, band, label)` |

## Systems / handlers involved

| Piece | Kind | Status | Shape / change |
|---|---|---|---|
| `YamlCodec` / `YamlDefinitionDirectory<TDto>` / `YamlReadResult<TDto>` / `YamlFileEntry` / `DefinitionValidation` (`Core/Systems/Definitions/`) | core infrastructure | **reused unchanged** (shipped by slice 4) | See [WP1](#wp1--scenario-yaml-on-the-shared-store-expectations-family). Per-call YamlDotNet (de)serializers, camelCase, `IgnoreUnmatchedProperties`, ordinal `List`, malformed → `Error` (never throws on read) |
| `PlaytestScenario` + `BotSpec` + `WalkerPlan`/`WalkerPhase`/`WalkerStep`/`StepExpectation` + `AcceptanceCriterion {A1…A8}` (`Core/Modules/Playtest/`) | records | **new** | `PlaytestScenario(int SchemaVersion, string Name, string? World, string? Standards, int Seed, int MaxTicks, IReadOnlyList<AcceptanceCriterion> Criteria, IReadOnlyList<string> Setup, IReadOnlyList<BotSpec> Bots)`; `BotSpec(string Name, string PolicyId, WalkerPlan? Plan)` |
| `IPlaytestScenarioStore` / `PlaytestScenarioStore` (`Systems/`) | domain system (store) | **new** | `PlaytestScenario Load(string path, int? seedOverride = null)` (any path; `world:`/`standards:` resolved against the file's directory); `void Validate(PlaytestScenario)`; `IReadOnlyList<PlaytestScenarioSummary> List(string? directory = null)` (path, file name, name, parse error) (default `Playtest:ScenarioDirectory`); `IReadOnlyCollection<string> ReferencedBlueprintIds(PlaytestScenario)`. No `SaveAsync` (the editor page is PT-5) |
| `PlaytestOptions` (`Playtest:` section) | options | **new** | `ScenarioDirectory` (operator scenarios, gitignored; committed world scenarios live in `<world>/playtest/`) and `ReportDirectory`: derived by a new `PostConfigure<PlaytestOptions>` in `Server/DataPaths.AddDataPaths` as `<Paths:DataDirectory>/playtest/{scenarios,reports}`, a per-key override (`Playtest:ScenarioDirectory`/`Playtest:ReportDirectory`) resolving against the Hedron root and winning (the `Simulation:` precedent). `DefaultWorld = "content/dev-world"` resolves against the Hedron root (install-relative, like `Help:EngineTopicDirectory`; it is not data). `appsettings.DevWorld.json` gains `Playtest:ScenarioDirectory: content/dev-world/playtest`, mirroring its sim-scenario pin, so `playtest --list` works under the profile without `--dir` |
| `PlaytestExpectations`, `MetricThreshold(double? Min, double? Max)`, `BandPlaytestExpectations(int Tier, int Band, IReadOnlyDictionary<PlaytestMetricId, MetricThreshold>)`, `PlaytestMetricId` enum (`BalanceInspection/Standards/`) | standards family | **new** | `PlaytestExpectations(IReadOnlyDictionary<PlaytestMetricId, MetricThreshold> Global, IReadOnlyList<BandPlaytestExpectations> Bands)`, `static Empty` (joins PT-1's T4 read-only static-record allowlist); `MetricThreshold? ThresholdFor(PlaytestMetricId, PowerBand? band)` (no fallback between scopes). The metric vocabulary lives in BalanceInspection because the standards document owns it; Playtest depends on it (domain → domain, the `SimOutcomeEvaluator` precedent) |
| `BalanceStandardsDocument` | record | **changed** | + trailing `PlaytestExpectations? PlaytestExpectations = null` after `GearSlotUnits`, normalized to `Empty` through an init property (the `HuntingLadder ?? BalanceStandardsDefaults.HuntingLadder` precedent) |
| `BalanceStandardsStore` | store | **changed** | parse/validate/save `playtestExpectations` (Post. 4) |
| `IBalanceStandardsRegistry` / `BalanceStandardsRegistry` | registry | **changed** | + `PlaytestExpectations PlaytestExpectations { get; }` |
| `Standards.razor` | Blazor page | **changed** | A "Playtest expectations" section: a global table (one row per `PlaytestMetricId`, optional min/max, blank = descriptive) and a per-band table for band-scoped metrics. Binding only; the page delegates load/build to `StandardsForm`; validation is the store's |
| `StandardsForm` (`Hedron.Web/Services/`) | web form model | **new (extracted)** | The `ProgressionSettingsForm`/`CombatantForm` precedent. `static StandardsForm FromDocument(BalanceStandardsDocument)` (today's `LoadForm`) and `BalanceStandardsDocument ToDocument()` (today's `BuildDocument`), now carrying `PlaytestExpectations` as global + band rows. Plain class, no Blazor dependency, so the round-trip is unit-tested |
| `CommandOutcome.Rejected` | enum value | **new (additive)** | "The command ran and rejected the request with a typed `CommandRefusalMessage` (any `RefusalKind`, including `RefusalKind.Declined`)". Distinct from the existing `Refused` (dispatcher incapacitation gate; the command never ran). Named `Rejected`, not `Declined`, so it does not collide with PT-1's `RefusalKind.Declined` (resolved decision 2's substance unchanged) |
| `CommandOutcomeSink` (`Core/Commands/`) | command framework | **new** | Sealed class, one per dispatch, created by `CommandDispatcher`. `void MarkRejected()`; `bool Rejected { get; }`. Not shared across dispatches; confined to the dispatching flow |
| `CommandContext` | record | **changed (additive)** | + trailing optional positional `CommandOutcomeSink? OutcomeSink = null`. The record stays immutable (it holds a reference, never a mutable flag of its own); the 23 direct constructions in tests keep compiling |
| `CommandContext.RefuseAsync(CommandRefusalMessage)` | command framework | **new** | `await Output.WriteAsync(message); OutcomeSink?.MarkRejected();`. The dispatcher reads `sink.Rejected` after `ExecuteAsync` returns and publishes `Rejected` instead of `Success`; an exception still publishes `Threw` |
| `KillCommand`, `FleeCommand`, `BuyCommand`, `SellCommand`, `ListCommand`, `WearCommand`, `GetCommand` | commands | **changed** | Their 24 `CommandRefusalMessage` writes become `await context.RefuseAsync(…)`. Text, severity, kind and audience are unchanged. `WearCommand`'s pre-existing `SaveEntityAsync` is untouched |
| `CommandLoggingHandler` | handler | **unchanged** | logs the new value through its existing outcome formatting |
| `PlaytestRecorder` (`Handlers/`) | handler (observation-only) | **new** | `IEventHandler<T>` for the 16 events above, at `HandlerPriority.Ai`. Ctor: `IPlaytestTickSource`, `IPlaytestBotRegistry`, `ITemplateRegistry`, `PlaytestRecordBuffer` (appends to it). Registered **only** through the playtest world's overrides, never in `Register` (keeps PT-1 T2 green) |
| `IPlaytestTickSource`, `IPlaytestBotRegistry`, `PlaytestRecordBuffer` | harness seams | **new** | `long CurrentStepTick`: the factory creates one `PlaytestTickSource` per world; `PlaytestTickDriver` takes it as a new constructor argument and writes it wherever it sets `StampTick` today (start of a step, before dispatch), so the recorder and `BotSession` stamp the same tick. `bool TryGetBot(uint entityId, out BotId)`, written by `PlaytestWorld.AddBotAsync` once the character exists. `PlaytestRecordBuffer`: an append-only `List<PlaytestFact>` with a snapshot read |
| `PlaytestFact` + `FactKind` | records | **new** | `PlaytestFact(long Tick, int Seq, BotId Bot, FactKind Kind, string? Verb, string? Args, CommandOutcome? Outcome, uint? FromRoom, uint? ToRoom, uint? ItemEntityId, long? Amount, string? BlueprintId, int? Tier, int? Band, string? Detail)`. `Considered` carries the label in `Detail`. Entity ids stay inside the harness and are never compared across runs |
| `CompositionRoot.SubscribePlaytestObservers(this IServiceProvider)` | composition | **new** | Subscribes `PlaytestRecorder` for its event set if registered. Called by `PlaytestEngineComposer` right after `SubscribeGameplayHandlers` |
| `PlaytestWorld` (PT-1) | harness | **changed** | + `PlaytestRecord Record { get; }` (fact snapshot); + `DefinitionProbe Probe(string blueprintId)` (a template/definition read, plus the room's spawned entity id for room ids); + `PlaytestWorldInfo Info` (`StartingRoomEntityId`, `TickInterval`, `Seed`, `PlaytestExpectations Expectations` — the booted world's `IBalanceStandardsRegistry.PlaytestExpectations`). These are **runner-only measurement surfaces**: they carry entity ids for harness correlation, they are never handed to a bot or policy (R4: bots still see only observations), and tests still read world *state* through `CapturingEngineComposer`, never through a new accessor. PT-1's "no state accessor" wording is amended to say exactly this (WP2 Docs) |
| `PlaytestWorldOptions` (PT-1) | record | **changed** | + trailing `string? StandardsSourcePath = null`. When set (a scenario named `standards:`), the factory copies the file to `<scratch>/standards.yaml` and the overlay's `Balance:StandardsPath` points there instead of PT-1's content-local default (`<scratch>/content/balance/standards.yaml`); a missing file is a `FileNotFoundException` before boot. Either way the world loads exactly one standards file, and the grader reads that same file's expectations from the world (resolved decision 9) |
| `PlaytestWorldFactory` (PT-1) | harness | **changed** | Overrides also register the recorder, the buffer, the tick source and the bot registry; it passes the tick source and registry into the world (internal ctor) |
| `PlaytestTickDriver` (PT-1) | harness | **changed** | + `IPlaytestTickSource`-writer constructor argument (see above); stepping order unchanged |
| `IPlaytestMetricsSystem` / `PlaytestMetricsSystem` (`Systems/`) | domain system (pure) | **new** | `IReadOnlyList<BotMeasurements> Compute(PlaytestRecord record, IReadOnlyList<PhaseSpan> phases, IReadOnlyList<StepExpectationRecord> expectations, PlaytestWorldInfo info)`. `BotMeasurements(BotId, string Name, IReadOnlyList<MetricValue> Global, IReadOnlyList<BandMetricValues> Bands, IReadOnlyDictionary<AcceptanceCriterion, Achievement> Achievements, IReadOnlyList<string> Warnings)`. `MetricValue(PlaytestMetricId Id, double? Value, string? UnavailableReason)`; `BandMetricValues(int Tier, int Band, IReadOnlyList<MetricValue> Values, IReadOnlyList<RelativePowerLabel> ConsiderLabels)` (the labels are descriptive band data, not a `PlaytestMetricId`) |
| `IPlaytestGrader` / `PlaytestGrader` (`Systems/`) | domain system (pure) | **new** | `IReadOnlyList<PlaytestVerdict> Grade(IReadOnlyList<BotMeasurements>, PlaytestExpectations, IReadOnlyCollection<AcceptanceCriterion> scope)`; `PlaytestVerdict(string Bot, string Name, bool? Passed, string Reason)` |
| `PlaytestReport` + `PlaytestReportBuilder` (`Systems/`, pure) / `IPlaytestReportWriter` / `PlaytestReportWriter` (`Systems/`, I/O) | report | **new** | `Task<PlaytestReportPaths> WriteAsync(PlaytestReport, DateTimeOffset writtenAtUtc, CancellationToken)`; JSON options are a `static readonly JsonSerializerOptions` (`SimReportJson` precedent; immutable once used) |
| `IBotPolicy` / `IBotPolicyRun` / `BotDecision` / `BotPolicyContext` / `PolicyPhase` (`Policies/`) | driver contract | **new** | `IBotPolicy { string PolicyId; IBotPolicyRun Start(BotPolicyContext ctx); }`; `IBotPolicyRun { BotDecision Next(IReadOnlyList<Observation> observations); PolicyPhase CurrentPhase { get; } }`; `BotDecision = Command(string Line, StepExpectation? Expect) \| Wait \| Done`. `BotPolicyContext(BotSpec Spec, IReadOnlyDictionary<string, DefinitionProbe> Resolved)` carries probed nouns only, never world state. DI-collected (the `ISimCombatantPolicy` precedent) |
| `AcceptanceWalkerPolicy` (`Policies/`) | scripted driver | **new** | `PolicyId = "acceptanceWalker"`. The [phase plan](#acceptance-walker-phase-plan) |
| `ObservationView` (`Policies/`) | helper | **new** | Parses `Observation.Json` once (`JsonDocument`) and exposes `Type`, `Kind`, `GetString(name)`; the only JSON reader policies use |
| `PlaytestRunner` (`Core/Modules/Playtest/`, **not** `Systems/`) | Initiator-tier harness | **new** | `Task<PlaytestReport> RunAsync(PlaytestScenario, PlaytestRunOptions, CancellationToken)`; `PlaytestRunOptions(string ContentSourceDirectory, string? StandardsSourcePath, bool KeepScratch, ILoggerFactory? LoggerFactory)` (expectations come from `world.Info.Expectations`, decision 9). Ctor: `PlaytestWorldFactory`, `IEnumerable<IBotPolicy>`, `IPlaytestMetricsSystem`, `IPlaytestGrader`, `PlaytestReportBuilder`. Reused by PT-3 sweeps and PT-5 |
| `PlaytestModule.AddPlaytestModule` | DI | **new** | Options, store, metrics, grader, builder, writer, policies, `PlaytestWorldFactory`, `PlaytestRunner`. Called from `CompositionRoot.Register`. **Registers no `IEventHandler`** |
| `IPlaytestEngineComposer` → `PlaytestEngineComposer` | DI | **changed** | Registered in `CompositionRoot.Register` (Server owns the type), so the run mode, tests and (later) PT-5 resolve one composer |
| `RunModeArguments` (`Server/`) | run-mode CLI parsing | **new (extracted, resolved decision 10)** | The third hand-rolled `switch (args[i])` parser triggers the ≥3× rule (INV-19). A small parser: declared flags (`--name` with a value, typed `int`/`string`) and switches (`--keep-scratch`, `--list`, `--validate`), unknown flag / missing value / non-integer → one usage error. `GenerationRunMode` and `SimulateRunMode` migrate onto it with their existing tests unchanged (behavior pin); `PlaytestRunMode` uses it |
| `PlaytestRunMode` (`Server/`) | Initiator (run mode) | **new** | `Matches(args)`, `RunAsync(args, configuration)`, `static ConfigureServices(IServiceCollection, IConfiguration)` (no hosted service; G8); Post. 13. Branches in `Program.Main` beside `simulate` |

## Implementation plan — work packages

### WP1 — Scenario YAML on the shared store; expectations family

- **Scope:**
  1. **YAML store: consume** (Phase 5 `help-topics` shipped the extraction and migrated the three earlier stores; the plan's former "branch B" extract-and-migrate path is retired). Build `PlaytestScenarioStore` on the shared store as shipped and change nothing in it. The shipped contract:
     - `YamlDefinitionDirectory<TDto>.Read(path)` (the public API; `YamlCodec` is internal; the `SimScenarioStore` precedent) → `YamlReadResult<TDto>(TDto? Dto, bool Exists, string? Error, Exception? Fault = null)`. `Load(path)` reads one file this way and, unlike the throwing precedent, folds a missing file (`Exists == false`) and a malformed file (`Error`) into the one aggregated `InvalidOperationException` of Post. 2, so `--validate` reports every problem at once.
     - `YamlDefinitionDirectory<TDto>(directory, options?)`: `List(Func<TDto, string?> nameOf)` → ordinal `IReadOnlyList<YamlFileEntry(Path, FileName, Name, Error)>` (`Name` falls back to the file-name stem; an unparseable file is listed with `Error`, never thrown). `List(directory?)` maps these to `ScenarioFileSummary`.
     - `YamlCodecOptions(bool OmitNulls = false)`; camelCase and `IgnoreUnmatchedProperties` always on. `DefinitionValidation.Failed(subject, errors)` builds the `"… failed validation:\n  • …"` text Post. 2's aggregated exception uses.
     - The `IContentReloadParticipant` port exists if scenarios ever need to re-derive on content load (they don't in PT-2).
  2. `PlaytestScenario` model + `PlaytestScenarioStore` + `PlaytestOptions` (Post. 2), including the walker plan DTOs (see [Content tooling impact](#content-tooling-impact) for the schema).
  3. `PlaytestExpectations` family: domain types, the document field, store parse/validate/save, the registry accessor, the Standards page section (Post. 4).
  4. Extract `Standards.razor`'s `LoadForm`/`BuildDocument` into `Hedron.Web/Services/StandardsForm` (pure refactor first, then the new section), so the "a save never drops the section" postcondition is unit-tested (U12).
- **Files:**
  - `Core/Modules/BalanceInspection/Standards/{BalanceStandardsDocument.cs, BalanceStandardsStore.cs, BalanceStandardsRegistry.cs, IBalanceStandardsRegistry.cs, BalanceStandardsDefaults.cs, PlaytestExpectations.cs}`;
  - `Core/Modules/Playtest/{PlaytestScenario.cs, PlaytestOptions.cs, Systems/IPlaytestScenarioStore.cs, Systems/PlaytestScenarioStore.cs}`;
  - `Hedron.Web/Components/Pages/Standards.razor`, `Hedron.Web/Services/StandardsForm.cs` (the page's nested `TunablesForm`/`CellForm`/`RungForm` and the hunting-ladder and gear-slot fields move with `LoadForm`/`BuildDocument`, so the extracted mapping carries every field the page carries today);
  - tests under `Hedron.Tests/{Modules/BalanceInspection/Standards, Playtest, Web}/` (U4/U5 extend the existing `Modules/BalanceInspection/Standards/` suites).
- **Docs:**
  - `design/balance.md`: a knob-catalog row for the playtest-expectations family; the Observability row for the `playtest` CLI and its reports (rule 5); rule 4 gains "playtest outcomes are graded from `playtestExpectations`";
  - `features/progression/power-budget-system.md` (the standards document section);
  - flow-29 (Standards-page leg: the expectations section; the page maps through `StandardsForm`);
  - `reference/systems.md`: updated `BalanceStandardsRegistry` row (+ `PlaytestExpectations` accessor) and `BalanceStandardsStore` row (+ the `playtestExpectations` family and its validation); a new `PlaytestScenarioStore` row (domain systems; `Load` any path, `List(directory?)`; a consumer of the shared YAML store);
  - the backlog "YAML-authored definition pipeline" entry, if it still lists open consumers: scenarios are now a consumer.
- **Depends on:** PT-1.
- **Out of scope:** scenario `SaveAsync` and the editor page (PT-5); any change to `Core/Systems/Definitions/`; any change to standards *semantics* beyond the new family; authoring dev-world's thresholds (resolved decision 5; the dev-world README's "Band targets" stay prose until slice 9 ports them into `content/dev-world/balance/standards.yaml`).
- **Exit criterion:** U3–U5, U12, G9 green; the existing `BalanceStandardsStore` tests green with their existing cases unmodified; build + test green; manual: the Standards page loads, edits and saves an expectations row, and a cell edit preserves it.

### WP2 — Measurement: declined outcome, recorder, metrics, grader, report

- **Scope:**
  - `CommandOutcome.Rejected` + `CommandOutcomeSink` + `CommandContext.OutcomeSink`/`RefuseAsync`, the dispatcher's per-dispatch sink and post-execute read, and the 24 site conversions (Post. 6);
  - the new `CommandDispatcherTests` (U6), including on-touch ratchet coverage of the dispatcher's existing outcomes;
  - `IPlaytestTickSource`, `IPlaytestBotRegistry`, `PlaytestRecordBuffer`, `PlaytestFact`, `PlaytestRecorder`;
  - `CompositionRoot.SubscribePlaytestObservers`; the PT-1 factory and composer wiring; `PlaytestWorld.Record`/`Probe`/`Info`; `PlaytestWorldOptions.StandardsSourcePath`;
  - `PlaytestMetricsSystem` (metrics + achievements), `PlaytestGrader`, `PlaytestReport` + builder + writer.
- **Files:**
  - `Core/Commands/{CommandOutcome.cs, CommandOutcomeSink.cs, CommandContext.cs, CommandDispatcher.cs}`; the seven commands listed above;
  - `Core/Modules/Playtest/{Handlers/PlaytestRecorder.cs, IPlaytestTickSource.cs, IPlaytestBotRegistry.cs, PlaytestRecordBuffer.cs, PlaytestFact.cs, PlaytestWorld.cs, PlaytestWorldFactory.cs, PlaytestWorldOptions.cs, PlaytestTickDriver.cs, DefinitionProbe.cs, PlaytestWorldInfo.cs}`;
  - `Core/Modules/Playtest/Systems/{IPlaytestMetricsSystem.cs, PlaytestMetricsSystem.cs, IPlaytestGrader.cs, PlaytestGrader.cs, PlaytestReport.cs, PlaytestReportBuilder.cs, IPlaytestReportWriter.cs, PlaytestReportWriter.cs, PlaytestReportJson.cs}`;
  - `Server/{CompositionRoot.cs, Playtest/PlaytestEngineComposer.cs}`;
  - `Hedron.Tests/Playtest/PlaytestTickDriverTests.cs` (the driver's new constructor argument; a case: the tick source equals `StampTick` before the step's first dispatch), `Hedron.Tests/Playtest/PlaytestWorldEntryTests.cs` (a case: the bot registry holds the bot's character id before `EnterWorldAsync` publishes `PlayerConnectedEvent`);
  - `Hedron.Tests/Commands/CommandDispatcherTests.cs` (**new**), `Hedron.Tests/Architecture/ArchitectureGuardTests.cs` (G1, G2), `Hedron.Tests/Playtest/PlaytestWorldCompositionTests.cs` (G3 = PT-1's T18), `Hedron.Tests/Playtest/CommandRefusalCharacterizationTests.cs` (T28a's `Rejected` leg), the rest under `Hedron.Tests/Playtest/`.
- **Docs:**
  - [flow-03](../architecture/flows/flow-03-player-command-lifecycle.md): body step 7 (execute) gains "a command refusing through `RefuseAsync` marks the dispatch's `CommandOutcomeSink`; the dispatcher publishes `Rejected` instead of `Success`", and body step 8 (publish) reads "`Success`, or `Rejected` when the sink was marked"; **and** the mermaid's execute branch becomes an `alt` over three outcomes — `Success`, `Rejected` (via `RefuseAsync` → sink) and `Threw` — adding the `Threw` edge the current diagram is missing (pre-existing drift against step 7);
  - `features/commands/commands.md` + `command-framework.md`: the outcome table lists all six values with a one-line meaning each, and explicitly distinguishes `Refused` (dispatcher incapacitation gate; the command never ran) from `Rejected` (the command ran and wrote a typed `CommandRefusalMessage` via `RefuseAsync`, whatever its `RefusalKind`, including `RefusalKind.Declined`); documents `RefuseAsync` and the per-dispatch sink;
  - `reference/commands.md` (the seven verbs' refusals report `Rejected`);
  - `reference/handlers.md`: the `PlaytestRecorder` row (priority `Ai`, "playtest worlds only", subscribed by `SubscribePlaytestObservers`); the `CommandLoggingHandler` row (line 176 at the 2026-12-14 refresh) outcome list rewritten to the full set `Success, ParseFailed, Unauthorized, Threw, Refused, Rejected`, fixing the pre-existing omission of `Refused` in the same edit;
  - `reference/systems.md`: rows for `PlaytestMetricsSystem`, `PlaytestGrader`, `PlaytestReportBuilder` (pure) and `PlaytestReportWriter` (I/O) under domain systems; `PlaytestRunner` under "Background Services / Initiators";
  - skill `add-command`: write a typed refusal with `context.RefuseAsync`, never `Output.WriteAsync(new CommandRefusalMessage…)`;
  - **R4 accessor wording (review finding 3):** `features/playtest/playtest-world.md` ("The world API exposes no entity, provider or system"), `07-testing.md`'s playtest-world harness row ("R4 keeps it off the world API") and skill `add-tests` ("never add a state accessor to `PlaytestWorld`") each say: bots and policies see only observations (R4); the runner alone reads the measurement surfaces `Record`/`Probe`/`Info` (entity ids for harness correlation only); tests read world state through `CapturingEngineComposer`, never a new accessor;
  - **`MobConsideredEvent` subscriber (review finding 4):** [flow-17](../architecture/flows/flow-17-kill-mob-combat-initiation.md) body ("no subscriber yet") and mermaid annotation (`[no subscriber]`) become "no live subscriber; `PlaytestRecorder` in playtest worlds only"; `03-events.md`'s catalog line likewise;
  - skill `add-event` (and the remark in `CompositionRoot.Subscriptions.cs`): every gameplay handler subscribes in `SubscribeGameplayHandlers`, **except** playtest-only observers, which subscribe in `SubscribePlaytestObservers` (pointer to the `add-handler` note);
  - skill **`add-handler`** (`.claude/skills/add-handler/SKILL.md`, INV-20): a **playtest-only observer** (a handler that measures but must never run in the live host) is registered through `PlaytestWorldFactory`'s overrides, subscribed in `CompositionRoot.SubscribePlaytestObservers` at `HandlerPriority.Ai`, and added to G3's expected event set; it never goes in `CompositionRoot.Register`, `SubscribeGameplayHandlers` or any `Add<Feature>Module`. Cite the recorder's `MobConsideredEvent` subscription as the worked example of an event published for the harness alone.
- **Depends on:** WP1 (`PlaytestExpectations`, `PlaytestMetricId`).
- **Out of scope:** stuck detection (PT-3); converting non-typed refusals (movement "no exit", ability refusals) to `RefuseAsync` (on-touch ratchet with the output ratchet); per-band attribution from events (see Design notes).
- **Exit criterion:** U6–U10, G1–G4 green; PT-1's T18 updated per G3 and green; PT-1's T28a extended to assert `Rejected`; build + test green; a manual telnet smoke of `kill nothing` / `buy nothing` shows unchanged text.

### WP3 — Walker, runner, CLI, smoke golden, docs

- **Scope:**
  - `IBotPolicy` contract, `ObservationView`, `AcceptanceWalkerPolicy`;
  - `PlaytestRunner`; `AddPlaytestModule` + its `Register` call; the composer registration;
  - `Server/PlaytestRunMode.cs` + the `Program.Main` branch;
  - the committed `content/dev-world/playtest/hub-smoke.yaml` (resolved decisions 7 and 8; `content/` is committed, so no `.gitignore` change). The pinned seed must give a won rat fight; if seed 1 loses the fight (the rat is a 96% rung), pick the lowest seed that wins and record why in the file. Never tune content to make the golden pass;
  - `PlaytestFixtureContent` (PT-1 test helper; ids `room.fx.*`, `mob.fx.*`, `item.fx.*`) extended with a band-tagged weak mob, a band-tagged deadly mob, a found item with `value > 0`, and a shop stocking one wearable upgrade (the existing `mob.fx.rat`/`item.fx.pebble`/`item.fx.stick` may be re-tagged where that keeps PT-1's tests green);
  - the golden, the runner flow tests, and the cross-process test.
- **Files:**
  - `Core/Modules/Playtest/{PlaytestModule.cs, PlaytestRunner.cs, PlaytestRunOptions.cs, Policies/IBotPolicy.cs, Policies/BotDecision.cs, Policies/ObservationView.cs, Policies/AcceptanceWalkerPolicy.cs}`;
  - `Server/{PlaytestRunMode.cs, RunModeArguments.cs, GenerationRunMode.cs, SimulateRunMode.cs, DataPaths.cs, Program.cs, CompositionRoot.cs, appsettings.DevWorld.json}`;
  - `Hedron.Tests/` run-mode and `DataPathsTests` suites (U13, U14);
  - `content/dev-world/playtest/hub-smoke.yaml`;
  - `Hedron.Tests/Playtest/{PlaytestFixtureContent.cs, AcceptanceWalkerPolicyTests.cs, PlaytestRunnerTests.cs, PlaytestReportDeterminismTests.cs, PlaytestRunModeTests.cs, Golden/DevWorldHubSmokeGolden.cs, PlaytestCliDeterminismTests.cs}`; `Hedron.Tests/Composition/HostCompositionTests.cs` (G8); `Hedron.Tests/Architecture/ArchitectureGuardTests.cs` (G5).
- **Docs:**
  - [flow-34](#flows-introduced-or-modified) retitled and extended into the **playtest run journey**;
  - new `features/playtest/playtest-run.md` (scenario schema, scenario-relative path resolution, where scenarios live, walker phases, A-criteria definitions, metrics, report, CLI, and the standards source: a scenario run against an operator world grades against `<world>/balance/standards.yaml`, not the operator's configured `Balance:StandardsPath`, so name it with `standards: ../balance/standards.yaml` when that is wanted), linked from `features/playtest/playtest.md` (its Status, Systems table and Surfaces) and `features/README.md`; `playtest-world.md`'s "No DI module or CLI yet" known limit and "cannot be observed inside one test process" cross-process limit are retired (P1 now observes it);
  - `content/dev-world/README.md`: the "Band targets" lead-in says the `playtestExpectations` family has landed and slice 9 ports the targets into `balance/standards.yaml` (decision 5), and a "Playtest scenarios (`playtest/`)" section beside "Sim scenarios" names `hub-smoke.yaml`, what it walks and that the loader never reads the folder;
  - `features/world/world-content.md`, the content-ownership table: the `content/dev-world/` row states the dev world owns its committed playtest scenarios (`content/dev-world/playtest/`) and acceptance standards (`content/dev-world/balance/standards.yaml`, resolved decision 5), that the content loader reads only the kind subdirectories so neither loads as templates, and that both stay generic like the rest of the fixture; a new `data/playtest/` row ("operator scenarios and reports; **No**, `/data/*` is gitignored");
  - `reference/systems.md`: an `IBotPolicy + built-ins (Playtest module)` row with `AcceptanceWalkerPolicy` (the `ISimCombatantPolicy + built-ins` precedent: location, DI-collected as `IEnumerable<IBotPolicy>` in `AddPlaytestModule`, keyed by `PolicyId` in `PlaytestScenarioStore` and `PlaytestRunner`), plus `IBotPolicyRun`/`BotDecision`;
  - `07-testing.md`: registers **Tier 7 — playtest golden** (what it asserts: criterion verdicts only, never metric values; the ≤ 10 s budget; re-pin only when the loop breaks) and the process-level determinism test;
  - root `README.md`: a "Playtest (headless)" section beside "Balance simulation (headless)", carrying the same standards-source note;
  - `05-configuration.md`: the `Playtest:` section (`ScenarioDirectory` is for operator scenarios; committed world scenarios live in `<world>/playtest/`); a "Data locations" table row "Playtest reports / operator scenarios | `playtest/reports/`, `playtest/scenarios/` | `Playtest:ReportDirectory`, `Playtest:ScenarioDirectory`", the "moves all N locations" count updated, and `Playtest:DefaultWorld` named beside the help layer as install-relative;
  - skill `add-tests`: the `PlaytestFixtureContent` description (now band-tagged mobs, a valued found item, a shop with a wearable upgrade);
  - skill `add-tests`: when to add a playtest golden vs. a flow test; **and** the process-level companion (P1): when a determinism or exit-code claim must hold across processes, launch the built `Server.dll` with `ProcessStartInfo`, set overrides (e.g. `HEDRON_Playtest__ReportDirectory`) only on `ProcessStartInfo.Environment` (never `Environment.SetEnvironmentVariable`, which leaks into the parallel test process), redirect output to a per-test temp directory, and keep it to the minimum number of launches;
  - skill `balance-tuning`: a playtest-expectations edit re-runs the relevant playtest scenario (R27 policy unchanged).
- **Depends on:** WP1, WP2.
- **Out of scope:** the other five behaviours, stuck detection, N-bot sweeps, findings files (PT-3); MCP (PT-4); the editor page (PT-5); the acceptance golden over A1–A8 (Phase 5 slice 9).
- **Exit criterion:** U11, U13, U14, F1–F3, G5–G8, P1 green; the existing `generate`/`simulate` run-mode tests green unmodified; build + test green; manual `dotnet run --project Server -- playtest --scenario content/dev-world/playtest/hub-smoke.yaml` from the repo root writes a report with A1, A2 and A5 PASS; `playtest --list --dir content/dev-world/playtest` and `--validate` behave per Post. 13.

**Primary agent:** once all three packages land, run `architecture-reviewer` (code mode) across the combined diff.

## Player-facing output

None. Every converted refusal keeps its text and audience (telnet byte-identical; PT-1 T26 and the WP2 manual smoke). The `playtest` CLI's console summary and `.summary.md` are developer-facing.

## Content tooling impact

*(INV-18.)*

**New data file: playtest scenario.** Where scenarios live (resolved decision 7):
- **Committed world scenarios** live beside their world: `content/dev-world/playtest/*.yaml` (dev-world's own, beside its `balance/standards.yaml` from decision 5). The content loader never reads `playtest/`.
- **Operator scenarios** live under `Playtest:ScenarioDirectory` (`data/playtest/scenarios/`, gitignored) or anywhere else; `--scenario` takes any path.

Paths inside a scenario resolve against the scenario file's directory. The committed smoke scenario, `content/dev-world/playtest/hub-smoke.yaml` (widened at the 2026-12-14 refresh; resolved decision 8):

```yaml
schemaVersion: 1
name: dev-world-hub-smoke
world: ..                         # optional; relative to this file (→ content/dev-world); default Playtest:DefaultWorld
# standards: ../balance/standards.yaml   # optional; relative to this file; default: the world's own balance/standards.yaml (decision 9).
#                                        # Slice 9 sets it once the file exists (decision 5).
seed: 1                           # must give a won rat fight (WP3)
maxTicks: 200                     # step budget (2 s game time each); hitting it marks budgetExhausted
criteria: [A1, A2, A5]            # A-criteria graded; others report "not in scenario scope"
setup: []                         # admin verb lines run by the setup actor before bots enter (R6)
bots:
  - name: Bota
    policy: acceptanceWalker
    plan:
      - phase: onboard            # A1's phase: the designed onboarding loop, Square → Field Entrance
        steps:
          - { do: look }
          - { do: score }
          - { do: inventory }
          - { do: help }
          - { do: north, expect: { movedTo: room.hub.north } }
          - { do: north, expect: { movedTo: room.hub.training_yard } }
          - { do: east,  expect: { movedTo: room.hub.outfitting_lane } }
          - { do: east,  expect: { movedTo: room.hub.general_store } }
          - { do: south, expect: { movedTo: room.hub.market_lane } }
          - { do: south, expect: { movedTo: room.hub.gate } }
          - { do: east,  expect: { movedTo: room.b1.entrance } }
      - phase: walk
        steps:
          - { do: north, expect: { movedTo: room.b1.northwest } }
      - phase: hunt               # A2: consider, then one band-1 kill
        tier: 0
        band: 1
        target: mob.b1.rat
        kills: 1
        maxTicks: 120
      - phase: collect            # A5 source: the old bone in the same room
        item: item.b1.old_bone
      - phase: walk
        steps:
          - { do: south, expect: { movedTo: room.b1.entrance } }
          - { do: west,  expect: { movedTo: room.hub.gate } }
          - { do: north, expect: { movedTo: room.hub.market_lane } }
          - { do: north, expect: { movedTo: room.hub.general_store } }
      - phase: sell               # A5: sell the found item
        item: item.b1.old_bone
```

The full walker plan vocabulary (documented in `features/playtest/playtest-run.md`; exercised by F1 against the test fixture):

```yaml
      - phase: walk               # travel; same step/expect syntax; not A1-graded
        steps: [ { do: east, expect: moved } ]
      - phase: hunt
        tier: 0
        band: 1
        target: mob.b1.rat        # probed; the walker types the template's keyword
        kills: 3
        maxTicks: 200             # phase budget; exhausting it ends the phase as not achieved
      - phase: collect            # pick up a found item here (A5 source)
        item: item.junk.bone
      - phase: sell               # at a shop in this room
        item: item.junk.bone
      - phase: buy                # list → buy → wear
        item: item.b1.blade
        wear: true
      - phase: seekDeath          # fight the target until death and respawn
        tier: 0
        band: 3
        target: mob.b3.brute
        maxTicks: 400
      - phase: wait
        ticks: 20                 # recover in the hub
```

`expect` forms: omitted (default `succeeded`: outcome `Success`), `moved` (any `PlayerMovedEvent` by the bot that tick), `{ movedTo: <room id> }` (the move landed in that room; the id is probed).

**New standards family: `playtestExpectations`** (in the balance-standards document; for a playtest run, the file read is the scenario's `standards:` or the world's own `balance/standards.yaml`, resolved decision 9):

```yaml
playtestExpectations:
  global:
    gameTimeToFirstKill: { max: 600 }    # seconds of game time
    failedCommandRate:   { max: 0.05 }
  bands:
    - tier: 0
      band: 3
      lossRate: { min: 0.3 }
```

**Authoring and inspection surfaces:**

| Surface | Author | Inspect |
|---|---|---|
| Scenario YAML (hand-edited) | everything above | `playtest --validate`, `playtest --list [--dir <dir>]`, the report's scenario echo |
| `playtest` CLI | — | JSON report + `.summary.md`, console summary |
| Standards page (`/standards`) | the playtest-expectations section (global + per band) | the same page; the report's verdict reasons quote each bound |
| Hand-edited standards YAML | yes | Standards page; load validation errors |

- **Restart-to-apply:** expectations are read per run from the file, not composed into a live singleton, so a CLI run always sees the saved file.
- No new admin command, no `TemplateRegistry` kind, no `[Persistent]` component.
- **Committed:** `content/dev-world/playtest/hub-smoke.yaml` only, inside the already-committed dev world (no `.gitignore` change; `world-content.md`'s ownership table gains the row, WP3). It is generic fixture content under the dev-world rules: functional ids, no lore. The full A1–A8 plan lives in the feature doc and the F1 fixture until dev-world has Band 3 (drop B3) and slice 9 writes it.

## Cross-cutting surfaces stressed

*(INV-19, INV-31, INV-17.)*

| Surface | Classification | Notes |
|---|---|---|
| **YAML definition store** | Adequate (reuse) | Phase 5 slice 4 extracted the shared store and migrated the three earlier families; scenarios are a plain consumer (WP1). *(Was "gap exposed → fixed in-slice, branch B" at first planning.)* |
| **Commands (outcome taxonomy)** | **Gap exposed → fixed in-slice** *(resolved decision 2)* | R10's failed-command rate and the edge case "a failed command is recorded" need business refusals on an event. Resolved decision 1 forbids measuring from perception. `RefuseAsync` + `Rejected` is the thin publishing-seam fact the brief prescribes, reported through a dispatcher-owned per-dispatch `CommandOutcomeSink` (the `CommandContext` record stays immutable), and it is guarded so a new refusal can't bypass it. The dispatcher had no tests; U6 lands them (on-touch ratchet). Non-typed refusals stay `Success` until the output ratchet converts them (backlog entry amended). |
| **Event bus** | Adequate | No new event types. One observer handler at the reserved `Ai` priority, subscribed only in playtest worlds through a dedicated composition method (`SubscribePlaytestObservers`), pinned by G3. It becomes the first subscriber of slice 5's `MobConsideredEvent`, so the live host still has none (the event is published for the harness alone; the `add-handler` note covers the pattern). |
| **Output / perception** | Adequate | The walker reads PT-1's typed observations through one helper (`ObservationView`). No prose parsing (G5 scans the policy for `"text"` access). |
| **ECS queries / world-state reads** | Adequate (bounded) | The recorder reads no component. It does one **definition** read (`ITemplateRegistry.TryGet(blueprintId)` → `MobTemplate.Tier/Band`) keyed by an event-carried id. `PlaytestWorld.Probe` reads templates plus a room's spawned entity id, for the runner only, before bots act. Neither is a live-state query, and policies never see either (R4). |
| **Per-band attribution** | **Acknowledged debt** | Kills are attributed by the victim's template band (event-carried). Fights, losses, deaths and dwell time are attributed by the walker phase's declared `(tier, band)`, a harness fact. A kill whose template band differs from its phase's band adds a report **warning**. Event-carried opponent attribution (an opponent blueprint on `CombatStartedEvent`) is deferred until a policy fights outside a declared phase (PT-3 explorer/grinder). Backlog entry below. |
| **Persistence** | Adequate | No new persistent state; see the audit below. |
| **Time** | Adequate | All game time is ticks × interval from PT-1's `SteppedClock`. The run mode supplies a wall-clock write time for the report **filename** only (an Initiator; INV-26 covers gameplay logic). The golden's `Stopwatch` measures the test, not the game. |
| **Randomness** | Adequate | One `SeededRandom(seed)` per world (PT-1). The walker and grader draw nothing. |
| **Content templates** | Adequate | Probes go through the existing registry. Missing references fail fast (Post. 3). World-local scenarios in `<world>/playtest/` sit outside the kind subdirectories every content reader scans, so they never load as templates (resolved decision 7). |
| **Configuration** | Adequate | A new `Playtest:` options section whose locations derive from `Paths:DataDirectory` in `Server/DataPaths` (the one data-location rule; `DefaultWorld` is install-relative like the engine help layer). The run mode uses slice 1's `RunModeConfiguration`. |
| **Run-mode CLI parsing** | **Gap exposed → fixed in-slice** (resolved decision 10) | `generate` and `simulate` each hand-roll their flag loop; `playtest` would be the third. `RunModeArguments` is extracted and all three use it, the existing run-mode tests pinning `generate`/`simulate` behavior. |
| **Sessions** | Adequate | Bots and setup use PT-1's `SessionEntry` path unchanged. |
| **Modules / DI** | Adequate | `AddPlaytestModule` registers no event handler, so PT-1's T2 holds. The composer is registered in `Register` (Server-owned). The DI-smoke guard resolves the new registrations (G4). |
| **Web host (INV-8)** | Adequate | The Standards page only binds the new section; document↔form mapping moves to `StandardsForm` (a plain, tested class), and parse and validation live in `BalanceStandardsStore`. |
| **Concurrency (INV-31)** | Adequate (posture below) | — |
| **Flows** | Adequate | Flow 34 extended; flows 03 and 29 touched. See below. |

### INV-31 posture

- **The run mode is one logical flow.** It composes, runs one world through `PlaytestRunner` (the world's single writer, PT-1's confine posture), grades after the loop, disposes, then writes. There is no new thread, timer or `BackgroundService`.
- **The recorder** runs inside the world's flow (it is a handler on that world's bus), so its buffer is confined with the world. `Record` snapshots are taken between steps by the same flow.
- **Policies** are per-bot run objects driven by the runner's flow; they hold no shared state.
- **The shared YAML types** keep no cached state and build (de)serializers per call. Concurrent web-circuit use of the migrated stores is unchanged.
- **Static state:** `PlaytestExpectations.Empty` joins PT-1's T4 allowlist (`No_mutable_static_state_in_engine_assemblies`); the report's `static readonly JsonSerializerOptions` needs no entry (`JsonSerializerOptions` is already a known-immutable type). T4 checks only the declared type, so the allowlist rationale is what promises `Empty` holds read-only collections (`ReadOnlyDictionary.Empty`, an empty array); code review enforces that, not the test.
- **Registered everywhere, invoked only by the run mode and tests.** `AddPlaytestModule` and the composer are called from `CompositionRoot.Register`, so the playtest services exist in **every** composition: the live telnet host, the Web host, and each playtest world's nested container. In PT-2 they are resolved and invoked **only** by `PlaytestRunMode` and by tests (G4 resolves them for the DI smoke only). No session, heartbeat, handler or web-circuit path resolves them, and no playtest world ever resolves the `PlaytestWorldFactory` or `PlaytestRunner` in its own nested container. Every registration is stateless or creates fresh per-call state (the store and writer build per call; metrics, grader and builder are pure; the factory returns a new, self-confined world per call), so mere registration adds no shared mutable state. Kept in `Register` rather than scoped to run-mode/test compositions so the run mode, tests and PT-5 resolve one composer. **PT-5's web path** (the editor's run button) is the first non-run-mode caller and must declare its own INV-31 posture (web-circuit → background run, confinement of the world) in its plan.
- **The command outcome sink** is created per dispatch by `CommandDispatcher` and referenced only by that dispatch's `CommandContext`; it is confined to the dispatching flow (session or tick driver) and never shared.

### Persistence opt-in audit (INV-14 / INV-22 / INV-23)

- **Level 1 (domains):** no new entity construction. Bots and the setup actor are PT-1's persistent entities in the world's in-memory DB. World content is fresh-spawned from the scratch copy.
- **Level 2 (components):** no component added or reshaped. Scenarios, expectations, facts and reports are files or harness memory, never components.
- **Level 3 (save sites):** no new `SaveEntityAsync`. `RefuseAsync` edits `WearCommand`'s refusal sites only; its pre-existing post-equip save (acknowledged backlog debt, PT-1 audit) is untouched.

## Flows introduced or modified

*(INV-17. Reference the flow; never reproduce its diagram here.)*

- **[Flow 34](../architecture/flows/flow-34-playtest-world.md) — retitled "Playtest run journey (compose · boot · probe · setup · loop · record · grade · report)"** (WP3). New trigger: `dotnet run --project Server -- playtest --scenario <path>` (tests still use the world API directly). New steps follow Main flow 1–9: scenario load, content probe, the runner's drain → decide → enqueue → step loop, recorder facts at `Ai`, metrics → grade → report → write. Participants stay ≤ 7: RunMode/Runner, World, Driver, `IEventBus`, Recorder, Policy, Grader/Writer. The `flows/README.md` index row's title and trigger are updated.
- **[Flow 17 — Kill / combat initiation](../architecture/flows/flow-17-kill-mob-combat-initiation.md)** (WP2): `MobConsideredEvent`'s annotation, body and mermaid, says "no live subscriber; `PlaytestRecorder` in playtest worlds only".
- **[Flow 3 — Command journey](../architecture/flows/flow-03-player-command-lifecycle.md)** (WP2): body step 7 (execute) gains `CommandContext.RefuseAsync` → the per-dispatch `CommandOutcomeSink` → `CommandOutcome.Rejected` on the published `CommandExecutedEvent`; body step 8 (publish) changes from a hard-coded `Success` to "`Success`, or `Rejected` when the sink was marked"; the mermaid diagram's execute branch becomes an `alt` over `Success`, `Rejected` and `Threw`, adding the `Threw` edge the current diagram lacks (pre-existing drift), so body and diagram stay in step.
- **[Flow 29 — Content-tooling journey](../architecture/flows/flow-29-bulk-content-generation.md)** (WP1): the Standards-page leg includes the playtest-expectations section; the `flows/README.md` row's provenance gains "playtest expectations added PT-2".

## Test plan / Verification

*(INV-25; rubric in [07-testing.md](../architecture/07-testing.md).)*

| # | Tier | Target | Asserts | Post. |
|---|---|---|---|---|
| ~~U1~~ ~~U2~~ | — | *retired at the 2026-12-14 refresh* | the shared store's own tests and the three stores' migration pins shipped with slice 4; PT-2 changes neither. Post. 1's "no builder of its own" is covered by U3's source check | 1 |
| U3 | system-unit | `PlaytestScenarioStoreTests` | the committed `content/dev-world/playtest/hub-smoke.yaml` loads to the expected model, its `world: ..` resolving to the absolute `content/dev-world` path regardless of cwd; a temp scenario's relative `standards:` resolves against its own directory; a scenario without `world:` → `World == null`; `List(dir)` over a temp directory and `List()` over the configured default; a file with every listed error throws once with **all** errors; `seedOverride` wins; `List` ordinal; `ReferencedBlueprintIds` returns every room/mob/item id the plan names | 2 |
| G9 | guard (extends `ArchitectureGuardTests.YAML_definition_families_use_the_shared_store`) | the existing help-topics guard | `PlaytestScenarioStore.cs` joins its file list: it builds no YamlDotNet (de)serializer of its own | 1 |
| U4 | system-unit (temp dir) | `BalanceStandardsStoreTests` (extend) | `playtestExpectations` round-trips; absent → `Empty`; each Post. 4 validation error is reported; existing documents without the section load unchanged | 4 |
| U5 | system-unit | `BalanceStandardsRegistryTests` (extend) | `PlaytestExpectations.ThresholdFor(metric, null)` returns the global row; `(metric, band)` returns only that band's row (no fallback) | 4 |
| U6 | handler (initiator) | `CommandDispatcherTests` (**new**; no dispatcher test exists today) | with a recording bus and test commands, one case per outcome: **new behavior:** a command calling `RefuseAsync` → message written unchanged + `CommandExecutedEvent` with `Rejected`; a plain command → `Success`; a throw after `RefuseAsync` → `Threw` (throw wins); two consecutive dispatches don't share a sink (a refusal in the first leaves the second `Success`). **On-touch ratchet of existing outcomes:** an unknown verb → `ParseFailed`; a known verb with unparseable arguments → `ParseFailed`; an admin-gated verb from a non-admin → `Unauthorized`; an incapacitated invoker on a non-`UsableWhileIncapacitated` verb → `Refused` (and the command never runs); a direct `CommandContext` without a sink → `RefuseAsync` still writes, no throw | 6 |
| U7 | system-unit | `PlaytestMetricsSystemTests` | from synthetic fact lists: each Post. 7 metric (times = ticks × interval; per-hour on game hours; recovery mean; coin earned = awards + sales; coin to first upgrade = earned before the first bought-then-equipped item; rooms reached = distinct `ToRoom` + entry room; failed rate counts non-`Success` outcomes and unmet expectations); zero denominators → `null`; per-band values come from phase spans; a band-mismatched kill → warning; `considerLabels` per band = distinct labels in first-seen order from `Considered` facts; `stuckEvents` → `null` with reason | 7 |
| U8 | system-unit | `PlaytestMetricsSystemTests.Achievements_*` | A1–A7 achieved and not-achieved cases per the [definitions](#a-criteria-as-built-definitions), including: A1 fails on one unmet `movedTo`, on a `Rejected` command in the onboard phase, and when the first move does not start from the starting room; A4 fails when the bought item is never equipped; A6 fails without a post-respawn engagement; A7 fails on a rising loss rate with flat `consider` labels, and on a band with no `Considered` fact; A8 → `Unavailable` | 8 |
| U9 | system-unit | `PlaytestGraderTests` | threshold met → pass, missed → fail, `null` value → fail "no data"; no threshold → no verdict; out-of-scope criterion → `null`; criterion = achievement ∧ linked thresholds; `Unavailable` → `null`; empty expectations + achieved A1 → exactly one verdict (A1 pass) and no metric verdicts | 9 |
| U10 | system-unit (temp dir) | `PlaytestReportBuilderTests`, `PlaytestReportWriterTests` | `schemaVersion 1`, `automated true`, no `DateTime`/`DateTimeOffset` property anywhere in the report graph (reflection); filename stem from the supplied write time + name + seed; `.summary.md` beside the JSON; atomic write | 10 |
| G1 | guard (source scan; extends `ArchitectureGuardTests`) | `CommandRefusalMessage_is_only_written_via_RefuseAsync` | precheck: the scan found ≥ 1 `.cs` file under `Core/` (and ≥ 1 `RefuseAsync` call), else fail loudly "scanned zero files"; then no `WriteAsync(new CommandRefusalMessage` in `Core/` outside `CommandContext.cs`. Known gap, accepted: a refusal built into a local and written via `Output.WriteAsync(r)` passes the text scan; the `add-command` skill and code review cover it, and a syntax-tree guard is the upgrade if it recurs | 6 |
| G2 | guard (source scan; extends `ArchitectureGuardTests`) | `Playtest_module_never_reads_event_wall_clock_or_ids` | precheck: ≥ 1 `.cs` file found under `Core/Modules/Playtest/`, else fail loudly; then no `.OccurredAt` / `.EventId` there | 5, 10 |
| G3 | guard (PT-1 T18, `PlaytestWorldSubscriptionTests` in `PlaytestWorldCompositionTests.cs`, updated) | `Playtest_world_subscriptions_equal_live_plus_observers` (renamed from `Playtest_world_subscriptions_equal_live_composition`) | world subscriptions = the live `Register` + `SubscribeGameplayHandlers` set ∪ `{(T, PlaytestRecorder, 95)}` for exactly the 16 events; the live set contains no `Hedron.Core.Modules.Playtest` handler | 5 |
| G4 | guard (existing DI-smoke) | `CompositionRoot_resolves_all_…` | resolves the store, metrics, grader, writer, policies, `PlaytestRunner`, `IPlaytestEngineComposer` | — |
| H1 | handler | `PlaytestRecorderTests` | with a fake tick source and bot registry: each of the 16 events for a bot → one fact with the current tick and increasing `Seq`; the same events for a non-bot or the setup actor → nothing; `MobDiedEvent` with a bot killer and `MobConsideredEvent` → `Tier/Band` from the template (and the label in `Detail` for the latter); an unknown blueprint → fact with `null` band, no throw | 5 |
| U11 | system-unit | `AcceptanceWalkerPolicyTests` | over synthetic `Observation` JSON, per the [phase table](#acceptance-walker-phase-plan): onboard emits steps in order with their expectations, then advances; hunt emits `consider <keyword>` once, then `kill <keyword>`, emits nothing while engaged, re-kills after `combatNarration slain`, waits one step on `commandRefusal targetNotFound` (respawn), ends the phase at `kills` or `maxTicks`, and on `deathNarration respawned`; collect emits `get <keyword>` until `itemNarration pickedUp`; sell ends on `shopTransaction sold`; buy emits `list` → `buy <keyword>` → `wear <keyword>`; seekDeath ends after `deathNarration respawned`; `CurrentPhase` tracks the plan; `Done` after the last phase; no read of the `text` property (G5) | 12 |
| G5 | guard (source scan; extends `ArchitectureGuardTests`) | `Policies_never_read_observation_text` | precheck: ≥ 1 `.cs` file found under `Core/Modules/Playtest/Policies/`, else fail loudly; then none reads `"text"` | 12 |
| F1 | flow (playtest world, extended PT-1 fixture) | `PlaytestRunnerTests` | a full walker plan (onboard → hunt B1 → collect → sell → buy+wear → seekDeath B3 → wait → hunt B1) → A1–A6 `Achieved`, A7 per the fixture, status `completed`; `maxTicks` too small → `budgetExhausted` with in-scope criteria failed for budget; a scenario naming an unknown mob and an unknown room → `PlaytestScenarioContentException` listing both, no bot entered (capturing composer), no report file | 3, 8, 11 |
| F2 | flow (determinism) | `PlaytestReportDeterminismTests` | the same scenario + seed twice in one process → byte-identical report JSON; a different seed over the fixture combat → different | 10 |
| F3 | flow | `PlaytestRunnerTests.Probe_*` | `Probe` returns kind, keyword and band for a mob, and the room entity id for a room; a miss → `Exists=false` | 3 |
| F4 | flow | `PlaytestRunnerTests.Standards_source_*` | over the fixture: (i) the world's own `<content>/balance/standards.yaml` states a global threshold → a matching metric verdict appears; (ii) a scenario `standards:` file with a different bound → that bound is quoted in the verdict reason and the world file's is not; (iii) a `BaseConfiguration` whose `Balance:StandardsPath` points at a threshold file → no verdict from it | 9 |
| G6 | flow (CLI plumbing smoke) | `PlaytestRunModeTests` | `--validate --scenario <repo>/content/dev-world/playtest/hub-smoke.yaml` (repo-root-absolute, as P1; the test runs from the bin directory) → `0`, no report; a missing `--scenario` → `2`; `--validate` on a temp scenario (world = a scratch copy of dev-world) naming `mob.does.not.exist` and `room.does.not.exist` → exit `2`, both ids on stderr, no report file in the temp report dir; `--validate` with `--content <missing dir>` → exit `2` naming the path, no report; `--validate` on a temp scenario whose `standards:` file has `min > max` → exit `2` naming the file and the error, no report; `--list --dir <temp>` prints the names | 13, 3 |
| G7 | **Tier 7 — playtest golden** | `DevWorldHubSmokeGolden` | Post. 14 over `content/dev-world/playtest/hub-smoke.yaml`: `completed`; A1, A2, A5 `true`; A3, A4, A6–A8 `null`; `Stopwatch` (boot → dispose) ≤ 10 s, failing with a message citing resolved decision 1 | 14 |
| G8 | guard (composition; extends `HostCompositionTests`) | `PlaytestRunMode_composes_no_hosted_service` | a `ServiceCollection` passed through `PlaytestRunMode.ConfigureServices(services, config)` has **zero** `IHostedService` descriptors (in particular no `TelnetServer`, `HeartbeatBackgroundService`, `PersistenceFlushTimer`), the `AddContentBootstrapHostedServices` assertion style | 13 |
| P1 | process (Tier 7 companion) | `PlaytestCliDeterminismTests` | runs `dotnet <Server.dll> playtest --scenario <repo>/content/dev-world/playtest/hub-smoke.yaml` twice, reports redirected to a per-test temp dir by setting `HEDRON_Playtest__ReportDirectory` **only on each child's `ProcessStartInfo.Environment`** (never `Environment.SetEnvironmentVariable`, which would leak into the parallel test process); (no `Balance:StandardsPath` pin is needed: a playtest run never reads the configured standards path, decision 9); both exit `0`; report bodies are byte-identical; one run with `--content <missing dir>` → exit `2` and no report | 15, 3, 13 |
| U13 | system-unit | `RunModeArgumentsTests` | a declared value flag and switch parse; an unknown flag, a value flag with no value, and a non-integer `--seed` each → a usage error naming the flag; positional verb skipped; the existing `GenerationRunMode`/`SimulateRunMode` test suites pass unchanged after migration | 13 |
| U14 | system-unit (extends `DataPathsTests`) | `Playtest_locations_follow_the_data_directory` | with only `Paths:DataDirectory` set, `PlaytestOptions.ScenarioDirectory`/`ReportDirectory` are `<data>/playtest/scenarios`/`reports`; a relative per-key override resolves against the Hedron root, not the cwd; `DefaultWorld` resolves against the root and does not move with the data directory | 13 |
| U12 | system-unit (Web form model) | `StandardsFormTests` (`Hedron.Tests/Web/`) | a `BalanceStandardsDocument` with a non-empty `PlaytestExpectations` (global + one band row) → `FromDocument` → edit an unrelated field (e.g. a band power target) → `ToDocument` → `PlaytestExpectations` equal to the original and the edited field changed; a document without the section → `Empty` after the round-trip; an edited expectations cell round-trips | 4 |

**Skipped (with reason):**
- `Standards.razor` markup (presentation; the mapping is U12 over `StandardsForm`, the parse/validation is U4).
- The `.summary.md` prose and console summary (presentation).
- `PlaytestRunMode`'s own flag wiring beyond G6 (thin plumbing over `RunModeArguments`, which U13 covers).
- The pure-data records (`PlaytestScenario`, `PlaytestFact`, `PlaytestVerdict`, `DefinitionProbe`, `PlaytestReport`).
- `ObservationView` on its own (covered through U11).
- `CommandLoggingHandler`'s rendering of `Rejected` (one log template; no decision).

**Testability notes:**
- Every system here is pure over records (metrics, grader, builder) or temp-dir I/O (stores, writer). The walker is pure over observation batches.
- Time is ticks; chance is the world's seeded random. No new seam is needed.
- Wall time appears only in the report filename (injected `writtenAtUtc`) and the golden's `Stopwatch`.
- **Golden budget design (≤ 10 s):** 1 bot, about 75 steps (`maxTicks: 200`), the full dev-world (31 rooms). The run ends when the walker is `Done`. Measured at refresh: container build + content load + bot entry 0.45–1.0 s, and stepping about 0.15–0.25 ms a step, so the golden should take ~1–2 s locally and leaves wide headroom on slow CI runners. P1's two processes are a separate test with their own budget (about 2 × process start).

## Design notes

*(Slice rationale. The seam reasoning lives in the program's [Design notes](playtest-automation-program.md#design-notes) and [brief](playtest-automation-program.md#architecture-brief).)*

### Resolved decisions (PT-2 planning)

1. **Golden runtime budget: the per-PR smoke golden runs in ≤ 10 s wall time** inside the normal `dotnet test` run. *(User, 2026-10-30; resolves the program's "Golden runtime budget" open question.)* The smoke scenario is sized to it (at first planning: one bot, about 9 steps, a 40-step budget, the three-room hub skeleton; **superseded by decision 8**: about 75 steps, `maxTicks: 200`, the 31-room dev-world), and G7 asserts it. The Phase 5 acceptance golden (slice 9) inherits the same ceiling: it must size its A1–A8 plan to ≤ 10 s, or split, or move the long tail to advisory sweeps (R15).
2. **Business refusals report a distinct command outcome in this slice.** PT-2 lands `CommandContext.RefuseAsync` + the new outcome over PT-1's 24 typed refusal sites, guarded by G1 (WP2), so R10's failed-command rate is measured from events. *(User, 2026-10-30; rejected: deferring to PT-3 and counting only framework failures.)* **Naming (spec-review follow-up, not a change of substance):** the value is `CommandOutcome.Rejected`, not `Declined`, so it does not collide with PT-1's `RefusalKind.Declined` (one refusal kind among twelve); `command-framework.md` documents `Refused` (dispatcher gate) vs. `Rejected` (command-written refusal). The outcome is carried by a dispatcher-owned per-dispatch `CommandOutcomeSink`, not a flag on the immutable `CommandContext` record.
3. **A8 depends on PT-3.** PT-2 reports A8 `Unavailable`; the program's acceptance-golden row now depends on PT-2, **PT-3**, and drops B1–B3. *(User, 2026-10-30; rejected: a minimal no-progress window in PT-2.)*
4. **`consider` labels per band (R10, A7) come from `MobConsideredEvent`.** Phase 5 slice 5 adds a thin `MobConsideredEvent(PlayerEntityId, MobBlueprintId, DangerLabel)` published by `ConsiderCommand` (an Initiator), and the recorder subscribes to it. *(User, 2026-10-30.)* **Refresh (2026-12-14):** slice 5 shipped first, so the event exists with no subscriber; PT-2's recorder subscribes it, `considerLabels` is measured (descriptive band data), and A7's label leg is defined instead of `Unavailable`. This is the decision's own intent, now in order.
5. **Dev-world acceptance thresholds get a committed home** at `content/dev-world/balance/standards.yaml`, referenced by the dev-world scenarios' `standards:` field and by `appsettings.DevWorld.json`'s `Balance:StandardsPath`, authored on the Standards page under the `DevWorld` profile. PT-2 needs no values (the smoke has no thresholds); slice 9 / the B1 drop authors them. *(User, 2026-10-30; a dev-world content-policy touch owned by that slice.)*
6. **The cross-process determinism test (P1) runs in every PR's `dotnet test`** (about 2–5 s, separate from the ≤ 10 s smoke budget). *(User, 2026-10-30; rejected: tagging it out to per-drop runs.)*
7. **Committed dev-world playtest scenarios live beside their world**, e.g. `content/dev-world/playtest/hub-smoke.yaml`, consistent with decision 5's `content/dev-world/balance/standards.yaml`. `Playtest:ScenarioDirectory` (`data/playtest/scenarios/`, gitignored) stays the home for operator scenarios. No `.gitignore` un-ignore is added. Consequences: `--scenario` takes any path; paths inside a scenario resolve against the scenario file's directory (`world: ..`); `--list` takes an optional `--dir`; `world-content.md`'s ownership table records that dev-world owns its scenarios and standards. *(User, 2026-10-30; resolves the spec review's content-policy finding: committed scenarios under `data/` would have widened the `/data/*` exception.)*

8. **The smoke golden widens to A1 + A2 + A5 on dev-world** (onboarding loop → one Field rat → the old bone sold at the General Store). A3 and A4 stay out: they need a resting, route-aware hunter (slice 9 / PT-3), and the walker gains no rest rule in this slice. *(User, 2026-12-14, at the refresh; rejected: a hunt-phase `restTicks` to reach A3/A4, which would make the per-PR golden sensitive to combat tuning; and keeping A1 only.)*
9. **One standards file plays and grades a playtest run: the scenario's `standards:` when named, otherwise the world's own `<world>/balance/standards.yaml`** (PT-1's overlay default; absent → compiled defaults). The grader reads expectations from the booted world's registry; the configured `Balance:StandardsPath` is never consulted. *(User, 2026-12-14, at the refresh's spec review; rejected: the configured path, which would change PT-1's overlay and let an operator's file grade dev-world runs.)*
10. **The shared run-mode argument parser is extracted in PT-2** (`RunModeArguments`), and `generate`/`simulate` migrate onto it: `playtest` is the third hand-rolled copy (INV-19). *(User, 2026-12-14; rejected: hand-rolling a third and backlogging the debt.)*

### Runner vs. world: who knows what

- The **world** keeps R4: policies receive only `Observation` batches and the probed nouns their plan names.
- The **runner** is a harness Initiator. It may read the world's measurement surfaces (`Record`, `Probe`, `Info`), but it never hands them to a policy.
- Step expectations and phase spans are harness facts (the scenario author's declared intent), so grading against them doesn't contradict "measurement comes from events": the *outcome* side of every comparison is an event fact.
- One command per bot per step makes `(bot, tick)` an exact correlation key. A command's effect events and its `CommandExecutedEvent` share the step's tick, because the dispatcher publishes after execution and before the tick.

### A-criteria as-built definitions

*(An adopted default. Slice 9 may tighten these without a schema break; the linked metrics are each criterion's thresholdable numbers.)*

| Criterion | Achieved iff (from facts + phases) | Linked metrics (graded only if a threshold is stated) |
|---|---|---|
| A1 | the bot's first `Moved.from` (or, with no move, its entry) is `Info.StartingRoomEntityId`; **every** onboard-phase step met its `expect`; the onboard phase has no non-`Success` outcome | `failedCommandRate` |
| A2 | a `Killed` fact in a band-1 hunt phase (template band 1), followed in the same tick by `XpAwarded(CombatKill)` and `CoinAwarded` | `gameTimeToFirstKill` |
| A3 | ≥ 1 `Improved` | `gameTimeToFirstImprovement`, `killsToFirstImprovement`, `killsPerImprovement` |
| A4 | a `Bought(item)` with `coinEarned` before it ≥ its price, then `Equipped(item)` | `coinToFirstUpgrade` |
| A5 | a `PickedUp(item)` and later a `Sold(item)` of the same item entity | `coinEarned` |
| A6 | `Died` during a band-3 seekDeath phase, then `Respawned(room == StartingRoomEntityId)`, then an `Engaged` | `recoveryTime` |
| A7 | every band 1–3 has ≥ 1 fight, and `lossRate` is non-decreasing B1 → B2 → B3 with B3 > B1; **and** every band 1–3 has ≥ 1 `Considered` fact, and the highest label seen per band (by `RelativePowerLabel` order `Trivial < Easy < Even < Dangerous < Deadly`) is non-decreasing B1 → B2 → B3 with B3 > B1 (resolved decision 4, refreshed) | per-band `lossRate`, `deathsPerHour` |
| A8 | `Unavailable` in PT-2 (resolved decision 3) | `stuckEvents` |

Respawn-room equality uses the starting room because dev-world's respawn point is the hub start (Phase 5 R15). A world whose respawn differs would need a manifest respawn field; slice 1 explicitly leaves that unbuilt.

### Acceptance walker phase plan

*(Added at the 2026-12-14 refresh: Post. 12 and the systems table linked this table, but it was never written; the rows below consolidate what U11 and the vocabulary example already required, plus the `consider` step.)*

The walker emits at most one command per step (`CommandsPerBotPerStep = 1`) and decides from the observations the previous step produced. "Keyword" is the probed template's first keyword; "the mob" is matched by the probed display name. Combat facts are keyed on `actorName`/`targetName` (PT-1's audience note), never `perspective`. A phase that exhausts its `maxTicks` (default 200 for `hunt`/`seekDeath`, 20 otherwise) ends **not achieved** and the walker moves on; the scenario's `maxTicks` still bounds the run.

| Phase | Emits | Advances when | Ends not achieved when |
|---|---|---|---|
| `onboard`, `walk` | each step's `do`, in order, with its `expect` (recorded by the runner) | the last step has been emitted | — (unmet expectations are graded from facts, not by the walker) |
| `hunt` | `consider <keyword>` once, then `kill <keyword>`; `Wait` while engaged (from a `combatNarration engaged` naming the bot until `slain`/`fled`/`incapacitated`); after `commandRefusal targetNotFound`, `Wait` one step and retry; after `alreadyInCombat`, `Wait` | `kills` `combatNarration slain` lines with the bot as `actorName` and the mob as `targetName` | `maxTicks`; or a `deathNarration respawned` (the walker does not route back) |
| `collect` | `get <keyword>`; retries after a refusal | `itemNarration pickedUp` of the item | `maxTicks` |
| `sell` | `sell <keyword>` | `shopTransaction sold` | a `commandRefusal`, or `maxTicks` |
| `buy` | `list` → `buy <keyword>` → (`wear: true`) `wear <keyword>` | `shopTransaction bought`, then `itemNarration worn` when `wear` | a `commandRefusal`, or `maxTicks` |
| `seekDeath` | `consider <keyword>` once, then `kill <keyword>` again after each fight | `deathNarration respawned` | `maxTicks` |
| `wait` | nothing (`Wait`) | `ticks` steps have passed | — |

After the last phase the walker returns `Done`. The `consider` step is what makes A7's label leg measurable on real content (resolved decision 4, refreshed).

### Why the walker is a plan executor

The A1–A8 loop is content-shaped: routes, targets, shop items. Hard-coding dev-world knowledge into C# would couple the engine to a fixture and break on every content drop. The walker therefore executes a **declared plan** (phases + steps), and the content knowledge lives in the scenario YAML beside the world it walks. The C# owns only generic reactions to typed observations (engaged/slain/refused/respawned). It is a stateful run object (a cursor through the plan); the `ISimCombatantPolicy` "stateless where possible" precedent is honored by keeping `IBotPolicy` itself stateless and putting per-bot state in `IBotPolicyRun`.

### Expectations: no fallback, no defaults

`ThresholdFor(metric, band)` never falls back from band to global, because the two describe different measurements (a band's loss rate vs. the run's). The compiled default is `Empty`, so CI grades nothing numeric until a designer states a value (R12; the "missing threshold never fails CI" edge case). `OutcomeTolerances` fills defaults, so it is the wrong model to copy here: an unstated playtest expectation must stay unstated.

### Smoke golden scope

*(Rewritten at the 2026-12-14 refresh.)* At first planning dev-world was a three-room hub skeleton, so only A1 was in scope. Drops B1 and B2 put a shop, Band 1 mobs and found items one short walk from the start, so the golden covers what a plain walker plan can reach (resolved decision 8):

- **A1** over the designed onboarding loop (Square → … → Field Entrance), every move `movedTo`-checked;
- **A2** from one field rat in `room.b1.northwest` (template band 1, coin and kill XP in the kill's step);
- **A5** from the old bone in the same room, sold at the General Store on the way back.

**A3** (an improvement) and **A4** (earn 50 copper and buy the vest) need a long hunt with HP-aware rest and a route back after a death; the walker has neither, and at refresh a bot fighting rat after rat died on its third fight. They stay `null` and belong to slice 9's acceptance golden (with PT-3's grinder). **A6/A7** need Band 3 (drop B3); **A8** needs PT-3. Asserting those `null` keeps pinning the grader's non-invention rule on real content.

The scenario is about 75 steps, well inside the ≤ 10 s budget (refresh measurement: boot under 1 s, 4,000 steps under 1 s). It is sensitive to dev-world's Field layout; a content drop that moves the rat or the bone, or the store, re-pins the scenario, never the engine.

## Open questions

None open. The planning forks and the spec review's content-policy fork were resolved by the user on 2026-10-30, and the refresh's forks on 2026-12-14; see [Resolved decisions](#resolved-decisions-pt-2-planning) 1–10.

**Backlog entries (firm deliverables of this slice):**
- "Event-carried opponent attribution for playtest metrics: add the opponent blueprint (or `(Tier, Band)`) to `CombatStartedEvent` when a playtest policy fights outside a declared phase (PT-3 explorer/grinder). Until then, per-band fights/losses/deaths are attributed by the walker's declared phase band, with a mismatch warning."
- Amend "Output structuring ratchet" (PT-1): each converted refusal site uses `context.RefuseAsync` so it reports `Rejected`.

## Refresh log (2026-12-14)

The plan was written 2026-10-30, before PT-1, Phase 5 slices 1–5, 5b–5e and drops B1–B2 shipped. Every precondition was re-verified against code (see the "re-verified" and "new since first planning" bullets) and against a temporary dev-world timing probe (not committed). Design decisions 1–3 and 5–7 are unchanged; decision 4 is applied as its own intent; decision 8 is new.

- **WP1 is consume-only.** Slice 4 shipped the shared YAML store and migrated `BalanceStandardsStore`, `SimScenarioStore` and `WorldManifestStore`. The extract-and-migrate "branch B", its files, docs, backlog amendment and tests U1/U2 are retired; Post. 1 now pins "no builder of its own" through U3.
- **`MobConsideredEvent` is recorded** (16 events, not 15): slice 5 shipped it with no subscriber. `considerLabels` becomes descriptive per-band data, A7 gains a defined label leg, and the walker's `hunt`/`seekDeath` phases emit `consider <keyword>` once (H1, G3, U7, U8, U11 updated).
- **Smoke golden widened to A1 + A2 + A5** on dev-world's B1 content (resolved decision 8): the onboarding loop, one Field rat, the old bone sold at the General Store. The committed `hub-smoke.yaml`, Post. 14, G7, the budget note and the "Smoke golden scope" note are rewritten. A3/A4 need a resting, route-aware hunter and stay with slice 9 / PT-3.
- **Walker phase table written.** Post. 12 and the systems table linked an "Acceptance walker phase plan" section that did not exist; it now consolidates U11's behavior.
- **PT-1 shapes folded in:** `StandardsSourcePath` replaces the world's content-local standards path (PT-1's factory already points `Balance:StandardsPath` into the content copy); the tick source is written by `PlaytestTickDriver` (constructed inside the world, not by DI) and the bot registry by `AddBotAsync`; G3 extends T18 where it actually lives (`PlaytestWorldCompositionTests`); fixture ids are `*.fx.*`; `PlaytestExpectations.Empty` must use read-only collections to pass T4.
- **Counts and lines:** 23 direct `CommandContext` constructions in tests (was ~17); `Standards.razor` `BuildDocument` at line 1009 and `LoadForm` at 688 (was 449–469), and `StandardsForm` must also carry the hunting ladder and gear-slot units added by slice 5d; `CommandLoggingHandler` row at `handlers.md` line 176; the 24 refusal sites hold exactly.
- **Docs targets corrected:** `features/playtest/playtest.md` (there is no `README`), the dev-world README's "Band targets" lead-in (it said PT-2 ports the targets; decision 5 gives that to slice 9) and a new "Playtest scenarios" section, and `playtest-world.md`'s two retired known limits.
- **Spec review (2026-12-14): needs changes, all applied.** Blocking: `Playtest:` locations follow the data-location rule (`DataPaths`, U14); one standards file plays and grades (decision 9; expectations from `PlaytestWorldInfo`); the R4 accessor wording in `playtest-world.md`/`07-testing.md`/`add-tests` amended; flow-17 and `03-events.md` lose "no subscriber"; the run-mode parser is extracted (decision 10, U13). Nits: the public `YamlDefinitionDirectory.Read` and guard G9; T18's class name; counts; the T4 static-state wording; stale decision-1/open-questions/exit-criterion text; the recorder ctor; tick-source and bot-registry wiring cases; entity-free action log; `add-event`/`add-tests` notes; the flow-29 index row; `appsettings.DevWorld.json` scenario pin; a Player-facing output line.
- **Spec review confirmation pass (2026-12-14): one blocking item and four nits, all applied; gate passed.** Blocking: decision 9 is stated in Post. 9 and tested by F4. Nits: the stale `Balance:StandardsPath` default wording; Post. 10 narrowed to an entity-free and name-free report; an invalid standards file exits `2` (Post. 13, G6); the operator-world standards note in `playtest-run.md` and the README.

## Related

- [`playtest-automation-program.md`](playtest-automation-program.md): the PT-2 row; R1, R7, R10–R14, R25; brief resolved decisions 1–4.
- [`playtest-world-substrate`](../roadmap/completed/playtest-world-substrate.md) (shipped; living docs [`features/playtest/`](../features/playtest/playtest.md)): PT-1; the world API, tick driver, agent formatter, typed refusals, T18/T28 updated here.
- [`dev-world-foundation.md`](../roadmap/completed/dev-world-foundation.md): Phase 5 slice 1; `world.yaml`, `RunModeConfiguration`. [`phase-5-content-drop-b1`](../roadmap/completed/phase-5-content-drop-b1.md): the hub and the Band 1 Field the smoke walks.
- [`phase-5-content-baseline-program.md`](phase-5-content-baseline-program.md): R25–R29 (A1–A8), slice 4 (`help-topics`, the YAML store), slice 5 (`consider`), slice 9 (the acceptance golden).
- [`spawn-system.md`](../features/world/spawn-system.md) (spawn-authoring, shipped): spawn slots the walker's hunt phase waits on.
- Features: [`simulation/simulation.md`](../features/simulation/simulation.md) (run-mode, store and report precedents) · [`commands/commands.md`](../features/commands/commands.md) · [`output/output.md`](../features/output/output.md)
- Design: [`balance.md`](../design/balance.md) (rule 4, rule 5, the standards document)
- Architecture: [`07-testing.md`](../architecture/07-testing.md) (Tier 7) · [`checklist.md`](../architecture/checklist.md) (INV-5, 8, 10, 12, 17, 18, 19, 22, 25, 26, 31)
- Backlog: "YAML-authored definition pipeline"; "Output structuring ratchet"; the `WearCommand` save-on-change entry; the combat round-narration audience fix (before PT-3; the walker already keys on names, so PT-2 does not wait for it).
