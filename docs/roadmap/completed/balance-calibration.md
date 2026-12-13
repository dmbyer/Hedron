# Balance calibration — outcome-defined bands + weight calibration (Phase 5 gap slice 5d, completed)

> Implemented on branch `claude/refine-slice-5d-b43c77` (WP1–WP3 in `15def59`, WP3b + WP4 after), 2026-12-12 → 2026-12-13. Living docs: [`simulation-engine.md`](../../features/simulation/simulation-engine.md) · [`power-budget-system.md`](../../features/progression/power-budget-system.md) · [`relative-power-system.md`](../../features/progression/relative-power-system.md) · [`balance.md`](../../design/balance.md) · [`power-model.md`](../../design/power-model.md) · flows [33](../../architecture/flows/flow-33-simulation-run.md), [29](../../architecture/flows/flow-29-bulk-content-generation.md), [17](../../architecture/flows/flow-17-kill-mob-combat-initiation.md).

## Outcome

The simulator is now the judge of balance and the oracle a **calibrated** stand-in for it. A band is defined by outcomes: a **hunting ladder** of per-offset win-rate windows grades every reference-vs-mob fight (in-cell ≈ 85%), while the old equal-cell tolerances survive as the **oracle honesty check** for reference-vs-reference fights. Mobs are classified on their own **mob scale**, a calibrated **hunting offset** (1.6 band steps) below the character scale. Each cell has a **derived reference build** (half gear, half progression per band step). A new `Calibration` scenario kind measures every score's implied weight, the hunting offset, in-cell items and a gear set against a weight-independent yardstick (`simulate --calibrate`, the Standards page with per-row Adopt). Items are priced by a **slot-weighted gear budget** (a full set is half of each band's growth). The closing pass adopted the measured numbers into the compiled defaults, switched the `consider` labels to hunting-ladder rungs, and retuned the four B1 Field mobs onto the ladder.

## Behavior digest

The as-specified snapshot (present truth lives in the living docs above).

**Requirements (R1–R30, condensed).**
- **Ladder (R1–R5):** four rungs by the mob's global band-index offset from the reference — −1 ≥ 95%; 0 target 85% (75–98%); +1 target 50% (35–65%); +2 ≤ 20%. Graded per mob against its window, with the cell mean descriptive. No Band 1 special case. Pacing is out (PT-2).
- **Reference ladder (R6–R7):** derived per cell; a cell may override it.
- **Calibration (R8–R15):** a seeded, advisory report, from the CLI and the Standards page with identical results. It gives implied weight vs. configured weight per score; Mind, Spirit and Attunement calibrate to ≈ 0 (R13). Item evidence is in band steps. Adoption is a per-row explicit edit; nothing is auto-applied.
- **Closing pass (R16–R17):** adopt the measured numbers, bring every B1 hunt onto its rung, and re-pin the goldens in one change.
- **Labels (R18–R20):** in-cell *easy*, +1 *even*, +2 *dangerous*, past that *deadly*. *Trivial* stays the anti-grind floor. A fresh character reads B1 at or below *easy* and B3 at *dangerous* or worse.
- **Docs (R21):** updated alongside the change.

**Postconditions (condensed).**
- **Oracle and mob scale (1–6):**
  - `PowerScale { Character, Mob }` is a plain data key.
  - `PowerBudgetTunables.ScaleOffsets` plus `ScaleShift` is the single home of the shift.
  - `UniformTrackedGainBandSteps` is the single home of the yardstick conversion.
  - `Classify` and `TargetRange` take a required scale. `BandSteps` and `ScaleOffset` are facade reads.
  - Every mob-cell consumer passes `Mob`; `powerband` shows a mob column.
- **Standards (7–11):**
  - A validated, round-tripping `huntingLadder` section, and sparse `scaleOffsets`.
  - `ReferenceLadder.Derive`: band 1 gets no bonus, each reference sits at its cell floor, and adjacent references are about one band step apart.
  - Override semantics: a present `gearBonuses` key overrides, even when empty. `IsReferenceOverridden` and `OverriddenCells` expose it.
  - `RelativePowerReading.BandStepDistance`.
