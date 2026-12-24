# Power-budget system

> The core-tier, generic power-budget oracle: weighted-sum power estimation, a two-axis Tier×Band
> classification, the inverse target-range query, the designer-editable standards registry that
> backs its tunables, and the consumers that read it (admin inspectors, the Blazor editor readout,
> the bulk drift audit, the relative-power read behind `consider` and anti-grind).
> **Authoring checkpoint:** slice prog-3 (one-axis), revised prog-3b (Tier×Band), tunables promoted
> to injected data + the balance-standards registry sim-1, the template conformance fitter sim-5,
> the item contribution ladder (wholes vs. parts) power-contribution-budget.
> Living document.

## What it is / does

**Core-tier** (INV-2). `PowerBudgetSystem` is a pure function taking exactly one constructor
dependency — the plain-data `PowerBudgetTunables` record, never a service or domain type (see
[`../../design/power-model.md`](../../design/power-model.md)): given a `PowerSnapshot`
(`ScoreId → int`, gathered by the caller — never an entity id, never an internal `IStatSystem`
call), it computes a weighted-sum power scalar and classifies it into a `PowerBand` (Tier×Band)
cell. It never touches the event bus or persistence (INV-5), and it imports no
`Core/Modules/<Feature>/` domain type — the load-bearing property that lets one function serve
every consumer without becoming a hub of domain knowledge. `PowerBudgetTunables` is composed by
the host from the **balance-standards registry** (sim-1) — a designer-editable YAML document with
compiled defaults as fallback — not hand-rolled per caller.

## How it works

**The snapshot input is what keeps the oracle core-generic and singular.** `IPowerBudgetSystem`
takes a `PowerSnapshot`, not an entity id, so callers gather scores *first* and hand in plain data:

- the shared relative-power read (`IRelativePowerSystem`, Progression module) reads
  `IStatSystem.Get` per score for a **live** entity (domain-tier orchestration — folds
  gear/abilities/progression/tier) for `power <self>`/`<mob>`, `consider`, and anti-grind;
- the `power <item>` inspector, `ItemEditor`, `IBalanceAuditSystem`, the conformance fitter and
  the simulation prefill all read through the shared `IItemPowerProjectionSystem` seam (template or
  live `ItemDataComponent`, both keyed on `StatBonuses`) and measure the result as a
  **contribution** (see "Wholes vs. parts" below); `MobEditor` and the audit read mob templates
  through `IMobPowerProjectionSystem`;
- anti-grind no longer builds its own snapshot: `ProgressionSystem` takes a caller-supplied
  effective-power ratio from the relative-power read (see below).

Because the snapshot is generic data, INV-2 is satisfied structurally (the oracle imports no
domain module) and INV-19 is satisfied by construction (one function, many call sites, no drift).

**Power = weighted sum over a full table.** `Estimate(snapshot, tier)` is
`Σ (weight[score] × snapshot[score])` over `PowerBudgetTunables.Weights` — a full
`ScoreId → weight` table where combat-relevant scores (`Body`, `HpMax`, `AttackPower`, `Defense`)
carry meaningful positive weights and pools/current-value scores carry light-or-zero weights.
When `tier` is positive, it adds `weight[score] × (TierBaselineStep × tier)` for each of
`PowerBudgetTunables.TrackedScores` — the same additive baseline `AscensionEffectContributor`
folds into `IStatSystem.Get`, so a self/mob snapshot (which already includes the baseline via the
contributor) omits the tier argument, while an item/mob snapshot from *authored* data (no live
baseline) supplies its authored `Tier` as the tier argument to project "if this were built for
tier N." **This algorithm and signature are untouched by the prog-3b revision** — only the
classification/inverse surface below changed.

### Tier×Band classification (prog-3b) — Tier is mechanical, Band is descriptive

Tier grants power; Band only describes it. **Tier** (0–`MaxTier`) is the Ascension scalar that
confers the additive baseline through `AscensionEffectContributor` — a real mechanical input to
`IStatSystem.Get`. **Band** (1–3, low/mid/high) is a pure classification device, a
Challenge-Rating-style label answering "where in this tier does this build sit?" It grants no
power, feeds no contributor, and gates nothing mechanically.

`Classify(power)` returns a `PowerBand(Tier, Band)`:

- **Tier** is derived exactly as before: the highest tier whose anchor
  (`Estimate(ReferenceBaseScores, tier: N) − BandSpan`) is at or below `power`, floored to tier 0.
  The `BandSpan` overlap is retained **only** as this tier-boundary hysteresis — a maxed
  lower-tier build reaching into the next tier before formally ascending.
