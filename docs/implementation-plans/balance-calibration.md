# Balance calibration: outcome-defined bands + weight calibration report (Phase 5 gap slice 5d, R30)

- **Status:** planned — **framing seed** (architecture-advisor intake, 2026-12-12). **Not blocking** B1. **Required before** slice 9 (acceptance golden grades against the standards family); **recommended before** B3's numbers sign-off. Next: `/refine` on the outcome ladder (OQ1, a design decision) → `/new-plan` → spec gate → build → code gate.
- **Actors:**
  - Designer/maintainer: states what a band means in outcomes, reads the calibration report, and decides whether to adopt suggested weights and the 5c ladder fraction.
  - System: the simulation engine (sweeps), the balance-standards store.
- **Module:** `Core/Modules/Simulation/` (a calibration scenario kind or sweep, executor, report), `Core/Modules/BalanceInspection/Standards/` (outcome targets, reference ladder), `Hedron.Web` Standards page. Placement detail is the planner's.

**Description.** The power oracle is the balance system's **instant estimate**: a weighted sum of stats behind every editor readout, `consider`, anti-grind, the drift audit and the fitter. The B1 drop's probes show **it isn't calibrated to how combat plays**:
- **Attack power is under-weighted.** +2 attack power reads +16 power (+0.4 band) but turns a 50% fight into 90%.
- **Mind, Spirit and Attunement count but don't fight.** They add to power but have no melee effect today (12 of the 32 points separating two B1 mobs).
- **The outcome targets don't distinguish bands within a tier.** Under the compiled standards every cell's reference build is the empty-gear dense fill, so **(0,1), (0,2) and (0,3) reference builds are identical** (only tier grants power). The outcome tolerances ("equal cell ≈ 50% ± 10%", "a higher band beats a lower one") have no within-tier ladder to grade against, and in-cell forces every B1 mob to be a coin flip for a new player. The maintainer considers that too tight.

This slice makes the **simulator the judge** and the oracle a **checked stand-in** for it:
1. It defines bands by expected outcomes (a reference ladder).
2. It ships a report that measures what each stat actually does and the weight that implies.

The maintainer then adopts numbers through the Standards page, as balance-tuning changes. It also re-sets gap slice 5c's provisional item ladder fraction ([`power-contribution-budget`](../roadmap/completed/power-contribution-budget.md), shipped: `tunables.contributionLadder.item`, default `0.5`).

## Design notes

*(Durable rationale; survives into the shipped balance docs.)*

- **The balance system's shape: three layers.**

  | Layer | Role | Today |
  |---|---|---|
  | **Targets** | what a band *means*, stated as outcomes | outcome tolerances + reference builds in the standards document |
  | **Estimate** | the instant, pure oracle every authoring surface reads | weights, band span, classification, the 5c contribution ladder |
  | **Ground truth** | the simulator | combat / progression-rate scenarios, the baseline sweep |

  **Every number in the estimate layer is a stand-in for an outcome, and is checked against the simulator, never hand-tuned in isolation.** That rule keeps the system from growing into a parallel hand-maintained game model as power sources multiply: a new source (a spell, an effect, a slot class) is priced by "run it against the reference ladder", not by a new formula.
- **Calibrate by marginal effect.** For each score, the report measures what +Δ of that score does to the reference build's outcomes against the ladder, converts it into band steps using the ladder's own band-to-band outcome difference, and reports the **implied weight** beside the configured weight. The same measurement later prices an ability ("add it to the reference kit") and an item ("the reference wearing it"), which is the general seam power-model rule (b) needs.
- **Suggest, never auto-apply.** The report is advisory. Adopting a weight is a Standards-page edit under `balance-tuning`, with goldens re-pinned in the same commit. No auto-fitting loop.
- **Scope guardrails (the "not an application" line).** Out of scope, deliberately, until real content proves the need:
  - multi-variable or cross-score interaction sweeps;
  - automated weight fitting/regression;
  - a balance dashboard;
  - procedural stat-block synthesis from targets.

  Surfaces stay as they are: Standards-page fields and tables, `simulate` reports, editor readouts and CI checks.

