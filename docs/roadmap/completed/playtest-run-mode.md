# Playtest PT-2 — Playtest run mode (completed)

> Implemented on branch `claude/pt2-roadmap-refresh-spec-c2e63f`, 2026-12-14 (commits 044a059 … 22489b1). Living docs: [`features/playtest/playtest-run.md`](../../features/playtest/playtest-run.md) · [`playtest.md`](../../features/playtest/playtest.md) · [Flow 34](../../architecture/flows/flow-34-playtest-world.md). Program: [`playtest-automation-program.md`](../../implementation-plans/playtest-automation-program.md) (covers R1, R7, R10–R14, R25).

## Outcome

`dotnet run --project Server -- playtest --scenario <path>` loads a scenario YAML, boots an isolated playtest world, lets an acceptance-walker bot play a declared plan through the real command pipeline, records gameplay events about bots as facts, computes player-experience metrics and the A1–A8 acceptance criteria, grades them against the world's `playtestExpectations`, and writes a deterministic JSON + markdown report. Commands that refuse through `CommandContext.RefuseAsync` now publish a distinct `CommandOutcome.Rejected`. The committed dev-world hub smoke is the per-PR Tier 7 golden (A1, A2, A5 in under a second), and two `Server` processes produce byte-identical reports.

## Behavior digest

*As specified (present truth: the feature docs and Flow 34).*

- **Preconditions (re-verified 2026-12-14):** PT-1 shipped (world API, tick driver, agent formatter, 24 typed refusal sites); the shared YAML store (help-topics) shipped; `MobConsideredEvent` (slice 5) shipped with no subscriber; dev-world B1/B2 content; `RunModeConfiguration` (slice 1).
- **Postconditions:**
  1. The scenario store reads through the shared YAML store and builds no YamlDotNet builder of its own (guard G9).
  2. Scenario load is fail-fast and aggregated; `world:`/`standards:` resolve against the scenario file; `List` never throws.
  3. Every id the plan names is probed before any bot enters; misses and wrong kinds fail with all listed (exit 2, no report).
  4. The `playtestExpectations` standards family (global + per-band `{min?, max?}` thresholds), validated, round-tripped, served by the registry, edited on the Standards page through `StandardsForm`.
  5. `PlaytestRecorder` at `HandlerPriority.Ai` in playtest worlds only records bot-subject facts stamped with the step tick; the live host subscribes no Playtest handler.
  6. `RefuseAsync` → per-dispatch `CommandOutcomeSink` → `CommandOutcome.Rejected`; telnet bytes unchanged; all 24 sites converted (guard G1).
  7. Metrics (R10) per bot and per band; `null` for no data; `stuckEvents` unavailable.
  8. Achievements A1–A7; A8 unavailable (PT-3).
  9. Grading: verdicts only for stated thresholds and in-scope criteria; thresholds from the run's one standards file (decision 9).
  10. Report: schema v1, no wall clock, no entity id or display name; byte-identical for the same scenario/seed/content.
  11. Runner loop: boot → probe → setup → bots → drain/decide/enqueue/step until done or budget.
  12. Walker per the phase table, branching on typed fields only (guard G5).
  13. CLI exit codes 0/1/2; `--list`, `--validate`; no hosted service (G8); `RunModeArguments`; `Playtest:` paths follow the data-location rule.
  14. `DevWorldHubSmokeGolden`: completed; A1/A2/A5 true; the rest null; ≤ 10 s.
  15. Cross-process determinism (P1).