- **Simulation (12–22):**
  - The evaluator dispatches on the pairing: hunting ladder for character vs. mob, honesty check for character vs. character, mob vs. mob skipped. Each graded verdict carries a structured `LadderGrade`, rolled up by `LadderGradeSummary`.
  - `ReferenceComposition.Wearing` is shared by the prefill and calibration.
  - `ScenarioKind.Calibration`, with `ICalibrationScenarioComposer`, `CalibrationPlanner`, `CalibrationAnalysis` and `CalibrationResult`. Runs are deterministic per seed, and `PlannedRuns` gives the exact progress total.
  - `CalibrationAdoption.Apply` makes exactly one change per call.
  - CLI: `--calibrate`, `--anchor`, `--iterations` and `--all`, with unchanged exit codes.
- **Web (23–26):** the Standards page adds the ladder editor, the mob-offset field, the derived-vs-override reference table, a mob target column, Run calibration with per-row Adopt and a preview, a committed-content warning, and a ladder-grading panel. The Simulation page summarizes calibration reports.
- **Gear budget (26a–26e):**
  - A required `share` on the contribution members.
  - `gearSlotUnits` in the standards, with `GearBudget.Share` as the one home.
  - A slot-units editor.
  - A gear-set calibration row.
  - The B1 stat items pinned as recorded debt.
- **Closing pass (27–31):**
  - The calibrated numbers are in the compiled defaults, with no dev-world standards file.
  - Labels are classified by rung distance against integer boundaries 1/2/3.
  - Every B1 hunt passes its rung, and the dev-world audit is clean for mobs.
  - One re-pin; docs updated.

**Main flow (designer: calibrate → adopt → regrade).** No events and no handlers.
1. Standards page or `simulate --calibrate`.
2. `ICalibrationScenarioComposer.Compose(anchor, seed, N)` lists the anchor cell's shop upgrades.
3. The run goes through `SimulationRunService.Enqueue` or `ISimulationRunner.Run`.
4. `CalibrationPlanner.Plan` builds the inline matchups: baseline, yardstick, one marginal per score, spacing, the offset grid, items and the gear set.
5. Every matchup runs on common random numbers.
6. `CalibrationAnalysis.Analyze` produces the report.
7. The designer adopts per row (`CalibrationAdoption.Apply` → `IBalanceStandardsStore.SaveAsync`), restarts, and regrades with `simulate --all` or the ladder panel.

## Shipped pieces

