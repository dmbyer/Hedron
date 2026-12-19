# Playtest PT-3 — Scripted bots (completed)

> Implemented on branch `claude/scripted-bots-implementation-b730a8`, 2026-12-18 (WP1+WP2 in `c8b64aa`, WP3 after it). Living docs: [`features/playtest/playtest-run.md`](../../features/playtest/playtest-run.md) · [`playtest-world.md`](../../features/playtest/playtest-world.md) · [`playtest.md`](../../features/playtest/playtest.md) · [Flow 34](../../architecture/flows/flow-34-playtest-world.md) · [`systems.md`](../../reference/systems.md).

## Outcome

The scripted bots can now play long enough, and be judged, to check content as it is authored. The acceptance walker rests (`rest`) and loops (`repeat`) toward goals judged only from what the bot observed; a runner-side detector marks a bot with no progress for `stuckWindow` steps as stuck (A8, `stuckEvents`) and ends its phase; every run writes a findings file beside its report; and `--seeds A-B`, `--bots N` and `--parallel N` run one scenario across seeds and bot copies into one deterministic sweep summary. `hub-smoke` gained A8 and a second per-PR golden, `b1-grind`, runs in about half a second. 2799 tests, build and `dotnet test` green.

## Behavior digest

*As specified (present truth: the feature docs and Flow 34).*

- **Walker (P1–P7a).** `rest` reads HP from the typed `prompt` pools by sending a blank line each step, types `rest`, then `stand`; `repeat` runs child phases until a goal (`untilImprovement`, `untilCoin`, `untilAffordable`; a `hunt` may carry its own); goals use `BotObservedState` (wallet from `score`, listed prices, improvements, kills). The plan is a tree with stable pre-order indexes; a phase visit is `(index, visit)`; a `repeat` is a container span that metrics skip. A scenario validates fail-fast with every refusal listed; the runner probes repeat children and goal items. Policies get a names-only `PolicyDefinition`, never the runner's `DefinitionProbe` (a new Tier 5 guard pins this).
- **Refusals (P8).** The `rest` and `stand` refusals become `CommandRefusalMessage(StateBlocked)` with outcome `Rejected`; telnet text is unchanged (ten converted commands).
- **Stuck (P9–P13).** After each step the runner folds that tick's new facts into a pure `PlaytestStuckDetector` and judges each running bot (`tick − quietSince ≥ stuckWindow`, default 90). Progress is a move into a new room, XP or coin awarded, a kill, a sale or purchase, a pickup or an improvement. `wait` and `rest` phases, and a hunt/seekDeath whose target is absent while its room's spawn slot refills, are exempt (the runner reads the spawn slot; policies cannot). A verdict appends a `Stuck` fact and calls `EndCurrentPhase(Stuck)`; A8 is achieved iff there are none. Report schema 2.
- **Findings (P14–P17).** `<report>.findings.json` per run: scripted categories `stuck`, `expectationUnmet`, `criterionNotAchieved`, `thresholdFailed`, `budgetExhausted`, `tickFault`, `bandMismatch`, `goalUnobservable`; id `<category>:<botBase>:<phase>:<location>` names the plan location (never seed, tick or copy suffix); merged within a run; replay line per finding.
- **Sweeps (P18–P22).** `--bots N` expands each bot to letter-suffixed copies (`BotaA`…, 1–26); `--seeds A-B` validates once, runs one world per seed under bounded parallelism with per-seed failure isolation, writes per-seed files plus `sweep.json`/`sweep.summary.md` (criteria counts, metric n/min/median/max, threshold pass counts, deduplicated findings, failed runs). Byte-identical whatever `--parallel`. Exit `0`, `1` only if every run failed, `2` on usage or validation errors.
- **Goldens and scenarios (P23–P25).** `hub-smoke` lists A8; `b1-grind` (A3/A4/A8) and `die-and-recover` (A8) are committed; `b1-grind` joins the per-PR golden because it fits the shared budget.

## Shipped pieces

| Surface | Location |
|---|---|
| Walker tree, goals, `rest`/`repeat`, `WalkerPlanCursor`, `BotObservedState`, `PolicyDefinition`, `PhaseOutcome` | `Core/Modules/Playtest/PlaytestScenario.cs`, `Policies/` |
| Scenario store (phases, goals, `stuckWindow`, validations, `ExpandBots`) | `Core/Modules/Playtest/Systems/PlaytestScenarioStore.cs` |
| `PlaytestStuckDetector`, `PlaytestSpawnSlot`, runner-only world surfaces (`RecordSince`, `SpawnStatus`, `RoomBlueprintId`, write-only `AppendHarnessFact`) | `Systems/PlaytestStuckDetector.cs`, `PlaytestWorld.cs` |
| Runner (stuck judging, span outcomes, `RunWithFindingsAsync`) | `Core/Modules/Playtest/PlaytestRunner.cs` |
| Findings: `PlaytestFinding`, `PlaytestFindingsBuilder`, shared `PlaytestTraceRules` | `Systems/PlaytestFinding.cs`, `PlaytestFindingsBuilder.cs`, `PlaytestTraceRules.cs` |
| Sweeps: `PlaytestSweepRunner`, `PlaytestSweepAggregator`, `PlaytestSweepSummary`, `PlaytestSweepWriter` | `Core/Modules/Playtest/PlaytestSweepRunner.cs`, `Systems/PlaytestSweep*.cs` |
| Report schema 2 and writer (`.findings.json`, sweep stems) | `Systems/PlaytestReport.cs`, `PlaytestReportBuilder.cs`, `PlaytestReportWriter.cs` |
| `DistributionStats` moved + `DoubleDistributionStats` | `Core/Systems/Statistics/DistributionStats.cs` |
| `rest`/`stand` refusals typed | `Core/Modules/Regeneration/Commands/RestCommand.cs`, `StandCommand.cs` |
| CLI: `--seeds`, `--bots`, `--parallel`, `TryGetIntRange` | `Server/PlaytestRunMode.cs`, `Server/RunModeArguments.cs` |
| Scenarios | `content/world/playtest/b1-grind.yaml`, `die-and-recover.yaml`, `hub-smoke.yaml` (A8) |