## Architecture brief

*(In-flight. Trimmed on ship.)*

### Placement

| Piece | Home | Disposition |
|---|---|---|
| Outcome targets per band: replace/extend `OutcomeTolerances` with a designer-stated ladder (e.g. the expected win rate vs. the own-cell reference, and vs. the cell below) | `BalanceInspection/Standards` + Standards page | **Build now** (shape set by OQ1) |
| A reference ladder that differs within a tier: authored or derived `gearBonuses` / progression bonuses per cell, so adjacent cells' reference builds are actually different | standards document (dense-fill rule) | **Build now** (derived vs. authored: OQ2) |
| Calibration sweep: per score, +Δ on the reference vs. the ladder, implied weight vs. configured | `Core/Modules/Simulation/` (new scenario kind or `simulate --calibrate`), report on the existing report artifact | **Build now** |
| Standards page: show the latest calibration report (implied vs. configured per score) and allow adopting a value | `Hedron.Web` | **Build now** (INV-18) |
| Re-grade dev-world's committed scenarios against the new targets; re-set 5c's item ladder fraction from the calibrated weights | content + standards (balance-tuning change) | **Build now** (as the slice's closing balance pass) |
| Ability pricing via the reference kit (the inert `AbilityKit` field becomes live) | same calibration seam | **Shape for later**: lands with ability authoring |
| Progression-rate expectations family | standards | **Separate** (existing backlog entry; PT-2 `playtestExpectations` overlaps) |

### Invariants in tension

- **INV-2 / power-model.md.** Calibration runs in the simulation module and writes a report. The oracle stays a pure weighted sum over injected tunables, and only the *values* change, through the standards document.
- **INV-25 / the balance maintenance contract.** Adopting calibrated weights moves goldens, including the relative-power cut-point calibration (a fresh character reads (0,1) *even*). Every adoption is a deliberate re-pin, and the `consider` label fixture is re-checked.
- **INV-26.** Sweeps are seeded; the report records seed and N.
- **R28 (program).** Sweeps stay out of CI. CI pins only small golden scenarios, as today.

### Resolved decisions

*(Confirmed by the user on 2026-12-12. Do not relitigate.)*

1. **The simulator is the judge; the oracle is a calibrated stand-in** for live readouts. Rejected: hand-set static accounting (share tables) on uncalibrated weights.
2. **The equal-cell 50% ± 10% target is too tight** and is replaced through design by outcome-defined bands (this slice). B1 ships graded easy mobs meanwhile; their advisory FAILs are recorded as descriptive.
3. **Split from 5c.** 5c ships the contribution mechanism with a provisional knob, to unblock the drops; this slice sets the real numbers.
4. **Thin surfaces only** (the guardrails above).

## Open questions

- **OQ1 (maintainer, design — load-bearing; `/refine`).** What does a band mean in outcomes?
  - The expected win rate of a fresh/reference character vs. a mob of its own cell, the cell below and the cell above (e.g. a ramp like 85% / 65% / 35%, rather than 50% everywhere)?
  - A time-to-kill or deaths-per-hour component?
  - Does Band 1 deliberately sit easier than "even" for onboarding?
- **OQ2 (planner + maintainer).** Reference ladder within a tier: derive each cell's reference bonuses from the oracle (spend the cell's target midpoint over the base), or author them per cell on the Standards page?
- **OQ3 (planner).** The calibration's outcome metric (win rate, ticks-to-kill, or both), Δ size and sample size, so the implied weights are stable under the seeded RNG.
- **OQ4 (planner).** Whether `Mind`/`Spirit`/`Attunement` weights should calibrate to ~0 for melee-only content now (and rise when spells land), or stay as a forward placeholder with a noted bias.

**Next:** `/refine` on OQ1 with the maintainer, then `/new-plan` (the `implementation-planner` agent) on this file, then the **spec-review gate** (`architecture-reviewer`, spec mode) before any code.
