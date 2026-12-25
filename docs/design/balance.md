# Balance — Catalog & Maintenance Guide

> The balance reference for Hedron: what "balanced" means mechanically, **where every tunable
> number lives**, which surfaces observe balance, and the workflow that keeps the balance system
> current as content and mechanics expand. Companion to [`power-model.md`](power-model.md) (the
> oracle's extensibility rule) — that doc says how power *inputs* may be added; this doc says
> where the *numbers* live and how tuning happens. Shipped as slice `prog-5` of the
> [Progression & Balance program](../roadmap/completed/balance-doc-layer.md).
>
> Day-to-day tuning work goes through the [`balance-tuning`](../../.claude/skills/balance-tuning/SKILL.md)
> skill, which operationalizes this catalog into recipes. This doc is the reference; the skill is
> the how-to.

## The model in one screen

Balance in Hedron is anchored to one shared vocabulary and one oracle:

- **Power** — a heuristic scalar computed by [`IPowerBudgetSystem.Estimate`](../features/progression/power-budget-system.md)
  (`Core/Systems/PowerBudgetSystem.cs`): a weighted sum over a caller-supplied `ScoreId → magnitude`
  snapshot plus an additive per-tier baseline. Snapshot-only by rule — see [`power-model.md`](power-model.md).
- **Tier × Band** — `Classify(power)` maps a power scalar onto **Tier 0–6** (character-wide,
  Ascension-gated, mechanical) × **Band 1–3** (low/mid/high within a tier, descriptive). The
  inverse `TargetRange(tier, band)` gives the authored power range for forward design. A *part*
  (an item; later an ability) is measured as a **contribution** — its own power, no tier
  baseline, in band steps — on a per-kind contribution ladder priced by the part's **share** of
  its kind's whole budget (an item's slot units over a full gear set's); the inverse
  `ContributionRange(kind, tier, band, share)` is its design target.
- **Standards** — the designer-authored expected values: reference builds per (Tier, Band),
  outcome tolerances, drift tolerance, and the oracle's tunables, all in the YAML
  balance-standards document (see catalog below).
- **Validation** — the [simulation engine](../features/simulation/simulation.md) runs
  deterministic batch scenarios (combat outcomes, progression rates) and grades results against
  the standards; a thin subset of derived invariants is CI-pinned in `Hedron.Tests/Simulation/`.
- **Correction** — the band-drift audit (`IBalanceAuditSystem`) flags content whose projected
  power has drifted from its authored (Tier, Band); the conformance fitter
  (`ITemplateConformanceSystem`) scales it back. Both soft/advisory, never a build gate on authored
  content — the one CI use is the committed game-world fixture
  (`GameWorldConformanceTests.Band_drift_audit_is_clean`), which keeps every shipped mob and item in-cell, with no allow-list.

The loop: **author → observe (oracle) → validate (sim) → correct (conformance) → check (CI)**.

## Knob catalog

Every tunable balance number, by home. "Category" is the
[configuration strategy](../architecture/05-configuration.md) bucket: **2** = authored content
data (designer-editable), **3** = system-math constants (compiled, co-located with the owning
system), **settings** = `appsettings.json` options.

### Balance-standards document — Category 2 (the primary tuning surface)

`content/world/balance/standards.yaml` (path via `Balance:StandardsPath`, set by the base configuration;
the committed file states only `playtestExpectations`, so the game world is graded against the compiled
defaults for everything else. Edit it by hand: the Standards page saves every value, which would pin
today's defaults into the file), loaded/validated/saved by
`IBalanceStandardsStore`, served by `IBalanceStandardsRegistry`, authored on the Blazor
**Standards page** (`/standards`). **Restart-to-apply** (composed into the oracle's constructor
once at boot — see [live-reload deferral](../roadmap/backlog.md)). Compiled fallback:
`PowerBudgetTunables.Default` + `BalanceStandardsDefaults`.

| Knob | What it tunes |
|---|---|
| `Weights` (per `ScoreId`) | How much each score contributes to estimated power — the oracle's entire formula. **Measured, not guessed**: the compiled defaults are calibrated on the game world's Band 1–2 content (measured when it was the dev-world; re-measured at the combat stat scale, gap slice 5e — Body 10, HpMax 2, AttackPower 33, Defense 18; Mind/Spirit/Attunement 0 until spells give them a combat effect). Re-derive with `simulate --calibrate` and adopt on the Standards page; the tracked weights (Body, HpMax) set `BandStep`, which adoption preserves |
| `BandSpan` | Width of one band's power range (must stay `< TierSpan / BandsPerTier`) |
| `BandsPerTier` | Sub-bands per tier (3: low/mid/high) |
| `ReferenceBaseScores` | The reference base build bands are derived from (mirrors `CharacterDefaultsOptions` — load-time drift warning) |
| `MaxTier` / `TierBaselineStep` / `TrackedScores` | Mirror of `AscensionConstants` for the oracle's tier math (load-time drift warning) |
| Reference builds per (Tier, Band) | Gear-equivalent stat bonuses + ability-kit field per cell — the sim's canonical combatants. **Derived** from the tunables (`ReferenceLadder`: the tier's base build plus `band − 1` band steps split by `ReferenceStepMix`) unless a cell **overrides** it; an override is frozen against future weight adoptions, so calibration lists overridden cells |
| `ScaleOffsets` (`tunables.scaleOffsets`, per `PowerScale`) | How many band steps below the character scale each whole's scale sits. `character` is always 0; `mob` is the **hunting offset** (1.7, calibrated) — a mob authored at (t, b) is prey the (t, b) reference beats ≈ 85% of the time. The audit, readouts, fitter and `consider` labels all read it; adopt it from `simulate --calibrate` |
| Hunting ladder (`huntingLadder`, per band offset) | The **outcome** a character-vs-mob fight should have, by the mob's band offset from the character's cell: in-cell target 0.85 (window 0.75–0.98), +1 0.5 (0.35–0.65), +2 ≤ 0.2, −1 ≥ 0.95. Grades every reference-vs-mob scenario; the `consider` labels mean these rungs. A window or target that rises with the offset loads with a warning |
| Outcome tolerances | The **oracle honesty check** for character-vs-character runs (equal-cell win-rate window, higher-band win-rate floor) — an engine fact, distinct from the hunting ladder |
| `BandDriftTolerance` | How many bands off authored (Tier, Band) content may project before the audit flags it |
| `ContributionLadder` (`tunables.contributionLadder`, per contribution kind — today `item`) | The share of one band step a kind's **whole budget** is worth per band level — for items, a full gear set: `0.5` means gear carries half of each band's growth (gap slice 5d, decision 22). Sets the whole-budget rung (`w · BandStep()`, 400 power at the defaults); one part classifies on that rung × its share. Must be `> 0`; sparse (an omitted kind inherits its default) |
| `GearSlotUnits` (`gearSlotUnits`, per `WornSlot`) | The gear budget's slot weighting (decision 24): an item's share of a full set is its slots' units over the total. Defaults: main hand 2, chest 1.5, off hand 1, head/legs/feet/hands/arms/waist 0.5, neck/fingers/wrists 0.1 (8 in all). Every slot `> 0`; sparse (an omitted slot inherits its default); an unknown slot is an error |
| Playtest expectations (`playtestExpectations`: `global` metric thresholds, per-(tier, band) `bands` rows) | The **player-experience** outcomes a playtest run is graded against — e.g. `failedCommandRate: { max: 0.25 }`, a band's `lossRate` window. Thresholds only, no compiled defaults: an unstated metric grades nothing. Read from the run's one standards file — the scenario's `standards:`, else `<world>/balance/standards.yaml` ([playtest run](../features/playtest/playtest-run.md#standards-source)) |

### System-math constants — Category 3 (compiled, co-located)

| Home | Knobs | Notes |
|---|---|---|
| `Core/Modules/Progression/ProgressionConstants.cs` | `PowerPerImprovement`, `ThresholdBase`, `ThresholdIncrement`, **`GlobalXpScalar`**, `AntiGrindFloorRatio`, `AntiGrindCap`, `CombatTracks` | The progression curve — see [`progression-system.md`](../features/progression/progression-system.md). `GlobalXpScalar` is the **macro knob**: it multiplies every award from every source, so `2.0` exactly doubles progression speed. `AntiGrindFloorRatio` (0.25) / `AntiGrindCap` (1.5) bound the challenge-gating scale on the opponent ÷ earner **effective**-power ratio, applied to every opponent-bearing row (kill, offensive ability use, damage taken). Some golden numbers are CI-pinned in `SimulationInvariantTests`; when a tuning change would move one, re-run the sweep and replace the pin with a relationship, or delete it |
| `Core/Modules/Progression/ProgressionConstants.cs` — relative-power rung boundaries | `RelativeEvenFloorRung` (1), `RelativeDangerousFloorRung` (2), `RelativeDeadlyFloorRung` (3); the *trivial*/*easy* boundary **is** `AntiGrindFloorRatio` (a ratio) | Inclusive lower bounds on the **rung distance** (band steps target − subject + the target scale's offset) for the danger labels `consider` shows and `power`'s relation line prints, so the labels mean hunting-ladder outcomes: in-cell *easy*, +1 *even*, +2 *dangerous*, +3 *deadly* ([relative-power-system.md](../features/progression/relative-power-system.md)). Integers on purpose — the hunting offset lives only in `scaleOffsets`, so adopting it moves the labels with no constant change. Never add a second "easy floor" constant — *trivial* ⇔ anti-grind-ineligible. Fixtures: `RelativePowerSystemTests` (mob-cell interiors read the ladder labels at any offset), `GameWorldLadderTests` (a fresh character reads every B1 mob *easy*). Check against real mobs in-game with `power <mob>` |
| `Core/Modules/Progression/ProgressionConstants.cs` → `Rules` | Per `XpSource` row: `BaseAwardMin`/`Max`, `BaseChance`, `ChanceDecayPerImprovement`, `SourceScale`, `StaticTracks`, `AdvancementEligibility` | The **advancement table** (prog-6) — one row per wired XP source, read through `IAdvancementRuleRegistry`. `BaseChance` and `ChanceDecayPerImprovement` are the per-action rate-slowing curve (the per-step XP cost is flat; the *cumulative* threshold grows). The `AbilityUse`/`DamageTaken` rows also flag `AppliesAntiGrindPowerRatio`, applied when the trigger names an opponent. Compiled rather than YAML precisely *because* these are golden-pinned; promotion needs the pinning contract reworked first |
| `Core/Modules/Abilities/AbilityRegistry.cs` | Per-ability `XpScale`, `XpAttributeTrack` | Granular progression knobs on the compiled ability rows (prog-6). `XpAttributeTrack` is opt-in: an ability that names none grants **rank only** and adds no attribute power. Inspect via `defs ability <id>`; a YAML/editor pipeline is [backlogged](../roadmap/backlog.md) |
| `Core/Modules/Ascension/AscensionConstants.cs` | `MaxTier`, `TierBaselineStep`, `TrackedScores`, `UnlocksForTier` | The *real gameplay* tier power (the standards document mirrors it for the oracle; keep in sync — drift warns at load). Since combat-effective-scores the baseline reaches combat (effective `Body` → attack/defense, effective `HpMax` → starting/respawn HP); its *magnitude* is untuned (see Known gaps) |
| `Core/Modules/Combat/CombatConstants.cs` | `HitDieSides` (400), `HitThresholdBase` (181), `DamageRollMin` (20), `AbilityStrikeMinDamage` (20) | The stat-unit literals of the round math at the combat stat scale (gap slice 5e): a d400 hit die against `181 + Defense` reproduces the pre-scale d20 hit chance exactly at even Body. Named so the Phase 6 hit/miss redesign replaces constants; `CombatScaleEquivalenceTests` pins the equivalence |
| `Core/Modules/Regeneration/Systems/RegenerationSystem.cs` | `RegenAmount`, `IdleIntervalTicks`, resting multiplier | Deliberately isolated for cheap later promotion ([backlog](../roadmap/backlog.md)) |
| Effect `PowerScaling` specs | Per-effect potency / stack-rank `Power` at apply time | A *different* "Power" from the oracle's — see the distinction in [`power-model.md`](power-model.md#distinct-from-effect-power) |

### Settings — `appsettings.json` options

| Section / class | Balance-relevant knobs |
|---|---|
| `CharacterDefaults:` (`CharacterDefaultsOptions`) | Starting attributes, pools, starting abilities — the Tier-0 baseline the reference build mirrors |
| `Shop:` (`ShopOptions`) | `BuyRatio`, `SellRatio`, `RestockInterval`, `BuyBackRetention`, `DefaultTillSeed` — the economy spread |
| `Death:` (`DeathOptions`) | HP floor, bleed-out pacing |
| `Heartbeat:IntervalMs` | Real-time length of one tick — the time base under regen, cooldowns, combat rounds, restock; also the simulator's round length, so changing it changes simulated ability results |

### Authored content — Category 2 (per-definition, YAML + editors)

Per-item `statBonuses`/`value`/`tier`/`band`, per-mob attributes/`tier`/`band`/**`xpScale`** (the
per-mob kill-experience multiplier, prog-6 — `0` makes a mob award nothing), mob
`CurrencyLoot` ranges, ability definitions (costs, cooldowns, effect magnitudes), shop stock and
till seeds. Authored via `setitem`/`setmob`/YAML/the Blazor editors; each definition's projected
power and cell fit shows in the editor readout as it is edited.

## Observability surfaces

| Surface | What it shows |
|---|---|
| `power` / `powerband` (admin commands) | An entity's/definition's estimated power + Tier×Band; the band anchor table. For a mob, a `vs you` relation line (ratio, band steps, label) — the in-game check of the relative-power rung boundaries. For an item, its contribution in power and band steps plus its item-ladder cell at its slot share; `powerband` rows carry each cell's full-set `item set:` contribution range |
| `consider` (player command) | The relative-power label as a player sees it — descriptive only, no numbers |
| Blazor `ItemEditor` / `MobEditor` readout | Live projected power + cell fit (band-mismatch flag) while authoring; the `ItemEditor` shows the item's contribution (`+66 power (+0.08 band)`), its item cell and the authored cell's "build toward" range |
| Blazor **Integrity** page — band-drift audit | Every item/mob past `BandDriftTolerance`, plus content counts per (Tier, Band); per-row and bulk conformance preview/apply |
| Blazor **Standards** page | The standards document + live derived target-range preview, the item ladder fraction with its derived full-set rung ("one full item set step = 400 power (0.50 band)"), the gear slot units with a main-hand preview line, and each cell's item-set range |
| Blazor **Simulation** page / `simulate` CLI run-mode | Batch scenario runs (combat outcome, progression rate) graded against the standards; JSON report artifacts |
| `progress` (player command) | Per-track XP/improvements — the progression curve as experienced |
| `playtest` CLI run-mode | Bots walk a scenario through the real command pipeline; a JSON + markdown report of player-experience metrics, A-criteria achievements and verdicts against `playtestExpectations` ([playtest run](../features/playtest/playtest-run.md)) |
| `PlaytestWorld` (playtest harness, PT-1) | An isolated, seeded, stepped world that bots drive through the real command pipeline, observing typed JSON narration ([playtest world](../features/playtest/playtest-world.md)); agents may launch runs and report — see [Agent autonomy](#agent-autonomy) |
| `Hedron.Tests/Simulation/` CI invariants | Relationship checks (such as a higher band winning more often), plus older exact pins that stay until a change would move one; they catch balance regressions on every PR |

## Keeping balance current (the maintenance contract)

Balance is a **living featureset**: every slice that adds a mechanic or content either feeds the
model or tunes against it. The rules, each enforced at the normal per-slice gates:

1. **A new power source never changes the oracle.** A new ability family, attribute, pool, or
   gear mechanic folds in per [`power-model.md`](power-model.md): a new `ScoreId` weight, or a
   caller-summed estimated contribution. The advisor/planner ask this question at intake.
2. **New content is authored against a cell.** Give items/mobs a (Tier, Band), check the editor
   readout, and let the audit/conformance loop catch drift. For items the forward-design query is
   `ContributionRange(Item, tier, band, share)` at the item's slot share (a part is judged on the
   item ladder); for mobs `TargetRange(tier, band, Mob)` and for characters
   `TargetRange(tier, band, Character)` is the
   forward-design query (and the seam future procedural generation will consume).
3. **A tuning change re-validates.** Constants and standards edits re-run the relevant
   sim scenario (combat sweep or progression-rate sweep). Replace any exact CI pin they move with a
   relationship, or delete it, in the same commit. Recipes: [`balance-tuning`](../../.claude/skills/balance-tuning/SKILL.md).
4. **New expected outcomes become standards, not constants.** When a designer can state an
   expectation ("a one-band-higher build should win ≥65%"), it belongs in the standards document
   (tolerances), where the sim grades it — not hardcoded in a test. Playtest outcomes are
   graded from the document's `playtestExpectations` the same way.
5. **This catalog stays current.** A slice that adds a tunable knob, a new observability
   surface, or a new standards family adds its row here in the same PR (the balance instance of
   the INV-20 discipline).

### Agent autonomy

**Agents may launch playtest runs and the sweeps they need, and report; every tuning, content or
code change a finding implies is decided by a human.** An agent can create a
`PlaytestWorld`, drive bots, run `simulate` sweeps and write up what it saw, but it never
applies the balance, content or code change a finding suggests without a human decision.
This amends the 2026-07-17 "agents never run sweeps" ruling
([`completed/balance-doc-layer.md`](../roadmap/completed/balance-doc-layer.md)) per playtest
program R27 (2026-10). The validation recipe in
[`balance-tuning`](../../.claude/skills/balance-tuning/SKILL.md) stays the path for a
deliberate, human-decided change.

## Pacing target (provisional)

Stated by the maintainer 2026-12-21, before there is enough content for graded playtime limits:

- Tier 0 takes about **10 hours** of play.
- A character fights Band 3 creatures with some comfort no sooner than **5–6 hours** in.

The progression curve (`PowerPerImprovement`, `ThresholdIncrement`) was set against this with a
melee-only scripted bot; it runs a little slow on purpose, leaving room for gear and skills to
shorten it. Baseline when it was set (scripted grind, median of 8 seeds, resting to full): the Band 3
hill bear read *Easy* after about 5.7 hours and power reached the next tier's floor after about
12.5 hours. No gate checks it. Revisit it when significant content, new XP sources or crafting land.

Two things the curve does not account for:

- A `Body` improvement also raises derived attack and defense, so it moves the oracle further than
  its score step. The same holds for the ascension step (below).
- Early fights are less forgiving than under a steeper curve, because improvements arrive as smaller
  steps.

## Known gaps (tracked in [`backlog.md`](../roadmap/backlog.md))

- **Ascension tier step is untuned** *(mechanism fixed by combat-effective-scores)* — the baseline
  now reaches combat, and one tier up wins ~99–100% of reference-build fights (the one-band-higher CI
  test passes the 65% floor; equal tier-2 fights end in ~15 ticks instead of ~44, both sweep figures
  measured before simulated fighters stopped regenerating mid-fight). The step's
  magnitude, and the oracle's projection asymmetry (it projects the baseline onto `Body`/`HpMax` but
  not onto the `AttackPower`/`Defense` that effective `Body` now raises — also why a sandbox tier-1
  combatant reads stronger than a live tier-1 mob), are Phase 6 tier tuning. Tier-0 content is
  unaffected.
- **The `progressionRate` sim is blind to use-based accrual** *(prog-6, stated at ship)* — the
  ability-use and damage-taken rules feed **attribute** tracks, which do grant power through
  `ProgressionEffectContributor`, but `ProgressionScenarioExecutor` exercises
  `AwardCombatExperience` exclusively. No golden moved when prog-6 shipped, and that is because
  the sim cannot see the new sources — **not** because they are power-neutral. Bounded by
  deliberately conservative defaults (low `BaseChance`, meaningful `ChanceDecayPerImprovement`) so
  the unvalidated rate is a slow drift rather than a step change. Since relative-power-consider
  the same two rows also carry **anti-grind** when they name an opponent — a conservative change
  (it can only lower their awards) that the kill-only sweep likewise cannot validate. The rule
  table now gives the generalization a vocabulary to point at; see the backlog entry.
- ***Trivial* is unreachable in Tier 0 at the 0.25 floor** *(relative-power-consider, resolved
  decision 11)* — a B1 mob (mob-scale (0,1) midpoint 9240 power) reads *trivial* only once the player reaches
  about 9240 / 0.25 ≈ 36960 power, above even the T6 reference (24600). So in Phase 5 anti-grind scales an
  outgrown kill down but never zeroes it, and `consider` never shows *trivial* in Tier 0. Retune the
  floor at balance closure (R24–R25), alongside slice 5b (combat reads effective scores).
- **Progression-rate expectation tolerances unpromoted** — the sim's progression-rate verdict is
  descriptive-only until a designer states a kills-to-improvement expectation.
- **Live standards reload** — Standards-page edits are restart-to-apply.
- **Mob projection-vs-spawn attribute defaulting divergence** — an authored-zero attribute
  projects weaker than it spawns.
- **Balance-reviewer agent** — a stretch backstop that would sweep balance-affecting diffs with
  sim runs; build when balance regressions from expansion become a recurring cost.

## Related

- [`power-model.md`](power-model.md) — the snapshot-only extensibility rule for power inputs.
- [`../features/progression/power-budget-system.md`](../features/progression/power-budget-system.md) —
  the oracle, standards registry, audit, and conformance fitter designs.
- [`../features/progression/progression.md`](../features/progression/progression.md) ·
  [`../features/simulation/simulation.md`](../features/simulation/simulation.md) — the features
  this catalog spans.
- [`../architecture/05-configuration.md`](../architecture/05-configuration.md) — the category
  model and the OD-2 promotion trigger (constants → data when recompile-free iteration is real).
- [`balance-tuning`](../../.claude/skills/balance-tuning/SKILL.md) ·
  [`edit-progression-system`](../../.claude/skills/edit-progression-system/SKILL.md) — the
  operational skills.
