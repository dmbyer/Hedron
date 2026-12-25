# Simulation engine

> The deterministic batch-simulation engine behind the `simulate` run-mode and the sim-3 Simulation
> editor page: scenario model, sandbox world factory, two-phase combatant resolution, two kind
> executors (combat, progression-rate), the parallel batch runner, expected-vs-actual outcome
> evaluation, and the JSON report artifact.
> **Authoring checkpoint:** slice sim-2; four additive seams (cancellation/progress, report reader,
> scenario save/list, verdict-cell fallback) added sim-3; the `ProgressionRate` kind (executor,
> evaluator method, report payload, `ticksPerKill` bridge) added sim-4. Living document.

## What it is / does

**Domain-tier, tooling-tier** (like `IContentGenerationSystem`) — `Core/Modules/Simulation/`. The
engine's one job: given a validated `ScenarioDefinition`, run every iteration to completion in an
**isolated sandbox world it builds and discards per run** (never the host's live world — INV-12
allows many isolated worlds per process, sharing no mutable state), and reduce the
outcomes into a statistical report with expected-vs-actual verdicts. It publishes nothing (INV-5);
the `simulate` run-mode (`Server/SimulateRunMode.cs`) is the no-chain Initiator that calls it
(INV-10).

## How it works

### Scenario model — data-keyed, kind-generic from day one

