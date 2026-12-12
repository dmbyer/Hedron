# Power contribution budget — Phase 5 gap slice 5c, R30 (completed)

> Implemented on branch `claude/power-contribution-budget-plan-db0b4c`, 2026-12-11. Living docs: [`power-budget-system`](../../features/progression/power-budget-system.md) (§Wholes vs. parts), [`power-model`](../../design/power-model.md), [`balance`](../../design/balance.md).

## Outcome

Items are now measured as **contributions** instead of being classified on the whole-character power scale. Before this slice, a +2 attack-power sword (16 power) sat against Tier-0 bands of 386–505, so every realistic item read (0,1) whatever it was tagged: the ItemEditor and `power <item>` couldn't size gear, the drift audit was blind on items (and a (0,3) or Tier ≥ 1 tag failed the dev-world CI guard), and the conformance fitter would inflate a (0,2) item to ≈ 426 power. Now an item's power is its own weighted bonuses with no tier baseline, shown in **band steps** (`+16 power (+0.40 band)`), and classified on a per-kind **contribution ladder** set by one tunable fraction (`item: 0.5`, provisional). All five item consumers switched together, the mechanism is shaped for skills/spells to join as a second kind, and the Phase 5 content drops (B1 → B3) are unblocked.

## Behavior digest

- **Preconditions.** Slices through 5b shipped (oracle, standards store/registry, projection seams, `IMobPowerReadoutSystem`, audit, fitter, `power`/`powerband`, ItemEditor/Standards/Integrity/Simulation pages). `content/dev-world/` carried no banded item, so the dev-world CI guard was unaffected at merge. The B1 derivation sheet's gear (club +1 attack power, gloves and vest +1 defense, short sword +2 attack power: 8–16 power) all read (0,1) under `w = 0.5`, confirming the provisional default.
- **Postconditions** (the coverage contract):
  1. `MeasureContribution(Item, part)` → `ContributionReading(Power, BandSteps, Cell)`: `Power` = `Estimate(part, 0)`; `BandSteps` = `Power / BandStep()`; `Cell` = `floor(Power / (w·BandStep()))` tier-major, clamped to (0,1) below zero and (`MaxTier`, `BandsPerTier`) above the top rung.
  2. `ContributionRange(kind, tier, band)` = `[ceil(k·unit), ceil((k+1)·unit))`, and for every cell under an integer and a non-integer rung `Min` and `Max − 1` classify into the cell and `Max` equals the next `Min`; out-of-table cells, missing kinds and a non-positive unit throw `ArgumentOutOfRangeException`.
  3. `Estimate`/`Classify`/`TargetRange`/`BandAnchor` unchanged; their goldens pass unedited.
  4. `BandStep()` is the only `TierSpan()/BandsPerTier` computation in `Core/` (guard-tested).
  5. `ContributionLadder` defaults to `{ Item: 0.5 }`; YAML `tunables.contributionLadder` merges sparsely; a non-positive/non-finite fraction, an unknown kind or `BandStep() ≤ 0` is a structural error (`Load` throws, `SaveAsync` refuses); an omitted kind is filled from the (complete, unit-tested) default; it round-trips.
  6. `IItemPowerReadoutSystem.Read(template | component)` → contribution, authored tier/band, authored cell's `ContributionRange` (or `null`), `DriftsFromAuthoredCell` (audit rule, `false` when unbanded); both overloads read identically; writes nothing.
  7. The audit classifies and buckets items by `MeasureContribution`; +8 attack power tagged (1,1) reads (1,1); +2 attack power tagged (1,1) is flagged (drift 3).
  8. The fitter fits an item to the midpoint of its `ContributionRange` with tier term 0 (a (0,2) +1 attack power item → +4 = 32, not ≈ 426); mob fits unchanged; five ctor seams unchanged.
  9. `power <item>` writes a `PowerReadoutMessage` with the contribution, ladder cell and non-null `BandSteps`; self/mob readouts carry `BandSteps = null`.
  10. Every `PowerBandRow` carries `ContributionRanges[Item]`.
  11. `SimulationPrefill.ForItem` resolves an unbanded item's cell via `MeasureContribution`.
  12. No item projection reaches `Estimate(` in `Core/` or `Hedron.Web/` (guard-tested).
  13. The Standards page edits the fraction, shows the derived rung and each cell's item range, and renders store errors (manually verified).
