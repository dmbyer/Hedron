# Simulation Run Journey

> [Back to flows index](README.md)

**Source:** [`../../features/progression/power-budget-system.md`](../../features/progression/power-budget-system.md) (the sim-1 standards registry this engine consumes)

**Summary.** A headless `simulate` run-mode composes DI without gameplay hosted services, loads and validates one scenario (or composes a calibration scenario, or sweeps every committed one), runs it through `ISimulationRunner` — which dispatches on `ScenarioKind` to one of three legs, resolves combatants once, fans out isolated per-run sandbox worlds in parallel, drives each run to completion with no event bus, and reduces the results deterministically — then writes a JSON report artifact and prints a console summary. `Combat` (sim-2) drives a synthetic per-tick combat sequence via `CombatScenarioExecutor`; `ProgressionRate` (sim-4) drives a kill-event loop over the real `IProgressionSystem.AwardCombatExperience` seam via `ProgressionScenarioExecutor` — no combat rounds, analytical kill-events only (see the sim-4 plan's Design notes); `Calibration` (balance-calibration) plans many inline-vs-inline combat batches around one anchor reference and analyzes them into one report (leg below). No live entity, no process-global world, no `IEventBus` publish anywhere in the run (INV-12 nuance, INV-5, INV-10).

**Trigger:** `dotnet run --project Server -- simulate --scenario <path> [--seed N]` **or** the Simulation page in `Hedron.Web` (`/simulation`) — a designer composing/loading/prefilled a scenario and clicking **Run** (sim-3). Balance-calibration adds `simulate --calibrate [--anchor T,B] [--seed N] [--iterations N]` (the calibration leg) and `simulate --all [--seed N]` (every `Combat`/`ProgressionRate` scenario in `Simulation:ScenarioDirectory` — calibration files skipped with a note — each report written, each verdict line printed, then the `LadderGradeSummary`: per-cell descriptive means and "no mobs (ungraded)" cells). The Standards page's **Run calibration** and **Re-run committed scenarios** join the editor leg at `Enqueue` (below).

```mermaid
sequenceDiagram
    participant CLI as Program.Main
    participant RM as SimulateRunMode
    participant Store as ISimScenarioStore
    participant Runner as ISimulationRunner
    participant CF as ISimCombatantFactory
    participant SWF as ISandboxWorldFactory
    participant Exec as CombatScenarioExecutor
    participant Eval as ISimOutcomeEvaluator
    participant W as ISimReportWriter

    CLI->>RM: Matches(args) → RunAsync(args, config)
    RM->>RM: CompositionRoot.Register (no gameplay hosted services)
    RM->>Store: Load(path, seedOverride)
    Store->>Store: deserialize + structural validation (fail-fast)
    Store-->>RM: ScenarioDefinition
    RM->>Runner: Run(scenario)
    Runner->>CF: Resolve(sideA spec) / Resolve(sideB spec)  — once per scenario
    CF-->>Runner: ResolvedCombatant × 2
    loop per run index i (parallel, bounded)
        Runner->>Runner: SimSeeds.DeriveRunSeed(scenario.Seed, i) → SeededRandom
        Runner->>SWF: Create(random) → fresh EntityService + system graph
        Runner->>CF: Materialize(world, resolved) × 2 → entity ids
        Runner->>Exec: ExecuteRun(world, entityA, entityB, policyA, policyB, maxTicks, i)
        Exec->>Exec: per tick: AdvanceTick effects → AdvanceCooldowns → randomized-initiative actions → ApplyTickRegen → ReconcileAllPools
        Exec-->>Runner: RunRecord (indexed by i)
    end
    Runner->>Runner: index-ordered reduce → win counts, TTK/damage distributions
    Runner->>Eval: Evaluate(resolvedA, resolvedB, wins, wins, draws)
    Eval-->>Runner: SimVerdict[]
    Runner-->>RM: SimulationReport
    RM->>W: WriteAsync(report)  (atomic tmp → rename)
    W-->>RM: report file path
    RM->>CLI: print summary; return 0 / 1 / 2
```

**Steps.**
1. `Program.Main` detects the `simulate` token and branches before building the listener host (mirrors `generate`). Exactly one of `--scenario <path>`, `--calibrate` or `--all` is required (none, or two → exit 2); `--anchor`/`--iterations` are calibrate-only, and a malformed or out-of-table anchor or a non-positive N → exit 2.
2. `SimulateRunMode` composes DI via `CompositionRoot.Register` (plus `AddLogging`, since `ISimCombatantFactory` resolves the real `IContentDefinitionCatalog` for the mob-template combatant source) — no `AddGameplayHostedServices`, so no telnet, no heartbeat, no world-content spawn.
3. `ISimScenarioStore.Load` deserializes the scenario YAML and runs fail-fast structural validation (unknown kind, unknown policy id — combat-only, since a progression side never chooses actions — wrong combatant count per side, non-positive iterations/maxTicks, unresolvable source discriminator, and — for `progressionRate` — the kind-gated `progression:` section's own checks). Any violation → exit 2 before a single run executes.
4. `ISimulationRunner.Run` dispatches on `ScenarioKind` to one of two executors — `Combat` (below) or `ProgressionRate` (sim-4 leg, below) — and resolves each side's `CombatantSpec` **once** via `ISimCombatantFactory.Resolve` — mob-template catalog reads and standards-registry reads happen here, never inside the per-run hot path.
5. Runs fan out in parallel (bounded by `maxParallelism`, default processor count). Each run derives its own seed via `SimSeeds.DeriveRunSeed(scenarioSeed, runIndex)` (a stable, non-`HashCode.Combine` mix — INV-26), builds a fresh isolated `SandboxWorld` via `ISandboxWorldFactory.Create` (never the host's live world — INV-12 nuance), and materializes both resolved combatants into it via `ISimCombatantFactory.Materialize` (which ends by filling every pool to its effective cap, after tier, residuals and the ability kit).
6. `CombatScenarioExecutor.ExecuteRun` drives one run to completion: each synthetic tick advances effects (due periodics applied directly, no `EffectExpiredEvent`), advances ability cooldowns, draws a randomized initiative order from the run's own `IRandom` (avoiding a structural first-strike bias), and lets each living combatant's `ISimCombatantPolicy` choose melee or an ability (activated via `IAbilitySystem.Activate` + `ICombatSystem.ResolveAbilityStrike` for offensive abilities — mirroring `AbilityInvocationPipeline` minus every bus publish), then applies regeneration, then reconciles pools (`world.Attributes.ReconcileAllPools()`, mirroring the live `PoolReconcileTickHandler`; no `IRandom` draws). Ends on a `MobDied` outcome or the `maxTicksPerRun` cap (a draw).
7. The runner reduces every `RunRecord` **in run-index order** (independent of completion scheduling) into win counts, draw count, and `DistributionStats` (mean/median/p10/p90/min/max) for time-to-kill and per-side damage dealt.
8. `ISimOutcomeEvaluator.Evaluate` dispatches on the **pairing** (balance-calibration): a `MobTemplate` side is mob-scale, a `ReferenceBuild`/`Inline` side character-scale. Each outcome family grades only its own pairing:
   - **Character vs mob, either order — the hunting ladder.** One `huntingLadder` verdict on the rung of `IBalanceStandardsRegistry.HuntingLadder` for the mob's global band-index offset from the character side's cell, graded on the character side's decisive win rate against the rung's inclusive window, carrying a structured `LadderGrade` (cells, offset, win rate, rung bounds). An offset with no rung is descriptive (`Passed = null`); all draws, or a side without a cell, is skipped.
   - **Character vs character — the oracle honesty check.** The reduced win rates against `OutcomesFor` tolerances: an equal-cell check when both sides share a cell, a one-band-higher floor when their global band indexes differ by exactly one, or a skipped-with-reason verdict otherwise. Names and math unchanged.
   - **Mob vs mob** is skipped with a reason.

   Verdict math lives here, not in the CLI or an editor page (INV-19).
9. `SimulateRunMode` calls `ISimReportWriter.WriteAsync` (atomic tmp → rename JSON into `Simulation:ReportDirectory`), prints a console summary (win rates or, for a progression-rate report, the progression payload — verdicts either way; the calibration table for a calibration report), and returns 0 — FAIL verdicts are advisory. An engine-level exception (e.g. `NotSupportedException` for an unbuilt scenario kind) is caught and mapped to exit 1. Under `--all`, any run failure exits 1, else any invalid file exits 2, else 0.

---

## Calibration leg (balance-calibration)

Activates at step 4 above when `Scenario.Kind == Calibration`. Triggered by `simulate --calibrate`, which composes the scenario through `ICalibrationScenarioComposer` (the anchor's reference build, melee-only, plus `calibration.items` = every shop base-stock item with stat bonuses authored at the anchor cell, via `ICalibrationItemSource`) and validates it with `ISimScenarioStore.Validate`. Rejoins the main diagram at step 9 with an additive `Calibration` payload, no verdicts, and empty combat scalars.

```mermaid
sequenceDiagram
    participant RM as SimulateRunMode
    participant Comp as ICalibrationScenarioComposer
    participant Items as ICalibrationItemSource
    participant Runner as ISimulationRunner
    participant Plan as CalibrationPlanner
    participant Reg as IBalanceStandardsRegistry
    participant CF as ISimCombatantFactory
    participant Exec as CombatScenarioExecutor
    participant An as CalibrationAnalysis

    RM->>Comp: Compose(anchor, seed, N)
    Comp->>Items: ShopUpgradesAt(anchor)
    Comp-->>RM: ScenarioDefinition (Calibration)
    RM->>Runner: Run(scenario)
    Runner->>Plan: Plan(scenario, registry, Items.Find)
    Plan->>Reg: ReferenceSnapshot(anchor) — override, else derived
    Plan-->>Runner: matchups: baseline · yardstick · one marginal per score · spacing · offset grid · items · gear set
    Runner->>CF: Resolve(inline challenger / opponent) per matchup — before any run
    loop per matchup
        loop per run index i (parallel, bounded) — seed DeriveRunSeed(scenario.Seed, i) for EVERY matchup
            Runner->>Exec: ExecuteRun(...) on a fresh SandboxWorld
        end
        Runner->>Runner: BatchCounts(challenger wins, opponent wins, draws)
    end
    Runner->>An: Analyze(scenario, plan, counts, tunables, ladder, overridden cells)
    An-->>Runner: CalibrationResult
    Runner-->>RM: SimulationReport (Calibration populated)
```

- **The plan** (`CalibrationPlanner`, pure): from the anchor's resolved reference `R` — baseline `R` vs `R`; the **yardstick** `R + d` on every tracked score (`d` = the whole point count whose `UniformTrackedGainBandSteps(d)` is nearest one band step — 67 ≈ 1.005 steps at the defaults (`TierBaselineStep` 200); weight-independent by the oracle's definition of a tier); one **marginal** per weighted score except the `*Current` pools (`R + Δ_s`, `Δ_s ≈ ½ band step` at the configured weight); the **reference spacing** (next cell's reference vs `R`, omitted at the top cell); the **hunting-offset grid** (`R` vs `R − k` on every tracked score, clamped ≥ 1, distinct `k` over the grid's gaps); one **item** matchup per listed item (`ReferenceComposition.Wearing(R, part)` vs `R`), and the **gear set** (`R` wearing one listed item per slot, first by id; its budget = the anchor cell's slot-weighted rung top — gap slice 5d WP3b). Every matchup is inline-vs-inline on the anchor's policy and ability kit.
- **Common random numbers.** Every matchup reuses the scenario seed (run `i` ↔ `DeriveRunSeed(seed, i)`), so differences between matchups cancel most fight-to-fight noise; the reduce is index-ordered and the report deterministic for a seed, independent of `maxParallelism`.
- **The analysis** (`CalibrationAnalysis`, pure) works in logit space on continuity-corrected decisive win rates: `steps = y × (L(p) − L(p₀)) ÷ (L(p_Y) − L(p₀))`; raw implied weight `= steps × BandStep ÷ Δ`, then **normalized** by one factor so the tracked scores keep their configured sum (the band step) — logit effects don't add, so raw weights over-count and would grow the band step on every adoption; normalized, adopted weights re-measure to themselves (a fixed point), and no weight is suggested when a tracked score is unmeasured; a no-measurable-effect flag below the noise threshold; an unmeasurable yardstick suppresses every suggestion; the offset crossing `g*` of the in-cell rung's target and the suggested offset `g* + ½` (rounded to 0.05); item band steps beside each item's contribution reading; the gear set's measured steps beside its budget, which is the item-fraction check (gear's share of a band, 0.5); the overridden cells. Advisory only — adoption is a Standards-page edit (`CalibrationAdoption`, WP3).
- **Progress total.** `ISimulationRunner.PlannedRuns(scenario)` = `matchups × Iterations` for calibration (`Iterations` otherwise); `onRunCompleted` fires exactly that many times. Cancellation throws between runs, and no report is written.

---

## Progression-rate leg (sim-4)

Activates at step 4 above when `Scenario.Kind == ProgressionRate`. Subject = `Sides[0]`, victim = `Sides[1]` (the same `CombatantSpec`/`ISimCombatantFactory` two-phase resolution as combat — no forked combatant shape). Rejoins the diagram above at step 9 (`ISimReportWriter.WriteAsync`) with an additive `ProgressionRate` payload instead of populated combat scalars.

```mermaid
sequenceDiagram
    participant Runner as ISimulationRunner
    participant CF as ISimCombatantFactory
    participant SWF as ISandboxWorldFactory
    participant Exec as ProgressionScenarioExecutor
    participant RP as SandboxWorld.RelativePower
    participant Prog as IProgressionSystem
    participant Eval as ISimOutcomeEvaluator

    Runner->>CF: Resolve(subject spec) / Resolve(victim spec) — once per scenario
    loop per run index i (parallel, bounded)
        Runner->>SWF: Create(random) → fresh SandboxWorld (contains IProgressionSystem + RelativePower already)
        Runner->>CF: Materialize(world, resolved) × 2 → subjectId, victimId
        loop per kill-event, until target reached or maxKillsPerRun
            Exec->>RP: Relate(subjectId, victimId) → ratio (regathered per kill — subject power grows)
            Exec->>Prog: AwardCombatExperience(subjectId, victimId, ratio)
            Prog-->>Exec: CombatAwardResult (one AwardOutcome per CombatTracks row)
            Exec->>Exec: record a milestone kill-count on each threshold crossing of TargetTrack
        end
        Exec-->>Runner: ProgressionRunRecord (indexed by i)
    end
    Runner->>Runner: index-ordered reduce → kills/XP-to-target distributions, milestone means
    Runner->>Eval: EvaluateProgressionRate(runsReachedTarget, totalRuns)
    Eval-->>Runner: targetReached verdict + skipped progressionRateExpectation verdict
    Runner-->>Runner: SimulationReport (ProgressionRate populated; combat scalars empty defaults)
```

- **Analytical kill-events, not simulated combat.** Each kill-event gathers the anti-grind ratio from `SandboxWorld.RelativePower` (the same `RelativePowerSystem` type the live host composes, built over the sandbox's `StatSystem` and the shared oracle) **once per kill**, then calls `IProgressionSystem.AwardCombatExperience(subject, victim, ratio)` directly — the exact live award path (`MobDiedEvent` → `AdvancementHandler` → `Relate` → `AwardCombatExperience` → `TryImprove`) minus the bus, mirrored the same way `CombatScenarioExecutor` mirrors `AbilityInvocationPipeline` and pinned equal to the live path by a live-vs-sandbox parity test at Tier 0; above Tier 0 the two deliberately diverge (a sandbox combatant's tier folds into combat, a live mob's only feeds the oracle — pinned, see [relative-power-system](../../features/progression/relative-power-system.md#considerations) and the [Ascension tier-tuning backlog entry](../../roadmap/backlog.md#-ascension-tier-tuning-and-the-tier-projection-gap)). Because the ratio is regathered per kill, later kills scale down as the subject outgrows the victim. The executor models kills only, so it cannot see the `AbilityUse`/`DamageTaken` rows' anti-grind (backlog: use-based accrual). No combat rounds run per kill; the victim is never destroyed (one award models one kill of a fresh identical spawn — what live template respawn produces). See the sim-4 record's decisions for why (cost, and the then-current gap that severed the combat-outcome feedback loop — closed by combat-effective-scores, so moving to real per-kill combat is now an open decision rather than a blocked one).
- **Termination.** A run ends when the target track's improvement count reaches `targetImprovements`, or at `maxKillsPerRun` (target not reached — the run still reports its final kill count and per-track XP/improvements).
- **`ticksPerKill` is authored, not engine-chained.** When present on the scenario, the reduce step converts each reaching run's kill count to synthetic ticks (`kills × ticksPerKill`) into a `TicksToTarget` distribution; the editor can prefill this field from a chosen combat report's `TicksToKill.Mean`, but the engine itself never reads report files as input.
- **Verdicts are descriptive-first.** `targetReached` is a real, standards-free pass/fail (every run reached the target before the cap); `progressionRateExpectation` is always skipped, naming the not-yet-authored standards tolerance family (no progression-rate expectation has ever been stated by a designer — inventing one now would ship speculative authored state).

---

## Editor trigger leg (sim-3)

The Simulation page reaches the identical engine call chain (steps 3–9 above, unchanged) through a background-job registry instead of a process exit code — see [`../08-blazor.md`](../08-blazor.md) "Background tooling jobs" for the shape rationale.

```mermaid
sequenceDiagram
    participant Page as Simulation.razor
    participant RunSvc as SimulationRunService
    participant Store as ISimScenarioStore
    participant Runner as ISimulationRunner
    participant W as ISimReportWriter
    participant Reader as ISimReportReader

    Page->>RunSvc: Enqueue(scenario)
    RunSvc->>Store: Validate(scenario)
    alt structural violation
        Store-->>RunSvc: throws InvalidOperationException
        RunSvc-->>Page: propagates — nothing queued
    else valid
        RunSvc-->>Page: run id (Queued)
        RunSvc->>RunSvc: drain loop dequeues → Running
        RunSvc->>Runner: Run(scenario, ct: perRunCts.Token, onRunCompleted: progress++)
        alt canceled (queued or mid-batch)
            RunSvc->>RunSvc: state → Canceled, no WriteAsync call
        else engine exception
            RunSvc->>RunSvc: state → Failed(message), no WriteAsync call
        else completed
            Runner-->>RunSvc: SimulationReport
            RunSvc->>W: WriteAsync(report)
            W-->>RunSvc: report path
            RunSvc->>RunSvc: state → Completed(path, verdicts)
        end
    end
    loop while any run active, ~750ms
        Page->>RunSvc: Snapshot()
        RunSvc-->>Page: SimRunStatus[]
    end
    Page->>Reader: List() / Read(path)
    Reader-->>Page: history rows / full SimulationReport
```

- **Enqueue validates immediately** — the same `ISimScenarioStore.Validate` the CLI's `Load` calls internally, so a structural violation surfaces inline before anything is queued (no per-surface validation fork, INV-19).
- **Single-flight FIFO.** One background drain loop processes one run at a time; the engine already saturates cores per batch, so concurrent batches would oversubscribe and confound wall-clock comparisons between reports.
- **Cancellation.** A queued run cancels in place (the runner is never invoked). An active run's cooperative `CancellationToken` is signaled; `ISimulationRunner.Run` throws `OperationCanceledException` between per-iteration runs, and `SimulationRunService` marks the run `Canceled` **without calling `ISimReportWriter.WriteAsync`** — report artifacts are always complete (schema untouched).
- **Report-read leg.** `ISimReportReader.List`/`Read` share the writer's `SimReportJson` serializer options, so a CLI-written report and an editor-written report are indistinguishable in the history list — one artifact class, two producers.
- **Entry-point / sweep prefill hop.** `MobEditor`/`ItemEditor`'s "Simulate vs reference" buttons and the Standards page's "Re-run baseline sweep" button all rejoin this same diagram at `Enqueue` — they only differ in how the `ScenarioDefinition` is composed beforehand (`SimulationPrefill`/`BaselineSweep`, both pure web-side composers with no engine seam of their own). `SimulationPrefill.ForItem` keeps a banded item's authored cell; an **unbanded** item's cell resolves on the item contribution ladder (`MeasureContribution(Item, …).Cell`, no tier baseline — power-contribution-budget). See [Flow 29](flow-29-bulk-content-generation.md) for the precedent of one content-tooling journey carrying multiple entry triggers.
- **Standards-page hop (balance-calibration).** **Run calibration** composes through `ICalibrationScenarioComposer.Compose(anchor, seed, N)` — the same scenario `simulate --calibrate` runs (R8 parity) — and rejoins at `Enqueue`; the run's progress total is `ISimulationRunner.PlannedRuns` (matchups × N), fixed at enqueue. On completion the page re-reads the reports (`StandardsCalibration.LatestCalibration`) and offers per-row **Adopt** → `CalibrationAdoption.Apply` → `IBalanceStandardsStore.SaveAsync` (restart-to-apply). **Re-run committed scenarios** enqueues `StandardsCalibration.LoadCommitted` (what `simulate --all` runs); the Ladder grading panel is `LadderGradeSummary.From` over each committed scenario's latest report.
- **`ticksPerKill` prefill (sim-4).** The compose form's kind switch adds progression-rate fields alongside the combat ones; a "prefill from combat report" dropdown reads a selected readable combat report's `TicksToKill.Mean` via `SimulationPrefill.TicksPerKillFrom` (pure static, `Kind == Combat` + decisive-runs guard) into the `ticksPerKill` field — the same prefill-only posture as the mob/item entry-point hop above, never auto-run.

---

## Invariants

- INV-2: the engine's inputs are computed values (`ResolvedCombatant.Scores`, an `IBalanceStandardsRegistry.ReferenceSnapshot`) — the sim never reaches into `PowerBudgetSystem`'s snapshot-only contract from a domain angle.
- INV-5 / INV-10: `ISimulationRunner`, `CombatScenarioExecutor`, `ProgressionScenarioExecutor` (sim-4), and every Simulation-module system return results only; `SimulateRunMode` is a no-chain Initiator. Guard-tested: no `Core/Modules/Simulation/` type references `IEventBus`.
- INV-12 (named nuance): a sandbox world is explicitly **not** the "one live world" — it uses no process-global world (the sandbox `EntityService` is per run) and never resolves the host's `EntityService`. Guard-tested by reflection.
- INV-19: verdict math and the standards-registry read live in the engine, so the CLI (today), the sim-3 editor, and the promoted CI invariants can never drift onto different expected-outcome math.
- INV-22 (by absence): no `SaveEntityAsync` call site anywhere in the Simulation module — sandbox entities are discarded with their `EntityService` at the end of each run.
- INV-26 (calibration): every calibration matchup reuses the scenario seed across its runs (common random numbers) — still one `SeededRandom` per run, so a (scenario, seed) pair reproduces identically.
- INV-26: every chance path flows through a per-run `SeededRandom` derived by `SimSeeds.DeriveRunSeed` (a stable SplitMix64-style mix, never `HashCode.Combine`/`Random.Shared`); a fixed (scenario, seed) pair reproduces byte-identically regardless of `maxParallelism` **or whether the editor's cancellation token/progress callback are supplied** (sim-3 — the callback carries no data and cannot perturb the seed/reduce).
- **Isolation is the concurrency model.** Worlds share nothing except immutable, `EntityService`-free singletons (`IAbilityRegistry`, `IEffectRegistry`, `IPowerBudgetSystem`); per-run records land in an index-keyed array slot, so the reduce is independent of scheduling.
- **No bus events, no live-world touch (editor leg, sim-3).** `SimulationRunService` is a plain host singleton, not an `IHostedService`; run completion is `SimRunStatus` state it owns — there is no live-world observer for an offline sim, so publishing has no subscriber (INV-5/INV-10 continue to hold).

## Cross-references

- Systems: [`../../reference/systems.md`](../../reference/systems.md) — `ISimScenarioStore` (+ sim-3 `SaveAsync`/`List`, + sim-4 `progression:` section validation), `ISandboxWorldFactory`, `ISimCombatantFactory` (+ sim-3 verdict-cell fallback), `ISimCombatantPolicy` (+ built-ins), `ISimulationRunner` (+ sim-3 cancellation/progress, + sim-4 kind dispatch, + balance-calibration calibration leg / `PlannedRuns`), `CalibrationPlanner`/`CalibrationAnalysis`/`ICalibrationScenarioComposer`/`ICalibrationItemSource`/`LadderGradeSummary` (balance-calibration), `ProgressionScenarioExecutor` (sim-4), `ISimOutcomeEvaluator` (+ sim-4 `EvaluateProgressionRate`, + balance-calibration pairing dispatch / `huntingLadder`), `ISimReportWriter`, `ISimReportReader` (sim-3), `SimulationRunService`/`BaselineSweep`/`SimulationPrefill` (sim-3/sim-4, `Hedron.Web/Services/`).
- Feature: [`../../features/progression/power-budget-system.md`](../../features/progression/power-budget-system.md) (the sim-1 standards registry this engine's reference builds and verdicts read) · [`../../features/simulation/simulation.md`](../../features/simulation/simulation.md) (the editor surface this leg documents) · [`../../features/progression/progression-system.md`](../../features/progression/progression-system.md) (the `IProgressionSystem` seam the sim-4 leg sweeps).
- Architecture: [`../08-blazor.md`](../08-blazor.md) "Background tooling jobs" — the polling/singleton/cancellation shape rationale.
- Related flow: [Flow 29 — content-tooling journey](flow-29-bulk-content-generation.md) (the `generate` run-mode precedent this mirrors, and the precedent for one journey carrying multiple entry triggers) · [Flow 17 — combat journey](flow-17-kill-mob-combat-initiation.md) (the live per-tick sequence the executor's synthetic heartbeat deliberately mirrors, minus the bus) · [Flow 24 — abilities journey](flow-24-ability-activation.md) (the `Activate` + `ResolveAbilityStrike` pairing the executor drives directly) · [Flow 31 — progression award](flow-31-progression-award.md) (the system leg the sim-4 executor mirrors, minus the bus/handler leg).