## Tests shipped

Tier 1: `AcceptanceWalkerEnduranceTests`, `BotObservedStateTests`, `PlaytestStuckDetectorTests`, `PlaytestFindingsBuilderTests`, `PlaytestSweepAggregatorTests`, `DistributionStatsTests`, `RunModeArgumentsTests` (range), store tests (tree, refusals, `ExpandBots`), metrics (`stuckEvents`, A8, container spans). Tier 2: refusal characterization (31 rows), score `walletBalances` shape, blank-line prompt read. Tier 3: `PlaytestRunnerEnduranceTests` (rest, repeat, stuck step-order pin, refill exemption, probe, policy context, findings), `PlaytestMultiBotTests`, `PlaytestSweepRunnerTests` (parallel-vs-serial byte identity, throwing-seed seam, validate-first), `PlaytestRunModeTests` (usage errors, findings beside the report, sweep layout, every-run-fails exit 1). Tier 5: `Policies_never_reference_world_or_measurement_surfaces`. Tier 7: `GameWorldHubSmokeGolden` (A8), `GameWorldB1GrindGolden`, `CommittedScenarioTests`, `PlaytestCliDeterminismTests` (+ a sweep launch pair). `dotnet test Hedron.sln` green, 2799 tests.

## Decisions

- **Measurement judges, policies act, a control channel joins them.** Stuck is judged by the runner from recorded facts (the policy cannot see spawn slots) and reaches the walker as an "end your phase" control, not an observation; a policy-side detector would have forked the definition of stuck. The verdict is a `Stuck` fact, so `stuckEvents`, A8 and findings all derive from the record.
- **Waiting is decided by phase kind plus one world read.** `wait`/`rest` are exempt by kind (their own budgets bound them); only the hunt whose target slot is refilling needs the spawn read, and it stays in the runner.
- **Window 90 steps, rest budget 150.** A field fight runs about 38–50 steps; 90 clears it with headroom and stays under a hunt's 200 default. Rest at 20 HP/tick refills 2000 HP in 100 steps, plus about 50 for an interrupting fight.
- **Stuck inside a `repeat` ends the leaf**; the container is `stuck` only if the verdict lands on its own goal-check step. A repeat's own budget ends the active leaf `Unfinished` and the repeat `BudgetExhausted`.
- **Observed state outlives phases.** Goals and rest need knowledge across phases, so a per-bot `BotObservedState` (prompt pools, wallet, listed prices, improvements) sits beside per-phase state. Wallet is set absolutely from `score` once, then adjusted by awards and own shop transactions.
- **`rest`/`stand` refusals reuse `StateBlocked`** instead of a new kind, so the `RefusalKind` namespacing trigger ("needs a new kind") does not fire. Resting is read from the typed `prompt` pools via blank lines, never the display `stateLabel`.
- **Finding ids name where, not when.** `<category>:<botBase>:<phase>:<location>`; a `repeat`'s location is its goal (never the room) so one repeat has one id across seeds. One shared finding shape with an open category list (a `source` field) lets PT-4's personas reuse it.
- **`PlaytestTraceRules`** holds the two judgements findings and metrics both need (step expectation met; kill-band mismatch), so a metric and a finding cannot disagree (INV-19).
- **Sweep loop lives in Core** (`PlaytestSweepRunner`, an Initiator beside `PlaytestRunner`, outside `*.Systems`) so parallel determinism is testable in-process and PT-5's page can reuse it. Parallelism is an argument; each task catches its own exception; aggregation and file writes happen on the caller after the join (INV-31).
- **`--bots` suffixes are letters** because character names are letters only; N = 1 changes nothing, so PT-2 reports stay byte-identical.
- **Shared golden budget.** The goldens share one 10 s allowance, each asserting its own bound with the bounds summing to ≤ 10 s. `b1-grind` (about 1,143 steps) measured about 0.5 s, so it joined the per-PR golden rather than staying advisory.
- **`DistributionStats` moved** to `Core/Systems/Statistics/` with a double-valued sibling sharing one percentile implementation; the `int` shape Simulation serializes is unchanged.

## Deviations / Follow-ups

- **Golden bounds are 3 s each**, not ⌈1.5 × measured CI time⌉: only local times were measured (about 0.5–0.7 s), so a CI-sized allowance was used; tighten when CI times are known.
- **A `budgetExhausted` finding on a leaf with no subject** (walk, rest, wait) uses `-` as its location; the plan's "room at the tick" fallback is only available to `stuck`, whose fact already carries the room blueprint id.
- **A repeat `kills: N` goal counts every kill by the bot**, not only the phase mob; no committed scenario uses it.
- **Partial-failure sweep exit (`0`)** is exercised at the sweep-runner and aggregator level, not through the CLI (no CLI way to make one seed throw).
- **`BotObservedState` hardcodes the currency id `coin`** (a world fact in `Core/`); a content-sourced currency is a follow-up.
- **`rest`'s own engaged/down tracking** duplicates part of `BotObservedState`; folding them is optional debt.
- **Contention** with `--bots 2` is real and shows up as stuck findings for the second copy on a single-rat room (R21); the summary reports it as it is.
- Out of scope, by design: a findings ledger, cross-run dedupe and ranking (PT-4), a sweep file format listing scenarios × seeds × bot counts, the Blazor page (PT-5).