| Surface | Location |
|---|---|
| `PowerScale`; `ScaleOffsets`/`ScaleShift`/`UniformTrackedGainBandSteps`; required scale on `Classify`/`TargetRange`; `BandSteps`/`ScaleOffset` facades; required `share` on `MeasureContribution`/`ClassifyContribution`/`ContributionRange` | `Core/Systems/{PowerScale,PowerBudgetTunables,PowerBudgetMath,IPowerBudgetSystem,PowerBudgetSystem}.cs` |
| Calibrated compiled defaults — Weights Body 10 / HpMax 2 / AttackPower 31 / Defense 19 / Mind·Spirit·Attunement 0; `DefaultScaleOffsets[Mob]` 1.6 | `Core/Systems/PowerBudgetTunables.cs` |
| `HuntingLadder` section, `scaleOffsets`, `gearSlotUnits`, reference overrides; store validation and DTO | `Core/Modules/BalanceInspection/Standards/{BalanceStandardsDocument,BalanceStandardsDefaults,BalanceStandardsStore,BalanceStandardsRegistry,IBalanceStandardsRegistry}.cs` |
| `ReferenceLadder` (derived references, `ReferenceStepMix`), `GearBudget` (slot share), `CalibrationAdoption` | `Core/Modules/BalanceInspection/Standards/{ReferenceLadder,GearBudget,CalibrationAdoption}.cs` |
| Mob-scale consumers and slot-share item consumers | `Core/Modules/BalanceInspection/Systems/{BalanceAuditSystem,MobPowerReadoutSystem,ItemPowerReadoutSystem,TemplateConformanceSystem}.cs`, `Commands/{PowerCommand,PowerbandCommand}.cs`, `Hedron.Web/Services/SimulationPrefill.cs` |
| Rung-distance labels — `RelativePowerReading.{BandStepDistance,RungDistance}`, `Relate(subject, power, scale)`, `Classify(ratio, rungDistance)`, `RelativeEven/Dangerous/DeadlyFloorRung` 1/2/3 | `Core/Modules/Progression/{ProgressionConstants.cs,Systems/IRelativePowerSystem.cs,Systems/RelativePowerSystem.cs}` |
| Pairing-dispatched evaluator, `LadderGrade`/`LadderGradeSummary`, `ResolvedCombatant.Source` | `Core/Modules/Simulation/{SimulationReport.cs,Systems/SimOutcomeEvaluator.cs,LadderGradeSummary.cs}` |
| Calibration kind — `CalibrationSettings`, `ICalibrationScenarioComposer`, `ICalibrationItemSource`, `CalibrationPlanner`, `CalibrationAnalysis` (tracked-sum normalization), `CalibrationResult`, `ReferenceComposition`, runner leg + `PlannedRuns` | `Core/Modules/Simulation/**` |
| CLI `simulate --calibrate/--anchor/--iterations/--all` | `Server/SimulateRunMode.cs` |
| Standards page (ladder, offset, references, gear slot units, calibration + Adopt, ladder grading), Simulation page summary, `StandardsCalibration`, `DataPaths.IsInside` | `Hedron.Web/Components/Pages/{Standards,Simulation}.razor`, `Hedron.Web/Services/{StandardsCalibration,SimulationRunService}.cs`, `Server/DataPaths.cs` |
| B1 Field retune (rat 8/94, snake 9/98, wild dog 10/78, boar 9/108 Body/HP) and README band targets | `content/dev-world/mobs/mob.b1.*.yaml`, `content/dev-world/README.md` |

## Tests shipped

All tiers per the plan's Test plan; `dotnet test` green at close — **2255 passed**, build 0 warnings (INV-25).
- **Oracle:** scale shift and inversion on every cell, offset-zero parity, the yardstick conversion, the shared rung (share scales the rung, a full share reproduces it, a sub-1-power rung leaves empty cells yet inverts, invalid shares throw), and the compiled-offset pin.
- **Standards:** ladder, offsets and slot-unit validation, plus round-trips; `ReferenceLadderTests` (cell-floor placement, one-step spacing, zero-weight renormalization); `GearBudgetTests`; override semantics; the characterization YAML golden.
- **Simulation:**
  - the evaluator's pairing matrix, `LadderGradeSummary`, store kind validation and the composer;
  - `CalibrationPlannerTests` (matchup set, grid, gear-set selection and budget) and `CalibrationAnalysisTests` (logit formula, continuity correction, noise, negative weights, unmeasurable yardstick, normalization keeps the tracked sum, no normalization when a tracked score is noisy);
  - CLI run-mode tests and the report round-trip.
- **Call-site parity:**
  - the readout, audit and fitter price an item at its slot share (`An_item_is_priced_at_its_slot_share`, `Audit_prices_an_item_at_its_slot_share`, `Preview_fits_a_slotted_item_into_its_slot_share_range`);
  - the prefill;
  - the mob-scale audit and fitter;
  - the fitter's six-seam ctor guard.
- **Labels:**
  - `RelativePowerSystemTests`: inclusive rung boundaries, exact 1/2/3, interior points of mob cells at offsets −1…+3, follows-the-offset at h = 0.8/1.6/2.4, *trivial* depends only on the ratio, and the mob-scale B1/B3 gradient;
  - `ConsiderCommandTests` rung-derived fixtures.