`ScenarioDefinition` (`Kind`, `Name`, `Seed`, `Iterations`, `MaxTicksPerRun`, `Sides`, `Progression`)
is plain data — YAML-authorable today, editor-composable at sim-3, generator-constructable later.
`ScenarioKind` carries `Combat` (sim-2) and `ProgressionRate` (sim-4) — proof that a second kind is an
additive executor + report payload, never a change to the store/runner/writer shell. A `ScenarioSide`
is a list of `CombatantSpec`s from day one — both shipped kinds validate exactly one per side (1v1;
for `Combat` the current `CombatStateComponent` model is single-opponent, for `ProgressionRate` it's
subject vs. victim), N-vs-N is additive data for a future slice. `Progression` (a `ProgressionSettings`
record: `TargetTrack`, `TargetImprovements`, `MaxKillsPerRun`, optional `TicksPerKill`) is populated
only for `ProgressionRate` — kind-gated, additive, `null` on every `Combat` scenario. A third kind,
`Calibration`, takes exactly one side holding one `ReferenceBuild` combatant (the anchor) and requires
a `calibration:` section, which no other kind accepts
([Calibration](#calibration)).

A `CombatantSpec` resolves through one of three sources:

- **`MobTemplate`** — an authored mob blueprint id, read via `IContentDefinitionCatalog.Load` (no
  live spawn, no `TemplateRegistry`). Its cell for verdict purposes is the template's own
  `Tier`/`Band` tag when `Band >= 1`; when the template is unbanded, the scenario spec's own
  `Tier`/`Band` annotation resolves as the verdict cell instead (sim-3 fallback — the authored tag
  still wins whenever it exists).
- **`ReferenceBuild`** — a `(Tier, Band)` cell from the sim-1 `IBalanceStandardsRegistry`. This *is*
  the cell for verdict purposes.
- **`Inline`** — a caller-authored `ScoreId → int` map plus an ability-kit list, taken as-is. The
  future procedural mob generator's validate-a-candidate entry point. An optional `Tier`/`Band`
  annotation supplies its verdict cell.

`ISimScenarioStore` loads and structurally validates a scenario (unknown kind, empty/wrong-count
side, non-positive iteration/tick counts, unresolvable source discriminator) — posture mirrors
`BalanceStandardsStore`: validate-then-use, every violation named in one thrown exception. The
known-policy-id set is DI-collected from every registered `ISimCombatantPolicy`, never hardcoded —
**sim-4:** policy-id validation is **Combat-only** (a `ProgressionRate` side never chooses an action,
so `PolicyId` may be omitted). **Sim-3 addition:** the same store gained `SaveAsync`
(validate-then-write, atomic tmp→rename, camelCase YAML — the identical hand-authored shape, upsert
by sanitized scenario name) and `List` (the editor's load dropdown) — the store owns the YAML DTO
shape, so this is the only place a scenario is ever serialized, never a second page-side dialect.
**Sim-4 addition:** a `ProgressionRate` scenario requires its `progression:` section (missing → a
named violation); `targetTrack` must be one of `ProgressionConstants.CombatTracks`,
`targetImprovements`/`maxKillsPerRun` must be positive, `ticksPerKill` (when present) must be
positive; the section is rejected outright on a `Combat` scenario.

### Sandbox worlds — hand-built, isolated, never the live world

`ISandboxWorldFactory.Create(IRandom)` news up a fresh `EntityService` plus the full system graph
(`EffectSystem` with its four contributors, `AttributeSystem`, `StatSystem`, `AspectSystem`,
`CombatSystem`, `AbilitySystem`, `EntityStateService`, `RegenerationSystem`, `ProgressionSystem`,
`AscensionSystem`) by hand — mirroring, not reusing, the composition `Hedron.Tests`' harness proves
is per-instance composable (resolved decision: no per-run scoped DI container; construction cost is
cheap — a 10k-run local timing came in under 4 seconds total, dominated by process startup, not
world construction). It shares only immutable, `EntityService`-free singletons across every world it
creates: `IAbilityRegistry`, `IEffectRegistry`, `IPowerBudgetSystem`, `IOptions<DeathOptions>`. It
uses no process-global world (there is none) and never resolves the host's `EntityService` — guard-tested by a
Tier-5 reflection guard (`ArchitectureGuardTests.Simulation_module_does_not_reference_EventBus`), with `No_mutable_static_state_in_engine_assemblies` keeping any process-global accessor out.

### Combatant materialization — real seams, not a parallel math path

`ISimCombatantFactory` is two-phase: `Resolve(CombatantSpec)` reads the catalog/registry **once per
scenario** (never per run — the hot path does no file/registry I/O), producing a `ResolvedCombatant`
(name, scores, ability kit, tier, policy id, optional verdict cell). `Materialize(SandboxWorld,
ResolvedCombatant)` stamps that into a specific run's world: `MobDataComponent` (so `CombatSystem`
recognizes a `MobDied` outcome), `AttributesComponent`/`PoolsComponent` from the resolved scores, an
`AscensionComponent { Tier }` when the resolved tier is positive (folded automatically by the shared
`AscensionEffectContributor` — no bespoke tier-injection path), and `Learn` per ability-kit id.

`AttackPower`/`Defense` are **computed** scores (`StatSystem` derives them from effective `Body`, not
stored directly), so a reference build's gear-equivalent bonus on either folds through a synthetic
**permanent** `StatModifier` effect via `IEffectSystem.Apply`
(`Duration: -1f` → `EffectLifetime.UntilRemoved`, `PowerScalingFormula: "fixed"`) — exactly the seam
worn gear rides (`EquipmentEffectContributor`). `IStatSystem.Get` is the only path any value reaches
a sandbox combatant; nothing is written straight onto a component the stat pipeline wouldn't also
see for a live entity. The residual is taken against **raw** `Body` on purpose: the tier baseline's
`Body` then adds on top (computing it against effective `Body` would cancel the tier). Materialization
ends by filling every pool to its effective cap (`IAttributeSystem.RestoreAllToFraction(…, 1.0)`), after
tier, residuals and the ability kit are attached, so a tier or passive `HpMax` bonus starts full.

### Policies — pure, stateless, shared across concurrent worlds

`ISimCombatantPolicy.ChooseAction(world, selfId, opponentId, roundIndex)` returns `SimAction.Melee`
(swing only) or `SimAction.Ability(id)` (use this, then swing). Because a policy instance is DI-shared across every concurrently-running
world, it holds **no mutable state** — `RoundRobinPolicy`'s cycle position is `roundIndex % known.Count`,
not an instance counter. Three built-ins ship day one: `MeleeOnlyPolicy`, `RoundRobinPolicy` (cycles
known abilities in `Known` order), `CooldownFirstPolicy` (first known ability that is off cooldown,
`Activation.Active`, affordable and not a wasted heal; melee otherwise). A **pure heal** is a
`Targeting.Self` ability with at least one effect, whose effects are all `Instant`, target a
`*Current` score and have a positive `BaseMagnitude`. It is skipped, and the next known ability
tried, if for any of its effects the effective maximum minus current is less than `BaseMagnitude`.
No other ability is skipped by this rule. A future `IAISystem` adapter binds behind this
same seam (backlogged, not built).

### The executor — a synthetic heartbeat with no bus

`CombatScenarioExecutor.ExecuteRun` drives one 1v1 run to completion by calling system methods
directly. The live game is the reference: abilities are used between ticks, so they resolve first,
and an ability comes on top of the swing. Before the first round, `ICombatSystem.TryStartCombat`
starts the fight, and a refusal throws. Each round:

1. `ICombatSystem.PlanExchanges` plans the round's one exchange, tossing who strikes first from the
   run's own `IRandom` — a fixed order would give one side a structural first-strike advantage,
   silently biasing the equal-cell 50% expectation the CI invariant exists to catch.
2. **Abilities**, in strike order: each living combatant's policy may use at most one. The
   target is `IAbilitySystem.GetFixedTarget`, else the opponent. The executor calls `Activate`, then
   `ICombatSystem.ResolveAbilityStrike` with the ability's aspect for an offensive one, mirroring
   `AbilityInvocationPipeline` minus every event publish. A failed activation spends nothing and
   does not cost the swing.
3. `IEffectSystem.AdvanceTick`, apply due periodics directly (no `EffectExpiredEvent` — no bus),
   check for a combatant at 0 HP, then `IAbilitySystem.AdvanceCooldowns`.
4. **Strikes**: `ICombatSystem.ResolveExchange`, the live tick's own resolution. No counterattack
   follows a strike that ends the fight.
5. `IRegenerationSystem.ApplyTickRegen`, then `IAttributeSystem.ReconcileAllPools`. Both fighters
   are `InCombat`, so baseline regeneration skips them, as live.

The round length is the configured heartbeat interval (`HeartbeatOptions`), passed to the executor's
constructor. It drives effect durations and cooldowns. A kill ends the run at once, whether by
ability or swing. So does a periodic leaving either side at 0 HP or less.
Reaching the scenario's `maxTicksPerRun` is a draw. Both combatants are mob-archetype entities — including
"synthetic players" built from a reference build — so there is no `IDeathSystem` in the sandbox
graph and no incapacitate/bleed/respawn lifecycle to simulate.

### The progression-rate executor (sim-4) — analytical kill-events, no combat rounds

`ProgressionScenarioExecutor.ExecuteRun` drives one subject-vs-victim run to completion with **no
synthetic ticks and no combat resolution at all** — each iteration of its loop is one kill-event, and
one kill-event gathers `ratio = world.RelativePower.Relate(subjectId, victimId).Ratio` (once per kill,
so the subject's grown effective power is seen) and then calls
`world.Progression.AwardCombatExperience(subjectId, victimId, ratio)` — see
[`relative-power-system.md`](../progression/relative-power-system.md).
This *is* the live award path minus the bus (`MobDiedEvent` → `AdvancementHandler` → `Relate` →
`AwardCombatExperience` → `TryImprove`), mirrored the same way `CombatScenarioExecutor` mirrors
`AbilityInvocationPipeline` — so anti-grind scale, threshold math, and award randomization are never
re-implemented in the Simulation module (INV-19). The victim is never destroyed; one award models one
kill of a fresh identical spawn, exactly what live template respawn produces.

Per kill-event, the executor reads the `AwardOutcome` row for the scenario's `TargetTrack` out of the
returned `CombatAwardResult`, and for each improvement gained (usually 0 or 1, but the loop handles a
larger `ImprovementsGained` correctly by construction) records the current kill count as a milestone,
capped at `TargetImprovements`. The run ends the moment the target is reached, or at `MaxKillsPerRun`
(target not reached — the run still reports its final kill count and per-`CombatTracks` XP/improvement
snapshot, read back through `IProgressionSystem.GetXp`/`GetImprovementCount` — never a bypass write).

Three executors were considered for this slice; running full combat per kill was rejected on cost
*and* on a then-current fidelity fact: the tier baseline and accrued improvements had no effect on
combat outcomes, so paying for simulated combat wouldn't have bought the feedback loop it looks like
it would. (combat-effective-scores closed that mechanism gap; whether to move this executor onto real
per-kill combat is now an open decision, not a blocked one.) Re-deriving the award formula analytically was rejected outright
as a second copy of anti-grind/threshold math. See
[`../../roadmap/completed/progression-rate-scenarios.md`](../../roadmap/completed/progression-rate-scenarios.md)
for the full comparison.

### The runner — parallel fan-out, deterministic reduce, two-way kind dispatch

`ISimulationRunner.Run` dispatches on `ScenarioKind` to one of two executors (`Combat` →
`CombatScenarioExecutor`; `ProgressionRate` → `ProgressionScenarioExecutor`, sim-4 — a plain two-way
branch, not a strategy interface; rule-of-three, see Extensibility below), resolves both sides once,
then fans `Iterations` runs out via `Parallel.For` (bounded by `maxParallelism`, default processor
count). Each run derives its own seed via `SimSeeds.DeriveRunSeed(scenarioSeed, runIndex)` — a stable
SplitMix64-style mix, deliberately **not** `HashCode.Combine` (process-randomized) or `Random.Shared`
— so a fixed `(scenario, seed)` pair reproduces byte-identically regardless of `maxParallelism` or
scenario kind. Runs land in an array slot keyed by run index; the `Combat` reduce produces win counts
and `DistributionStats` (mean/median/p10/p90/min/max for time-to-kill and per-side damage) iterating
that array in order, so the report is independent of completion scheduling — the `ProgressionRate`
reduce (sim-4) produces kills/XP-to-target distributions, per-milestone mean kill counts (averaged
over whichever runs actually reached each milestone — a subset that shrinks as the milestone index
grows), and — when the scenario authors `TicksPerKill` — a `TicksToTarget` distribution
(`kills × TicksPerKill`, reduced per reaching run), leaving the combat scalar fields at empty
defaults. **Sim-3 addition:** `Run` gained an optional `CancellationToken` (wired directly into
`ParallelOptions.CancellationToken` — an already-canceled token throws before any run executes; a
live cancel is checked cooperatively between per-iteration runs) and an optional `onRunCompleted`
callback invoked once per completed iteration from worker threads (thread-safe, cheap, non-throwing
by contract — it carries no data, so it cannot perturb the seed, the scheduling, or the reduced
report; pinned by
`SimulationRunnerTests.Run_WithAndWithoutCallback_ProducesEquivalentReports_DeterminismUnperturbed`).
Both parameters default to inert, so `SimulateRunMode` and every sim-2 call site are unchanged.

### Calibration

The third kind measures what each score is worth in this world's combat. `simulate --calibrate
[--anchor T,B] [--seed N] [--iterations N]` or the Standards page's **Run calibration** asks
`ICalibrationScenarioComposer` for a one-anchor scenario: the anchor cell's melee-only
`ReferenceBuild`, plus the shop-stocked upgrade items at that cell (`ICalibrationItemSource`). The
runner resolves every planned matchup before any run, plays each as a combat batch on the scenario
seed (common random numbers), and reduces the counts to one `CalibrationResult`; progress counts
matchups times iterations. The report carries no verdicts and is advisory: adopting a measured value
is a Standards-page edit. The matchup set and the analysis math are documented on
[`CalibrationPlanner`](../../../Core/Modules/Simulation/Systems/CalibrationPlanner.cs) and
[`CalibrationAnalysis`](../../../Core/Modules/Simulation/Systems/CalibrationAnalysis.cs).

### Outcome evaluation — one interface, every kind, every surface

`ISimOutcomeEvaluator.Evaluate` (combat) dispatches on the **pairing** (balance-calibration). A
`MobTemplate` side is mob-scale; a `ReferenceBuild` or `Inline` side is character-scale
(`ResolvedCombatant.Source`). Two outcome families, each grading only its own pairing:

- **Hunting ladder** (character vs mob, either order — a world-design fact: a band's mobs are prey
  for that band's players). One `huntingLadder` verdict: the mob's global band-index offset from the
  character side's cell selects a rung of `IBalanceStandardsRegistry.HuntingLadder`, and the
  character side's win rate must sit inside the rung's inclusive window. The verdict carries a
  structured `LadderGrade` (both cells, offset, win rate, rung bounds) that `LadderGradeSummary`
  rolls up per reference cell (mean over graded mobs; "no mobs (ungraded)" cells) without reading
  prose. No rung for the offset → descriptive (`Passed = null`), never a FAIL.
- **Oracle honesty check** (character vs character — an engine fact: equal power ≈ an even fight).
  Reads `OutcomesFor`: an **equal-cell** verdict when both sides share a `(Tier, Band)` cell (win
  rate within tolerance of `EqualCellWinRate`), a **one-band-higher** verdict when their
  `GlobalBandIndex`es differ by exactly one (the higher side's win rate at or above
  `HigherBandWinRateFloor`), or a skipped-with-reason verdict otherwise.

Mob vs mob is skipped; so is any matchup with no cell on a graded side or no decisive runs. Win rate
excludes draws (decisive-run share). A `Calibration` report carries no verdicts — its payload is the
advisory `CalibrationResult` ([Calibration](#calibration)).
**`EvaluateProgressionRate` (sim-4)** produces two verdicts for every
progression-rate report instead: `targetReached` — a real, standards-free pass (every run reached the
target before the cap; reason names the reached share) — and `progressionRateExpectation`, which is
**always skipped**, naming the not-yet-authored standards tolerance family. This is deliberate,
descriptive-first: no designer has ever stated a progression-rate expectation, so inventing tolerance
numbers now would ship speculative authored state nobody can ground (see
[`../../roadmap/backlog.md`](../../roadmap/backlog.md) — the promotion trigger is recorded there).
Either way this lives in the engine, not the CLI — the sim-3 editor and the promoted CI invariants
read the same verdict rows (INV-19); the math can never fork per surface.

### The report — a third durable artifact class, outside SQLite and world YAML

`SimulationReport` (`SchemaVersion: 1`; additive fields never bump it, breaking changes do) echoes
the scenario, the combat win/draw counts and rates, the two `DistributionStats`, the verdict list,
and — sim-4 — an additive optional `ProgressionRateResult? ProgressionRate`. A `Combat` report leaves
`ProgressionRate` `null`; a `ProgressionRate` report populates it and leaves the combat scalar fields
at their empty defaults (`DistributionStats.From([])` is all-zeros by design) — one envelope, two
mutually-exclusive payload shapes, `SchemaVersion` unchanged. `ISimReportWriter` serializes it to JSON
(atomic tmp→rename) under `Simulation:ReportDirectory`, filename
`{timestamp}-{scenarioName}-{seed}.json`. Run history is the directory listing — the same posture as
the `generate` run-mode's output, deliberately outside SQLite (INV-14 is for live entity
state) and world YAML. **Sim-3 addition:** `ISimReportReader` (`List`/`Read`) is the read-side
counterpart, sharing the writer's extracted `SimReportJson` serializer options so a report reads back
identically whether the CLI or the editor wrote it — `List` never throws on an unparseable file
(flags it `Readable: false` instead), since a bad file must not break the whole history listing.

## Interface

- [`ScenarioDefinition.cs`](../../../Core/Modules/Simulation/ScenarioDefinition.cs) — `ScenarioKind`,
  `CombatantSourceKind`, `InlineStatBlock`, `CombatantSpec`, `ScenarioSide`, `ProgressionSettings`
  (sim-4), `ScenarioDefinition`.
- [`ISimScenarioStore.cs`](../../../Core/Modules/Simulation/Systems/ISimScenarioStore.cs) /
  [`SimScenarioStore.cs`](../../../Core/Modules/Simulation/Systems/SimScenarioStore.cs) — YAML load + validate
  (+ sim-4 `progression:` section).
- [`ISandboxWorldFactory.cs`](../../../Core/Modules/Simulation/Systems/ISandboxWorldFactory.cs) /
  [`SandboxWorldFactory.cs`](../../../Core/Modules/Simulation/Systems/SandboxWorldFactory.cs) /
  [`SandboxWorld.cs`](../../../Core/Modules/Simulation/Systems/SandboxWorld.cs) — per-run isolated world + graph.
- [`ISimCombatantFactory.cs`](../../../Core/Modules/Simulation/Systems/ISimCombatantFactory.cs) /
  [`SimCombatantFactory.cs`](../../../Core/Modules/Simulation/Systems/SimCombatantFactory.cs) — `ResolvedCombatant`, two-phase resolution.
- [`ISimCombatantPolicy.cs`](../../../Core/Modules/Simulation/Systems/ISimCombatantPolicy.cs) (+ `SimAction`) /
  [`MeleeOnlyPolicy.cs`](../../../Core/Modules/Simulation/Systems/MeleeOnlyPolicy.cs) /
  [`RoundRobinPolicy.cs`](../../../Core/Modules/Simulation/Systems/RoundRobinPolicy.cs) /
  [`CooldownFirstPolicy.cs`](../../../Core/Modules/Simulation/Systems/CooldownFirstPolicy.cs).
- [`CombatScenarioExecutor.cs`](../../../Core/Modules/Simulation/Systems/CombatScenarioExecutor.cs) (+ `RunRecord`) —
  single-run driver, `Combat` kind.
- [`ProgressionScenarioExecutor.cs`](../../../Core/Modules/Simulation/Systems/ProgressionScenarioExecutor.cs)
  (+ `ProgressionRunRecord`) — sim-4, single-run driver, `ProgressionRate` kind.
- [`SimSeeds.cs`](../../../Core/Modules/Simulation/Systems/SimSeeds.cs) — deterministic per-run seed derivation.
- [`ISimulationRunner.cs`](../../../Core/Modules/Simulation/Systems/ISimulationRunner.cs) /
  [`SimulationRunner.cs`](../../../Core/Modules/Simulation/Systems/SimulationRunner.cs) — batch orchestration,
  kind dispatch (+ sim-4 `ProgressionRate` branch).
- [`ISimOutcomeEvaluator.cs`](../../../Core/Modules/Simulation/Systems/ISimOutcomeEvaluator.cs) /
  [`SimOutcomeEvaluator.cs`](../../../Core/Modules/Simulation/Systems/SimOutcomeEvaluator.cs) — `Evaluate`
  (combat) + `EvaluateProgressionRate` (sim-4).
- [`SimulationReport.cs`](../../../Core/Modules/Simulation/SimulationReport.cs) — `SimVerdict`,
  `ProgressionTrackResult`/`ProgressionRateResult` (sim-4), `SimulationReport`.
- [`DistributionStats.cs`](../../../Core/Systems/Statistics/DistributionStats.cs) (moved to `Core/Systems/Statistics/` in PT-3; shared with the playtest sweep).
- [`ISimReportWriter.cs`](../../../Core/Modules/Simulation/Systems/ISimReportWriter.cs) /
  [`SimReportWriter.cs`](../../../Core/Modules/Simulation/Systems/SimReportWriter.cs) /
  [`SimReportJson.cs`](../../../Core/Modules/Simulation/Systems/SimReportJson.cs) (sim-3, shared serializer options).
- [`ISimReportReader.cs`](../../../Core/Modules/Simulation/Systems/ISimReportReader.cs) /
  [`SimReportReader.cs`](../../../Core/Modules/Simulation/Systems/SimReportReader.cs) — sim-3, `List`/`Read`.
- [`SimulationOptions.cs`](../../../Core/Modules/Simulation/SimulationOptions.cs) — `Simulation:ReportDirectory`,
  `Simulation:ScenarioDirectory` (sim-3).
- [`SimulationModule.cs`](../../../Core/Modules/Simulation/SimulationModule.cs) — registered from
  `Server/CompositionRoot.Register` (not `Program.cs`), so `Hedron.Web` resolves `ISimulationRunner`
  directly (sim-3).
- [`Server/SimulateRunMode.cs`](../../../Server/SimulateRunMode.cs) — the CLI Initiator; console summary
  branches on `ProgressionRate` vs `Combat` (sim-4).
- [`Hedron.Web/Services/SimulationRunService.cs`](../../../Hedron.Web/Services/SimulationRunService.cs) /
  [`BaselineSweep.cs`](../../../Hedron.Web/Services/BaselineSweep.cs) /
  [`SimulationPrefill.cs`](../../../Hedron.Web/Services/SimulationPrefill.cs) (+ sim-4 `TicksPerKillFrom`) /
  [`ProgressionSettingsForm.cs`](../../../Hedron.Web/Services/ProgressionSettingsForm.cs) (sim-4) — sim-3, the
  editor's background-run registry + scenario/prefill/settings-form composers (this engine's second caller,
  alongside the CLI).
- [`Hedron.Web/Components/Pages/Simulation.razor`](../../../Hedron.Web/Components/Pages/Simulation.razor) —
  sim-3, the editor page; kind switch + progression fields + report payload rendering added sim-4.
- [`Hedron.Web/Components/Shared/CombatantSideEditor.razor`](../../../Hedron.Web/Components/Shared/CombatantSideEditor.razor) —
  sim-3, the reusable side-composer; `ShowPolicy` parameter added sim-4 (hidden for `ProgressionRate`, which
  never chooses actions).

## Considerations

- **Determinism (INV-26):** every chance path flows through a per-run `SeededRandom` derived by
  `SimSeeds.DeriveRunSeed`; no wall-clock reaches a run outcome (`IClock` only stamps the report's
  `GeneratedAt`). Parallel sweeps share no `IRandom`/`EntityService` across worlds.
- **Persistence:** none. Sandbox entities never carry `PersistentEntity`, there is no `SaveEntityAsync`
  call site in the module (INV-22 by absence), and the whole `EntityService` is discarded per run.
- **`SimulationReport`'s collection fields break record equality.** `Scenario.Sides` and `Verdicts`
  are lists/arrays; the compiler-generated `Equals` compares them by reference, not value. Tests that
  need "are these two reports the same" compare the scalar/`DistributionStats` fields and the
  verdicts' content directly — see `SimulationRunnerTests.AssertReportsEquivalent`.
- **Tier reaches combat; tuning is open:** until combat-effective-scores the tier baseline had no
  combat effect (the real gaps were the derived scores' raw-`Body` base and combatants spawning at the
  raw max — not the death check). Now `AscensionEffectContributor`'s `Body`/`HpMax` fold raises
  attack, defense and starting HP, and the promoted one-band-higher CI invariant passes the standards'
  65% floor (pinned 197/3 at seed 2026, N 200; it was 106/94). The *magnitude* of the tier step is
  Phase 6 tier tuning, along with the oracle's projection asymmetry (it projects the baseline onto
  `Body`/`HpMax` but not the derived scores). The sandbox executor reconciles pools after regen each
  tick, mirroring the live `PoolReconcileTickHandler`. See
  [`../../roadmap/backlog.md`](../../roadmap/backlog.md#-ascension-tier-tuning-and-the-tier-projection-gap).
- **Scenario YAML storage:** `SimScenarioStore` reads, lists and writes through the shared
  `YamlDefinitionDirectory` (`Core/Systems/Definitions/`, help-topics WP1), keeping its own mapping
  and validation. **Acknowledged debt (carried from the seed):** the sandbox
  factory deliberately mirrors, rather than shares, the `Hedron.Tests` harness composition —
  unification is shape-for-later on a real ≥3 duplication signal.
- **Acknowledged debt (sim-4):** `SimulationReport`'s combat scalar fields (`SideAWins`, `TicksToKill`,
  …) sit vestigial-but-harmless on a progression-rate report (empty defaults); `SimulationRunner.Run`'s
  kind dispatch is a plain two-way branch, not a strategy interface (rule-of-three — two kinds don't
  justify the seam yet). Both are recorded triggers, not oversights: a **third** scenario kind is the
  point to refactor the envelope into per-kind payload sections (`SchemaVersion` 2) and land an
  executor-strategy seam in the runner, together, in the same slice.
- **Progression-rate expectation tolerances (sim-4, deferred):** `EvaluateProgressionRate`'s second
  verdict is permanently skipped — no designer has ever stated a kills-to-improvement expectation, so
  none is invented here. See
  [`../../roadmap/backlog.md`](../../roadmap/backlog.md) "Progression-rate expectation tolerances" for
  the promotion trigger.
- **Background execution in `Hedron.Web` (sim-3, watch item):** `SimulationRunService` is the web
  host's first background-job pattern (queue/progress/cancel over a long-running call). It is
  deliberately sim-specific, not a generic web-job framework — see
  [`../../architecture/08-blazor.md`](../../architecture/08-blazor.md) "Background tooling jobs" for
  the shape and the named promotion trigger (a second long-running editor job generalizes it).

## Extensibility

- **New XP event sources beyond combat kills (sim-4 forward note)** — the progression-rate executor's
  kill-event loop generalizes to a modeled-event-source list on `ProgressionSettings`; because it
  always calls the real `IProgressionSystem` seam, award/anti-grind/threshold changes inside
  Progression sweep correctly with zero sim changes. Alignment trigger: when Progression's ≥3-source
  advancement-rule table lands, repoint the sweep's event model at the same `XpSource`/rule vocabulary
  in the same slice. See [`../../roadmap/backlog.md`](../../roadmap/backlog.md) "Progression-rate sweep
  — event-source generalization" for the full forward map (time-to-tier targets, non-combat domains).
- **N-vs-N combat** is additive data (`ScenarioSide.Combatants` is already a list); it activates when
  the combat model supports multi-opponent state (`CombatStateComponent` is single-opponent today).
- **A live-player-snapshot combatant source** is a fourth `CombatantSourceKind` — deferred, not
  built.
- **Template/instance conformance (sim-5)** reuses `IItemPowerProjectionSystem`/`IMobPowerProjectionSystem`
  and this engine's validated target ranges; nothing here needs to change for it to land.
- **A real `IAISystem` policy adapter** binds behind `ISimCombatantPolicy` without touching the
  executor or runner (already backlogged).

## Related

- Feature: [`simulation.md`](simulation.md)
- [`power-budget-system.md`](../progression/power-budget-system.md) — the sim-1 standards registry
  this engine's reference builds and combat verdicts read; the tier-baseline contributor referenced in
  the calibration-gap note above.
- [`../progression/progression-system.md`](../progression/progression-system.md) — the
  `IProgressionSystem` seam the sim-4 progression-rate executor sweeps directly.
- Reference catalogs: [`systems.md`](../../reference/systems.md).
- The `prog-4` balance-simulator program (five sub-slices, `sim-1`–`sim-5`, all shipped) this engine
  is `sim-2`/`sim-3`/`sim-4` of; `sim-5` (template conformance tooling) lives in
  [`power-budget-system.md`](../progression/power-budget-system.md).
- [`../../roadmap/completed/simulation-engine-core.md`](../../roadmap/completed/simulation-engine-core.md) ·
  [`../../roadmap/completed/simulation-editor-integration.md`](../../roadmap/completed/simulation-editor-integration.md) ·
  [`../../roadmap/completed/progression-rate-scenarios.md`](../../roadmap/completed/progression-rate-scenarios.md) —
  as-built history and decisions for sim-2, sim-3, and sim-4.
- [`../../architecture/08-blazor.md`](../../architecture/08-blazor.md) — the background-tooling-job
  shape sim-3's `SimulationRunService` introduced.
- [`../../architecture/checklist.md`](../../architecture/checklist.md) — INV-2, INV-5, INV-10, INV-12
  (named sandbox-world nuance), INV-19, INV-22 (by absence), INV-25/26.
