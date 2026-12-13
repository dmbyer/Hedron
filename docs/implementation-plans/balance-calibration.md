# Balance calibration: outcome-defined bands + weight calibration report (Phase 5 gap slice 5d, R30)

- **Status:** partial — **WP1–WP3 implemented** (2026-12-12; build + `dotnet test` green, 2213 tests; WP3's manual DevWorld web pass done — see WP3 "As built". WP2: `simulate --calibrate --seed 42` and `simulate --all` verified manually on `DevWorld` — `--all` reproduces the predicted B1 grades: boar 49.0%, rat 100%, snake 99.5%, wild dog 67.0%, cell (0,1) mean 78.9%). WP4 pending (gated on OQ8 + OQ12). The full plan is drafted (implementation-planner, 2026-12-12). The **spec-review gate** (2026-12-12) returned NEEDS CHANGES with five blocking plan-doc items; all five, the non-blocking items and the OQ13/OQ14 rulings are folded in (see *Spec-gate changes* under Design notes). History: framing seed from the architecture-advisor intake (2026-12-12); requirements from the `/refine` intake (2026-12-12), which settled OQ1, OQ2's shape and OQ4; an advisor refresh (2026-12-12) added the hunting-offset mob scale and settled OQ5–OQ6. The planner resolved OQ2, OQ3, OQ7, OQ9, OQ10 and OQ11 (see Open questions). **Not blocking** B1. **Required before** slice 9 (the acceptance golden grades against the standards family); **recommended before** B3's numbers sign-off. WP4 (the closing pass) is gated on the maintainer's OQ8 and OQ12. Next: OQ8/OQ12 → WP4 → code gate.
- **Actors:**
  - Designer/maintainer: states what a band means in outcomes, reads the calibration report, and decides whether to adopt suggested weights and the 5c ladder fraction.
  - Player: feels the result indirectly. Fights match what a band means, and `consider` labels mean outcomes.
  - System: the simulation engine (sweeps), the balance-standards store.
- **Module:**
  - `Core/Modules/Simulation/`: the calibration scenario kind and executor, plus the evaluator's pairing dispatch;
  - `Core/Modules/BalanceInspection/`: the hunting ladder, reference ladder and overrides; mob-cell consumers switch to the mob scale;
  - `Core/Systems/` oracle: the hunting offset and scale key, data only;
  - `Core/Modules/Progression/`: band-step `consider` labels;
  - `Hedron.Web`: the Standards page.

  Placement detail is the planner's.

**Description.** The power oracle is the balance system's **instant estimate**: a weighted sum of stats behind every editor readout, `consider`, anti-grind, the drift audit and the fitter. The B1 drop's probes show **it isn't calibrated to how combat plays**:
- **Attack power is under-weighted.** +2 attack power reads +16 power (+0.4 band) but turns a 50% fight into 90%.
- **Mind, Spirit and Attunement count but don't fight.** They add to power but have no melee effect today (12 of the 32 points separating two B1 mobs).
- **The outcome targets don't distinguish bands within a tier.** Under the compiled standards every cell's reference build is the empty-gear dense fill, so **(0,1), (0,2) and (0,3) reference builds are identical** (only tier grants power). The outcome tolerances ("equal cell ≈ 50% ± 10%", "a higher band beats a lower one") have no within-tier ladder to grade against, and in-cell forces every B1 mob to be a coin flip for a new player. The maintainer considers that too tight.

This slice makes the **simulator the judge** and the oracle a **checked stand-in** for it:
1. It defines bands by expected outcomes (a reference ladder).
2. It ships a report that measures what each stat actually does and the weight that implies.

The maintainer then adopts numbers through the Standards page, as balance-tuning changes. It also re-sets gap slice 5c's provisional item ladder fraction ([`power-contribution-budget`](../roadmap/completed/power-contribution-budget.md), shipped: `tunables.contributionLadder.item`, default `0.5`).

## Requirements

*(In-flight, from the `/refine` intake of 2026-12-12. The planner absorbs this section into Preconditions/Postconditions and the Main flow, and the file disintegrates on ship per the [plan lifecycle](README.md).)*

### User stories

- **As the designer/maintainer**, I want to state what a band means as expected fight outcomes, so that the simulator can grade content against a meaning I chose, not against a coin flip.
- **As the designer/maintainer**, I want each cell's reference character to actually differ from its neighbors within a tier, so that "one band harder" is something the simulator can measure.
- **As the designer/maintainer**, I want a report that tells me what each stat is really worth in combat next to the weight the oracle uses, so that I can correct the oracle from evidence and adopt changes one at a time.
- **As a player**, I want a mob that belongs in my band to be one I usually beat, and `consider` to tell me honestly when a mob is a real fight, so that hunting in my band feels right and danger is readable.
- **As the system** (simulation engine), I grade every committed reference-vs-mob combat scenario against the ladder rung for that mob's offset, and produce a deterministic, seeded calibration report.

**Main scenario (designer).** The designer opens the Standards page. They see the outcome ladder (four rungs with windows) and each cell's derived reference build. They press **Run calibration**, or run `simulate --calibrate` headless. The report lists each weighted score's configured and implied weight and flags the scores with no melee effect. It also shows what each committed shop upgrade measures in band steps. The designer adopts the rows they agree with, restarts, re-runs dev-world's committed scenarios, and sees each mob PASS or FAIL against its rung.

### Scope

**In:**
- The outcome ladder in the standards document, editable on the Standards page.
- Per-mob grading against it.
- A reference ladder that differs within a tier: derived automatically, with per-cell override.
- The calibration report, from the CLI and from the Standards page, with per-score adoption.
- Item evidence in the report.
- A closing balance pass on dev-world: adopt the weights, re-set 5c's item fraction, bring B1 into the ladder, re-pin goldens.
- Re-aligning `consider`'s *even* / *dangerous* / *deadly* cut-points to ladder outcomes.

**Out (confirmed):**
- **Pacing targets.** Time to kill, rest downtime, coin to first upgrade and deaths per hour are the bot-measured R25 metrics of the PT-2 `playtestExpectations` family. The backlog's "B1 pacing" entry is re-pointed there.
- **The *trivial*/*easy* boundary and the anti-grind floor (0.25).** They stay at balance closure (R24–R25).
- **Per-cell target overrides.** One ladder serves every cell, and Band 1 is not special.
- **The advisor's guardrails:**
  - multi-variable or cross-score sweeps;
  - automated weight fitting;
  - a balance dashboard;
  - stat-block synthesis.
- **Ability pricing through the reference kit.** It is shaped for later and lands with ability authoring.
- **The progression-rate expectations family.**
- **The tier step's magnitude.** It is Phase 6 tier tuning.

### Behavioral requirements

**A. The outcome ladder**

- **R1.** The standards document states an **outcome ladder**: the melee-only win rate a cell's reference character is expected to have against a mob authored at a band offset from its own cell. Shipped starting values:

  | Mob's offset from the reference's cell | Target | Window (PASS when inside) |
  |---|---|---|
  | −1 band | — | ≥ 95% (floor only) |
  | 0 (in-cell) | 85% | 75–98% |
  | +1 band | ≈ 50% | 35–65% |
  | +2 bands | — | ≤ 20% (ceiling only) |

- **R2.** One ladder applies to every (Tier, Band) cell. Offsets count in global band steps, so +1 from (0,3) is (1,1), as the existing one-band-higher verdict does ([simulation-engine.md](../features/simulation/simulation-engine.md), "Outcome evaluation").
- **R3.** The ladder's windows are **designer-stated and editable** on the Standards page ([balance.md](../design/balance.md), rule 4). For reference-vs-mob matchups they replace the equal-cell 50% ± 10% tolerance and the one-band-higher 65% floor.
- **R4.** Grading is **per mob**. A committed combat scenario of a cell's reference character against one mob gets PASS/FAIL against the rung for the mob's offset. The report also shows each cell's mean win rate across its graded mobs, as a descriptive figure.
- **R5.** A mob more than one band below or more than two bands above the reference's cell has no rung. Its outcome is reported descriptively, never as a FAIL.

**B. The reference ladder**

- **R6.** Every (Tier, Band) cell's reference character is **distinct from its neighbors** within a tier. It is derived automatically: the base character plus a fixed gear/progression mix that lands it at the same position in its cell as the fresh character holds in (0,1). That position is the cell floor, so adjacent references are exactly one band step apart. *(Advisor refinement: the intake wrote "the midpoint". That would have put (0,1)→(0,2) 1.5 steps apart and every later pair 1 step apart.)* (0,1)'s reference stays the fresh character, which the dev-world README's "fresh-character win rate" already equates with the (0,1) reference build.
- **R7.** The Standards page shows each cell's derived reference build, and the designer can **override** any cell. An overridden cell is visibly marked, and clearing the override returns it to the derived build. Grading and calibration use the override when one is set.

**C. The calibration report**

- **R8.** A designer runs a seeded calibration from the `simulate` CLI **and** from a **Run calibration** button on the Standards page. Both produce the same report artifact and the same result for the same seed (the sim-3 parity precedent).
- **R9.** For each weighted score, the report measures what +Δ of that score does to the reference character's outcomes against the ladder. It converts that into band steps against a **weight-independent yardstick** (a uniform gain of the tracked scores, whose size in band steps the oracle fixes by definition), and states the **implied weight**. *(Amended at the spec gate, 2026-12-12, maintainer-acknowledged: the intake wrote "the ladder's own band-to-band outcome difference". The reference ladder's spacing is priced through the current weights, so measuring against it would be circular. The spacing is still measured, as the honesty readout. OQ13.)* Each row shows: score, configured weight, implied weight, difference, seed, N, and a **no measurable effect** flag.
- **R10.** The report includes **item evidence**. For each committed shop upgrade, it measures the reference character of the item's cell wearing the item, in band steps, beside the item's current contribution reading.
- **R11.** Adoption is **per row and explicit**: an **Adopt** action writes that value into the standards document. Nothing is applied automatically. Adopted values take effect on restart, as Standards edits do today.
- **R12.** Calibration sweeps stay **out of CI** (program R28). Every report records its seed and N and is deterministic for a seed (INV-26).
- **R13.** **Mind, Spirit and Attunement calibrate to about 0** for today's melee-only content, and are adopted as such. Their weights rise again when spells give them an effect, through the same report.

**D. The closing balance pass (in this slice)**

- **R14.** The slice **adopts the calibrated weights** as the values dev-world (and its CI goldens) grade against.
- **R15.** The slice **re-sets 5c's item ladder fraction**, keeping its meaning: two in-cell items together are worth about one band step. The fraction is re-derived from the calibrated weights and cross-checked against R10's item evidence.
- **R16.** The slice **re-grades dev-world's committed combat scenarios** against the ladder and brings Band 1 into it. Every B1 hunting mob passes its rung, and the dev-world fixture stays audit-clean (program R23). Expected failures today are wild dog (67%) and boar (49%) against the in-cell window of 75–98%. Each is re-banded or retuned, as the designer chooses per mob.
- **R17.** Every affected golden is **re-pinned in the same commit** ([balance.md](../design/balance.md), rule 3), including the relative-power label fixture.

**E. `consider` labels mean outcomes**

- **R18.** The *even*, *dangerous* and *deadly* cut-points are re-set so the labels mean ladder outcomes:
  - a mob at −1 band or in-cell reads ***easy***;
  - a mob at +1 band reads ***even*** (about a fair fight);
  - a mob at +2 bands reads ***dangerous*** or worse.
- **R19.** The ***trivial*/*easy* boundary is unchanged.** It is the anti-grind floor, and moving it would change XP awards.
- **R20.** Program R21 still holds: for a fresh character, B1 mobs read at or below *even* (now *easy*), and B3 mobs read *dangerous* or worse.

**F. Docs**

- **R21.** The shipped balance docs state what a band means in outcome terms. That covers:
  - [balance.md](../design/balance.md): the knob catalog's outcome row, and a new row for the reference-ladder overrides;
  - the dev-world README's band targets (ladder-graded win rates);
  - [relative-power-system.md](../features/progression/relative-power-system.md): the labels' outcome meaning;
  - the backlog's B1 pacing entry, re-pointed to PT-2.

### Edge cases & failure behavior

- **Mob outside the ladder's span:** reported descriptively (R5). No FAIL, no verdict skipped silently.
- **A cell with no committed mob scenarios:** its rungs are ungraded, and the report says "no mobs" for that cell rather than passing it.
- **Draws (tick cap):** excluded from the win rate, as the evaluator does today ([simulation-engine.md](../features/simulation/simulation-engine.md), "Outcome evaluation").
- **A score with no melee effect:** implied weight ≈ 0, with the **no measurable effect** flag. A noisy measurement that comes out slightly negative is shown as measured and flagged, never clamped silently. The noise threshold is the planner's (OQ3).
- **Re-banding a B1 mob to (0,2):** this can break the Field's designation (an out-of-designation warning) and the conformance guard's "≥3 distinct hunting mobs inside the designation". The closing pass must leave both green, so it retunes, widens the designation, or adds a mob.
- **Adopting weights reclassifies content:** the band-drift audit may flag mobs and items after adoption. The closing pass ends audit-clean (R16).
- **Adopted but not restarted:** live readouts (`consider`, editor readouts) keep the old weights until restart. This is the existing restart-to-apply behavior, and the page says so.
- **An overridden reference cell:** calibration and grading use the override (R7). The report names which cells were overridden.

### Sample output

*(Illustrative. The numbers are invented except the configured `AttackPower` weight, which follows from "+2 attack power reads +16 power". The planner writes the full surfaces.)*

Designer, headless:

```
$ simulate --calibrate --seed 42
Calibration: reference vs outcome ladder, seed 42, N=400 per point
score         configured  implied   diff   note
AttackPower        8         30     +22
Defense            8         19     +11
Body              10         12      +2
HpMax              2          3      +1
Mind               4          0      -4    no measurable effect
Spirit             4          0      -4    no measurable effect
Attunement         4          0      -4    no measurable effect

Item evidence (band steps, measured vs. contribution reading)
  short sword (0,1)    +0.62   reads +0.40
  leather vest (0,1)   +0.31   reads +0.40
```

Ladder grading of dev-world's committed scenarios, before the closing pass:

```
b1-rat        (0,1) ref vs field rat (0,1)   in-cell 75–98%   win 100.0%   FAIL (above window)
b1-snake      (0,1) ref vs snake (0,1)       in-cell 75–98%   win  99.5%   FAIL (above window)
b1-wild-dog   (0,1) ref vs wild dog (0,1)    in-cell 75–98%   win  67.0%   FAIL
b1-boar       (0,1) ref vs boar (0,1)        in-cell 75–98%   win  49.0%   FAIL
cell (0,1) mean: 78.9% (descriptive)
```

*(Rat and snake also fail on the ceiling: the in-cell window caps at 98%. Whether the closing pass makes them a little harder or the ceiling moves is the designer's call in OQ8.)*

Player, after the closing pass (label names only; `consider`'s phrases are unchanged):

| A fresh character considers… | Label before | Label after |
|---|---|---|
| a B1 mob (in-cell) | *easy* or *even* | *easy* |
| a B2 mob (+1) | *even* / *dangerous* | *even* |
| a B3 mob (+2) | *dangerous* | *dangerous* or worse |

### Content & authoring needs

- The designer can **author and inspect the outcome ladder** (rung windows) on the Standards page (INV-18).
- The designer can **see every cell's derived reference build and override any cell** on the Standards page.
- The designer can **run calibration and read its report** from both the Standards page and the CLI, and **adopt** a row from the page.
- Dev-world's committed `sim/` combat scenarios show their ladder verdict on the existing Simulation page and report surfaces. No new scenario authoring is needed beyond what B1 committed.

### Grounding notes

- The advisor's framing and four resolved decisions (above and below in this file) stand. This intake fills OQ1, decides OQ2's shape and settles OQ4.
- The current tolerances (equal-cell 50% ± 10%, one-band-higher ≥ 65%) and how they are evaluated: [simulation-engine.md](../features/simulation/simulation-engine.md), "Outcome evaluation"; knob catalog in [balance.md](../design/balance.md).
- B1's measured win rates (rat 100%, snake 99.5%, wild dog 67%, boar 49%): [dev-world README](../../content/dev-world/README.md#band-targets).
- The `consider` cut-points (0.85 / 1.12 / 1.30, *trivial* = the anti-grind floor 0.25), their calibration to a fresh character, and the known gap "*trivial* is unreachable in Tier 0": [balance.md](../design/balance.md) and [relative-power-system.md](../features/progression/relative-power-system.md).
- **Overlap with PT-2:** program R25 lists "win rate of a fresh character by band" among the bot-measured `playtestExpectations` ([playtest-run-mode.md](playtest-run-mode.md)). 5d's ladder is the **sim-measured** reference-vs-mob counterpart. The two should agree in spirit: PT-2's band win-rate threshold can be read off this ladder's in-cell rung.
- Program slice table: 5d precedes slice 9 ([phase-5-content-baseline-program.md](phase-5-content-baseline-program.md#slice-decomposition)). The B1 pacing hand-off is the backlog's "B1 pacing" entry, now re-pointed to PT-2.

### Resolved decisions (requirements intake, 2026-12-12; do not relitigate)

5. **In-cell means strongly favored:** about 85% (window 75–98%). *Rejected:* about 75%, and keeping 50% with a wider window.
6. **Four rungs (−1, 0, +1, +2)**, with the R1 windows as shipped starting values. *Rejected:* three rungs; in-cell and +1 only.
7. **Graded per mob** against a min–max window, with the cell mean reported descriptively. *Rejected:* a cell mean plus a per-mob floor.
8. **No Band 1 special case.** Onboarding softness comes from mob choice. *Rejected:* a per-cell override row for (0,1).
9. **Mind, Spirit and Attunement calibrate to about 0 now.** *Rejected:* a forward placeholder weight.
10. **Pacing is out:** it goes to PT-2 `playtestExpectations`. *Rejected:* sim-graded pacing targets in 5d.
11. **`consider` labels align to the ladder** (in-cell *easy*, +1 *even*, +2 *dangerous*+). *Rejected:* re-check only; parking it.
12. **Reference ladder: derived, with per-cell override.** *Rejected:* authoring all 21 cells by hand.
13. **The closing pass is in this slice** (adopt, fix B1, re-pin). *Rejected:* tooling only.
14. **The item fraction keeps its meaning** (two in-cell items ≈ one band step), re-derived and cross-checked against measured item evidence. *Rejected:* setting it from measurement alone.
15. **The *trivial*/anti-grind boundary is untouched.** *Rejected:* re-setting it in this slice.
16. **Surfaces:** CLI and Standards-page calibration, per-row Adopt, restart-to-apply, sweeps out of CI. *(Adopted as defaults without objection.)*

## Preconditions

- Gap slice 5c has shipped: `ContributionKind`, `ContributionLadder`, `MeasureContribution`/`ContributionRange`, and `IItemPowerReadoutSystem`.
- Slices sim-1 to sim-4 have shipped: the standards store and registry; `ISimulationRunner` with its `ScenarioKind` dispatch (`Combat`, `ProgressionRate`); `SimulationRunService`; the `simulate` run mode; report writer/reader; `BaselineSweep`; `SimulationPrefill`.
- B1 is committed on dev-world. That includes four `Combat` scenarios (reference (0,1) vs rat, snake, wild dog, boar; `melee-only`), `b1-progression`, the `area.b1` designation (0,1)–(0,1), and two shop upgrades in the hub shopkeeper's stock (short sword +2 attack power, leather vest +1 defense).
- The standards are load-once, restart-to-apply (`Live balance-standards reload` is still backlog).
- Every chance path in the sim resolves through `SimSeeds.DeriveRunSeed` → `SeededRandom` (INV-26). No new seam is needed.
- **Before WP4 only:** the maintainer has decided OQ8 (the B1 rat/snake ceiling, and re-band vs. retune for wild dog and boar) and OQ12 (the item-fraction reading).

## Postconditions

*(The coverage contract. Each item maps to a named test in the Test plan; tags in brackets name the work package.)*

**Oracle and mob scale** [WP1]
1. `PowerScale { Character, Mob }` is a plain data key in `Core/Systems/`. `PowerBudgetTunables.ScaleOffsets` (band steps) has a complete compiled default `{ Character: 0, Mob: 0.0 }`. The default stays `Mob: 0.0` until WP4 sets the measured value, so WP1–WP3 don't change behavior.
2. `PowerBudgetTunables.ScaleShift(scale)` is the **single home** for the shift: `round-half-away-from-zero(ScaleOffsets[scale] × BandStep())` in power. A scale missing from the map throws `ArgumentOutOfRangeException`.
   - `PowerBudgetTunables.UniformTrackedGainBandSteps(int points)` is the **single home** for the yardstick conversion: `points × BandsPerTier / TierBaselineStep`, the band steps that `+points` of **every** tracked score is worth. It is weight-independent by definition (`TierSpan = Σ w[tracked] × TierBaselineStep`), and it keeps `BandStep()` the only place a band step is computed (the `Band_step_is_computed_only_in_PowerBudgetTunables` guard). Calibration never divides by `BandsPerTier` itself.
3. `Classify` and `TargetRange` take a **required** `PowerScale`:
   - `Classify(p, Mob) == Classify(p + ScaleShift(Mob), Character)`.
   - `TargetRange(t, b, Mob)` is `TargetRange(t, b, Character)` with both bounds lowered by `ScaleShift(Mob)`.
   - `Character` is exactly today's math.
   - `BandAnchor`, `Estimate` and the contribution members are unchanged.
4. `IPowerBudgetSystem.BandSteps(int power)` is a facade over `PowerBudgetMath.BandSteps`. `IPowerBudgetSystem.ScaleOffset(PowerScale scale)` returns `ScaleOffsets[scale]` in band steps; it is how the `consider` labels read the hunting offset (WP4), so *h* has one home.
5. Every mob-cell consumer reads the **Mob** scale through the oracle and never shifts by hand (INV-19). The full list is in the call-site table under Systems / handlers involved.
   - Character-scale consumers pass `Character`: `power` self, the Standards preview, and `powerband`'s character row.
   - Items, live relative power and PvP are untouched.
6. `powerband` rows carry a mob-scale range beside the character range and item range. `power <mob>` classifies the mob on the Mob scale.

**Standards: hunting ladder, offsets, reference ladder** [WP1]

7. The standards document has a `huntingLadder` section, a list of rungs `{offset, target?, min?, max?}`.
   - **Default:** R1's four rungs. A missing section means the defaults.
   - **Structural errors** (`Load` throws, `SaveAsync` refuses):
     - a duplicate offset;
     - a bound outside [0,1], or `min > max`;
     - a target outside its window;
     - a rung with no bound;
     - no offset-0 rung with a `target`.
   - **Load/save warning:** windows that don't fall as the offset rises.
   - The section round-trips.
8. `tunables.scaleOffsets` merges sparsely over the compiled default (the `contributionLadder` precedent).
   - **Errors:** an unknown key; a non-finite or negative value; a non-zero `character`.
   - It round-trips.
9. Every unauthored cell's reference build is **derived** by the pure static `ReferenceLadder.Derive(tunables, tier, band)`:
   - Band 1 of every tier gets no bonus, so (0,1) stays the fresh character.
   - `Classify(Estimate(ref, t), Character) == (t, b)`.
   - `Estimate(ref, t) − TargetRange(t, b, Character).Min` is smaller than the largest mix-score weight.
   - Adjacent cells within a tier are about one `BandStep` apart.
   - The registry, the Standards preview and the sim all read the same function.
10. **Override semantics:**
    - A document cell whose `gearBonuses` key is **present** overrides the derived build, even when the map is empty, which means "the base build".
    - **Absent** means derived. A pre-slice file's authored cells therefore keep their exact reference, now visibly marked as overridden.
    - `abilityKit` stays independent of the override.
    - The registry exposes `IsReferenceOverridden(t, b)` and `OverriddenCells`.
11. `RelativePowerReading` gains `BandStepDistance = BandSteps(targetPower − subjectPower)`. This is additive; WP1 changes no label.

**Simulation: grading** [WP2]

12. `ResolvedCombatant` carries its `Source`. `ISimOutcomeEvaluator.Evaluate` dispatches on the pairing:
    - **Character-scale side (`ReferenceBuild`/`Inline` with a cell) vs. `MobTemplate`, in either order:** one `huntingLadder` verdict. The offset is `GlobalBandIndex(mob) − GlobalBandIndex(character)`. It is graded on the character side's decisive win rate, with `min ≤ rate ≤ max` inclusive. An offset with no rung → `Passed = null` (descriptive). All draws → skipped.
    - **Character vs. character:** today's `equalCellWinRate` / `higherBandWinRateFloor` verdicts, names and math unchanged. This is the oracle honesty check.
    - **Mob vs. mob:** skipped with a reason.
    - A `huntingLadder` verdict carries a structured `LadderGrade(ReferenceCell, MobCell, Offset, WinRate, RungMin, RungMax)`. This is additive on `SimVerdict`; the report stays at schema 1.
13. `LadderGradeSummary.From(reports)` lists:
    - every graded scenario's line;
    - each reference cell's **mean** win rate over its graded (non-descriptive) mobs;
    - "no mobs (ungraded)" for every cell from (0,1) up to the highest graded reference cell that has none.

    It never reads verdict prose.
14. `SimulationPrefill.ForItem` composes through the Core `ReferenceComposition.Wearing(reference, part)`, which calibration's item evidence also uses (INV-19). The prefill's output is unchanged.

**Simulation: calibration** [WP2]

15. `ScenarioKind.Calibration` exists.
    - **Shape:** exactly one side with one `ReferenceBuild` combatant (the anchor cell and policy), plus a required `calibration:` section. That section is `items` (blueprint ids) and the optional `marginalBandSteps` (0.5), `offsetGridStep` (0.25) and `offsetGridMax` (2.0).
    - The section is invalid on any other kind.
    - It round-trips through `SimScenarioStore`.
16. `ICalibrationScenarioComposer.Compose(anchor, seed, iterations)` builds the canonical calibration scenario.
    - `items` = every shop base-stock item (across every shop mob template in the catalog) that carries stat bonuses and is authored at the anchor cell, ordinal-sorted.
    - The CLI and the Standards page both call it (R8 parity).
17. `ISimulationRunner.Run` executes `Calibration`.
    - It runs each `CalibrationPlanner.Plan` matchup as an inline-vs-inline batch of `Iterations` runs on the scenario seed (common random numbers).
    - `CalibrationAnalysis.Analyze` produces `SimulationReport.Calibration` (`CalibrationResult`, additive). It contains:
      - seed and N;
      - the anchor;
      - baseline and yardstick;
      - one row per non-`*Current` weighted score (configured weight, Δ, win rate, band steps, implied weight, difference, *no measurable effect* flag);
      - the reference-spacing readout;
      - the hunting-offset grid, crossing and suggested offset;
      - item evidence rows (measured steps vs. contribution reading);
      - the item-fraction check;
      - the overridden cells.
    - It is deterministic for a seed, independent of `maxParallelism`.
18. `ISimulationRunner.PlannedRuns(scenario)` gives the progress total: `Iterations` for combat/progression, and `plan.Count × Iterations` for calibration. `onRunCompleted` fires exactly that many times. Cancellation throws between runs and writes no report.
19. `CalibrationAdoption.Apply(document, choice)` returns a new document with exactly one change:
    - a weight (rounded half-away to an int);
    - the mob scale offset (rounded to 0.05);
    - or the item fraction.

    Nothing is applied automatically.

**CLI** [WP2]

20. `simulate --calibrate [--anchor T,B] [--seed N] [--iterations N]` composes through the composer, runs, writes the report and prints the calibration table (default anchor (0,1), N = 400).
21. `simulate --all` runs every `Combat`/`ProgressionRate` scenario in `Simulation:ScenarioDirectory` (calibration files are skipped with a note). It writes each report and prints each verdict line plus the `LadderGradeSummary`.
22. Exit codes keep today's contract: 0 clean (FAILs are advisory), 1 engine failure, 2 usage/invalid.

**Web** [WP3]

23. The Standards page:
    - edits the hunting ladder, with store errors and warnings shown inline;
    - edits the mob scale offset;
    - shows every cell's **derived** reference build beside its override control (marked when overridden; clearing returns to derived);
    - shows a mob-scale target column.
24. **Run calibration** (anchor, seed, N) enqueues through `SimulationRunService`, with progress total = `PlannedRuns`. The latest calibration report renders with per-row **Adopt** buttons:
    - weights;
    - the mob offset;
    - the item fraction, when it differs.

    Adopt saves through `IBalanceStandardsStore.SaveAsync`, previews the resulting `BandStep` and how far the cell anchors move, shows errors and warnings, and states restart-to-apply. After the restart the mob scale **and** the `consider` labels both follow an adopted mob offset, because both read the one `ScaleOffsets[Mob]`.
    - **Committed-content warning:** when the host's `Balance:StandardsPath` resolves outside `Paths:DataDirectory` (e.g. the DevWorld profile's `content/dev-world/balance/standards.yaml`), the page warns before Adopt or Save that the write would create or change a committed file (decision 20). It warns and does not block.
25. The **Ladder grading** panel shows `LadderGradeSummary` over the latest report per committed scenario. **Re-run committed scenarios** enqueues them all, as the baseline sweep does.
26. The Simulation page lists calibration reports, each with a one-line summary and a link to the Standards page, and renders `huntingLadder` verdicts like every other verdict.

**Closing pass** [WP4, gated on OQ8 + OQ12]
27. The compiled defaults carry the calibrated numbers (decision 20):
    - `PowerBudgetTunables.Default.Weights`;
    - `DefaultScaleOffsets[Mob]` = the measured *h*;
    - `DefaultContributionLadder[Item]`, per OQ12.

    No `content/dev-world/balance/standards.yaml` is committed.
28. The `consider` labels classify by **rung distance** `BandStepDistance + ScaleOffset(Mob)`, read from the oracle at label time, against the integer rung boundaries in `ProgressionConstants`: *Even* ≥ 1, *Dangerous* ≥ 2, *Deadly* ≥ 3. That is the same as cut-points `1 − h`, `2 − h`, `3 − h` on the raw distance, but *h* lives only in `ScaleOffsets` (INV-27/INV-19), so adopting a new offset moves the mob scale and the labels together. *Trivial* stays `ratio < AntiGrindFloorRatio`. The anti-grind **code** is unchanged; adopted weights still shift every effective-power ratio, so XP awards move (see WP4). R18 and R20 hold against the oracle's mob scale.
29. Every committed B1 hunting-mob scenario passes its rung, per OQ8. The dev-world fixture is audit-clean on the mob scale, and the designation and "≥3 hunting mobs inside the designation" guards are green.
30. Every affected golden is re-pinned in the closing-pass commit (R17).
31. The docs are updated (R21 and the INV-16/17/20 list under Flows / WP4).

## Main flow

*Designer (calibrate → adopt → regrade). Initiators: the `simulate` run mode, or the Standards page through `SimulationRunService`. No handler and no event bus.*

1. **Inspect.** The designer opens the Standards page. It loads the document (`IBalanceStandardsStore.Load`) and renders:
   - the hunting ladder;
   - `scaleOffsets.mob`;
   - each cell's reference, previewed by `ReferenceLadder.Derive` or the override;
   - each cell's character and mob target ranges (`PowerBudgetMath.TargetRange(…, scale)`).
2. **Compose.** **Run calibration** (or `simulate --calibrate`) calls `ICalibrationScenarioComposer.Compose(anchor, seed, N)`, which lists the anchor cell's shop upgrades from `IContentDefinitionCatalog`. The result is a `Calibration` scenario, validated by `ISimScenarioStore.Validate`.
3. **Queue/run.** The page calls `SimulationRunService.Enqueue` (FIFO drain, progress total `PlannedRuns`); the CLI calls `ISimulationRunner.Run` directly.
4. **Plan.** `ISimulationRunner.Run` dispatches `Calibration` → `CalibrationPlanner.Plan(scenario, registry)`, which builds the inline matchups:
   - baseline;
   - yardstick;
   - one marginal per score;
   - spacing;
   - the offset grid;
   - the items.
5. **Measure.** Each matchup runs `Iterations` sandbox fights through the existing combat path (`ISandboxWorldFactory` → `ISimCombatantFactory.Materialize` → `CombatScenarioExecutor`). Run *i* of every matchup uses `DeriveRunSeed(seed, i)`, and the reduce is index-ordered.
6. **Analyze.** `CalibrationAnalysis.Analyze(plan, counts, tunables, ladder)` returns a `CalibrationResult`: implied weights, the offset, item evidence and the fraction check. `ISimReportWriter.WriteAsync` writes one artifact.
7. **Adopt.** The designer presses **Adopt** on a row. `CalibrationAdoption.Apply` → `IBalanceStandardsStore.SaveAsync` (structural validation, warnings). The page says the change applies on restart.
8. **Restart.** `BalanceInspectionModule` composes `PowerBudgetTunables` from the document. The oracle's mob scale and the derived references move with it. The audit, fitter, readouts, `power` and `powerband` reflect it.
9. **Regrade.** `simulate --all`, or **Re-run committed scenarios**, runs every committed scenario. `ISimOutcomeEvaluator` grades each reference-vs-mob scenario on its rung. `LadderGradeSummary` prints PASS/FAIL per mob and the cell means.
10. **Player** (after WP4). `consider <mob>` → `IRelativePowerSystem.Relate`. The reading's `BandStepDistance` plus the oracle's `ScaleOffset(Mob)` selects the label, with *trivial* still decided by the ratio. `ConsiderCommand` renders the unchanged phrase.

## Player-facing output

The **phrases are unchanged**. Which label a target gets moves in WP4 (R18). `consider` is an actor-only one-line readout (A6). Refusals ("You don't see that here.", etc.) are unchanged. The transcript below is a fresh (0,1) character after the closing pass, with *h* = the adopted hunting offset:

```
> consider rat                       # B1 mob, in-cell
A field rat should be easy prey.                       # A6
> consider boar                      # B1 mob, in-cell (if OQ8 keeps it at (0,1))
A boar should be easy prey.                            # A6
> consider <a (0,2) mob>             # +1 band
<Name> looks like an even fight.                       # A6
> consider <a (0,3) mob>             # +2 bands
<Name> looks dangerous.                                # A6
> consider <a (1,1)+ mob>            # +3 or more
<Name> would almost certainly kill you.                # A6
> consider <target under the anti-grind ratio floor>
<Name> would be no challenge at all.                   # A6 (ratio rule, unchanged)
```

Admin readouts (A6, admin-only, actor-only). The new facts are listed below; tests assert the facts, not the prose:

```
> power boar
… computed cell on the mob scale … authored (0,1) … vs you: <ratio>× (<±d.dd> band steps), <label>   # A6
> powerband 0
… each row: character range · mob range · item range                                                # A6
```

- **New archetype / lexicon / catalog rows:** none.
- **Deviations:** none.
- **Designer surfaces** (CLI and web) are tooling, not player output. Their transcripts are under Content tooling impact.

## Events fired

**None.**
- Calibration is a closed tooling sweep: the run mode is a no-chain Initiator (INV-10), and `SimulationRunService` owns its run state.
- Adopt is a standards file save.
- The label change sits inside an existing read.
- No subscriber exists or is added. The existing guard (no `Core/Modules/Simulation/` type references `IEventBus`) covers every new Simulation type.

## Systems / handlers involved

**No handlers.** All work happens in core/domain systems, the two Initiators (the `simulate` run mode and `SimulationRunService`) and Web pages.

| Layer | Type | New / changed / reused | Shape |
|---|---|---|---|
| Core system data | `PowerScale` (`Core/Systems/PowerScale.cs`) | **new** | `enum { Character, Mob }`. Shaped for later: elite/boss keys (not built). |
| Core system data | `PowerBudgetTunables` | changed | `+ ScaleOffsets: IReadOnlyDictionary<PowerScale,double>` (ctor-optional, null → `DefaultScaleOffsets`); `+ static DefaultScaleOffsets`; `+ int ScaleShift(PowerScale)`; `+ double UniformTrackedGainBandSteps(int points)` (yardstick single home) |
| Core system | `PowerBudgetMath` / `IPowerBudgetSystem` / `PowerBudgetSystem` | changed | `Classify(int power, PowerScale scale)`; `TargetRange(int tier, int band, PowerScale scale)` (**required** parameter); `+ double BandSteps(int power)` and `+ double ScaleOffset(PowerScale)` on the facade |
| Domain data | `HuntingLadder`, `LadderRung` (`BalanceInspection/Standards/HuntingLadder.cs`) | **new** | `LadderRung(int Offset, double? Target, double? Min, double? Max)`; `HuntingLadder(IReadOnlyList<LadderRung> Rungs)` + `bool TryGetRung(int offset, out LadderRung)` |
| Domain data | `BalanceStandardsDocument` / `BalanceStandard` / `ReferenceBuildDefinition` | changed | doc `+ HuntingLadder`; `ReferenceBuildDefinition.GearBonuses` becomes nullable (null = derived) |
| Domain static | `ReferenceLadder` (`BalanceInspection/Standards/ReferenceLadder.cs`) | **new** | `static IReadOnlyDictionary<ScoreId,int> Derive(PowerBudgetTunables, int tier, int band)` (+ an explicit-mix overload); mix from `BalanceStandardsDefaults.ReferenceStepMix`; `static PowerSnapshot Compose(tunables, bonuses)` (base + bonuses — the registry's `ReferenceSnapshot` reads it) |
| Domain | `BalanceStandardsDefaults` | changed | `+ HuntingLadder` (R1), `+ ReferenceStepMix` (power shares: AttackPower .25, Defense .25, Body .25, HpMax .25) |
| Domain | `BalanceStandardsStore` | changed | DTO + validation for `huntingLadder`, `tunables.scaleOffsets`, presence-based `gearBonuses` |
| Domain | `IBalanceStandardsRegistry` / `BalanceStandardsRegistry` | changed | dense fill derives; `+ HuntingLadder`, `+ IReadOnlyDictionary<ScoreId,int> ReferenceBonuses(int,int)` (resolved: override, else derived), `+ bool IsReferenceOverridden(int,int)`, `+ IReadOnlyList<PowerBand> OverriddenCells`; `ReferenceSnapshot` unchanged signature |
| Domain systems | `BalanceAuditSystem`, `TemplateConformanceSystem`, `MobPowerReadoutSystem` | changed | Mob scale (call-site table) |
| Commands | `PowerCommand`, `PowerbandCommand`; `PowerReadoutMessage`, `PowerBandRow`, `PowerbandMessage` formatters | changed | scale per branch; `PowerBandRow + ScaleRanges: IReadOnlyDictionary<PowerScale,PowerRange>` (non-character scales); `PowerReadoutMessage + RelationBandSteps` |
| Domain system | `IRelativePowerSystem` / `RelativePowerSystem` | changed | `RelativePowerReading + double BandStepDistance` (WP1); WP4: `Classify(double ratio, double rungDistance)`, where `Relate` computes `rungDistance = BandStepDistance + powerBudget.ScaleOffset(PowerScale.Mob)` (downward read, INV-1) |
| Domain constants | `ProgressionConstants` | changed (WP4) | `RelativeEven/Dangerous/DeadlyFloorRatio` → `RelativeEven/Dangerous/DeadlyFloorRung` = `1`, `2`, `3` (integer rung boundaries; *h* is **not** copied here); `AntiGrindFloorRatio` untouched |
| Sim data | `ScenarioKind`, `ScenarioDefinition` | changed | `+ Calibration`; `+ CalibrationSettings? Calibration` (additive) |
| Sim data | `CalibrationSettings` | **new** | `(IReadOnlyList<string> Items, double MarginalBandSteps = 0.5, double OffsetGridStep = 0.25, double OffsetGridMax = 2.0)` |
| Sim data | `ResolvedCombatant` | changed | `+ CombatantSourceKind Source` (optional, default `Inline` = character scale; the factory always sets it) |
| Sim data | `SimVerdict`, `LadderGrade` | changed / **new** | `SimVerdict + LadderGrade? Grade = null`; `LadderGrade(PowerBand ReferenceCell, PowerBand MobCell, int Offset, double WinRate, double? RungMin, double? RungMax)` |
| Sim data | `SimulationReport`, `CalibrationResult` (+ row records) | changed / **new** | `+ CalibrationResult? Calibration` (additive, schema 1) |
| Sim system | `ISimOutcomeEvaluator` / `SimOutcomeEvaluator` | changed | pairing dispatch; reads `IBalanceStandardsRegistry.HuntingLadder` |
| Sim static | `LadderGradeSummary` | **new** | `static LadderGradeSummary From(IEnumerable<SimulationReport>)` |
| Sim static (pure) | `CalibrationPlanner` | **new** | `static IReadOnlyList<CalibrationMatchup> Plan(ScenarioDefinition, IBalanceStandardsRegistry, Func<string, PowerSnapshot?> itemPart)` |
| Sim static (pure) | `CalibrationAnalysis` | **new** | `static CalibrationResult Analyze(IReadOnlyList<CalibrationMatchup>, IReadOnlyList<BatchCounts>, PowerBudgetTunables, HuntingLadder, IReadOnlyList<PowerBand> overridden)` |
| Sim static | `ReferenceComposition` | **new** (moved from `SimulationPrefill.SumScores`) | `static Dictionary<ScoreId,int> Wearing(IReadOnlyDictionary<ScoreId,int> reference, IReadOnlyDictionary<ScoreId,int> part)` |
| Domain static | `CalibrationAdoption` (`BalanceInspection/Standards/`, beside the store: it edits only the standards document) | **new** | `static BalanceStandardsDocument Apply(BalanceStandardsDocument, CalibrationAdoptionChoice)`; choice = `Weight(ScoreId,int)` / `MobOffset(double)` / `ItemFraction(double)` |
| Sim system | `ICalibrationScenarioComposer` / `CalibrationScenarioComposer` | **new** | `ScenarioDefinition Compose(PowerBand anchor, int seed, int iterations)`; reads `IContentDefinitionCatalog` + `IItemPowerProjectionSystem` |
| Sim system | `ISimulationRunner` / `SimulationRunner` | changed | `+ Calibration` leg; `+ int PlannedRuns(ScenarioDefinition)`; the combat batch loop is factored into one private `RunBatch` shared by `Combat` and `Calibration` |
| Sim system | `ISimScenarioStore` / `SimScenarioStore` | changed | calibration-kind validation + DTO |
| Sim system | `SimCombatantFactory` | changed | sets `Source`; reads the registry's resolved reference (override or derived) |
| Report I/O | `SimReportWriter`/`SimReportReader` (`SimReportJson`) | reused | additive fields serialize as-is (verify old reports still read) |
| Server Initiator | `SimulateRunMode` | changed | `--calibrate`, `--anchor`, `--iterations`, `--all` |
| Web | `Standards.razor`, `Simulation.razor`, `SimulationRunService`, `SimulationPrefill` | changed | panels; `TotalRuns = PlannedRuns`; `ForItem` via `ReferenceComposition` |

**Mob-cell call sites (OQ9, INV-19).** Production call sites of `Classify`/`TargetRange` in `Core/`, `Server/` and `Hedron.Web/` (grep, 2026-12-12). The required parameter makes the compiler list every one.

| # | Call site | Today | After |
|---|---|---|---|
| 1 | `BalanceAuditSystem.Audit`: mob branch | `Classify(power)` | `Classify(power, Mob)` |
| 2 | `TemplateConformanceSystem.FitMob`: `cellBefore` | `Classify` | `Mob` |
| 3 | `TemplateConformanceSystem.FitMob`: `targetRange` | `TargetRange(t, b)` | `Mob` (the fitter fits to the mob-scale midpoint) |
| 4 | `TemplateConformanceSystem.FitMob`: local `MeasureMobFields` | `Classify` | `Mob` |
| 5 | `MobPowerReadoutSystem.Read`: computed cell | `Classify` | `Mob` |
| 6 | `MobPowerReadoutSystem.TargetRangeOrNull`: forward-design range | `TargetRange` | `Mob` |
| 7 | `PowerCommand.WriteReadout` | `Classify` | `Mob` for the mob branch; `Character` for self |
| 8 | `PowerbandCommand.BuildRows` | `TargetRange` | `Character` row + `ScaleRanges[Mob]` |
| 9 | `SimulationPrefill.ForMob`: unbanded fallback | `Classify` | `Mob` |
| 10 | `Standards.razor` `TargetRangeFor` (`PowerBudgetMath`) | `TargetRange` | `Character` column + new `Mob` column |

- **Inherited, no code change:** `MobEditor.razor` (through `IMobPowerReadoutSystem`), `Integrity.razor` and `ContentIntegritySweepService` (audit), `AuthoringApi` (readout/audit/conformance), `DevWorldConformanceTests` audit-clean, and `ConformanceRoundTripTests`.
- **Not mob-cell, unaffected:**
  - `RelativePowerSystem`: `Estimate` only, raw effective power (design note).
  - Item consumers: contribution members.
  - `Generation`: no oracle use.
- **The area-designation check is unaffected.** `AreaPlacementCheck.Judge` compares authored `(Tier, Band)` tags with `AreaDesignation.Contains` and never calls the oracle (its doc comment: "never the power oracle — band drift is `IBalanceAuditSystem`'s job").

## Implementation plan — work packages

**Four packages, one over the template's 1–3.** The closing pass (WP4) is gated on maintainer decisions and is a different kind of work (data + content + re-pin), so it stays independently executable. WP1 → WP2 → WP3 are sequential. WP4 needs WP2 (the CLI) and preferably WP3 (manual page verification). The primary agent runs `architecture-reviewer` (code mode) over the combined diff after WP4.

### WP1 — Oracle mob scale, standards shapes, reference ladder

- **Scope:**
  - Postconditions 1–11.
  - `PowerScale`, `ScaleOffsets`/`ScaleShift`, the required scale parameter and all 10 call sites; `BandSteps` and `ScaleOffset` on the facade; `UniformTrackedGainBandSteps`.
  - `HuntingLadder` (document, store, registry, defaults).
  - `ReferenceLadder.Derive` + `ReferenceStepMix` and the override semantics (store DTO, registry, `SimCombatantFactory` reads the resolved build).
  - `RelativePowerReading.BandStepDistance`.
  - The `powerband` mob row and `power` scale.
  - Minimal Web compile fixes: `Standards.razor` passes `Character` (the full panel is WP3) and `SimulationPrefill.ForMob` passes `Mob`.
  - *(As built.)* `Standards.razor` also **carries the document's hunting ladder and `scaleOffsets` through a save** (its form rebuilt the document from fields and would otherwise reset both to the defaults) and keeps a cell's gear **derived** unless edited (`GearOverridden`). `ResolvedCombatant.Source` landed here rather than WP2, because the spec-gate `SimCombatantFactoryTests` cases are WP1's.
- **Files:**
  - `Core/Systems/{PowerScale,PowerBudgetTunables,PowerBudgetMath,IPowerBudgetSystem,PowerBudgetSystem}.cs`
  - `Core/Modules/BalanceInspection/Standards/*`
  - `Core/Modules/BalanceInspection/Systems/{BalanceAuditSystem,TemplateConformanceSystem,MobPowerReadoutSystem}.cs`
  - `Core/Modules/BalanceInspection/Commands/*`
  - `Core/Output/{PowerbandMessage,PowerReadoutMessage}.cs` + their formatters
  - `Core/Modules/Progression/Systems/{IRelativePowerSystem,RelativePowerSystem}.cs`
  - `Core/Modules/Simulation/Systems/SimCombatantFactory.cs`
  - `Hedron.Web/Components/Pages/Standards.razor` (one-line scale fix)
  - `Hedron.Web/Services/SimulationPrefill.cs`
  - Tests under `Hedron.Tests/Modules/BalanceInspection/`, `Hedron.Tests/Progression/` and `Hedron.Tests/Simulation/`
  - `flow-29`: the Standards preview line in the mermaid, **and** leg B3 (the conformance fitter: mermaid line `Classify / TargetRange (mob)` and body steps 2–3 now on the mob scale)
  - `systems.md` rows
  - `docs/reference/commands.md`: `power` (mob cell on the mob scale; the relation line gains band steps) and `powerband` (the mob-range column)
  - `.claude/skills/balance-tuning/SKILL.md` L87: "`TargetRange(tier, band)` for a mob" → the mob scale
  - `.claude/skills/add-core-system/SKILL.md` Q4 and `.claude/skills/add-domain-system/SKILL.md` Q7: one clause, beside the `ContributionKind` note, that a whole judged on a non-character scale passes a `PowerScale` key
- **Depends on:** nothing.
- **Out of scope:**
  - any label change;
  - the evaluator;
  - calibration;
  - Standards page panels;
  - changing any compiled default **except** adding `Mob: 0.0`.
- **Golden movement:** none from the scale, since the offset is 0. Derived references move the ref-vs-ref sim pins that use band ≥ 2 cells (`SimulationInvariantTests.OneBandHigher_ReferenceBuild_WinRate_Pinned` uses (2,3); `BaselineSweepTests`/registry tests if they pin empty-gear references). Re-pin those in WP1 and record the old → new values in the commit. (0,1) is unchanged, so the dev-world B1 scenarios don't move.
- **Exit criterion:** build + `dotnet test` green. With `Mob: 0.0`, every pre-existing audit, readout, `power`, `powerband` and conformance test passes unchanged. The new oracle/store/registry/derivation tests pass.

### WP2 — Simulation: ladder grading and the calibration kind

- **Scope:**
  - Postconditions 12–22.
  - `ResolvedCombatant.Source`, the evaluator pairing dispatch, `LadderGrade`, `LadderGradeSummary`.
  - `ReferenceComposition` (move; `SimulationPrefill.ForItem` calls it).
  - `ScenarioKind.Calibration` + `CalibrationSettings` + store validation/DTO.
  - `CalibrationPlanner`, `CalibrationAnalysis`, `CalibrationResult`, the runner leg, `PlannedRuns`.
  - `ICalibrationScenarioComposer` (registered in `SimulationModule`).
  - `CalibrationAdoption` (in `BalanceInspection/Standards/`).
  - `SimulateRunMode --calibrate/--anchor/--iterations/--all`.
- **Files:**
  - `Core/Modules/Simulation/**`
  - `Core/Modules/BalanceInspection/Standards/CalibrationAdoption.cs`
  - `Server/SimulateRunMode.cs`
  - `Hedron.Web/Services/SimulationPrefill.cs` (delegation only)
  - Tests under `Hedron.Tests/Simulation/`, `Hedron.Tests/Modules/BalanceInspection/` and `Hedron.Tests/Web/SimulationPrefillTests.cs`
  - `flow-33` (body + mermaid)
  - `systems.md` rows
  - `README.md` "Balance simulation (headless)" and `docs/features/simulation/simulation.md` (lines 9 and 82): `--scenario` is no longer the only required form; document `--calibrate`, `--anchor`, `--iterations`, `--all`
  - `.claude/skills/balance-tuning/SKILL.md` L101: "Combat scenarios grade against the standards' outcome tolerances" → the hunting ladder (ref vs mob) vs. the honesty check (ref vs ref)
- **Depends on:** WP1 (`HuntingLadder`, the resolved reference, `ScaleShift`/`BandSteps`).
- **Out of scope:**
  - Web panels;
  - compiled-default changes;
  - committing a calibration YAML under `content/dev-world/sim/` (the composer synthesizes it; a committed file would only duplicate the default);
  - any ticks-based metric.
- **Golden movement:**
  - The dev-world B1 scenario reports now carry `huntingLadder` verdicts (advisory FAILs, as resolved decision 2 records) instead of `equalCellWinRate`.
  - Any test asserting the B1 reports' verdict name re-pins here.
  - Ref-vs-ref pins keep their verdict names.
- **Exit criterion:**
  - Build + test green.
  - `simulate --calibrate --seed 42` on `DevWorld` writes a report and prints the table (manual, out of CI).
  - `simulate --all` on `DevWorld` prints four `huntingLadder` lines and a (0,1) cell mean.
- **As built (WP2 deviations, 2026-12-12):**
  - **`ICalibrationItemSource`** (new seam, `CalibrationItemSource` over the catalog, item projection and item readout). The plan's composer and runner both needed item content; one source serves `ShopUpgradesAt` (the composer) and `Find` (the runner's `itemLookup`), so the runner stays off the catalog. `CalibrationItem` carries the item's contribution reading, so the analysis needs no oracle.
  - **`SimulationRunner` gains two ctor dependencies:** `IBalanceStandardsRegistry` and `ICalibrationItemSource`.
  - **`CalibrationPlanner.Plan` takes `Func<string, CalibrationItem?>`** (not `PowerSnapshot?`); an unresolvable item fails fast (engine failure, exit 1). **`CalibrationPlanner.Count`** gives `PlannedRuns` without resolving items. Grid points are **distinct** whole-point losses (0.75 and 1.0 steps both round to 3 points at the defaults, so the default grid has 7 points, not 8).
  - **`CalibrationAnalysis.Analyze`** also takes the scenario (seed, N, anchor). The reference spacing's expected steps are computed in the planner through `PowerBudgetMath` over the registry's tunables (systems.md's "call `PowerBudgetMath` directly only…" note now names calibration's pure planner).
  - **`LadderGradeSummary.From(reports, tunables)`** takes the tunables (enumerating cells from (0,1) needs `CellAt`/`GlobalBandIndex`).
  - **`CalibrationAdoption`:** the weight and the mob offset are floored at 0 (the store rejects negatives; a negative measurement stays visible in the report). The offset rounds by multiplying by 20, so a measured midpoint such as 1.125 rounds up.
  - **`SimulateRunMode.RunAsync` gains an optional `TextWriter output`** (stdout; defaults to `Console.Out`), so the CLI tests assert printed lines without process-wide console capture. `--all` exits 1 if any run fails, else 2 if any file is invalid, else 0.
  - **The scenario DTO omits a null `calibration:`**, keeping saved combat/progression scenarios byte-identical (characterization golden unchanged).
  - **No B1 re-pins were needed:** no test pinned the B1 scenarios' verdict name.

### WP3 — Web: Standards page calibration and ladder surfaces

- **Scope:** Postconditions 23–26.
  - The hunting-ladder editor and the `scaleOffsets.mob` field.
  - The reference table: the derived build (via `ReferenceLadder.Derive` over candidate tunables), an override checkbox, the bonuses editor when overridden, and an "overridden" marker. This replaces today's "Authored → gear bonuses" coupling. The outcomes override stays its own control.
  - The mob target column.
  - The **Run calibration** form and progress (poll `SimulationRunService.Snapshot`); the latest calibration report (via `ISimReportReader`) with per-row **Adopt** (`CalibrationAdoption.Apply` → `SaveAsync`) and a `BandStep` preview.
  - The **Ladder grading** panel + **Re-run committed scenarios**.
  - `SimulationRunService` uses `PlannedRuns` for `TotalRuns`.
  - The Simulation page's calibration-report summary row.
  - The committed-content warning when the standards path is outside `Paths:DataDirectory` (Postcondition 24).
- **Files:**
  - `Hedron.Web/Components/Pages/{Standards,Simulation}.razor`
  - `Hedron.Web/Services/SimulationRunService.cs`
  - `Hedron.Tests/Web/SimulationRunServiceTests.cs`
  - `flow-33` (editor trigger leg)
  - the `simulation.md` feature doc's editor section
- **Depends on:** WP2.
- **Out of scope:**
  - auto-apply;
  - live reload;
  - a dashboard (guardrails);
  - editing `ReferenceStepMix` (compiled; read-only display);
  - per-cell ladder overrides (out by R-scope).
- **Exit criterion:**
  - Build + test green.
  - **Manual `DevWorld` web pass:**
    - edit and save a ladder rung (an invalid one is refused, nothing written);
    - override a cell and clear it again;
    - run calibration and watch progress reach the total;
    - under the plain DevWorld profile, see the committed-content warning before any save;
    - Adopt one weight into a **scratch** standards path (not dev-world's), confirming the restart-to-apply notice;
    - see the ladder grading for the B1 scenarios.
- **As built (WP3, 2026-12-12):**
  - **`StandardsCalibration`** (new, `Hedron.Web/Services/`, pure statics + `StandardsCalibrationTests`): latest calibration report, latest report per committed scenario, committed-scenario loading (what `--all` runs), adoption offers, an `IsAdopted` check, the `AdoptPreview` (band step before/after, largest anchor move per scale) and the Simulation page's one-line `Headline`. The plan named only the page and the run service; the selection/preview logic is lifted out of the razor so it is unit-tested (the `BaselineSweep` precedent).
  - **`DataPaths.DataDirectory` / `DataPaths.IsInside`** (Server) back the committed-content warning (`DataPathsTests`).
  - **`SimReportSummary.Calibration`** (additive): the reader already parses each report, so the history row carries the section for its one-liner.
  - **`SimulationRunService`** fixes `TotalRuns = PlannedRuns` at enqueue (a queued run shows its real size).
  - **Cells:** the `Authored` checkbox is gone. A cell is written when it has an override, an ability kit or an outcomes override; checking Override seeds the bonuses from the derived build.
  - **Adopt** saves the page's current document (unsaved edits included — stated on the page) and reloads the form; an offer the document already holds shows "adopted (restart to apply)". Offers skip a weight that rounds to the configured one, and the item fraction without in-cell evidence.
  - **Simulation page:** the Kind dropdown no longer offers `Calibration`, and loading a calibration scenario file is refused with a pointer to the Standards page (the form cannot author the section). A graded verdict with no rung shows `DESCRIPTIVE`, not `SKIP`.
  - **Manual DevWorld pass (2026-12-12):** the committed-content warning shows under plain DevWorld (no save made there). With `--Balance:StandardsPath=<scratch>`: an invalid rung (min > max) was refused with both store errors and no file written; a rung edit saved; overriding (0,2) wrote its `gearBonuses` and clearing it wrote `cells: []`; Run calibration progressed to 8800 / 8800 (22 matchups × 400) and the report refreshed — identical, field for field, to the CLI's seed-42 report; Adopt AttackPower 39 wrote only the scratch file with the restart notice; Re-run committed scenarios enqueued 5 runs, and the B1 rows graded `huntingLadder`. `content/` stayed clean throughout.

### WP4 — Closing pass (gated: OQ8 + OQ12 decided by the maintainer)

- **Scope:** Postconditions 27–31, following OQ11's bootstrap order:
  1. **Calibrate.** Run `simulate --calibrate --anchor 0,1 --seed <S> --iterations 400` on `DevWorld` with the current defaults. Record the report path, seed and N in the commit.
  2. **Adopt weights into `PowerBudgetTunables.Default.Weights`** (rounded ints).
     - Confirm `BandStep()` is unchanged (expected: the yardstick pins it, ± rounding).
     - Record how far the cell anchors moved (`TargetRange(0,1,Character).Min` before → after). The anchors are `Estimate` of the base build, so they move with the weights even though `BandStep`, band widths and the item rung don't (e.g. Mind/Spirit/Attunement → 0 drops the base by 30).
     - Confirm `BandSpan < BandStep` still holds. If not, re-set `BandSpan` in the same commit.
     - Mind, Spirit and Attunement → 0 (R13).
  3. **Confirm convergence.** Re-run calibration under the adopted weights. Every implied weight must lie within its noise band of the configured one. If not, iterate (at most 3 rounds), and stop and surface to the maintainer past that.
  4. **Set the mob offset.** From the converged run, set `DefaultScaleOffsets[Mob]` = the suggested *h* (rounded to 0.05).
  5. **Item fraction.** Set `DefaultContributionLadder[Item]` per OQ12 (default reading: stays 0.5). Record the item-evidence cross-check.
  6. **Switch the labels.** `RelativePowerSystem.Classify(ratio, rungDistance)` with `rungDistance = BandStepDistance + ScaleOffset(Mob)`; `ProgressionConstants` rung boundaries = `1`, `2`, `3`. No *h*-derived constant is written anywhere but `DefaultScaleOffsets`.
     - **XP shift, surfaced at the OQ8/OQ12 gate:** the anti-grind code is untouched, but adopted weights change every effective-power ratio, so kill-XP awards near the floor shift. The maintainer sees the before/after ratio for a fresh character vs. each B1 mob before WP4 lands.
  7. **Fix B1 per OQ8.** Use the conformance fitter (`conform`/Integrity) on the mob scale as the starting point for retunes. Iterate `simulate --all` until every B1 hunting mob passes its rung, then check audit-clean and the designation guards.
  8. **Re-pin every affected golden in one commit** (R17). The list is under Test plan.
  9. **Docs:**
     - `balance.md`: the outcome row and the reference-override row in the knob catalog, and the labels' outcome meaning;
     - the dev-world README's band targets: ladder-graded win rates;
     - `relative-power-system.md`: replace the ratio→label table, the calibration paragraph (386 power, B1 midpoint reads *even*) and "labels compress at higher tiers"; add one sentence that the label meaning assumes a character near its cell floor (a fresh character in the B1 sword and vest, about +0.8 steps, reads most +1 mobs as *easy*);
     - `power-model.md`: "scales for wholes";
     - `power-budget-system.md`: reference ladder and mob scale, including lines 221 and 240 (the fitter and audit re-classify inside the **mob-scale** `TargetRange`, and the zero-drift definition), and the yardstick note stated correctly (`BandStep` and widths survive adoption; absolute anchors move);
     - `simulation-engine.md`: outcome evaluation (two families) and the calibration kind;
     - `docs/reference/commands.md`: `consider` (label from the rung distance, not the ratio; *trivial* still the ratio);
     - `flow-17` step 0: the label rule (committed prose update, not "verify"); `flow-31`: verify only;
     - the `balance-tuning` skill: a "calibrate and adopt" recipe, plus L32 (knob table: `huntingLadder`, `scaleOffsets`, derived vs. overridden references), L36 (cut-points are rung boundaries 1/2/3 read with the mob offset, not ratios 0.85/1.12/1.30) and L111 ("Wholes vs. parts" mentions mob-scale wholes);
     - backlog: B1 pacing → PT-2 (R21), and a "Further power scales (elite/boss)" shaped-for-later note;
     - `systems.md`/`components.md` rows.
- **Files:**
  - `Core/Systems/PowerBudgetTunables.cs`
  - `Core/Modules/Progression/{ProgressionConstants.cs,Systems/RelativePowerSystem.cs,Systems/IRelativePowerSystem.cs}`
  - `content/dev-world/mobs/mob.b1.*.yaml` (+ `areas/area.b1.yaml` / `sim/*.yaml` if OQ8 re-bands)
  - `content/dev-world/README.md`
  - `docs/architecture/flows/flow-17-kill-mob-combat-initiation.md`
  - goldens under `Hedron.Tests/**`
  - the docs listed above
- **Depends on:** WP2 (WP3 preferred), OQ8, OQ12.
- **Out of scope:**
  - the tier step's magnitude (Phase 6);
  - pacing (PT-2);
  - the *trivial*/anti-grind boundary;
  - B2/B3 content.
- **Exit criterion:**
  - Build + `dotnet test` green.
  - `DevWorldLadderTests` (new) passes: every B1 hunting mob inside its rung at the pinned seed.
  - `DevWorldConformanceTests` is audit-clean.
  - The R18/R20 label fixtures pass.
  - No dev-world standards file exists.

**OQ8 options for the closing pass** (the maintainer decides; laid out here, not decided):

*(a) Rat (100%) and snake (99.5%), above the 98% in-cell ceiling:*

| Option | Effect | Tension |
|---|---|---|
| a1. **Retune them slightly harder** toward the mob-cell midpoint (e.g. raise HP or Body until 90–97%) | Both pass. They stay the Field's easiest prey. | Small coin/XP feel change. The "near-certain win" onboarding moment softens slightly. |
| a2. **Raise the in-cell ceiling globally** (e.g. 98% → 100%, which makes the in-cell rung floor-only) | Both pass unchanged. | The ladder loses its "too easy" detection in every cell, not just (0,1). R1's shipped value changes (the designer may edit it, R3). |
| a3. **Floor-only at the lowest cell** | Both pass unchanged. | **Conflicts with resolved decision 8** (no Band 1 special case) and with "per-cell target overrides: out". It needs that decision reopened. |
| a4. **Accept the FAIL as recorded debt** | Nothing changes. | It breaks R16 ("every B1 hunting mob passes its rung") and the planned `DevWorldLadderTests` CI guard. |
| a5. **Replace them** with stronger in-cell mobs | Both pass. | Content churn. The "≥3 hunting mobs inside the designation" guard must stay green. |

*(b) Wild dog (67%) and boar (49%), below the 75% in-cell floor:*

| Option | Wild dog | Boar |
|---|---|---|
| b1. **Retune weaker** (fit to the mob-scale (0,1) midpoint ⇒ ≈85% by the offset's construction) | passes | passes |
| b2. **Re-band to (0,2)** (the +1 rung, 35–65%) | **fails**: 67% is above 65%, so it would also need a small retune | passes as-is (49%) |
| b3. Mix: retune the dog, re-band the boar | passes | passes |

Re-banding the boar to (0,2) also requires one of:
- widening `area.b1`'s designation to bands 1–2;
- accepting an out-of-designation warning (the conformance guard requires designated areas, but the out-of-designation check is advisory);
- moving the boar out of the Field.

Rat, snake and wild dog keep "≥3 inside the designation" either way. Coin rises by band (9–13 for the boar) still holds. Its sim scenario keeps the (0,1) reference, so it is graded at offset +1.

## Content tooling impact

*(INV-18: every new knob is authored and inspected on the Standards page; calibration is readable there and from the CLI.)*

- **Standards YAML** (the file at `Balance:StandardsPath`; optional — absent means the compiled defaults):

  ```yaml
  huntingLadder:              # absent → R1 defaults; present → replaces the list
    - { offset: -1, min: 0.95 }
    - { offset: 0,  target: 0.85, min: 0.75, max: 0.98 }
    - { offset: 1,  target: 0.50, min: 0.35, max: 0.65 }
    - { offset: 2,  max: 0.20 }
  tunables:
    scaleOffsets: { mob: 1.1 }   # sparse merge; character is always 0
  cells:
    - tier: 0
      band: 2
      gearBonuses: { attackpower: 2 }   # PRESENT ⇒ overrides the derived reference (an empty map = the base build)
                                        # ABSENT  ⇒ derived (ReferenceLadder.Derive)
  ```

- **Scenario YAML** (`Calibration` kind; normally composed, not hand-written):

  ```yaml
  kind: Calibration
  name: calibration.t0b1
  seed: 42
  iterations: 400
  maxTicksPerRun: 100
  sides:
  - combatants:
    - { source: ReferenceBuild, policyId: melee-only, tier: 0, band: 1 }
  calibration:
    items: [item.b1.leather_vest, item.b1.short_sword]
    marginalBandSteps: 0.5
    offsetGridStep: 0.25
    offsetGridMax: 2.0
  ```

- **CLI** (designer). The configured weights shown are today's compiled defaults; the measured numbers are illustrative:

  ```
  $ simulate --calibrate --seed 42
  Calibration: anchor (0,1), seed 42, N=400 per point, band step 40 power
  yardstick: +3 Body, +3 HpMax (tier baseline ÷ bands, whole points) = 0.90 band steps, win 68.5%
  score         configured  delta  implied   diff   note
  AttackPower        8        +3     30.0   +22.0
  Defense            8        +3     19.0   +11.0
  Body              10        +2      0.4    -9.6   no measurable effect
  HpMax              2       +10     11.6    +9.6
  Mind               1       +20      0.0    -1.0   no measurable effect
  Spirit             1       +20      0.0    -1.0   no measurable effect
  Attunement         1       +20     -0.1    -1.1   no measurable effect
  ManaMax / StaminaMax / AstraMax   0   …   0.0   no measurable effect
  reference spacing (0,1)→(0,2): 1.42 band steps measured (expected 1.00)
  hunting offset: 85% reached at gap 0.62 steps → suggested offset 1.10 (mob-cell midpoint)
  items (measured vs reading, band steps)
    leather vest (0,1)   +0.31   reads +0.20
    short sword  (0,1)   +0.62   reads +0.40
  item fraction: meaning "two in-cell items ≈ one band step" → 0.50 (current 0.50); in-cell mean 0.47
  overridden cells: none
  report: data/sim/reports/…json
  ```

  ```
  $ simulate --all
  b1-combat-rat        (0,1) ref vs a field rat (0,1)   in-cell 75–98%  win 100.0%  FAIL (above window)
  b1-combat-snake      (0,1) ref vs a grass snake (0,1) in-cell 75–98%  win  99.5%  FAIL (above window)
  b1-combat-wild-dog   (0,1) ref vs a wild dog (0,1)    in-cell 75–98%  win  67.0%  FAIL (below window)
  b1-combat-boar       (0,1) ref vs a boar (0,1)        in-cell 75–98%  win  49.0%  FAIL (below window)
  b1-progression       targetReached PASS
  cell (0,1): mean 78.9% over 4 graded mobs (descriptive)
  ```

- **Standards page** (WP3):
  - the hunting-ladder table;
  - the mob offset;
  - reference ladder columns (derived build | override ☐ | bonuses | overridden marker);
  - a mob range column;
  - the Run calibration form;
  - the latest calibration report with Adopt buttons;
  - the Ladder grading panel with Re-run committed scenarios.
- **Admin commands:** no new verbs. `power <mob>` shows the mob-scale cell and band-step distance; `powerband` shows the mob range.
- **TemplateRegistry entries:** none.
- **Report artifact:** an additive `calibration` section and `verdicts[].grade`. The schema stays at 1, and old reports still read.

## Cross-cutting surfaces stressed

*(Ground rule 9 / INV-19. The architecture brief's **Build now** rows are gaps this slice closes. Its **Defer**/**Separate** rows are acknowledged debt with backlog homes.)*

| Surface | Classification | Note |
|---|---|---|
| **Oracle: whole-block scale** (mob vs character) | **Gap exposed → closed in WP1** | Without it every mob consumer would subtract an offset by hand (5c's "three hand-rolled `thirdStep`s"). A required `PowerScale` parameter forces every one of the 10 call sites through `ScaleShift` (single home). It follows the `ContributionKind` precedent: a plain data key, so `PowerBudgetSystem_has_no_domain_module_dependency` still holds. |
| **Outcome grading families** (hunting vs. honesty) | **Gap exposed → closed in WP2** | Today one tolerance set grades every pairing. The evaluator's pairing dispatch is the one home, read by the CLI, the page and CI alike (INV-19). |
| **Reference builds within a tier** | **Gap exposed → closed in WP1** | Empty-gear dense fill made (0,1)–(0,3) identical. `ReferenceLadder.Derive` is one pure function for the registry, the preview and the sim. |
| **"Price a part by running it"** (calibration, item evidence) | **Gap exposed → closed in WP2** | It is the third `ScenarioKind`, on the existing store, runner, queue and artifact. Item evidence reuses `ReferenceComposition`, which moves out of `SimulationPrefill`, so two composers can't diverge. |
| Commands (`power`, `powerband`) | Adequate | Existing command framework; additive message fields. |
| Output (`consider`, readouts) | Adequate | Phrases unchanged. Label selection lives in `RelativePowerSystem`. No new lexicon or catalog rows. The consider phrasings are already inline in `ConsiderCommand`, and this slice doesn't touch them (message-catalog backlog unaffected). |
| Persistence: entity domain (INV-22/23) | Adequate (N/A) | **Level 1:** no entity construction path is added or changed. Calibration's sandbox combatants are throwaway `SandboxWorld` entities (never `PersistentEntity`, existing guard). **Level 2:** no component is added or touched. **Level 3:** no `SaveEntityAsync` call. |
| Persistence: standards file | Adequate | `YamlDocumentFile` + `SaveAsync` validation reused. New sections merge sparsely like `contributionLadder`. Adopt is a normal save. |
| Event bus | Adequate | None used (see Events fired). |
| ECS queries | Adequate | No new queries. `SimCombatantFactory.Materialize` is unchanged apart from the resolved reference. |
| Broadcast / sessions | Adequate (N/A) | None. |
| Time / randomness (INV-26) | Adequate | Every fight is seeded via `DeriveRunSeed`. Calibration reuses the scenario seed across matchups (common random numbers). `GeneratedAt` comes from `IClock`. The pure analysis has no RNG. |
| Content templates | Adequate | `IContentDefinitionCatalog.List/Load` (the `SimCombatantFactory` precedent) for shop stock + item templates. `IItemPowerProjectionSystem` for parts. |
| Configuration | Adequate | Everything lives in the standards document. `ReferenceStepMix` is compiled and displayed read-only. Promoting it to a document field later changes no consumer. |
| Modules | Adequate | No new module. Simulation → BalanceInspection is an existing dependency direction. |
| Sim run kinds / web background jobs | Adequate | The `ScenarioKind` seam was built for this. `SimulationRunService` is reused unchanged except `TotalRuns`. |
| Live standards reload | **Acknowledged debt** | Restart-to-apply remains (R11). Backlog: *Live balance-standards reload*. |
| Ability pricing via the reference kit | **Acknowledged debt** (shaped for later) | Calibration's item evidence is keyed by `ContributionKind`, and the `AbilityKit` field stays inert. It lands with ability authoring (5c follow-ups; backlog *Slot-class gear budgets* is a sibling). |
| Progression-rate expectations family | **Acknowledged debt** | Out of scope. Backlog: *Progression-rate expectation tolerances*. |
| Further power scales (elite/boss) | **Acknowledged debt** (shaped for later) | New `PowerScale` members + defaults would need no oracle code change. WP4 adds a backlog note. |
| Live tier vs. oracle tier (derived AP/Def) | **Acknowledged debt** (pre-existing) | Cross-tier reference spacing and live tier power exceed the oracle's `TierSpan`. Calibration reports the spacing honestly. Backlog: *Ascension tier tuning and the tier projection gap*. Phase 6 scope. |

**Concurrency posture (INV-31).**
- No new thread and no new shared mutable state.
- **Page-launched calibration** runs on `SimulationRunService`'s existing single drain loop. Each fight is confined to its own `SandboxWorld`.
- **Shared reads** go to immutable singletons (`IBalanceStandardsRegistry`, `PowerBudgetTunables`, `IAbilityRegistry`) and the disk-backed `IContentDefinitionCatalog`. That is the same posture `SimCombatantFactory.Resolve` already has on that thread.
- **Adopt** runs on the Blazor circuit and writes the standards file through `SaveAsync` (the existing last-writer-wins posture). It never mutates the composed tunables, which stay load-once.
- **The CLI** is single-threaded apart from the existing `Parallel.For` over sandboxes.
- **No new thread mutates live world components.**

## Flows introduced or modified

| Flow | Change | WP |
|---|---|---|
| [flow-33 — Simulation run](../architecture/flows/flow-33-simulation-run.md) | **Extended.** <br>• A third kind leg, *Calibration*: composer → planner → N batches on common seeds → analysis → one artifact. <br>• Step 8 rewritten for the pairing dispatch (hunting ladder vs. honesty check). <br>• New triggers `--calibrate`/`--all` and the Standards page's Run calibration and Re-run committed scenarios. <br>• `PlannedRuns` in the editor leg. <br>• The Invariants block notes the shared seed across matchups. <br>• Body **and** mermaid; index row summary updated. | WP2 (engine/CLI), WP3 (editor leg) |
| [flow-29 — Bulk content generation / content tooling](../architecture/flows/flow-29-bulk-content-generation.md) | **Modified (body + mermaid).** <br>• The Standards preview line `PowerBudgetMath.TargetRange / ContributionRange(candidateTunables, …)` gains the scale argument and the mob column; the derived-reference preview is added to the same note. <br>• Leg **B3** (the conformance fitter): the mermaid's `Classify / TargetRange (mob)` and body steps 2–3 run on the **mob** scale. | WP1 |
| [flow-17 — Kill mob / combat initiation](../architecture/flows/flow-17-kill-mob-combat-initiation.md) | **Modified (prose, committed).** Step 0 says consider "classifies the effective-power ratio into one of five labels"; it becomes: *trivial* by the ratio, the other labels by rung distance (band steps + the mob offset). No mermaid change. | WP4 |
| [flow-31 — Progression award](../architecture/flows/flow-31-progression-award.md) | **Verify only.** Anti-grind still consumes `Ratio` only; `BandStepDistance` is additive. | WP4 |

No new canonical flow. Calibration is a leg of flow-33, not a new journey.

## Test plan / Verification

*(INV-25; rubric in [07-testing.md](../architecture/07-testing.md). Assertions are on decisions, data and message types/recipients, never exact prose.)*

**WP1**
- **System-unit, oracle** (`PowerBudgetSystemTests`, append):
  - `Classify(p, Mob) == Classify(p + ScaleShift(Mob), Character)` over a power sweep.
  - `TargetRange(t, b, Mob)` equals the shifted character range for every cell.
  - `ScaleShift` rounding: a half step lands away from zero.
  - `Mob: 0.0` ≡ `Character` for every cell, which is the behavior-neutral default.
  - A missing scale key throws.
  - The `BandSteps` facade ≡ `PowerBudgetMath.BandSteps`; `ScaleOffset(scale)` ≡ `ScaleOffsets[scale]`.
  - `UniformTrackedGainBandSteps(d) × BandStep == Σ w[tracked] × d` for several weight sets (weight-independence in band steps); 3 at the defaults → 0.90.
  - The statics ≡ the facade, with scale.
  - `DefaultScaleOffsets` contains every `PowerScale`.
- **System-unit, store** (`BalanceStandardsStoreTests`):
  - The `huntingLadder` default when absent.
  - Round-trip.
  - A throws/refusal test for each structural error in Postcondition 7.
  - The non-monotonic-window warning.
  - `scaleOffsets` sparse merge, unknown key, negative, non-finite and non-zero-`character` errors, and round-trip.
  - `gearBonuses` presence semantics: absent → derived, `{}` → override, round-trip.
  - Update the standards YAML characterization golden.
- **System-unit, derivation/registry** (`BalanceStandardsRegistryTests` + `ReferenceLadderTests`, new):
  - Band 1 gets an empty bonus at every tier.
  - Every cell's derived reference classifies into its cell on the character scale, with floor error < the largest mix weight.
  - Adjacent in-tier cells differ by ≈ `BandStep`.
  - A zero-weight mix score is skipped and the mix renormalized.
  - An override wins, with `IsReferenceOverridden`/`OverriddenCells`.
  - `ReferenceLadder.Derive` equals the registry's resolved bonuses (preview parity).
- **System-unit, mob consumers** (`BalanceAuditSystemTests`, `MobPowerReadoutSystemTests`, `TemplateConformanceSystemTests`): with a non-zero mob offset fixture,
  - the audit and readout classify on the mob scale;
  - the fitter fits to the mob-scale midpoint;
  - the items' contribution results are unchanged.
- **Command/handler tier** (`PowerCommandTests`, `PowerbandCommandTests`):
  - The mob readout's computed cell is the Mob-scale classification. The self readout stays Character.
  - `powerband` rows carry `ScaleRanges[Mob] == TargetRange(t, b, Mob)`.
  - Message type and actor-only recipient.
- **System-unit, relative power** (`RelativePowerSystemTests`):
  - `BandStepDistance == BandSteps(target − subject)`.
  - Labels are unchanged in WP1.
- **System-unit, sim combatant factory** (`SimCombatantFactoryTests`, append):
  - `Source` is set for each `CombatantSourceKind`.
  - A `ReferenceBuild` at (0,2) resolves to the derived bonuses.
  - An overridden cell resolves to the override.
- **Architecture guard:** `PowerBudgetSystem_has_no_domain_module_dependency` and `Band_step_is_computed_only_in_PowerBudgetTunables` still pass. `PowerScale` lives in `Core/Systems` with no module import.
- **Re-pins (WP1):** ref-vs-ref sim pins that use band ≥ 2 references (`OneBandHigher_ReferenceBuild_WinRate_Pinned` (2,3)), and any registry/baseline-sweep test pinning empty-gear references.

**WP2**
- **System-unit, evaluator** (`SimOutcomeEvaluatorTests`):
  - The pairing matrix: ref-vs-mob with the mob on side A and on side B; an `Inline` side **with** a cell vs. `MobTemplate` (graded on the ladder); an `Inline` side **without** a cell (not graded on the ladder, with a reason).
  - Each rung at the inclusive window edges (PASS) and just outside (FAIL).
  - An offset outside the rungs → `Passed = null`.
  - All draws → skipped.
  - Ref-vs-ref verdict names and math unchanged; mob-vs-mob skipped.
  - `LadderGrade` populated.
- **System-unit, `LadderGradeSummary`:**
  - The mean covers only graded mobs; descriptive rows are excluded.
  - "No mobs" cells within the span.
  - No reliance on `Reason`.
- **System-unit, `CalibrationAnalysis`** (pure, synthetic counts):
  - The implied-weight formula.
  - The logit continuity correction at 0 and N wins.
  - The noise flag on both sides of the threshold.
  - A negative implied value is shown and flagged, never clamped.
  - An unmeasurable yardstick (`p_Y` outside [0.05, 0.95], or within the noise threshold of `p₀`) → no suggestions.
  - The yardstick size is taken from `UniformTrackedGainBandSteps`, never recomputed from `BandsPerTier`.
  - Offset crossing interpolation; `h = g* + 0.5`, rounded to 0.05.
  - Beyond the grid → no suggestion.
  - The non-monotonic grid note.
  - The item steps and the fraction check.
- **System-unit, `CalibrationPlanner`:**
  - Point count = 3 + score rows + grid points + items.
  - Δ formula, including weight 0 → `0.5·BandStep`.
  - Each marginal touches exactly one score.
  - The offset opponent is shifted along the tracked scores and clamped ≥ 1.
  - Spacing is omitted at the top cell.
  - `*Current` scores are excluded.
- **System-unit, `CalibrationScenarioComposer`:**
  - It enumerates shop base-stock items with stat bonuses at the anchor cell, ordinal-sorted.
  - It excludes unbanded items, other-cell items and items without bonuses.
- **System-unit, `CalibrationAdoption`:**
  - Each choice changes exactly one field.
  - Weight rounding half-away; offset rounding to 0.05.
  - The input document is unchanged (immutability).
- **System-unit, scenario store** (`SimScenarioStoreTests`):
  - Calibration-kind validation (side count, combatant source, required section, section invalid on other kinds, non-positive grid values).
  - YAML round-trip.
- **Flow tier, runner** (`SimulationRunnerTests` + `SimulationInvariantTests`):
  - A small-N calibration (N = 20, two scores via a minimal fixture tunables) is identical for the same seed and for `maxParallelism` 1 vs. default.
  - `onRunCompleted` count == `PlannedRuns`.
  - Cancellation throws and writes nothing.
  - A ref-vs-mob combat pin asserts the `huntingLadder` verdict and its `LadderGrade`.
- **Report round-trip** (`SimReportWriterTests`/`SimReportReaderTests`):
  - A report with `Calibration` + `Grade` writes → reads equal.
  - A pre-slice report fixture still reads.
- **CLI tier** (`SimulateRunModeTests`):
  - `--calibrate` exits 0 and writes a report with a calibration section.
  - A bad `--anchor` exits 2.
  - `--all` runs every scenario in a temp directory, skips calibration files, and prints a cell-mean line (asserted by presence, not prose).
- **Web service tier** (`SimulationPrefillTests`): `ForItem` output is unchanged after the `ReferenceComposition` move (parity pin).
- **Re-pins (WP2):** tests asserting the B1 scenarios' verdict name (now `huntingLadder`).

**WP3**
- **Web service tier** (`SimulationRunServiceTests`): calibration `TotalRuns == PlannedRuns`, and the completed count reaches it.
- **Manual:** the `DevWorld` web pass in the WP3 exit criterion. Razor rendering isn't unit-tested (presentation).

**WP4**
- **Relative-power label fixture** (rewrites the band-midpoint fixture; checks **rungs, not copied numbers**):
  - It is pure: it calls `Classify(ratio, rungDistance)` directly, with `rungDistance = BandSteps(target − subject) + ScaleOffset(Mob)`. Subject power is `TargetRange(1, 2, Character).Min`, the derived reference's floor. Targets are interior points (`Min + 1` and `Max − 2`) of the oracle's `TargetRange(·, ·, Mob)` for offsets −1, 0, +1, +2 and +3.
  - Labels must be easy, easy, even, dangerous and deadly (R18).
  - **Follows-the-offset fixture:** with test tunables at two different mob offsets, the same rung probes give the same labels (the labels track *h* with no constant change). The rung boundaries are asserted to be exactly 1, 2, 3.
- **R20 fixture:** a fresh character vs. each committed B1 mob reads *easy*, and a synthetic (0,3) mob-scale target reads *dangerous* or worse.
- **The trivial boundary** (existing ratio test) is unchanged. The anti-grind **code** is unchanged, but adopted weights move ratios: advancement tests that pin ratios under `PowerBudgetTunables.Default` either re-pin in the closing commit or move onto the frozen `TestTunables` (preferred), which then proves the award path itself is untouched.
- **`DevWorldLadderTests`** (new, dev-world tier):
  - Each committed reference-vs-mob scenario's `huntingLadder` verdict passes (R16).
  - It runs at the committed seed and N = 200, the same order of cost as existing sim pins. This is grading, not a sweep (R12).
- **`DevWorldConformanceTests`:** audit-clean under the adopted defaults (mob scale), and the designation/≥3 guards.
- **The single re-pin commit** (R17):
  - oracle numeric tests that use `PowerBudgetTunables.Default`;
  - `SimulationInvariantTests` pins;
  - the progression-rate pins;
  - the dev-world sim pins;
  - `RelativePowerSystemTests` / `ConsiderCommandTests` label expectations;
  - `PowerbandCommandTests`;
  - the standards characterization golden.

  **Recommended:** give the oracle math tests a frozen `TestTunables` fixture so future adoptions stop churning formula tests.
- **Calibration at production N:** manual, out of CI (R12). The report path, seed and N are recorded in the WP4 commit.

**Skipped, and why:**
- the exact prose of verdict reasons, CLI tables and the Standards panels (presentation; the rubric skips exact prose);
- the empirical accuracy of implied weights (a measurement, not a contract; the WP4 convergence re-run is its check);
- calibration sweeps in CI (R12);
- Razor rendering (manual pass).

**Testability gap:** none. Every chance path already goes through `SeededRandom` (INV-26), and planning/analysis are pure.

## Design notes

*(Durable rationale; survives into the shipped balance docs.)*

- **The balance system's shape: three layers.**

  | Layer | Role | Today |
  |---|---|---|
  | **Targets** | what a band *means*, stated as outcomes | outcome tolerances + reference builds in the standards document |
  | **Estimate** | the instant, pure oracle every authoring surface reads | weights, band span, classification, the 5c contribution ladder |
  | **Ground truth** | the simulator | combat / progression-rate scenarios, the baseline sweep |

  **Every number in the estimate layer is a stand-in for an outcome, and is checked against the simulator, never hand-tuned in isolation.** That rule keeps the system from growing into a parallel hand-maintained game model as power sources multiply: a new source (a spell, an effect, a slot class) is priced by "run it against the reference ladder", not by a new formula.
- **Calibrate by marginal effect.** For each score, the report measures what +Δ of that score does to the reference build's outcomes against the ladder, converts it into band steps against a weight-independent yardstick (a uniform gain of the tracked scores; see *Planner decisions*), and reports the **implied weight** beside the configured weight. The same measurement later prices an ability ("add it to the reference kit") and an item ("the reference wearing it"), which is the general seam power-model rule (b) needs.
- **Two outcome families, not one: honesty and hunting.** A calibrated oracle means **equal power ≈ an even fight**. That is an *engine* fact, checked by **symmetric** matchups (reference against reference): equal cell about 50%, one band higher wins. The old `OutcomeTolerances` (50% ± 10%, ≥ 65%) were never wrong; they were applied to the wrong pairing. They survive as the **oracle honesty check** and as calibration's measuring scale. The **hunting ladder** (R1) is a *world-design* fact about **player against mob**: a band's mobs are prey for that band's players. Each family grades only its own pairing.
- **Mobs sit on an offset scale (the hunting offset).** The two families together force a structural fact. If equal power is even, a mob the cell's reference beats 85% of the time must be weaker than that reference in real power, by about one band step (the +1 rung is about 50%). Characters can't absorb that gap, because a fresh character *is* the floor of (0,1) ([power-budget-system.md](../features/progression/power-budget-system.md), "Wholes vs. parts"). So a mob's authored cell is read on its own scale: **mob cell *c* = the character-scale cell *c*, shifted down by the hunting offset** (one standards value, in band steps).
  - **What reads through it:** every place a mob is judged against a cell, that is, the band-drift audit, the conformance fitter, the mob editor readout, `power <mob>` and the mob forward-design range.
  - **What doesn't:** characters, items (their own contribution ladder), live relative-power reads (`consider` and anti-grind compare raw effective power, so they need no offset), and PvP.
  - **Precedent:** this is the 5c precedent applied to wholes. A plain data key selects the scale, and the oracle learns no domain concept ([power-model.md](../design/power-model.md)).
  - **The value is measured, not hand-set:** calibration reports *g\**, the gap at which the reference wins the in-cell rung's target. The offset is `h = g* + ½`, which puts that gap at the mob-cell **midpoint**, where the conformance fitter places mobs.
  - **Assumed uniform:** *h* is measured at the anchor cell only and assumed to hold in every cell. The ladder grading of other cells' scenarios is its check.
- **`consider` labels read distance in band steps.** Live danger is `(target − subject) ÷ BandStep()` over effective power, the ladder's own unit. Unlike a ratio it doesn't compress at higher tiers, because the band step is constant. With mobs on the offset scale, an in-cell mob sits about *g\** = `h − ½` steps below the player (*easy*), a +1 mob about level (*even*), and a +2 mob about a step above (*dangerous*). *Trivial* stays the anti-grind **ratio** floor (R19), so the reading carries both a ratio (anti-grind) and band steps (labels): one read, two consumers, each with its own unit.
- **Suggest, never auto-apply.** The report is advisory. Adopting a weight is a Standards-page edit under `balance-tuning`, with goldens re-pinned in the same commit. No auto-fitting loop.
- **Scope guardrails (the "not an application" line).** Out of scope, deliberately, until real content proves the need:
  - multi-variable or cross-score interaction sweeps;
  - automated weight fitting/regression;
  - a balance dashboard;
  - procedural stat-block synthesis from targets.

  Surfaces stay as they are: Standards-page fields and tables, `simulate` reports, editor readouts and CI checks.

### Planner decisions (implementation-planner, 2026-12-12)

- **The calibration yardstick is the tier baseline ÷ `BandsPerTier`, not the reference-ladder spacing.** *(OQ3; surfaced as OQ13 for confirmation.)*
  - **Why not the spacing.** Each step of the derived reference ladder is measured in power under the *current* weights. If `AttackPower` is under-weighted, one "band step" of the mix buys a lot of attack power and is huge in outcome terms. Every implied weight is then deflated by the same unknown factor, so the measurement would be circular.
  - **Why the tier baseline.** The oracle *defines* `BandStep = TierSpan / BandsPerTier`, and `TierSpan = Σ w[tracked] × TierBaselineStep`. So a gain of `+d` in **every** tracked score is worth `UniformTrackedGainBandSteps(d)` band steps whatever the weights are (the conversion's single home is `PowerBudgetTunables`; calibration never divides by `BandsPerTier`).
  - **A one-band yardstick, in whole points.** The yardstick matchup is `R + d` on every tracked score vs. `R`, with `d` = the whole number whose `UniformTrackedGainBandSteps(d)` is closest to 1 (3 at the defaults, worth exactly **0.90** steps: +3 Body, +3 HpMax). Equal raw gains keep it weight-independent, and the exact step value replaces the non-integer "+3.3". A full-tier yardstick (≈3 steps) is rejected: it would sit near 100% and saturate the corrected logit.
  - **Unmeasurable yardstick, defined:** `p_Y` outside [0.05, 0.95], or `|p_Y − p₀|` under the no-effect threshold. The report then makes no weight or offset suggestions.
  - **A consequence:** the implied tracked weights reproduce the current `TierSpan` to first order. Adopting weights therefore **keeps `BandStep`, the band widths and the item rung (in power) fixed**, apart from integer rounding, and the bootstrap converges in one round. The **absolute anchors move**: `TargetRange.Min` is `Estimate` of the base build, so every cell's character range shifts with the weights (Mind/Spirit/Attunement → 0 alone drops it by 30). WP4 records the shift. The tier step's magnitude stays Phase 6's concern.
  - **What it measures:** the oracle's *definition* of a tier, not live ascension. The sim's residual keeps `AttackPower`/`Defense` fixed when Body moves, while a live Body gain also raises derived attack power. That matches the additive oracle and the acknowledged tier-projection debt.
  - **The spacing stays visible.** It is still measured, as the reference-spacing readout and the honesty view: it should read ≈ 1.0 after adoption.
- **Calibration metric (OQ3).**
  - The decisive win rate, draws excluded. No ticks tiebreak: pacing is PT-2's.
  - It is compared in logit space with a continuity correction, `p̂ = (wins + ½)/(decisive + 1)`, so near-saturated points don't blow up.
  - Each matchup is a mirror: inline `R(c)+Δ` vs. inline `R(c)`, the anchor's policy on both sides.
  - Every matchup reuses the scenario seed (run *i* ↔ `DeriveRunSeed(seed, i)`). These common random numbers cancel most fight-to-fight noise in a difference, and the report stays deterministic.
  - Δ for score *s* = `max(1, round(marginalBandSteps × BandStep / max(w_s, 1)))`, about half a band step at the configured weight. A weight-0 score gets half a step's worth of raw points.
  - `steps_s = y × (L(p_s) − L(p₀)) / (L(p_Y) − L(p₀))`, where `y = UniformTrackedGainBandSteps(d)` is the yardstick's exact size in band steps. The implied weight is `steps_s × BandStep / Δ_s`.
  - Default N = 400 per point.
  - **No measurable effect** is flagged when `|p_s − p₀| < 2·√(2·p̄(1−p̄)/N)`. This unpaired threshold is conservative under common random numbers, about ±7 points at N = 400.
  - A negative implied weight is shown as measured and flagged, never clamped.
  - The rows are every weighted score except the `*Current` pools, since `Materialize` fills current = max.
- **Scores are measured as snapshot scores.** `Materialize` keeps a snapshot's `AttackPower`/`Defense` fixed via the residual even when Body moves. So a Body row measures Body's *own* effect, which matches the oracle's additive model where a live entity's derived attack power is counted under `AttackPower`. If raw Body has little melee effect beyond what it derives, calibration says so. Its weight then falls, and HpMax carries most of the tier yardstick.
- **The hunting offset is anchored at the mob-cell midpoint.** *(OQ10; surfaced as OQ14.)*
  - **Method.** The opponent is the reference moved *down* by *g* band steps along the tracked scores, using the yardstick's direction (an equal raw loss on every tracked score) so the gap is weight-independent. *g* runs over a grid (0.25 to 2.0 in steps of 0.25); each grid point is rounded to whole points and its actual gap recomputed through `UniformTrackedGainBandSteps` before interpolation. The run finds *g\**, where the reference's win rate crosses the in-cell rung's `target` (logit-interpolated).
  - **The suggested offset is `h = g* + 0.5`.** The conformance fitter fits mobs to a cell's **midpoint**, so a fitted in-cell mob then sits exactly at *g\** and wins ≈ the target. Using `h = g*` would put the target at the mob cell's *floor*, so a fitted mob would land half a step stronger, which is the wrong side of the window.
  - **Consequence, accepted:** a mob cell spans a whole band step, which is wider than the in-cell window in outcome terms. A mob at the drift-clean edge of its cell can still FAIL its rung. The oracle is the estimate and the ladder is the judge, as the design intends.
- **Reference ladder derivation (OQ2).**
  - **Mix.** `bonus(t, b)` spreads `(b − 1) × BandStep` power across a **fixed player-shaped mix** of equal power shares: `AttackPower`, `Defense` (gear), `Body`, `HpMax` (the kill-XP `CombatTracks`). A player climbing a tier both buys gear and levels the combat tracks, so adjacent references differ the way real players do (half gear, half progression).
  - **Rounding.** The bonus is converted to score units through the current weights and **floored** *(as built in WP1; the draft said "rounded half-away", which can overshoot the floor by up to half of every mix weight — 14 power at the defaults — and break Postcondition 9's "< largest mix weight" bound)*. A top-up then adds +1 to the lowest-weight mix score until `Estimate ≥ TargetRange(t, b, Character).Min`, so the reference sits at the cell floor, never below it and above it by less than the smallest mix weight. A zero-weight mix score is skipped and the rest renormalized. At the defaults (0,2) is AttackPower +1, Defense +1, Body +1, HpMax +7 (exactly one 40-power band step).
  - **Tiers.** Band 1 of every tier gets no bonus, so (0,1) stays the fresh character, and every tier's band-1 reference is the base build plus the tier.
  - **Display.** The mix is a compiled `BalanceStandardsDefaults.ReferenceStepMix`, shown read-only on the Standards page. Per-cell overrides are the designer's lever (R7).
- **Item fraction (R15).** *(Surfaced as OQ12.)*
  - The 5c rung is `[k·w, (k+1)·w)` band steps for global cell *k*. "Two in-cell items ≈ one band step" fixes `w = ½` in band steps **independent of the weights**. Under the yardstick above, `BandStep` itself is preserved by adoption, so the rung in power doesn't move either.
  - Read literally, the "re-derivation" therefore **confirms 0.5**, and the substantive work is the cross-check: each committed in-cell shop item should measure ≤ *w* steps and the pair ≈ 1 step.
  - The illustrative numbers (short sword +0.62 measured) would be a **content** finding: retune or re-band the sword. They would not change the fraction.
  - The maintainer confirms or corrects this reading before WP4.
- **`consider` cut-points (OQ7).**
  - With references at the cell floor and mobs on the offset scale, a mob in mob-cell `c + o` spans band-step distance `[o − h, o + 1 − h)` from that cell's reference. A label is uniform across a whole rung only if its cut-points sit on those boundaries: *Even* ≥ `1 − h`, *Dangerous* ≥ `2 − h`, *Deadly* ≥ `3 − h`. This replaces the advisor's suggested midpoint-centred ±0.5 values, which would split a fitted in-cell mob (at distance `0.5 − h`) between *easy* and *even*.
  - **Where *h* lives (spec gate, Blocking #1).** *h* has **one home**, `ScaleOffsets[Mob]`. The labels don't copy it into constants: `Relate` reads `ScaleOffset(Mob)` from the oracle and compares the **rung distance** `BandStepDistance + h` against integer rung boundaries 1, 2, 3 in `ProgressionConstants`. That is equivalent to cut-points `1 − h`, `2 − h`, `3 − h`, PvP included, but adopting a new offset on the Standards page moves the mob scale and the labels together. *Rejected:* compiled `1 − h` constants (two homes for *h*; a Standards-page adoption would silently break R18). The earlier "as decision 19 says" was a mis-citation: decision 19 only fixes band-step distance as the unit.
  - The rung-based fixture probes points inside each rung, not the exact edges, because `ScaleShift` rounds `h × BandStep` to whole power. A second fixture changes the test tunables' mob offset and checks the labels follow.
  - A known side effect for PvP: an equal-power player reads *even* (distance 0 ≥ 1 − h when h ≥ 1). A slightly weaker one can read *easy*. PvP labels are out of scope.
- **Scale API shape (OQ9).**
  - It is a **required** `PowerScale` parameter on `Classify`/`TargetRange`, not 5c's "new named members".
  - 5c added a different *formula* (parts have no tier baseline), and new names kept whole-block call sites from changing meaning. Here the formula is the same with a shift, so a required argument is the stronger INV-19 guard: the compiler lists every whole-block call site, and each must state its scale.
  - The cost is test churn in `PowerBudgetSystemTests` and the readout tests. It is mechanical (`PowerScale.Character`).
- **Pairing roles (OQ9).**
  - A `ReferenceBuild` or a celled `Inline` side is **character-scale**. A `MobTemplate` side is **mob-scale**. That keeps `SimulationPrefill.ForItem` (reference wearing an item vs. reference) on the honesty check, as today.
  - An inline *mob candidate* (the future procedural-generator entry) would need a `scale:` annotation on the inline spec. That is shaped for later and not built.
- **Calibration scenarios are self-describing.** The composer lists the item ids **in the scenario**, so a report records exactly what it measured, and `PlannedRuns` is known at enqueue. Only items authored at the anchor cell are measured, against the anchor's yardstick. A designer measures other cells' items by anchoring there.
- **Integer weights.** Weights stay `int`. Adopt rounds half-away, which quantizes small weights coarsely (HpMax 2 vs. 3 is a 50% step). If that ever bites, scaling every weight, `BandSpan` and the ladder bounds by 10 is a balance-tuning move, not a schema change. It is not needed now.

## Architecture brief

*(In-flight. Trimmed on ship.)*

### Placement

| Piece | Home | Disposition |
|---|---|---|
| **Hunting ladder** (R1–R5): four rungs with windows, a new standards section; the evaluator grades reference-vs-mob scenarios by the mob's authored-cell offset | `BalanceInspection/Standards` (document, store validation, registry) + `Simulation` evaluator + Standards page | **Build now** |
| **Oracle honesty check**: the existing `OutcomeTolerances` (equal cell, one band higher) re-scoped to **reference-vs-reference** matchups only; the baseline sweep stays their producer | `Simulation` evaluator (pairing dispatch), unchanged tolerances | **Build now** (a re-scope; no new knob) |
| **Hunting offset**: one standards value (band steps) in `PowerBudgetTunables`. A plain data key selects the scale (character vs. mob), and mob classification and the mob target range read through it. All mob-cell consumers switch: audit, fitter, mob readout, `power <mob>`, `powerband`'s mob row | oracle (`Core/Systems/`, data only, per power-model.md) + `BalanceInspection` consumers + Standards page | **Build now**. The scale key is **shaped for later** (elite/boss scales would be further keys; not built) |
| **Reference ladder** (R6–R7): derived per cell in the registry's dense fill, with a per-cell override in the document. Each reference sits at the **same position in its cell as the fresh character holds in (0,1)** (the cell floor), so adjacent references are exactly one band step apart. The spacing is the **honesty readout**; calibration's yardstick is the tier baseline ÷ `BandsPerTier` (via `UniformTrackedGainBandSteps`, OQ13) | `BalanceInspection/Standards` registry + Standards page | **Build now** (derivation mix: OQ2) |
| **Calibration**: a third `ScenarioKind` (not a bespoke flag), so the existing store, runner, CLI, page queue (`SimulationRunService`) and the single report artifact carry it (the one-artifact, N-kinds precedent). Per score: +Δ on the reference, implied weight. Also: the **hunting offset**, and **item evidence** (R10: the reference wearing each committed shop upgrade, in band steps) | `Core/Modules/Simulation/` | **Build now**. Item evidence is the first instance of "price a part by running it": keyed by `ContributionKind`, so abilities join as data (**shaped for later**) |
| **Standards page**: ladder, overrides, hunting offset, latest calibration report, per-row **Adopt** (writes the document the host points at; restart-to-apply) | `Hedron.Web` | **Build now** (INV-18) |
| **`consider` labels by band-step distance**: the relative-power reading gains a band-step distance beside its ratio; *even*/*dangerous*/*deadly* become integer rung boundaries over `distance + ScaleOffset(Mob)`; *trivial* stays the ratio floor | `Progression` (relative-power system + `ProgressionConstants`), reading `BandStep()` and `ScaleOffset(Mob)` from the core oracle (downward, INV-1) | **Build now** |
| **Closing pass**: adopt calibrated weights, the hunting offset and the re-derived item fraction **into the compiled defaults** (`PowerBudgetTunables.Default`/`BalanceStandardsDefaults`), so dev-world and fresh installs grade on them; bring B1 into the ladder; re-pin | defaults + content + goldens (`balance-tuning` change) | **Build now** |
| Ability pricing via the reference kit (the inert `AbilityKit` field becomes live) | same calibration seam | **Shape for later**: lands with ability authoring |
| Progression-rate expectations family | standards | **Separate** (existing backlog entry; PT-2 `playtestExpectations` overlaps) |

**Observers and contributors.** No new events: calibration is a closed tooling sweep (INV-10's no-chain shape, as `simulate` already is), and adoption is a standards save. No new contributor port: the hunting offset and the scale key are plain tunables data, and the label distance is computed inside the existing read. **Ordering:** none; there is no heartbeat or handler work.

### Invariants in tension

- **INV-2 / power-model.md.** Calibration runs in the simulation module and writes a report. The oracle stays a pure weighted sum over injected tunables. The one surface change is the **scale key** on mob classification and target range, and it must be a plain data key with its offset in `PowerBudgetTunables` (the `ContributionKind` precedent), never a mob type or a `Mobs` import. The existing architecture guard (`PowerBudgetSystem_has_no_domain_module_dependency`) keeps holding.
- **INV-19 (one function, many call sites).** Every mob-cell consumer must get the offset from **the oracle**, not apply it itself. A consumer that subtracts the offset by hand is the 5c "three hand-rolled `thirdStep`s" bug again. The planner lists every mob-cell call site and switches all of them in this slice, as 5c did for its five item consumers.
- **INV-25 / the balance maintenance contract.** Adoption moves many goldens at once: sim pins, the band-midpoint `consider` fixture (now in band steps, and checked against the ladder per R20), the dev-world audit-clean guard (which now passes only *because* of the offset), and the relative-power parity tests. One deliberate re-pin, in the closing-pass commit.
- **INV-18.** Every new knob (ladder windows, per-cell overrides, the hunting offset) is authored and inspected on the Standards page, and the calibration report is readable there.
- **INV-26.** Sweeps are seeded; the report records seed and N.
- **INV-31.** Page-launched calibration rides the existing `SimulationRunService` background-job posture: each run is confined to its own sandbox world. Adopt goes through the existing store save path, and live tunables stay load-once (restart-to-apply). No new shared mutable state.
- **INV-17 / INV-16 / INV-20.**
  - Flow-33 gains the calibration kind's leg.
  - The relative-power read changes inside flow-17 and flow-31 without changing their shape.
  - `systems.md` covers the changed system rows.
  - The `balance-tuning` skill gains a "calibrate and adopt" recipe and has stale lines 32, 36, 87, 101 and 111 fixed (assigned per WP).
  - power-model.md gains the "scales for wholes" paragraph.
  - Flow-29 leg B3 (WP1) and flow-17 step 0 (WP4) are committed updates; `commands.md`, the README and `simulation.md` CLI text are updated (INV-16).
- **R28 (program).** Sweeps stay out of CI. CI pins only small golden scenarios, as today.

### Resolved decisions

*(Confirmed by the user on 2026-12-12. Do not relitigate.)*

1. **The simulator is the judge; the oracle is a calibrated stand-in** for live readouts. Rejected: hand-set static accounting (share tables) on uncalibrated weights.
2. **The equal-cell 50% ± 10% target is too tight** and is replaced through design by outcome-defined bands (this slice). B1 ships graded easy mobs meanwhile; their advisory FAILs are recorded as descriptive.
3. **Split from 5c.** 5c ships the contribution mechanism with a provisional knob, to unblock the drops; this slice sets the real numbers.
4. **Thin surfaces only** (the guardrails above).

*(Advisor refresh, confirmed 2026-12-12.)*

17. **Mobs are read on an offset scale** (the hunting offset, measured by calibration). *Rejected:* re-centering the ladder on equal power (it makes B1 hostile to a fresh character); shifting the reference upward (it breaks at the (0,1) floor).
18. **The old tolerances survive as the oracle honesty check** for reference-vs-reference matchups. *Rejected:* making them descriptive only.
19. **`consider` labels read distance in band steps** (*trivial* stays the ratio). *Rejected:* re-tuned ratio constants (they keep the tier compression).
20. **The closing pass adopts into the compiled defaults.** *Rejected:* a committed dev-world standards file.
21. **Calibration is a `ScenarioKind`,** and **references anchor at the cell floor** (the fresh-character position). *(Advisor calls, recorded so the planner doesn't relitigate them.)*

## Open questions

- ~~**OQ1**~~ **Resolved** by the requirements intake: R1–R5 (a win-rate ladder; pacing out, to PT-2; no Band 1 special case).
- ~~**OQ2 (planner)**~~ **Resolved** (Design notes → *Reference ladder derivation*):
  - `(b − 1) × BandStep` power above base, split into equal power shares across `AttackPower`/`Defense` (gear) and `Body`/`HpMax` (the kill-XP `CombatTracks`, i.e. progression).
  - Converted through the weights, rounded, and topped up to land at the cell floor, never below.
  - Band 1 gets no bonus at every tier.
  - The mix is a compiled `ReferenceStepMix`, displayed read-only.

  *Grounding:* `ProgressionConstants.CombatTracks = {Body, HpMax}`; the B1 shop gear is attack power and defense.
- ~~**OQ3 (planner)**~~ **Resolved** (Design notes → *yardstick* and *calibration metric*):
  - Decisive win rate in logit space with a continuity correction; no ticks tiebreak.
  - Mirror matchups on common random numbers.
  - Δ ≈ half a band step at the configured weight; N = 400 per point.
  - Yardstick = a one-band uniform gain of the tracked scores in whole points (`d = 3` → 0.90 steps at the defaults), sized through `UniformTrackedGainBandSteps`.
  - No-effect threshold = `2·√(2·p̄(1−p̄)/N)`.

  *Grounding:* `SimulationRunner` reduces in index order on `DeriveRunSeed(seed, i)`, so reusing the seed across matchups is free and deterministic.
- ~~**OQ4**~~ **Resolved:** calibrate to about 0 now (R13).
- ~~**OQ5**~~ **Resolved:** reference-vs-reference is the oracle honesty check (decision 18).
- ~~**OQ6**~~ **Resolved:** the compiled defaults (decision 20).
- ~~**OQ7 (planner)**~~ **Resolved** (Design notes → *`consider` cut-points*):
  - *Even* ≥ `1 − h`, *Dangerous* ≥ `2 − h`, *Deadly* ≥ `3 − h` in band steps, **implemented** as rung distance (`distance + ScaleOffset(Mob)`) against integer boundaries 1/2/3, so *h* has one home (spec gate). These replace the suggested midpoint-centred ±0.5 values, which would split a fitted in-cell mob between *easy* and *even*.
  - The fixture is pure and rung-based: interior points of the oracle's mob-scale ranges from a reference floor, plus a follows-the-offset check.
- ~~**OQ9 (planner)**~~ **Resolved:**
  - A new plain-data `PowerScale { Character, Mob }` in `Core/Systems/`, with `PowerBudgetTunables.ScaleOffsets` + `ScaleShift` (single home).
  - A **required** `PowerScale` parameter on `Classify`/`TargetRange` (Design notes → *Scale API shape*).
  - The 10 production call sites are listed in the call-site table under Systems / handlers involved, from a grep of `Core/`, `Server/` and `Hedron.Web/`.
  - **The area-designation check is unaffected, confirmed:** `AreaPlacementCheck.Judge` compares authored tags with `AreaDesignation.Contains` and never calls the oracle.
- ~~**OQ10 (planner)**~~ **Resolved** (Design notes → *hunting offset*):
  - A fixed grid of downward gaps along the tracked scores (0.25–2.0 band steps), on common random numbers.
  - A logit-interpolated crossing of the in-cell `target` gives *g\**, and the suggested offset is `h = g* + 0.5` (mob-cell midpoint), rounded to 0.05. It is reported with seed, N and the grid.
  - No crossing → no suggestion.
- ~~**OQ11 (planner)**~~ **Resolved** (WP4 steps 1–8):
  1. Calibrate on the current defaults.
  2. Adopt the weights.
  3. Re-run to confirm convergence (at most 3 rounds).
  4. Take *h* from the converged run.
  5. Set the item fraction per OQ12.
  6. Set the cut-points from *h*.
  7. Fix B1 per OQ8.
  8. One re-pin commit.

  The yardstick keeps `BandStep` fixed across adoption (the absolute anchors still move), so one round is expected to converge.
- **OQ8 (maintainer; gates WP4 only).** The in-cell window's 98% ceiling also fails the B1 **rat (100%) and snake (99.5%)**. (0,1) is the lowest cell, so they can't be re-banded down. Also undecided: re-band vs. retune per mob for **wild dog (67%) and boar (49%)** (R16). The options and their tensions are laid out under WP4 (*OQ8 options*). Option a3 (floor-only at the bottom cell) would reopen resolved decision 8. **Not decided by the planner.**
- **OQ12 (maintainer; gates WP4 step 5).** *R15's reading.* Taken literally, "two in-cell items ≈ one band step" fixes the item fraction at **0.5 band steps regardless of the weights**. With the tier yardstick, `BandStep` itself is also preserved by adoption, so "re-derive the fraction" reduces to **confirming 0.5** plus the item-evidence cross-check. An over-strong item (the illustrative sword at +0.62) would then be a content fix, not a fraction change. Confirm this reading. The alternative is that you meant a *typical* (rung-midpoint) item, which would imply `w = 1.0` and needs restating as a decision.
- ~~**OQ13**~~ **Resolved at the spec gate (confirmed):** the yardstick is a weight-independent uniform tracked-score gain (now one band, whole points, via `UniformTrackedGainBandSteps`), not the reference-ladder spacing, which is priced through the current weights and would be circular. The spacing stays as the honesty readout. R9, the *Calibrate by marginal effect* note and the brief's reference-ladder row are reworded.
- ~~**OQ14**~~ **Resolved at the spec gate (confirmed):** `h = g* + 0.5` puts the target gap at the mob-cell midpoint where the fitter places mobs; the cut-points `1 − h`, `2 − h`, `3 − h` make every rung label-uniform. Consistent with R16, R18, R20, decision 17, power-model.md and power-budget-system.md. The *Mobs sit on an offset scale* and *`consider` labels* notes are reworded, and the anchor-cell assumption is stated. Where *h* lives is settled separately (one home, `ScaleOffsets[Mob]`; Design notes → *`consider` cut-points*).

**Spec-gate changes (2026-12-12, folded in).**
- **Blocking:** *h* read from the oracle at label time (integer rung boundaries, no copied constants); the yardstick conversion homed in `PowerBudgetTunables.UniformTrackedGainBandSteps`; flow-29 B3 (WP1) and flow-17 step 0 (WP4) committed; `commands.md`, README and `simulation.md` CLI docs listed; `balance-tuning` lines 32/36/87/101/111 assigned to WPs.
- **Non-blocking:** "anchors move, `BandStep` doesn't" stated correctly and recorded in WP4; the XP-award shift surfaced at the OQ8/OQ12 gate and advancement tests moved to `TestTunables` or re-pinned; one-band yardstick with a defined unmeasurable range (CLI sample fixed); `SimCombatantFactoryTests` and inline-evaluator cases added; `CalibrationAdoption` moved to `BalanceInspection/Standards`; the committed-content warning on the Standards page; the floor-character assumption noted for `relative-power-system.md`; the optional `add-core-system`/`add-domain-system` clause taken into WP1.

**Next:** WP1 → WP2 → WP3 via `implement-plan`. The maintainer decides OQ8 and OQ12 before WP4 (the closing pass) and sees the XP-shift readout there. The code gate (`architecture-reviewer`, code mode) runs over the combined diff.

## Related

- [`power-contribution-budget`](../roadmap/completed/power-contribution-budget.md): gap slice 5c, whose `ContributionKind`/ladder fraction this slice re-sets and whose "plain data key" precedent the mob scale follows.
- [`phase-5-content-baseline-program.md`](phase-5-content-baseline-program.md): the program, slice table (5d before slice 9), R21/R23/R25/R28/R30.
- [`phase-5-content-drops.md`](phase-5-content-drops.md): B1 (graded here), B2/B3 (numbers sign-off after this slice).
- [`playtest-run-mode.md`](playtest-run-mode.md): PT-2 `playtestExpectations`, the bot-measured counterpart; it owns pacing (R25) and can read its band win-rate threshold off this ladder's in-cell rung.
- [simulation-engine.md](../features/simulation/simulation-engine.md) · [power-budget-system.md](../features/progression/power-budget-system.md) · [relative-power-system.md](../features/progression/relative-power-system.md) · [power-model.md](../design/power-model.md) · [balance.md](../design/balance.md).
- Flows: [flow-33](../architecture/flows/flow-33-simulation-run.md), [flow-29](../architecture/flows/flow-29-bulk-content-generation.md), [flow-17](../architecture/flows/flow-17-kill-mob-combat-initiation.md), [flow-31](../architecture/flows/flow-31-progression-award.md).
- Backlog: *Live balance-standards reload*, *Ascension tier tuning and the tier projection gap*, *B1 pacing* (→ PT-2), *Progression-rate expectation tolerances*, *Slot-class gear budgets*.