- **Dev-world:**
  - new `DevWorldLadderTests` (every committed hunt passes its rung at its committed seed; a fresh character reads every B1 mob *easy* and a (0,3) mob-cell midpoint *dangerous* or worse);
  - `DevWorldConformanceTests` (mob audit clean, B1 item drift pinned as debt, plus a ratchet).
- **Web:** `StandardsCalibrationTests`, `SimulationRunServiceTests`, `DataPathsTests`.
- **Harness:** frozen `TestTunables.{Frozen,FrozenDocument}` (pre-calibration weights, mob offset 0). Mechanism tests run on it, so future adoptions re-pin only the shipped-number goldens.
- **Re-pinned in the closing pass:** `SimulationInvariantTests` (equal-cell 113/87 → 108/92; one-band-higher 182/18 → 191/9), the standards characterization golden, the compiled-offset test, the consider fixtures.

## Decisions

**Program-level (confirmed 2026-12-12).**
- The simulator is the judge; the oracle is a calibrated stand-in. *Rejected:* hand-set share tables on uncalibrated weights.
- The equal-cell 50% ± 10% target was too tight. It was replaced by outcome-defined bands.
- Split from 5c: 5c shipped the mechanism, 5d set the numbers.
- Thin surfaces only: no dashboard, no auto-fitting, no multi-variable sweeps, no stat-block synthesis.

**Requirements intake.**
- In-cell means strongly favored, ≈ 85% (75–98%). *Rejected:* ≈ 75%; a wider 50%.
- Four rungs.
- Graded per mob.
- No Band 1 special case: onboarding softness comes from mob choice.
- Mind, Spirit and Attunement calibrate to ≈ 0 now.
- Pacing goes to PT-2.
- Labels align to the ladder.
- References are derived, with per-cell override.
- The closing pass is in this slice.
- The *trivial*/anti-grind boundary is untouched.

**Architecture (advisor refresh).**
- **Two outcome families.** Equal power ≈ an even fight is an engine fact, checked by reference vs. reference (the honesty check). "A band's mobs are prey for that band's players" is a world fact, checked by reference vs. mob (the hunting ladder).
- **Mobs sit on an offset scale.** If equal power is even, an in-cell mob the reference beats 85% of the time must be weaker by about a band step, and characters can't absorb that gap because a fresh character *is* the (0,1) floor. A mob's authored cell is therefore read *h* band steps lower.
  - Applied through a plain data key; the oracle learns no domain concept, following the 5c precedent.
  - *Rejected:* re-centering the ladder on equal power (B1 becomes hostile to a fresh character); shifting references up (breaks at the (0,1) floor).
- **The closing pass adopts into the compiled defaults.** *Rejected:* a committed dev-world standards file.
- **Calibration is a `ScenarioKind`**, so the existing store, runner, CLI, queue and report carry it.
- **References anchor at the cell floor** (the fresh-character position).

**Planner.**
- **Yardstick = a uniform gain on every tracked score** (`UniformTrackedGainBandSteps`; +3 = 0.90 steps), not the reference-ladder spacing. The spacing is priced through the current weights, so measuring against it would be circular. The tier definition `TierSpan = Σ w[tracked] × TierBaselineStep` makes the yardstick weight-independent. The spacing stays visible as the honesty readout.
- **Metric:**
  - decisive win rate in logit space with a continuity correction;
  - mirror matchups on common random numbers;
  - Δ ≈ half a band step at the configured weight;
  - N = 400;
  - no-effect threshold `2·√(2·p̄(1−p̄)/N)`;
  - negative weights shown, never clamped.
- **Scores are measured as snapshot scores.** The residual keeps AttackPower and Defense fixed when Body moves, matching the oracle's additive model.
- **Hunting offset `h = g* + ½`.** `g*` is the gap at which the reference wins the in-cell target; the extra ½ puts it at the mob-cell midpoint, where the fitter places mobs. *h* is measured at the anchor cell and assumed uniform; the ladder grading of other cells is the check.
  - Accepted consequence: a drift-clean mob at its cell's edge can still fail its rung.
