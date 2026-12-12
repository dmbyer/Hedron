# Power contribution budget (Phase 5 gap slice 5c, R30)

- **Status:** planned — **framing seed** (architecture-advisor intake 2026-11-04, reframed 2026-12-12). **Blocking:** the Phase 5 content drops are parked until this ships (resolved decision 4). Next: `/new-plan` → spec gate → build → code gate, then the B1 drop resumes.
- **Actors:**
  - Designer/administrator: reads an item's (and later an ability's) contribution and cell in the ItemEditor, `power <item>`, the Integrity audit and the conformance fitter.
  - System: the band-drift audit and the dev-world CI guard (`BandDriftAuditIsClean`).
- **Module:** the power oracle (`Core/Systems/PowerBudget*`, core tier) and its tunables; the consumers in `Core/Modules/BalanceInspection/` (`BalanceAuditSystem`, `TemplateConformanceSystem.FitItem`, `PowerCommand`) and `Hedron.Web` (`ItemEditor` readout, `SimulationPrefill.ForItem`, the Standards page). Exact API placement is the planner's, under the seam decisions below.

**Description.** The power oracle judges an **item** by classifying the item's own stat bonuses on the **whole-character** power scale:
- A fresh Tier-0 character is 386 power, and the Tier-0 bands are 386–425 / 426–465 / 466–505.
- A +2 attack-power sword is 16 power, and a +1 defense vest is 8.
- Anything below a tier's reference power floors to Band 1, so **every realistic item reads (0,1)**, whatever it's tagged. That includes Tier ≥ 1 items: their authored tier adds a 120-per-tier character baseline, which isn't the item's power.

The result:
- **Readouts can't size gear:** the ItemEditor readout and `power <item>` show every item as (0,1).
- **The drift audit is blind on items.** (0,1) tags are trivially "exact". (0,2) tags drift 1, which is inside tolerance but flagged as a mismatch in the readout. (0,3) and Tier ≥ 1 tags drift ≥ 2 and are flagged, which fails the dev-world CI guard and **blocks the B3 drop**.
- **The fitter inflates items.** Asked to fit a (0,2) item, the conformance fitter would grow it to about 426 power (≈ +53 attack power).

This slice makes items measured as **contributions**, on one mechanism that skills/spells will reuse. It also deliberately **ships the mechanism only, with provisional numbers**: calibrating the weights and setting outcome-defined band targets is gap slice 5d ([`balance-calibration`](balance-calibration.md)), which re-sets this slice's knob as a balance-tuning change, with no code.

Found by the Phase 5 B1 drop's checkpoint-1 derivation ([phase-5-content-drops.md](phase-5-content-drops.md#blocking-finding-power-contribution-budget)).

## Design notes

*(Durable rationale; survives into the shipped feature docs.)*

- **Mechanism vs. consequence.** The defect is in the *measurement*: which scale a partial contribution is classified on. It isn't in the audit, the fitter or the readouts that consume it. The fix belongs at the classification seam they share, so all five consumers change together (INV-19). A per-consumer fix would let two surfaces disagree.
- **Wholes vs. parts.** A whole stat block (a character, a mob) is measured on the character scale, and that stays as it is. A *part* (an item's bonuses; later an ability's estimated contribution, power-model rule (b)) is a **contribution**: the power it **adds** to a build. Because the oracle is a linear weighted sum, that delta is exactly the part's own weighted bonuses, with **no tier baseline added**. The authored tier selects *which cell's range the part is judged against*; it isn't extra power.
- **One yardstick: band steps.** A contribution is expressed in **band steps**, where one band step = `TierSpan / BandsPerTier` (40 power at the defaults). The ItemEditor and `power <item>` show it as `+16 power (+0.40 band)`. That unit is shared by stats, gear and (later) abilities, and it's what makes "how much does this move a character" readable at a glance.
- **A contribution ladder, one knob per contribution kind.** Each contribution kind has a per-cell range. Cell *k* (by `GlobalBandIndex`, tier-major across the whole table) covers `[k · w · step, (k+1) · w · step)`, where `w` is that kind's **ladder fraction** (the share of a band step one such part is worth per band level). So:
  - classifying a part is `k = floor(delta / (w · step))` → (Tier, Band), monotonic end to end across tiers;
  - the inverse, a cell's range, is the "build toward" target the editor shows.

  Items are the only kind today. Abilities join as a second key with their own fraction when ability power lands. Slot classes are a later extra key (backlog). The rationale for a fraction's value is "the share of a cell's progress that comes from this kind ÷ how many such parts a character carries", but the knob is the single number, not the shares.
- **Snapshot-only stays intact** ([power-model.md](../design/power-model.md), INV-2). The ladder is a pure derivation from `PowerBudgetTunables` (plain data). The contribution kind is a plain data key, never an item/ability/slot domain type in the oracle.
- **Provisional by design.** The current weights aren't calibrated to combat: +2 attack power reads +0.4 band but turns a 50% fight into 90% in the sim. So the default `w` is set only so the approved B1 proposal lands in B1. 5d calibrates the weights against outcomes and then re-sets `w`. Shipping the mechanism first unblocks the drops without pretending the numbers are final.

## Architecture brief

*(In-flight. Trimmed on ship.)*

### Placement

