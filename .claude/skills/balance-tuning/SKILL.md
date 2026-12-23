---
name: balance-tuning
description: Use when changing any balance number or balance-affecting mechanic — tuning oracle weights/bands, progression curves, combat/regen/economy constants, the balance-standards document, or when a slice adds a new power source, a new tunable knob, or content that must land in a (Tier, Band) cell. Covers where every knob lives, how a contribution enters the power model, and validating a change with a simulation sweep. Invoke for any deliberate balance change or when adding mechanics/content the balance system must account for.
---

# Balance Tuning

Balance in Hedron is one loop: **author → observe (power oracle) → validate (sim) → correct
(conformance) → check (CI)**. This skill is how you change a balance number — or extend the
model when a new mechanic must feed it — without the model drifting.

> **Status.** Ships with slice `prog-5` of the Progression & Balance program (as-built history:
> [`docs/roadmap/completed/balance-doc-layer.md`](../../../docs/roadmap/completed/balance-doc-layer.md)).
> A separate `run-simulation` skill was deliberately **not** built. Agents **may** launch
> playtest runs and the sweeps they need, and report; every tuning, content or code change a
> finding implies is decided by a human ([Agent autonomy](../../../docs/design/balance.md#agent-autonomy),
> amending the 2026-07-17 ruling). The validation recipe below is the path for that change.

**Authoritative:** [`docs/design/balance.md`](../../../docs/design/balance.md) (the knob catalog —
where every number lives) · [`docs/design/power-model.md`](../../../docs/design/power-model.md)
(snapshot-only extensibility rule) · [`power-budget-system.md`](../../../docs/features/progression/power-budget-system.md)
· [`simulation.md`](../../../docs/features/simulation/simulation.md) ·
[checklist](../../../docs/architecture/checklist.md) (INV-2 core-tier oracle, INV-18 content
tooling, INV-25/26 tests + determinism) · [config categories](../../../docs/architecture/05-configuration.md).

## First: find the knob's home

Look it up in the [knob catalog](../../../docs/design/balance.md#knob-catalog). The home decides
the change mechanics:

| Home | Change mechanics |
|---|---|
| **Balance-standards document** (path from `Balance:StandardsPath`, `content/world/balance/standards.yaml` from the base configuration (it states only `playtestExpectations`, so every other value is the compiled default; edit it by hand, because the Standards page saves every value) — oracle weights/bands, the contribution ladder (`tunables.contributionLadder`, one fraction per contribution kind — today `item`, the full gear set's share of a band), the gear budget's slot units (`gearSlotUnits`), the power scales' offsets (`tunables.scaleOffsets` — `mob` is the calibrated hunting offset), the hunting ladder (`huntingLadder`, per-rung win-rate targets), reference builds (derived from the tunables per cell unless a cell overrides them), tolerances; saving one commits the world's standards and is itself a balance-tuning change; the world's sim scenarios live in `content/world/sim/`) | Edit via the Blazor Standards page (`/standards`) or the YAML directly; structural validation refuses bad shapes; **restart-to-apply**. Keep the `AscensionConstants`/`CharacterDefaultsOptions` mirrors in sync or the load-time drift warning fires |
| **Category-3 constants** (`ProgressionConstants`, `AscensionConstants`, `CombatConstants` (the hit die, hit threshold and damage floors), `RegenerationSystem.RegenAmount`) | Edit the constant in the same commit as any dependent change; these are compiled — promotion to data happens only at a real OD-2 need |
| **`ProgressionConstants.GlobalXpScalar`** (prog-6) | The **macro** progression knob — multiplies every award from every source inside `ProgressionSystem`, so `2.0` exactly doubles progression speed. Reach for this to move overall pacing, not to fix one source |
| **`ProgressionConstants.Rules`** — the advancement table (prog-6) | One `AdvancementRule` per `XpSource`: `BaseAwardMin`/`Max`, `BaseChance`, `ChanceDecayPerImprovement`, `SourceScale`, `StaticTracks`, `AdvancementEligibility`. Read through `IAdvancementRuleRegistry`. Compiled precisely *because* these are golden-pinned; promotion to YAML needs the pinning contract reworked first. **`BaseChance`/`ChanceDecayPerImprovement` is the use rows' rate-slowing curve** (the per-step XP cost is flat; the *cumulative* threshold grows), composing with anti-grind on opponent-bearing rows — move one at a time |
| **Relative-power rung boundaries** (`ProgressionConstants.Relative*FloorRung`, balance-calibration) | The `consider` / `power` danger-label boundaries — **rungs, not ratios**: even ≥ 1, dangerous ≥ 2, deadly ≥ 3 on the rung distance (band steps + `ScaleOffset(Mob)` for a mob), so a label means a hunting-ladder outcome. Don't tune these; adopt the mob offset (`scaleOffsets`) instead and every label follows. The *trivial* boundary **is** `AntiGrindFloorRatio` (a ratio) — moving the floor moves both the label and anti-grind; never add a second constant. Fixtures: `RelativePowerSystemTests`, `GameWorldLadderTests`; spot-check real mobs with `power <mob>`'s relation line |
| **Per-ability `XpScale` / `XpAttributeTrack`** (`AbilityRegistry`, prog-6) | Compiled rows; inspect with `defs ability <id>`. `XpAttributeTrack` is opt-in — an ability naming none grants rank only and no attribute power. A YAML/editor pipeline is [backlogged](../../../docs/roadmap/backlog.md) |
| **Per-mob `XpScale`** (prog-6) | `setmob <blueprintId> xpscale <value>` / YAML `xpScale:` / the Blazor `MobEditor` field. Non-negative; `0` makes that mob's kills award nothing |
| **Settings** (`CharacterDefaults:`, `Shop:`, `Death:`, `Heartbeat:`) | `appsettings.json`; already recompile-free |
| **Authored content** (item/mob stats, tier/band tags, ability definitions, loot ranges) | `setitem`/`setmob`/Blazor editors/YAML — normal content authoring (INV-18 tooling already exists) |

## Recipe: tune a number

1. Change it in its home (table above). Never copy a balance number into a second home (INV-27).
2. **Validate at scale if outcomes shift** (see validation recipe): combat-affecting → a combat
   scenario at the affected cell(s); progression-affecting → a `progressionRate` scenario.

   > ⚠️ **The `progressionRate` scenario currently models kill events only.** As of `prog-6` the
   > advancement table has three rows, but `ProgressionScenarioExecutor` still exercises
   > `AwardCombatExperience` exclusively — so a change to the **`AbilityUse` or `DamageTaken`**
   > rows, or to a per-ability `XpScale`, **will not move a golden and cannot be swept**. That is a
   > known blind spot, not a clean bill of health: those rows feed *attribute* tracks, which do
   > grant power. Those two rows also carry **anti-grind** now (applied when the trigger names an
   > opponent — the offensive ability target, or the attacker), and the kill-only sweep does
   > **not** validate that either. Until the sweep is generalized onto the `XpSource` vocabulary
   > ([backlog](../../../docs/roadmap/backlog.md) · [balance.md Known gaps](../../../docs/design/balance.md)),
   > tune those rows conservatively and say in the plan that the change is unvalidated.
3. **Re-run the sweep.** `SimulationInvariantTests` (`Hedron.Tests/Simulation/`) still pins some
   win rates and kills-to-improvement exactly at fixed seeds. Replace a pin your change moved with a
   relationship (a higher band wins more often), or delete it; a test going red you didn't expect
   means the change did more than intended.
4. If the change alters what the balance catalog says (a new knob, a moved home, a changed
   default worth noting), update [`balance.md`](../../../docs/design/balance.md) in the same PR.

## Recipe: a new mechanic that affects power

When a slice adds abilities, attributes, pools, gear mechanics, buffs — anything that changes how
strong an entity effectively is:

1. **Never teach the oracle the domain concept.** Apply the
   [power-model rule](../../../docs/design/power-model.md): (a) a stat-like quantity becomes a
   new `ScoreId` with a weight in the standards document, or (b) the owning module computes its
   own estimated contribution and callers sum it into the snapshot.
2. Route the live-gameplay side through the existing contribute-on-read seam
   (`IEffectContributor`, INV-24) — precedents: equipment, progression, ascension.
3. Give the new quantity a weight (even 0) in the standards document so designers can tune its
   balance contribution without recompiling.
4. If sim combatants should exercise it, extend the reference builds (standards document) and, if
   needed, the `ISimCombatantFactory`/policy seams — never fork a second combat model.

## Recipe: land content in a cell

1. Author the item/mob with a `Tier` + `Band`; watch the live readout in the Blazor editor (or
   `power`/`powerband` in-game). A **mob** reads whole-block power and its (Tier, Band) cell; an
   **item** reads its **contribution** — its own power with no tier baseline, in band steps
   (`+66 power (+0.08 band)`) — and its cell on the item contribution ladder at its **slot share**
   (a main hand is a quarter of a full set at the default slot units, a ring an eightieth).
2. Off-target? The design target is `IPowerBudgetSystem.TargetRange(tier, band, PowerScale.Mob)` for a
   mob (the mob scale — the character window lowered by the hunting offset) and
   `IPowerBudgetSystem.ContributionRange(ContributionKind.Item, tier, band, GearBudget.Share(slots))`
   for an item (the editor's "build toward" range; `powerband`'s `item set:` column is the full
   set's). Or let the Integrity page's conformance **preview/apply** scale the stat vector to the cell.

## Recipe: the gear budget (gap slice 5d)

- **The rule.** A full in-cell gear set carries `ContributionLadder[Item]` band steps per band level
  (`0.5`: half of each band's growth; progression and skills supply the rest, matching the reference
  ladder's 50/50 mix). One item gets its slots' units over a full set's (`gearSlotUnits`, 8 at the
  defaults: weapons and body armor heaviest, accessories least). The share comes from
  `GearBudget.Share` — never compute it locally (INV-19).
- **What to tune.** To make gear matter more or less overall, move the fraction; to shift power
  between slots, move the slot units. Widening bands does nothing here — rungs are fractions of a
  band step.
- **Checking it.** `simulate --calibrate` prints a **gear set** row (the anchor's reference wearing
  one in-cell shop item per slot) measured against the set's budget. A single item's budget is below
  the sweep's noise floor, so judge the set, not each item.
- **Granularity is guarded.** Since gap slice 5e (combat stat scale, ×20), +1 Defense fits every
  armor slot's band-1 rung, a main hand holds +1/+2/+3 attack power, and an accessory holds +1 of
  a light score. `GearGranularityTests` fails if a recalibration breaks that. If it does, the
  weights and the scale are in conflict: escalate, don't loosen the test.
3. After bulk content changes, run the band-drift audit (Integrity page) — it doubles as a
   "content per cell" census.

## Recipe: calibrate and adopt (gap slice 5d)

The oracle's numbers are **measured**, not guessed. To re-derive them after a mechanic change
(spells giving Mind a combat effect, a new stat, a stat-scale change like gap slice 5e's ×20):

1. **Calibrate on the game world**: `dotnet run --project Server -- simulate
   --calibrate --anchor 0,1 --seed 42 --iterations 400`. Record seed and N in the commit.
2. **Adopt weights** — the *implied* column (raw implied weights × the normalization factor, so the
   tracked scores keep their sum and `BandStep` holds). A score with **no measurable effect** goes
   to 0. Compiled defaults (`PowerBudgetTunables.Default`) for shipped numbers; the Standards page
   writes the world's committed standards file instead. Adoption moves the absolute anchors (`Estimate` of the base build), never
   `BandStep`, band widths or the item rung.
3. **Re-run until it converges** — each implied weight within rounding of its configured one
   (normalization makes adopted weights a fixed point; at most 3 rounds, then stop and ask).
4. **Adopt the mob offset** *h* (`scaleOffsets.mob`, rounded to 0.05) from the converged run. The
   `consider` labels follow it with no constant change.
5. **Re-fit content**: mobs onto the mob-scale cell (`conform`/Integrity, then iterate `simulate
   --all` until every hunt passes its rung); `GameWorldLadderTests` and `GameWorldConformanceTests`
   are the guards.
6. **Re-run the sweep**, and replace each exact shipped-number pin it moved (sim pins, the standards
   characterization golden, label fixtures) with a relationship, or delete it. Mechanism tests run on `TestTunables.Frozen` (pinned at the pre-5e scale: `BandStep` 40, the old reference) and don't move.

## Recipe: validate with a simulation sweep

- **Headless:** `dotnet run --project Server -- simulate --scenario <path> [--seed <n>]` — runs a
  `ScenarioDefinition` YAML, writes the JSON report, prints a summary.
- **Interactive:** the Blazor Simulation page composes/saves/launches scenarios and browses the
  same reports; `MobEditor`/`ItemEditor` "Simulate vs reference" and the Standards page's
  "Re-run baseline sweep" prefill common cases.
- Combat scenarios grade by pairing: a reference (or celled inline build) vs a mob grades on the
  standards' **hunting ladder** (the rung for the mob's band offset — `huntingLadder` verdicts;
  `simulate --all` prints the per-cell summary); a reference vs a reference keeps the **honesty
  check** (equal-cell / one-band-higher tolerances). Progression-rate scenarios report
  kills-to-improvement (descriptive until a tolerance is authored — see backlog).
- **Playtest expectations:** an edit to `playtestExpectations` (or a change the new-player path
  feels) re-runs the relevant playtest scenario —
  `dotnet run --project Server -- playtest --scenario <path>` — and reads its verdicts; the game world's
  hub smoke (`content/world/playtest/hub-smoke.yaml`) and the acceptance session (`acceptance.yaml`) are the Tier 7 goldens. Agents may launch
  and report; a human decides any change (R27, unchanged). Reading verdicts and re-pinning: the **playtest-coverage** skill.
- `simulate --calibrate [--anchor T,B]` measures each score's implied weight, the hunting offset,
  in-cell item steps and the gear set against a weight-independent yardstick — advisory; adopt per row on the
  Standards page (WP3), then re-run the sweep.
- **Ability rounds.** Each living combatant swings every round, and its policy may add at most one
  ability on top. Abilities resolve first, then effects and cooldowns advance by
  `Heartbeat:IntervalMs`, then the swings. A kit only matters under a policy that uses it
  (`melee-only` never does).
- **Regeneration caveat.** Simulated fighters regenerate mid-fight, which live ones don't, so long
  fights and pool-limited abilities read high. Don't price an ability until that is fixed
  ([backlog](../../../docs/roadmap/backlog.md)).
- Determinism: identical scenario + seed + heartbeat interval ⇒ identical report; sweep comparisons
  are apples-to-apples only at the same seed and iteration count.

## Guardrails

- **The oracle stays snapshot-only** (INV-2 / power-model rule). If a tuning task tempts you to
  inject a service or domain type into `PowerBudgetSystem`, the design is wrong — route the
  contribution through the snapshot.
- **Wholes vs. parts.** Classify a *part* (an item; later an ability's estimated contribution)
  with `MeasureContribution(kind, part, share)` on its contribution ladder, never `Estimate(part, tier)` —
  the character scale floors every realistic part to (0,1) and adds a tier baseline that isn't the
  part's power. Wholes come in two scales: a character on the character scale, a mob on the
  **mob scale** (`TargetRange(t, b, PowerScale.Mob)`, *h* band steps below) — classify a mob there. An architecture guard scans for item projections fed to `Estimate(`.
- **One number, one home** (INV-27). The two deliberate mirrors (standards ↔ `AscensionConstants`
  / `CharacterDefaultsOptions`) are guarded by load-time drift warnings — change both sides.
- **Curve shape discipline:** progression slows via the *threshold* curve, never by curving the
  power step — see [`edit-progression-system`](../edit-progression-system/SKILL.md) for anything
  touching XP sources/tracks/curves (that skill owns progression mechanics; this one owns the
  numbers-and-validation loop).
- **Audit and conformance are advisory** — never wire band-drift into a build/CI gate on authored
  content in general; the one deliberate CI use is the committed game-world fixture
  (`GameWorldConformanceTests.Band_drift_audit_is_clean`), which keeps every shipped mob and item in-cell, with no allow-list. Variance
  within tolerance is expected content texture.
- **Tier reaches combat, but its step is untuned:** since combat-effective-scores combat reads
  effective `Body` and the effective `HpMax` cap, so the Ascension baseline (and every `Body`/`HpMax`
  modifier) changes fights. Any slice touching `StatSystem`'s derivations, `AscensionConstants`, the
  oracle's tier projection, or the win-rate tolerances must consult the "Ascension tier tuning"
  backlog entry first — the pinned one-band-higher test encodes today's *measured* outcome, not a
  design target. Combat-input changes move `SimulationInvariantTests` values: compare before and
  after sweeps that include ability-kit combatants.
- **Chance/time in systems resolve through `IRandom`/`IClock`** (INV-26) — sim determinism
  depends on it.

## Related

- [`balance.md`](../../../docs/design/balance.md) — the knob catalog + maintenance contract.
- [`power-model.md`](../../../docs/design/power-model.md) — how power inputs extend.
- [`edit-progression-system`](../edit-progression-system/SKILL.md) — progression mechanics
  (sources, tracks, rule-table promotion).
- [`power-budget-system.md`](../../../docs/features/progression/power-budget-system.md) ·
  [`simulation.md`](../../../docs/features/simulation/simulation.md) — the systems this skill drives.
- [`add-tests`](../add-tests/SKILL.md) — for the invariant tests and any new seams' coverage.