- **Main flow.** Boot loads and validates the ladder with the standards document and registers `IItemPowerReadoutSystem`. The ItemEditor and `power <item>` render one readout composition (projection → `MeasureContribution` → authored cell's `ContributionRange` → drift). `powerband` builds each row from `TargetRange` plus `ContributionRange(Item, …)`. The audit sweeps items on the ladder and mobs on the character scale into one bucket table. The fitter scales items toward the contribution-range midpoint, measuring each correction step by `MeasureContribution`. The prefill keeps a banded item's cell and resolves an unbanded one on the ladder. The Standards page previews the rung and item ranges against unsaved tunables through `PowerBudgetMath` (restart-to-apply).

## Shipped pieces

| Surface | Location |
|---|---|
| `ContributionKind { Item }` (plain data key) and `ContributionReading(Power, BandSteps, Cell)` | `Core/Systems/{ContributionKind,ContributionReading}.cs` |
| `PowerBudgetTunables`: optional `ContributionLadder` (`null` → read-only `DefaultContributionLadder` `{ Item: 0.5 }`), `BandStep()`, `CellAt(index)` | `Core/Systems/PowerBudgetTunables.cs` |
| `PowerBudgetMath`: `MeasureContribution`, `ClassifyContribution`, `ContributionRange`, `BandSteps`, `LadderRung`; `TargetRange`/band classifier on `BandStep()` | `Core/Systems/PowerBudgetMath.cs` |
| `IPowerBudgetSystem`/`PowerBudgetSystem`: `MeasureContribution`, `ContributionRange` | `Core/Systems/{IPowerBudgetSystem,PowerBudgetSystem}.cs` |
| `BalanceStandardsStore`: `tunables.contributionLadder` DTO, sparse merge, structural errors, lower-case `ToDto`, `BandStep()` | `Core/Modules/BalanceInspection/Standards/BalanceStandardsStore.cs` |
| `IItemPowerReadoutSystem`/`ItemPowerReadoutSystem` (+ DI registration) | `Core/Modules/BalanceInspection/Systems/`, `BalanceInspectionModule.cs` |
| `BalanceAuditSystem` item branch on the ladder | `Core/Modules/BalanceInspection/Systems/BalanceAuditSystem.cs` |
| `TemplateConformanceSystem`: loop generic over a measure delegate + tier term; items on `MeasureContribution`/`ContributionRange` | `Core/Modules/BalanceInspection/Systems/TemplateConformanceSystem.cs` |
| `PowerCommand` item path via the readout system; `PowerbandCommand` item ranges + help text | `Core/Modules/BalanceInspection/Commands/` |
| `PowerReadoutMessage.BandSteps`, `PowerBandRow.ContributionRanges`; formatter contribution form, `item:` column, `=== Power bands ===` header | `Core/Output/` |
| ItemEditor readout via `IItemPowerReadoutSystem`; Standards ladder fieldset, rung line, Item range column; Integrity "Contribution" label | `Hedron.Web/Components/Pages/{ItemEditor,Standards,Integrity}.razor` |
| `SimulationPrefill.ForItem` unbanded fallback on the ladder | `Hedron.Web/Services/SimulationPrefill.cs` |
| Skills: `balance-tuning` (recipe, knob row, wholes-vs-parts guardrail, CI-use clarification); one clause each in `architecture-advisor`, `add-domain-system`, `add-core-system` | `.claude/skills/` |
| `hedron-web-devworld` launch configuration (agent preview tooling) | `.claude/launch.json` |

## Tests shipped

- **System-unit, oracle** (`PowerBudgetSystemTests`, append-only): no-tier-baseline power, band steps, tier-major ladder walk + monotonicity, clamps below zero and above the top rung, range ↔ classification inverse under rungs 20 / 13.2 / 2.8, the provisional item table, out-of-table and missing-kind throws, non-positive-unit throws, fraction scaling, statics ≡ facade, `BandStep`, `CellAt`, default-ladder completeness, ctor normalization.
- **System-unit, store** (`BalanceStandardsStoreTests`): default ladder on a missing file; non-positive, non-finite (`.nan`/`.inf`/`-.inf`) and unknown-kind throws; `BandStep() ≤ 0` throw (negative `BandSpan`, asserts the new message); omitted-ladder merge; save → load round-trip of a non-default ladder; zero-fraction save refusal writing nothing.
- **System-unit, readout** (new `ItemPowerReadoutSystemTests`): measure over the seam, echoed tags, target range / unbanded / out-of-table `null`, drift rules, overload parity, no writes.
- **Audit / fitter / round-trip:** re-golded drifted item (now +2 attack power tagged (1,1), drift 3), new ladder-classification test; re-golded drifted-item fit (+14/+5 = 152 in [140,160)), re-golded already-in-range item (+14/+5), new (0,2) fit test (+4 = 32); round-trip reclassification on the ladder. Every other item-path test was walked against the ladder and stays unedited.
- **Command tier:** `power <item>` re-golded (160 → (2,3), 4.00 band steps, invoker only); self/mob assert `BandSteps == null`; `powerband` rows assert the item range.
- **Web service:** unbanded-item prefill re-golded (Defense 3 = 24 → (0,2)).
- **Characterization:** `YamlStoreMigrationCharacterizationTests.Standards_save_writes_the_pre_migration_yaml` golden gains `contributionLadder: item: 0.5` (the deliberate new document shape).
- **Architecture guards:** the oracle no-domain-import file list extended to the two new files; new `Band_step_is_computed_only_in_PowerBudgetTunables`; new `No_item_snapshot_is_estimated_on_the_character_scale`.
- **Manual:** a `DevWorld` web pass (ItemEditor readout + drift warning; Standards rung line, item column, zero-fraction refusal with no file written).
- `dotnet build` clean and `dotnet test` green — 2040 passed, 0 failed (INV-25).

## Decisions

- **Fix the measurement, not the consumers.** The defect was which scale a partial contribution is classified on, so the fix sits at the classification seam all five consumers share and they switched together (INV-19); a per-consumer patch would let surfaces disagree.
- **Wholes vs. parts.** A whole stat block stays on the character scale; a part is the power it adds, which for a linear weighted sum is exactly its own weighted bonuses, with no tier baseline. The authored tier picks the cell a part is judged against.
- **Band steps are the shared yardstick** (`TierSpan / BandsPerTier`), across stats, gear and later abilities.
- **One ladder fraction per contribution kind** — the knob is a single number, not a table of shares × counts; the kind is a plain data key, never a domain type (INV-2). Rejected (resolved decision 5, 2026-12-12): a headroom-share table on top of uncalibrated weights; judging a part as "reference + item" on the character scale (it barely moves a character); excluding items from drift (the editor goes silent on gear). Earlier resolved decisions (2026-11-04): scope is the family (stats, skills/spells, gear), not an item-only patch; numbers derive from tunables editable on the Standards page; one range per kind shaped for slot classes later; the slice blocks B1.
- **Provisional by design.** `w = 0.5` is set only so the approved B1 gear lands in (0,1). Weights aren't calibrated to combat (+2 attack power reads +0.4 band but moves a 50% fight to 90%); gap slice 5d calibrates and re-sets `w` with no code.
- **API shape: new named members, not a kind parameter** on the existing calls, so no whole-block call site can change meaning by accident (their goldens are the evidence). `MeasureContribution` takes no tier, making "no tier baseline" a signature property.
- **Ranges are derived from the classifier** so they can never disagree with it under a fractional rung; half-open like `TargetRange` (Q3: `powerband` displays `0-20`, one convention).
- **`IItemPowerReadoutSystem` (Q1)** gives the ItemEditor and `power <item>` one composition and moves the editor's drift arithmetic into a tested system. The two surfaces keep different mismatch rules on purpose (editor: past tolerance; `power`: exact match), as the mob surfaces do.
- **The oracle import guard was extended, not left byte-identical (Q2)** — additive file-list growth, no assertion relaxed.
- **Mob readouts show no band steps** — a mob's position within its cell is a different quantity, and the slice declared whole-block readouts unchanged.
- **Mixed buckets** — the audit's bucket table counts items at their contribution cell and mobs at their whole-block cell; the cell is the shared vocabulary.
- **Non-positive rungs are rejected, never divided by** — store structural error plus a throwing static that the Standards preview catches as "—".

## Deviations / Follow-ups

- **Sequencing:** the item guard landed in WP2 but two of its sites (ItemEditor, prefill) moved in WP3, so the suite was 1-red between WP2 and WP3; green from WP3 on.
- **Missed by the test walk:** the standards YAML characterization golden (re-golded, see Tests). The plan's clamp test split into two; two tests renamed; the zero-fraction refusal and ladder round-trip landed as their own tests.
- **Code-gate nits applied:** `PowerBudgetMath.LadderRung` made public as the one home for the rung (the Standards page reads it); `ItemPowerReadoutSystem`'s field renamed `_itemProjection` so the item guard covers it; the default ladder backed by a `ReadOnlyDictionary`; the Standards rung line hoists its tunables; the `SimulationPrefill` catalog entry documents the item fallback.
- **Pre-existing doc contradiction fixed:** the balance-tuning skill, `balance.md`, the power-budget feature doc and the audit's `systems.md` entry said drift is "never a CI gate", contradicting the dev-world `Band_drift_audit_is_clean` guard (#171); they now say advisory for authored content, with that fixture as the one CI use.
- **Not exercised by hand:** the Integrity page's "Contribution" label (dev-world has no banded items to flag).
- **Follow-ups:** gap slice 5d ([`balance-calibration`](../../implementation-plans/balance-calibration.md)) re-sets `ContributionLadder[Item]`; abilities join as a `ContributionKind` when ability power lands; slot-class keys stay in [`../backlog.md`](../backlog.md) (§Slot-class gear budgets); B1 resumes ([`phase-5-content-drops`](../../implementation-plans/phase-5-content-drops.md)).