| Piece | Home | Disposition |
|---|---|---|
| Contribution measure + ladder classify/inverse (per contribution kind) | Core power oracle (`PowerBudgetMath` / `IPowerBudgetSystem`); one home for the ladder formula, like `TierSpan()` (INV-27) | **Build now** (exact signatures: planner) |
| Ladder fraction knob(s) on `PowerBudgetTunables`; standards-document field, store validation (`w > 0`), compiled default | `Core/Systems/PowerBudgetTunables`, `BalanceInspection/Standards` | **Build now** |
| Standards page: edit the item ladder fraction, and show the per-cell item range table (like `powerband` shows character ranges) | `Hedron.Web` Standards page | **Build now** (INV-18) |
| Consumer switch: `ItemEditor` readout, `power <item>` (`PowerCommand`), `BalanceAuditSystem` items, `TemplateConformanceSystem.FitItem` (fits to the ladder range, not ~426), `SimulationPrefill.ForItem` cell resolution | their existing homes | **Build now**, one call each (INV-19) |
| `powerband` gains the item range per cell (or a sibling row) | `BalanceInspection/Commands` | **Build now** if cheap; otherwise the Standards table alone (planner's call) |
| Ability contribution kind | same seam, second key | **Shape for later** (joins as data when ability power lands) |
| Slot-class keys | same seam, extra key | **Defer** ([backlog](../roadmap/backlog.md)) |
| Weight calibration, outcome-defined targets, re-setting `w` | gap slice 5d | **Separate slice** ([`balance-calibration`](balance-calibration.md)) |
| Mob / character whole-block classification; live effective power (`consider`, anti-grind) | unchanged | **No change** |

### Provisional default

`w = 0.5` for items, so one item step is 20 power at the defaults:

| Item cell | Power range |
|---|---|
| (0,1) | 0–19 |
| (0,2) | 20–39 |
| (0,3) | 40–59 |
| (1,1) | 60–79 |

Under that default, the approved B1 proposal (club +1 attack power, gloves and vest +1 defense, sword +2 attack power: 8–16 power) reads (0,1). The planner confirms the value against the B1 sheet; it's a provisional, maintainer-approved number (balance catalog rule).

### Observers, contributors, ordering

None. No events, handlers or heartbeat work. The oracle stays pure and is called on read. Live effective power already folds gear through `IStatSystem` and is untouched.

### Invariants in tension

- **INV-2 / power-model.md.** The ladder is plain data, and the kind is a key, not a type. `ArchitectureGuardTests.PowerBudgetSystem_has_no_domain_module_dependency` stays green unedited.
- **INV-19.** All five item consumers switch in this slice. A surface left on the old scale is a defect.
- **INV-18.** The new knob ships with Standards-page authoring, the per-cell table and store validation.
- **INV-25 / the balance maintenance contract.** Item drift goldens move deliberately. Example: `BalanceAuditSystemTests.Audit_flags_an_item_whose_drift_exceeds_tolerance` authors a (2,2) item with +15 attack power / +5 defense (160 power), which classifies (2,3) on the provisional ladder (drift 1, no longer flagged). It's re-authored to a genuinely drifted item, called out in the PR. The dev-world CI guard keeps reading drift through `BalanceAuditSystem` unchanged.
- **INV-27.** One home for the ladder formula and the band-step unit.
- **Output standard** ([output-standards.md](../design/output-standards.md)). `power <item>`'s admin readout changes (contribution + band steps + item cell). The planner fills the plan's **Player-facing output** section under the admin relaxation.

### Resolved decisions

*(Confirmed by the user. Do not relitigate.)*

1. **Scope is the family, not items alone** (2026-11-04). One mechanism balances character stats, skills/spells and gear. Rejected: an item-only patch.
2. **Numbers derive from tunables** (2026-11-04): plain-data knobs with compiled defaults, editable on the Standards page. Rejected: authored per cell; derived from reference-build `gearBonuses`.
3. **One range per contribution kind, shaped for slot classes later** (2026-11-04). Rejected: per-slot-class budgets now.
4. **Blocking** (2026-11-04). B1 stays parked until this merges, then resumes in a local desktop session with the browser pane. Rejected: blocking only B3.
5. **Reframed as delta readouts plus a ladder knob; calibration split out** (2026-12-12). This slice ships the contribution measure, band-step readouts and one ladder fraction per kind, with a provisional default. Calibrating the weights against simulated outcomes and defining band targets by outcomes is gap slice 5d, which sets the real numbers. Rejected: a headroom-share table (several hand-set shares and counts on top of uncalibrated weights); judging a part as "reference + item" on the character scale (it moves a character too little to classify); excluding items from drift (the editor goes silent on gear).

## Open questions

- **OQ1 (planner).** API shape: a new `ContributionRange(kind, tier, band)` / `ClassifyContribution(kind, power)` pair, or a kind parameter on the existing calls. Either way, mob/character call sites must not change meaning.
- **OQ2 (planner + maintainer).** Confirm `w = 0.5` against the B1 sheet at planning, so the approved B1 gear reads (0,1), and decide whether the readout's band steps show on mobs too (a mob's position within its cell, in the same unit).
- **OQ3 (planner).** Whether `powerband` carries the item ladder, or the Standards page table is enough.

**Next:** run `/new-plan` (the `implementation-planner` agent) on this file. It will extend this seed into the full plan, folding the Architecture brief's seam decisions into Design notes and the ground-rule-9 cross-cutting audit. Then the **spec-review gate** (`architecture-reviewer`, spec mode) before any code.