- **Main flow:** invoke → load and check → boot (recorder seams in the world's overrides) → probe → setup and entry → loop → grade → dispose → write. See Flow 34 steps 9–12.

## Shipped pieces

| Surface | Location |
|---|---|
| `CommandOutcome.Rejected`, `CommandOutcomeSink`, `CommandContext.RefuseAsync`/`OutcomeSink`; dispatcher reads the sink | `Core/Commands/` |
| 24 refusal sites converted (flee, kill, get, wear, buy, list, sell) | `Core/Modules/*/Commands/` |
| `PlaytestExpectations`, `PlaytestMetricId`, store parse/validate/save, registry accessor | `Core/Modules/BalanceInspection/Standards/` |
| `StandardsForm` (extracted `LoadForm`/`BuildDocument`) + the Standards page's expectations section | `Hedron.Web/Services/StandardsForm.cs`, `Hedron.Web/Components/Pages/Standards.razor` |
| Scenario model, `DefinitionProbe`, `PlaytestOptions`, `IPlaytestScenarioStore`/`PlaytestScenarioStore` | `Core/Modules/Playtest/`, `…/Systems/` |
| `IBotPolicy`/`IBotPolicyRun`/`BotDecision`/`ObservationView`/`AcceptanceWalkerPolicy` | `Core/Modules/Playtest/Policies/` |
| `PlaytestRecorder`, `PlaytestFact`/`PlaytestRecordBuffer`, `IPlaytestTickSource`, `IPlaytestBotRegistry` | `Core/Modules/Playtest/`, `…/Handlers/` |
| `PlaytestWorld.Record`/`Probe`/`Info`; `PlaytestWorldOptions.StandardsSourcePath`; factory seams | `Core/Modules/Playtest/` |
| `PlaytestMetricsSystem`, `PlaytestGrader`, `PlaytestReport` + builder + JSON + writer | `Core/Modules/Playtest/Systems/` |
| `PlaytestRunner`, `PlaytestRunOptions`, `AddPlaytestModule` | `Core/Modules/Playtest/` |
| `SubscribePlaytestObservers` | `Server/CompositionRoot.Subscriptions.cs` |
| `PlaytestRunMode` (+ `Program.Main` branch), `RunModeArguments` (generate/simulate migrated), `DataPaths` `Playtest:` locations | `Server/` |
| `hub-smoke.yaml`; `Playtest:ScenarioDirectory` in both DevWorld profiles | `content/dev-world/playtest/`, `Server/` + `Hedron.Web/appsettings.DevWorld.json` |

## Tests shipped

All green: `dotnet test` 2537 passed (INV-25).

- **Unit:** U3 `PlaytestScenarioStoreTests`; U4/U5 standards expectations; U6 `CommandDispatcherTests` (on-touch backfill of every dispatcher outcome); U7/U8 `PlaytestMetricsSystemTests`; U9 `PlaytestGraderTests`; U10 `PlaytestReportTests`; U11 `AcceptanceWalkerPolicyTests`; U12 `StandardsForm`; U13 `RunModeArgumentsTests`; U14 `DataPathsTests.Playtest_locations_follow_the_data_directory`.
- **Handler:** H1 `PlaytestRecorderTests`.
- **Flow:** F1/F3/F4 `PlaytestRunnerTests` (full walker plan over the extended fixture, budget exhaustion, content misses, probe, standards source ×3); F2 `PlaytestReportDeterminismTests`; G6 `PlaytestRunModeTests`.
- **Guards:** G1 refusals via `RefuseAsync`; G2 no event wall clock/ids; G3 world subscriptions = live + observers; G4 DI smoke; G5 policies never read `text`; G8 no hosted service; G9 shared YAML store.
- **Tier 7:** G7 `DevWorldHubSmokeGolden`; P1 `PlaytestCliDeterminismTests` (process-level).
- PT-1 T18 and T28a extended; `PlaytestTickDriverTests`/`PlaytestWorldEntryTests` gained the seam cases.

## Decisions

1. **Golden budget ≤ 10 s** inside the normal `dotnet test`; slice 9's acceptance golden inherits it (or splits, or moves the long tail to advisory sweeps).
2. **Business refusals get a distinct outcome now**, named `Rejected` (not `Declined`, which is a `RefusalKind`); carried by a dispatcher-owned per-dispatch sink, not a flag on the immutable `CommandContext`.
3. **A8 depends on PT-3** (stuck detection); reported unavailable.
4. **`consider` labels come from `MobConsideredEvent`**; the walker considers once per fight phase, so A7's label leg is measurable.
5. **Dev-world thresholds get a committed home** at `content/dev-world/balance/standards.yaml`; PT-2 authors none (slice 9 does).
6. **The process-level determinism test runs on every PR.**
7. **Committed world scenarios live beside their world** (`<world>/playtest/`); `Playtest:ScenarioDirectory` is for operator scenarios; scenario-internal paths are scenario-relative.
8. **The smoke covers A1 + A2 + A5** on dev-world; A3/A4 need a resting, route-aware hunter (slice 9 / PT-3) — a rest rule would make the golden sensitive to combat tuning.
9. **One standards file plays and grades a run** (the scenario's `standards:`, else `<world>/balance/standards.yaml`); the configured `Balance:StandardsPath` is never read, so an operator's file cannot grade dev-world runs.
10. **`RunModeArguments` extracted** (playtest was the third hand-rolled parser, INV-19).

Other rationale:
- **Runner vs. world.** The world keeps R4 for policies; the runner is a harness Initiator that alone reads `Record`/`Probe`/`Info`. Step expectations and phase spans are declared intent; the outcome side of every comparison is an event fact. One command per bot per step makes `(bot, tick)` an exact correlation key.
- **The walker is a plan executor.** Content knowledge lives in YAML beside the world; C# owns generic reactions to typed observations. `IBotPolicy` is stateless; per-bot state lives in `IBotPolicyRun`.
- **Expectations have no fallback and no defaults** (unlike `OutcomeTolerances`): a band threshold never falls back to global, and an unstated expectation grades nothing.
- **Same-tick ordering.** Kill XP/coin and a death's respawn are published by handlers that run before the recorder (`Ai`), so they are recorded first; A2/A6 compare ticks, never append order.

## Refresh log (2026-12-14)

The plan was written 2026-10-30 and refreshed against code before implementation: WP1 became consume-only (the shared YAML store had shipped); `MobConsideredEvent` became the 16th recorded event with a defined A7 label leg; the smoke widened to A1 + A2 + A5 (decision 8); the walker phase table was written; PT-1's shapes were folded in (`StandardsSourcePath`, tick source written by the driver, bot registry by `AddBotAsync`). The spec review (needs changes: data-location rule for `Playtest:` paths, one standards file, R4 accessor wording, flow-17, the parser extraction) and its confirmation pass (decision 9 in Post. 9 + F4, invalid standards exit 2, entity-free report) were applied before code; the gate passed.

## Deviations / Follow-ups

- **Shapes differing from the plan** (accepted at code review): `PlaytestFact` carries a `Track` field; `IPlaytestMetricsSystem.Compute` takes one `PlaytestRunTrace` record; `PlaytestRunner.RunAsync`/`ValidateAsync` take the store's `referencedIds` (and also probe every id the plan names, so an incomplete set cannot hide a miss); `PlaytestRunOptions` gained `BaseConfiguration`; the store's list entry is `PlaytestScenarioSummary`.
- **Fixture:** `PlaytestFixtureContent` gained a band-1 `mob.fx.wolf` (enough HP to award kill XP; the rat is trivial and awards none) and a `room.fx.pit` with a band-3 `mob.fx.brute`, rather than re-tagging existing ids.
- **F1 asserts A3 not achieved** over the fixture (no rest rule), and A7 incomplete (no band-2 mob).
- **Fixed in passing:** an empty `playtestExpectations` is omitted on save (the standards characterization pin had regressed); a following flag is never taken as a value.
- **Code-review nits applied:** walker counts kills of its target only; A6 tries every qualifying death; a report-write failure exits 1. Left as-is: the walker stays down if a bot recovers without dying (no recovery narration yet; documented known limit); the run mode builds a `BalanceStandardsStore` over the resolved path by hand to validate it before boot.
- **Unlocks:** PT-3 (stuck detection → A8, N-bot sweeps, findings), PT-5 (scenario editor), Phase 5 slice 9 (the A1–A8 acceptance golden and dev-world thresholds).