- **Reference derivation:**
  - `(b − 1)·BandStep` power is split equally across AttackPower, Defense, Body and HpMax.
  - Values are floored, then topped up on the cheapest weight to the cell floor. (As built: floored, not rounded half-away — rounding could overshoot the "< largest mix weight" bound.)
- **Rung-distance labels; *h* has one home.** `Relate` reads `ScaleOffset(Mob)` and compares `BandStepDistance + h` against integer boundaries 1/2/3. This is equivalent to cut-points `1 − h`, `2 − h`, `3 − h` without copying *h* into constants. *Rejected:* compiled `1 − h` constants (two homes; adopting a new offset on the Standards page would silently break R18); midpoint-centered ±0.5 cut-points (they would split a fitted in-cell mob between *easy* and *even*). Band-step distance doesn't compress at higher tiers, unlike the old ratio. Accepted PvP side effect: an equal-power player reads *easy* and a slightly stronger one *even*.
- **Scale API.** A **required** `PowerScale` argument, not new members: same formula plus a shift, and the compiler lists every whole-block call site.
- **Pairing roles.** `ReferenceBuild` and celled `Inline` sides are character-scale; `MobTemplate` sides are mob-scale. An inline mob candidate would need a `scale:` annotation (shaped for later).
- **Integer weights stay `int`.** If quantization bites, scaling everything by 10 is a tuning move, not a schema change.

**Gear budget (maintainer, 2026-12-13).** WP2's calibration showed the 5c fraction priced each of 14 worn slots as if it were the whole gear set.
- 22: Gear is ≈ half of within-tier growth. `ContributionLadder[Item]` = 0.5 now means the **full set's** share of a band, matching `ReferenceStepMix`.
- 23: Gear upgrades several times per band, piece by piece and by quality.
- 24: Slots are weighted, 8 units in total: main hand 2, chest 1.5, off hand 1, head/legs/feet/hands/arms/waist 0.5, neck/fingers/wrists 0.1. An item's share is its slots' units ÷ total, computed by `GearBudget.Share` (one home). The oracle takes a plain `share`.
- 25: Stat granularity is its own gap slice, 5e (combat stat scale). +1 of a combat score is far coarser than an in-cell slot rung.
- Superseded: decision 14 ("two in-cell items ≈ one band step").
- **Tier boundary (Phase 6):** a real character carries gear through ascension, so the tier step's magnitude must account for it.

**OQ8 (maintainer): a1 + b1.** Retune all four B1 mobs inside the Field: rat and snake slightly harder (90–97%), wild dog and boar weaker (≈ 85%). *Rejected:*
- raising the global ceiling;
- floor-only at the bottom cell (would reopen decision 8);
- accepting the FAILs as debt;
- re-banding the boar.

## Deviations / Follow-ups

**Deviations from the plan (as built).**
- **WP2:**
  - a new `ICalibrationItemSource` seam;
  - two new `SimulationRunner` ctor dependencies;
  - `CalibrationPlanner.Plan` takes an item lookup;
  - distinct whole-point grid points (7 at the defaults, not 8);
  - `Analyze` also takes the scenario;
  - `LadderGradeSummary.From(reports, tunables)`;
  - adopted weight and offset floored at 0;
  - `SimulateRunMode.RunAsync(…, TextWriter output)`;
  - a null `calibration:` is omitted from the scenario DTO.
- **WP3:**
  - selection and preview logic lifted into a tested `StandardsCalibration`;
  - `DataPaths.IsInside` backs the committed-content warning;
  - `SimReportSummary.Calibration`;
  - `TotalRuns = PlannedRuns` at enqueue;
  - the cell `Authored` checkbox replaced by Override;
  - the Simulation page refuses to load or author calibration scenarios.
- **WP3b:**
  - `PowerBudgetMath.SharedRung` is the single validity check;
  - `GearBudget` rounds unit sums to 9 places (binary 0.1s made the total 7.999…, widening the main-hand range);
  - slot units must be > 0 and an unknown slot is an error (the plan said warning);
  - the Standards cells column is **Item set range** (share 1), with a per-slot line beside it.