- **Band** then buckets the position *within* that tier's power span into thirds (low/mid/high,
  `BandsPerTier = 3`), partitioning — not overlapping — since Band is purely descriptive and
  intra-tier overlap would only make classification ambiguous with no semantic payoff. A power
  still inside the tier-boundary overlap (below the tier's own reference power) floors to band 1.
  Computed `Band` is never `0` — that value is exclusively the authored "unbanded" sentinel.

`TargetRange(tier, band)` is the inverse: given a cell, it returns the `PowerRange(MinPower,
MaxPower)` a designer should build toward. Bands partition cleanly — band 3's `MaxPower` abuts the
next tier's band-1 `MinPower` — so the ~21-cell table (7 tiers × 3 bands) has strictly increasing
floors end to end. The oracle never inverts the weighted sum back to a stat block; a designer
converges an actual build by iterating in the editor, whose readout already shows computed
power/band live. Stat-block synthesis from a target range is procedural-generation scope, not
built here.

### Two scales for wholes, and the reference ladder (balance-calibration)

A **whole** is judged on a **power scale** (`PowerScale`): `Classify(power, scale)` and
`TargetRange(tier, band, scale)`. `Character` is the reference scale (offset 0). `Mob` sits
`ScaleOffset(Mob)` band steps **below** it — the calibrated **hunting offset** *h* (1.7 at the
compiled defaults, `tunables.scaleOffsets` in the standards): a mob authored at (t, b) is the prey
the (t, b) reference character beats about 85% of the time (the hunting ladder's in-cell rung), not
its mirror. `ScaleShift(scale)` is the offset in power (`h × BandStep`, rounded), so a mob cell is
the character cell shifted down by it; `BandStep` and the band widths are the same on both scales.
The drift audit, the readouts and the conformance fitter classify a mob on the mob scale; the zero-
drift definition is unchanged (`Classify(power, scale) == (tier, band)`). Labels read the same
offset (`RelativePowerSystem`'s rung distance).

The **reference ladder** (`ReferenceLadder.Derive`) is what "the (t, b) reference character" is:
the tier's base build plus `(b − 1)` band steps of bonuses split across `ReferenceStepMix` (half
gear scores, half combat tracks — the same 50/50 the gear budget uses), so each band's reference
sits on its cell floor. A standards cell may override it; otherwise it is derived from the
tunables, and so moves with adopted weights.

**Calibration fixes the numbers** (`simulate --calibrate`, the Standards page's adopt rows): the
weights are measured against a weight-independent yardstick (+67 on every tracked score, ≈ 1.00 band step), then
normalized so the tracked sum — which *defines* `BandStep` — is kept. Adopting weights therefore
leaves `BandStep`, band widths and the item rung unchanged, but moves the absolute anchors (the
cell floors are `Estimate` of the base build, which reprices with the weights). The compiled
weights are calibrated on DevWorld (seed 42, N 400) at the combat stat scale (gap slice 5e): Body 10,
HpMax 2, AttackPower 33, Defense 18; Mind/Spirit/Attunement 0 until spells give them a combat effect.

**The calibrated weights are scale-invariant; only the absolute anchors move.** Under a uniform
stat rescale (gap slice 5e, ×20) every score's per-point effect shrinks by the same factor, and
calibration normalizes to the tracked sum, so the weights come back unchanged within noise.
Re-running calibration after a rescale is therefore the outcome-neutrality check: a weight that
shifts points at a number that was missed or scaled wrongly. What moves are `TierBaselineStep`,
`BandSpan`, `BandStep` (40 → 800), `ReferenceBaseScores` and every cell floor. Nothing measured
in band steps moves: the ladder fractions, `gearSlotUnits`, *h*, the hunting ladder and the labels.
The payoff is that an item's integer bonus shrinks against its slot rung by exactly the factor.

### Wholes vs. parts — the contribution ladder (power-contribution-budget)

`Estimate`/`Classify` judge a **whole** stat block — a character or a mob — on its scale. A
**part** — an item's own bonuses, and later an ability's estimated contribution (power-model
rule (b)) — is not a whole: a fresh Tier-0 character is 10200 power and the Tier-0 character bands
run 10200–12600, while a +1 attack-power club is 33. Classifying a part on the whole-character scale floors
every realistic item to (0,1) whatever its tag (and adding its authored tier's 2400-per-tier
baseline counts power the item doesn't have), which blinded the drift audit on gear and made the
fitter inflate a (0,2) item toward a whole character's power. So a part is measured as a **contribution**: the power it
**adds** to a build. Because the oracle is a linear weighted sum, that delta is exactly the part's
own weighted bonuses with **no tier baseline**. The authored tier selects *which cell's range the
part is judged against*; it isn't extra power.

- **`MeasureContribution(kind, part, share) → ContributionReading(Power, BandSteps, Cell)`** — one call
  returns the contribution, the same value in **band steps** (`Power / BandStep()`; one band step =
  `TierSpan / BandsPerTier`, 800 power at the defaults) and its ladder cell, so no consumer
  re-derives either. It takes **no tier argument by design** — "a part carries no tier baseline" is
  a property of the signature, not a convention each caller must remember (the old bug was exactly
  a caller passing `item.Tier`). Band steps are the shared yardstick across stats, gear and (later)
  abilities: `+66 power (+0.08 band)` reads at a glance as "how much this moves a character".
- **One ladder per contribution kind, priced by share.** Cell *k* (by `GlobalBandIndex`,
  tier-major across the whole table) covers `[k·w·s·step, (k+1)·w·s·step)`, where
  `w = PowerBudgetTunables.ContributionLadder[kind]` is that kind's **ladder fraction** — the share
  of a band step the kind's **whole budget** is worth per band level — and `s` is the part's
  **share** of that whole, a caller-supplied plain number like `tier`. Classifying is
  `k = floor(delta / rung)` → `CellAt(k)`, monotonic end to end; the inverse
  `ContributionRange(kind, tier, band, share)` is the "build toward" target the editor shows.
  `share` is required on both, so the compiler lists every caller; it must be a positive finite
  number (`PowerBudgetMath.SharedRung` is its one validity check).
- **The gear budget (gap slice 5d, decisions 22–24).** For items the whole budget is a **full gear
  set**, and `w = 0.5` means a full in-cell set carries half of each band's growth — progression and
  skills the other half, matching the reference ladder's 50/50 `ReferenceStepMix`. One item's share
  is its slots' **units** over a full set's (`GearBudget.Share`, from the standards document's
  `gearSlotUnits`: main hand 2, chest 1.5, off hand 1, the six other armor slots 0.5, the five
  accessory slots 0.1 — 8 units in all). At the defaults the full-set rung is 400 power: a main hand
  is priced on a 100-power rung (`(0,1)` 0–100, `(0,2)` 100–200), a chest on 75, a ring on 5; an item
  with no worn slot reads on the full-set rung (share 1). Because rungs are fractions of a band
  step, widening bands doesn't loosen this — gear always carries the same share of each band, so a
  character can fill and upgrade slots several times within a band. Integer stats fit these rungs
  since gap slice 5e (combat stat scale, ×20): +1 Defense (18) fits every armor slot's band-1 rung,
  a main hand holds +1/+2/+3 attack power (33/66/99) within band 1, and an accessory holds +1 HP
  (2) — `GearGranularityTests` is the ratchet that keeps a recalibration from breaking this. `ContributionKind` is a plain data key — `Item` today; abilities join as a second
  key with their own fraction — and slots never reach the oracle, only the share (INV-2).
- **Range and classification can't disagree.** A fractional fraction gives a non-integer rung
  (e.g. 13.2), so `ContributionRange` derives its bounds from the classifier itself (start at
  `ceil(k·rung)`, nudge until the classifier agrees): for every integer power, `p ∈ [Min, Max) ⇔
  ClassifyContribution(p) == (tier, band)`, and `Max` abuts the next cell's `Min` — the same
  half-open convention `TargetRange` uses.
- **Clamping.** A negative contribution (cursed gear) floors to (0,1) but keeps its negative band
  steps, so the readout still shows the penalty; a contribution past the top rung clamps to
  (`MaxTier`, `BandsPerTier`), mirroring `Classify`. Computed `Band` is never 0.
- **Fail-fast, never a divide-by-zero.** A kind missing from the ladder or a rung that isn't a
  positive finite number throws `ArgumentOutOfRangeException` (`PowerBudgetMath.LadderRung` is the
  one home for the rung and that rule); the standards store rejects a non-positive/non-finite
  fraction, an unknown kind and a `BandStep() ≤ 0` as structural errors, so none reaches a live oracle.
- **One home for the band step.** `PowerBudgetTunables.BandStep()` replaced three hand-rolled
  `thirdStep` divisions (`TargetRange`, the within-tier band classifier, the store's `BandSpan`
  check); `CellAt(index)` is the clamped inverse of `GlobalBandIndex`. A source-scan guard
  (`Band_step_is_computed_only_in_PowerBudgetTunables`) keeps every `/`/`%` by `BandsPerTier` there.
- **Whole-block meaning is untouched.** `Estimate`/`Classify`/`TargetRange`/`BandAnchor` keep their
  signatures and results; mob, character and live-entity readouts are unchanged (mob readouts
  deliberately don't show band steps — a mob's position within its cell is a different quantity).
  An architecture guard (`No_item_snapshot_is_estimated_on_the_character_scale`) fails any item
  projection fed to `Estimate(` in `Core/` or `Hedron.Web/`.

### The oracle's tunables are injected plain data — mirror-checking moved to the domain-tier store (sim-1)

Before sim-1, `PowerBudgetConstants.ReferenceBaseScores` mirrored `CharacterDefaultsOptions`
(`Core/Modules/Account/`) and `PowerBudgetConstants.MaxTier`/`TierBaselineStep`/`TrackedScores`
mirrored `AscensionConstants` (`Core/Modules/Ascension/`) as co-located constants, with the sync
discipline enforced only by a doc comment. **Sim-1 promotes the whole constant class to
`PowerBudgetTunables`** — a plain-data record composed by `BalanceInspectionModule` from the
**balance-standards registry** (`IBalanceStandardsRegistry`, backed by a YAML document with
compiled defaults as fallback) and passed into `PowerBudgetSystem`'s single constructor parameter.
This is the one permitted constructor input under the snapshot-only principle — data, not a
service, so the oracle still imports no `Core/Modules/<Feature>/` domain type beyond the
allowlisted `Stats` (`ScoreId`), and the architecture-guard reflection check
(`ArchitectureGuardTests.PowerBudgetSystem_has_no_domain_module_dependency`) now asserts exactly
that shape: one ctor param of type `PowerBudgetTunables`, and no `Core/Modules/<Feature>/` import
across the oracle's six files (`PowerBudgetSystem`, `IPowerBudgetSystem`, `PowerBudgetTunables`,
`PowerSnapshot`, `PowerBand`, `PowerRange`) other than `Hedron.Core.Modules.Stats`.

**Mirror-sync becomes load-time validation, not a comment discipline.** The domain-tier
`BalanceStandardsStore` (which may legally import `Ascension`/`Account`, unlike the core-tier
oracle) compares the loaded document's `MaxTier`/`TierBaselineStep`/`TrackedScores` against
`AscensionConstants` and `ReferenceBaseScores` against `CharacterDefaultsOptions` (plus the base
`AttackPower = Body/2`/`Defense = Body/4` derivations) on every `Load()`/`SaveAsync()`, returning
one warning per drifted field — logged by the DI factory, never silently absorbed. The prog-3b
recalibration moved the **non-mirror** knobs (`Weights`, `BandSpan`, `BandsPerTier`); sim-1 leaves
the mirrored fields' *values* untouched (still locked to the real gameplay constants) but changes
*where* they live and *how* drift is caught. See [`../../design/power-model.md`](../../design/power-model.md)
for the amended extensibility rule and the [balance-standards-registry](../../roadmap/completed/balance-standards-registry.md)
history for the promotion itself.

**The document also carries the playtest expectations (PT-2).** A `playtestExpectations` section —
`global` metric thresholds and per-(tier, band) `bands` rows, each a `{ min?, max? }` window over a
`PlaytestMetricId` — is what the playtest grader judges a run's player-experience metrics against.
The oracle never reads it; `IBalanceStandardsRegistry.PlaytestExpectations` exposes it
(`PlaytestExpectations.Empty` when absent — no compiled defaults, an unstated metric grades nothing).
The store validates it structurally (a bound stated, finite, `min ≤ max`, known metric in the right
section, band rows in range and unique) and omits an empty section on save, so a document without it
round-trips unchanged. The Standards page edits it in its own section, mapped through
`Hedron.Web/Services/StandardsForm` so a cell edit never drops it. See
[playtest run](../playtest/playtest-run.md#standards-source) for which file a run grades against.

### Consumers, one function each (INV-19)

1. **`power [target]` / `powerband [tier]`** (`Core/Modules/BalanceInspection/Commands/`,
   admin/designer-gated like `defs`) — an in-game spot-check. `power` resolves a runtime-in-world
   target (self, item in inventory/room, or mob in room) to a snapshot and prints the computed
   power + `(Tier, Band)`, echoing the authored `(Tier, Band)` for a tagged target. Live targets
   (self, mob) are measured through `IRelativePowerSystem.GetEffectivePower`; a mob target adds a
   `vs you` relation line — the ratio, band steps and the label `consider` would show the admin — the
   designer's in-game check of the label rung boundaries. An item target reads through
   `IItemPowerReadoutSystem` in the contribution form (`Contribution : +66 power (+0.08 band)`,
   `Item cell : 0/1`). `powerband` lists every `(Tier, Band)` cell's target range (~21 rows), or
   just one tier's three, each with the cell's `item set:` contribution range (a full gear set, share 1).
2. **The Blazor `ItemEditor`/`MobEditor` readout** — the **primary designer observability
   surface**. Each renders one domain-tier readout composition: `IMobPowerReadoutSystem` (computed
   power and `(Tier, Band)`, shared with the authoring API's power endpoint) and
   `IItemPowerReadoutSystem` (the item's contribution and band steps, its item cell, and the
   authored cell's "build toward" `ContributionRange` — shared with `power <item>`). Both flag a
   mismatch when the authored/computed band-index drift exceeds
   `IBalanceStandardsRegistry.BandDriftTolerance`; the drift arithmetic lives in the tested readout
   systems, not in Razor. (`power <item>` keeps the admin readout's exact-match `MISMATCH` rule,
   the same split the mob surfaces have.)
3. **`IBalanceAuditSystem.Audit()`** (`Core/Modules/BalanceInspection/Systems/`) — the bulk sweep
   consumed by the Blazor Integrity page: enumerates every item/mob template, projects and
   classifies each — a mob as a whole block, an item on the item contribution ladder — and returns
   every content past the drift tolerance plus one bucket count by computed `(Tier, Band)` (items at
   their contribution cell, mobs at their whole-block cell: the cell is the shared vocabulary) — a
   free "how much content exists at power level X" report. Soft and advisory for authored content; its one CI use is the committed game-world fixture `GameWorldConformanceTests.Band_drift_audit_is_clean`, B1 WP1 / gap slice 5d), which keeps every shipped mob and item in-cell with no allow-list (gap slice 5e cleared the B1 item debt) — never a reload gate. Authored `Band = 0` (unbanded) is excluded from the
   drift list but still bucketed. The Integrity page also shows a **sibling check that is not this
   audit**: out-of-designation placements ([area designation](../world/area-model.md#area-designation)).
   That check compares authored tags with the area's designation and never calls the oracle, so the
   two checks are independent: a mis-tagged and misplaced mob appears in both.
4. **`IRelativePowerSystem`** (`Core/Modules/Progression/Systems/`, domain tier) — the shared
   live-entity read: snapshots every score through `IStatSystem.Get`, calls `Estimate` with
   `tier = MobDataComponent.Tier` (mobs) or 0 (players, whose tier is contributor-folded), and
   divides target ÷ subject into a ratio, reads the band-step and rung distance, and returns a
   five-way label. It serves `power`'s live readout,
   the player-facing `consider` danger read, and the anti-grind gather in `AdvancementHandler` and
   the sandbox's `ProgressionScenarioExecutor` — so all three measure an entity the same way. It
   replaced `ProgressionSystem`'s former raw-attribute estimate, which `ProgressionSystem` no longer
   has (nor its oracle dependency). See [`relative-power-system.md`](relative-power-system.md).
5. **`ITemplateConformanceSystem`** (sim-5, `Core/Modules/BalanceInspection/Systems/`) — the fitter
   the Blazor Integrity page drives to correct what `IBalanceAuditSystem` flags. See "Template
   conformance (sim-5)" below.

The player-facing `consider` danger-gauge is **live** through consumer 4: it compares the two
`Estimate` results and maps them to a coarse diegetic label (no raw numbers) — *trivial* by the
ratio, the rest by rung distance (`BandSteps` + `ScaleOffset`) — using only this oracle's public
reads. The label rule lives on the relative-power read, not here.

### Template conformance (sim-5) — scaling toward a target, not synthesis

`ITemplateConformanceSystem` (`Core/Modules/BalanceInspection/Systems/`) is the fifth consumer, and
closes the loop `IBalanceAuditSystem.Audit()` opens: given a template the audit flagged, it **scales
the template's existing stat vector** — items: `StatBonuses` magnitudes; mobs: `Mind`/`Body`/
`Spirit`/`Attunement`/`MaxHp`/`MaxMana`/`MaxStamina`/`MaxAstra` (exactly the fields the item/mob
projection seams read; derived `AttackPower`/`Defense` follow scaled `Body` through the real
projection) — until it re-classifies inside `TargetRange(authoredTier, authoredBand)`. It never
invents a stat block from a target range; that remains procedural-generation scope. This is why
ratio preservation is the natural policy: the designer's authored *shape* (a glass-cannon mob, a
defense-heavy item) survives, only its *magnitude* conforms.

**The oracle is the only source of target math.** The scale/verify/correct loop is generic over a
per-kind *measure* and tier term: a **mob** uses `Estimate`(…, tier)/`Classify` against
`TargetRange` with its tier baseline as the tier term; an **item** uses `MeasureContribution(Item, …)`
against `ContributionRange(Item, …)` with tier term 0 (`PowerBefore`/`PowerAfter` are contributions,
labelled so on the Integrity page). For a mob, the fitter calls `Estimate`/`Classify`/
`TargetRange` and exploits `Estimate`'s documented weighted-sum linearity to compute a closed-form
scale factor toward the target cell's **midpoint** — `k = (targetMid − tierTerm) / variablePower`,
where `tierTerm = Estimate(emptySnapshot, tier)` and `variablePower = Estimate(currentSnapshot, 0)`
— rounds each field half-away-from-zero, then **verifies with the real projection seam** (never a
hand-rolled snapshot) and, if the rounded result still misses the target cell, nudges the field
with the largest *measured* per-unit power contribution (probed via the real seam, not a raw
`PowerBudgetTunables.Weights` lookup — this is what makes the correction sensitive to a mob's
`Body`-driven derived-field nonlinearity) by ±1, re-verifies, and caps at 8 iterations. A future
oracle change degrades this to more correction steps, never to silent drift. "Classifies inside the
target range" is `Classify(power, scale) == (tier, band)` — on the **mob scale** for a mob, the
contribution ladder for an item — the same zero-drift definition the audit uses,
not raw `PowerRange` containment (the two diverge exactly at `Classify`'s documented
tier-boundary-overlap and below-every-anchor fallbacks).

**Preview and apply both re-derive the fit from disk**, never trusting a stale in-memory result:
`Preview`/`ApplyAsync` both call `IContentDefinitionCatalog.Load` fresh. This resolves the
audit-vs-disk staleness the flagged set inherits (the audit reads the boot-time `ITemplateRegistry`;
the fitter reads current disk) — a stale flagged row triggers a no-op (`AlreadyInRange`) at worst,
never a stale overwrite. `ApplyAsync` writes only a `Fitted` outcome, through the identical
`IContentDefinitionCatalog.SaveAsync` validate-then-write, warn-but-allow path the offline editors
use; `AlreadyInRange`/`NotFittable` write nothing. `PreviewFlagged`/`ApplyFlaggedAsync` loop the
single-template path over the audit's flagged set — one code path for single and bulk (INV-19).

**INV-21 posture.** Conformance mutates the **template definition only** — YAML in, YAML out. Unlike
`setitem`/`setmob` (which mutate a *live* entity and mirror to YAML), the fitter starts and ends at
the template; live entities re-apply from it on the existing `reload`/respawn step, so "update both
template and entity" is satisfied through that established path, not by touching entities directly.
Player-owned instances are never read or written — bringing already-owned items into conformance
when their blueprint is rebalanced is a **named, deferred INV-21 exception** (an explicit,
admin-triggered, audited "reconform owned instances" sweep, in the same spirit as INV-22's named
boundary saves), tracked in
[`../../roadmap/backlog.md`](../../roadmap/backlog.md#-player-owned-instance-reconform-sweep-deferred-from-the-balance-simulator-program-prog-4) —
nothing here builds toward it.

The Blazor Integrity page is the initiating surface: per-row **Preview fit**/**Apply** plus bulk
**Preview all flagged**/**Apply all flagged**, with an "applied — pending reload" row state pointing
at the existing Apply-to-live page (the same restart/reload-to-apply model sim-1's Standards page
uses). No event is published anywhere in this leg (INV-5) — the page consumes the returned records
directly.

## Interface

- [`IPowerBudgetSystem.cs`](../../../Core/Systems/IPowerBudgetSystem.cs) —
  `Estimate(PowerSnapshot, int tier = 0)`, `Classify(int power, PowerScale) → PowerBand`,
  `TargetRange(int tier, int band, PowerScale) → PowerRange`, `BandSteps(int power)`,
  `ScaleOffset(PowerScale)`, `BandAnchor(int tier)`,
  `MeasureContribution(ContributionKind, PowerSnapshot part, double share) → ContributionReading`,
  `ContributionRange(ContributionKind, int tier, int band, double share) → PowerRange`. Publishes nothing; takes
  exactly one constructor dependency, `PowerBudgetTunables`. The formulas are pure statics in
  [`PowerBudgetMath.cs`](../../../Core/Systems/PowerBudgetMath.cs) (also `ClassifyContribution`,
  `BandSteps`, `LadderRung`), which the Standards page previews unsaved tunables through.
- [`PowerBudgetTunables.cs`](../../../Core/Systems/PowerBudgetTunables.cs) — the plain-data record:
  `Weights`, `BandSpan`, `BandsPerTier`, `ReferenceBaseScores`, `MaxTier`, `TierBaselineStep`,
  `TrackedScores`, `ContributionLadder` (optional; `null` → `DefaultContributionLadder`
  `{ Item: 0.5 }`), `ScaleOffsets` (optional; `null` → `DefaultScaleOffsets`
  `{ Character: 0, Mob: 1.7 }`), plus `ScaleShift(scale)`, `GlobalBandIndex(tier, band)`, `CellAt(index)`, `TierSpan()` and
  `BandStep()`; `Default` is the compiled fallback. Replaces the former `PowerBudgetConstants`.
- [`ContributionKind.cs`](../../../Core/Systems/ContributionKind.cs) /
  [`ContributionReading.cs`](../../../Core/Systems/ContributionReading.cs) — the contribution-ladder
  key (`Item`) and the `(Power, BandSteps, Cell)` measure result.
- [`IItemPowerReadoutSystem.cs`](../../../Core/Modules/BalanceInspection/Systems/IItemPowerReadoutSystem.cs) /
  [`IMobPowerReadoutSystem.cs`](../../../Core/Modules/BalanceInspection/Systems/IMobPowerReadoutSystem.cs) —
  the per-definition readout compositions the editors (and `power <item>` / the authoring API)
  render.
- [`PowerSnapshot.cs`](../../../Core/Systems/PowerSnapshot.cs) — the `ScoreId → int` input wrapper.
- [`PowerBand.cs`](../../../Core/Systems/PowerBand.cs) /
  [`PowerRange.cs`](../../../Core/Systems/PowerRange.cs) — the two-axis result types.
- [`IItemPowerProjectionSystem.cs`](../../../Core/Modules/Items/Systems/IItemPowerProjectionSystem.cs) /
  [`IMobPowerProjectionSystem.cs`](../../../Core/Modules/Mobs/Systems/IMobPowerProjectionSystem.cs) —
  the shared template/component → `PowerSnapshot` seams.
- [`IBalanceAuditSystem.cs`](../../../Core/Modules/BalanceInspection/Systems/IBalanceAuditSystem.cs) /
  [`BalanceAuditReport.cs`](../../../Core/Modules/BalanceInspection/BalanceAuditReport.cs) —
  the bulk drift sweep and its report shape; tolerance/index math now sourced from
  `PowerBudgetTunables`/`IBalanceStandardsRegistry` (constructor-injected), not a standalone
  constants class.
- [`IBalanceStandardsStore.cs`](../../../Core/Modules/BalanceInspection/Standards/IBalanceStandardsStore.cs) /
  [`BalanceStandardsStore.cs`](../../../Core/Modules/BalanceInspection/Standards/BalanceStandardsStore.cs) /
  [`IBalanceStandardsRegistry.cs`](../../../Core/Modules/BalanceInspection/Standards/IBalanceStandardsRegistry.cs) /
  [`BalanceStandardsRegistry.cs`](../../../Core/Modules/BalanceInspection/Standards/BalanceStandardsRegistry.cs) /
  [`BalanceStandardsDocument.cs`](../../../Core/Modules/BalanceInspection/Standards/BalanceStandardsDocument.cs) /
  [`BalanceStandardsDefaults.cs`](../../../Core/Modules/BalanceInspection/Standards/BalanceStandardsDefaults.cs) —
  the sim-1 standards registry: YAML load/validate/save (store), the dense-filled (Tier, Band)
  table + `Tunables`/`BandDriftTolerance`/`OutcomesFor`/`ReferenceSnapshot` (registry), and the
  document/defaults data shapes.
- [`BalanceOptions.cs`](../../../Core/Modules/BalanceInspection/BalanceOptions.cs) —
  `Balance:StandardsPath` (Category 1 config key, default `data/balance/standards.yaml`).
- [`ITemplateConformanceSystem.cs`](../../../Core/Modules/BalanceInspection/Systems/ITemplateConformanceSystem.cs) /
  [`TemplateConformanceSystem.cs`](../../../Core/Modules/BalanceInspection/Systems/TemplateConformanceSystem.cs) —
  the sim-5 fitter: `Preview`/`PreviewFlagged`/`ApplyAsync`/`ApplyFlaggedAsync`. Ctor-shape
  guard-tested to exactly six seams: `IContentDefinitionCatalog`, `IPowerBudgetSystem`,
  `IItemPowerProjectionSystem`, `IMobPowerProjectionSystem`, `IBalanceAuditSystem` and the immutable
  `GearBudget` (an item fits to its slot-share range).
- [`ConformanceReport.cs`](../../../Core/Modules/BalanceInspection/ConformanceReport.cs) —
  `ConformancePreview`/`ConformanceFieldChange`/`ConformanceApplyResult`/`ConformanceBulkResult`/
  `ConformanceStatus`/`ConformanceNotFittableReason`, mirroring `BalanceAuditReport.cs`'s placement.
- [`BalanceInspectionModule.cs`](../../../Core/Modules/BalanceInspection/BalanceInspectionModule.cs) —
  registers the standards store/registry (load-once factory, warning logging), projects
  `PowerBudgetTunables` from the registry, then the oracle, the audit system, the conformance
  fitter, and the two inspector commands; called from `Server/CompositionRoot.Register` (not
  `Program.cs`) so `Hedron.Web` can resolve them for the editor readout, the Standards page, and the
  Integrity page.

## Considerations

- **Slot classes and abilities (power-contribution-budget):** gear has **one** contribution range
  per cell today; per-slot-class budgets are a backlogged extra ladder key
  ([`../../roadmap/backlog.md`](../../roadmap/backlog.md)), and ability power joins as a second
  `ContributionKind` with its own fraction when it lands.
- **Determinism (INV-26):** the power math is a pure weighted sum with no chance or wall-clock —
  no `IRandom`/`IClock` seam needed, stated explicitly and checked by a golden-number test.
- **Persistence:** the oracle, inspectors, and audit perform no persistence; `setitem`/`setmob`
  `tier`/`band` are world-content admin commands (YAML write only, no `SaveEntityAsync`), matching
  every existing `setitem`/`setmob` branch. The standards document is likewise YAML-side only —
  no SQLite, no entities. The sim-5 conformance fitter is the same: `IContentDefinitionCatalog.SaveAsync`
  only, never `EntityService`/`PersistentEntity`/`SaveEntityAsync` (guard-tested via the fitter's
  pinned ctor shape, see above).
- **Registration:** `BalanceInspectionModule.AddBalanceInspectionModule` — see Interface above.
- **Restart-to-apply (sim-1):** the oracle's ctor-injection means a saved standards edit takes
  effect on the **next host start**, not immediately — both hosts' `RegistryValidationBootstrap`
  eagerly resolves `IBalanceStandardsRegistry` at boot (fail-fast on structural violations); the
  Standards page states the restart requirement. Live-reload is a backlog entry, not built here.
- **Acknowledged debt:** a headless/admin bulk-audit command is deferred (the Blazor Integrity report is the primary
  surface; `Audit()` being one shared method makes a later command a thin caller). The standards
  store's YAML I/O now runs on the shared definition store (`Core/Systems/Definitions/`,
  help-topics WP1); its mapping, validation and warnings stay in the store.
- **Shipped consumer (sim-2):** the [simulation engine](../simulation/simulation-engine.md) reads
  `ReferenceSnapshot`/`OutcomesFor` as its default combatants and expected-outcome oracle. It
  surfaced a calibration gap — the tier baseline had no effect on combat — whose *mechanism*
  combat-effective-scores fixed (combat now reads effective `Body` and the effective `HpMax` cap).
  What remains is tier *tuning* plus one projection asymmetry: the oracle projects the tier baseline
  onto the tracked scores (`Body`/`HpMax`) but not onto the `AttackPower`/`Defense` that effective
  `Body` now raises ([`../../roadmap/backlog.md`](../../roadmap/backlog.md#-ascension-tier-tuning-and-the-tier-projection-gap)).

## Related

- [`../../design/power-model.md`](../../design/power-model.md) — the named snapshot-only
  extensibility principle this oracle follows (amended sim-1 to permit the single injected
  `PowerBudgetTunables` record), distinct from `gameplay-model.md` §6's effect-`Power`.
- Flow: [flow-31 — Progression journey](../../architecture/flows/flow-31-progression-award.md) —
  the anti-grind gather's trigger path (through the relative-power read). [flow-01 — Server startup](../../architecture/flows/flow-01-server-startup.md) —
  the standards-load boot step (sim-1). [flow-29 — Content-tooling journey](../../architecture/flows/flow-29-bulk-content-generation.md) —
  the Standards page's offline-edit leg (sim-1). No dedicated flow file for `power`/`powerband`/the
  audit themselves — they plug into the existing
  [flow-03 command journey](../../architecture/flows/flow-03-player-command-lifecycle.md).
- Reference catalogs: [`systems.md`](../../reference/systems.md), [`commands.md`](../../reference/commands.md),
  [`components.md`](../../reference/components.md) (`ItemDataComponent`/`MobDataComponent` `Tier`/`Band`).
- [`relative-power-system.md`](relative-power-system.md) — the live-entity read that consumes this
  oracle for `power`, `consider` and anti-grind. [`progression-system.md`](progression-system.md) —
  what the anti-grind ratio does to an award, and the DI-cycle guard precedent.
- [`ascension-system.md`](ascension-system.md) — the tier baseline and mob `Tier`/`Band` tags this
  oracle's tiers are derived from and item tags mirror.
- [`../../architecture/05-configuration.md`](../../architecture/05-configuration.md) — OD-2,
  resolved for the power-budget/balance-standards family by sim-1.
- [`../admin-authoring/content-authoring.md`](../admin-authoring/content-authoring.md) — the
  Standards page alongside the catalog-backed editors it mirrors in posture (validate-then-write,
  refuse-vs-warn, atomic write) without sharing its machinery.
- [`../../architecture/checklist.md`](../../architecture/checklist.md) — INV-2 (core-tier, single
  plain-data ctor input permitted), INV-18 (sim-1's standards YAML ships with the Standards page in
  the same slice), INV-19 (framework at ≥3 consumers), INV-24 (contribute-on-read, unaffected by
  this oracle since it never registers as an `IEffectContributor`).
- [`../../roadmap/completed/power-budget-inspector.md`](../../roadmap/completed/power-budget-inspector.md) —
  the one-axis slice-3 history, including the INV-2 deviation the code-review gate caught.
- [`../../roadmap/completed/power-model-revision.md`](../../roadmap/completed/power-model-revision.md) —
  the prog-3b Tier×Band revision history.
- [`../../roadmap/completed/balance-standards-registry.md`](../../roadmap/completed/balance-standards-registry.md) —
  the sim-1 tunables-as-injected-data promotion + standards registry history.
- [`../../roadmap/completed/power-contribution-budget.md`](../../roadmap/completed/power-contribution-budget.md) —
  the gap-slice-5c contribution-ladder history (wholes vs. parts, provisional item fraction).
- [`../../roadmap/completed/conformance-tooling.md`](../../roadmap/completed/conformance-tooling.md) —
  the sim-5 template-conformance-fitter history and design decisions; the final sub-slice of the
  `prog-4` balance-simulator program (now fully shipped).
- [flow-29 — Content-tooling journey](../../architecture/flows/flow-29-bulk-content-generation.md)
  B3 — the conformance fitter's Integrity-page preview/apply leg.