- **WP4 — tracked-sum normalization (needed to converge).**
  - Logit effects don't add, so raw marginal weights over-count: raw Body 14.4 + HpMax 2.3 vs. a configured 12. Adopting raw values would grow `BandStep` and re-inflate the weights every run.
  - `CalibrationAnalysis` scales raw implied weights by `Σ_tracked configured ÷ Σ_tracked raw` (0.716 here), so adopted weights are a fixed point. `RawImpliedWeight` and `WeightNormalization` are reported too.
  - No weight is suggested when a tracked score is unmeasured.
- **WP4 — calibration record** (DevWorld, `--anchor 0,1 --seed 42 --iterations 400`).
  - Round 1: implied Body 10.33, HpMax 1.67, AttackPower 28.02, Defense 17.87; Mind, Spirit and Attunement had no measurable effect; *h* 1.60.
  - Round 2, after adopting 28/18: AttackPower 31.45, Defense 18.79. The +3 marginal had saturated at 97.3%; the +1 marginal reads cleanly.
  - Round 3, after adopting 31/19: converged.
- **WP4 — what adoption moved and didn't.**
  - `BandStep` unchanged at 40; `BandSpan` 20 < 40 still holds.
  - The (0,1) character anchor moved 386 → 493.
  - Gear set (vest + sword, 3.5/8 units): measured +2.80 steps vs. a budget ≤ 0.22. Recorded for 5e, not fixed.
  - The re-priced AttackPower also pushes `item.b1.wooden_club` out of cell; it joined the recorded item debt.
- **WP4 — B1 retune.** All four mobs are now in the mob cell 429–469 (rat 430, snake 448, wild dog 449, boar 468), and every hunt passes its rung. Win rates at seed 42 / committed seeds:

  | Mob | Seed 42 | Committed seeds |
  |---|---|---|
  | rat | 96.5% | 93.5% |
  | snake | 94% | 87.5% |
  | wild dog | 87.5% | 87% |
  | boar | 86% | 79.5% |

  Feel cost: fights roughly double in length (rat ≈ 45 ticks, was 22).
- **XP shift (surfaced to the maintainer).** Fresh character vs. each B1 mob, ratio before → after:

  | Mob | Ratio |
  |---|---|
  | rat | 0.51 → 0.87 |
  | snake | 0.73 → 0.91 |
  | wild dog | 0.92 → 0.91 |
  | boar | 1.00 → 0.95 |

  The rise is driven by the retune, not the weights. `b1-progression` kills per Body improvement went from 14 to 11.6.
- **Code gate (2026-12-13), NEEDS CHANGES → fixed:**
  - the calibration planner's gear-set budget now goes through `GearBudget.Share` and `LadderRung`;
  - the audit and fitter slot-share tests were added;
  - stale `systems.md` and feature-doc wording was fixed, and the renamed audit test is now cited.

**Follow-ups.**
- **Gap slice 5e — combat stat scale** (program table): rescale base scores and combat math so in-cell items fit their slot rungs. It clears the pinned B1 item debt (vest, gloves, sword, club) and re-runs calibration. It also bears on fight length. It must land before B2/B3 numbers sign-off.
- **PT-2 `playtestExpectations`:** pacing (fight length, rest, coin per hour) — the [B1 pacing](../backlog.md) backlog item, updated with the longer fights.
- **Phase 6 tier tuning:** the tier step's magnitude, including gear carried through ascension.
- **Shaped for later:**
  - further power scales, elite and boss ([backlog](../backlog.md));
  - ability pricing through the reference kit;
  - an inline `scale:` annotation for procedural mob candidates;
  - Mind, Spirit and Attunement re-weighted once spells give them a combat effect (same calibrate-and-adopt recipe).
- Still backlog: live standards reload, progression-rate expectation tolerances, slot-class gear budgets.
