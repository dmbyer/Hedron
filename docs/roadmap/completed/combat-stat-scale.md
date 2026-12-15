# Combat stat scale — Phase 5 gap slice 5e (completed)

> Implemented on branch `claude/combat-stat-scale-impl-4dfef4`, 2026-12-13. Living docs: [`combat-system.md`](../../features/combat/combat-system.md), [`stat-system.md`](../../features/character-stats/stat-system.md), [`power-budget-system.md`](../../features/progression/power-budget-system.md), [conversion guide](#conversion-guide-pre-5e-worlds).

## Outcome

Every combat-relevant number is now ×20. That covers:
- attributes, pools and derived scores;
- mob stat blocks;
- ability costs and effect magnitudes;
- regeneration, bleed and the death floor;
- the progression and tier steps;
- the oracle's absolute anchors;
- the generation curve.

It is a pure units change: fights, win rates, rest time and XP play out as before. The round's stat-unit literals became named `CombatConstants`, and a d400 hit die against `181 + Defense` reproduces the old d20 hit chance exactly at even Body.

Calibration was re-run and adopted (AttackPower 33, Defense 18, mob offset 1.7). At those weights every gear slot's band-1 rung holds a whole-number in-cell bonus (R2), so the four B1 stat items are in-cell and the recorded item debt is gone. The band-drift audit is now strict for mobs and items.

Pre-scale worlds are a hard break, with a hand-conversion guide.

## Behavior digest

- **Preconditions:**
  - 5d shipped, with weights Body 10 / HpMax 2 / AttackPower 31 / Defense 19, *h* 1.6 and the frozen `TestTunables`.
  - B1 shipped, with four Field mobs, four stat items pinned as drift debt and four graded hunts.
  - There are no live players, so a hard break is acceptable.
- **Postconditions (as specified):**
  1. Character defaults are attributes 200, HP 2000, Mana and Stamina 1000, and Astra 200, in the compiled options and both appsettings files.
  2. Every default-character fallback agrees with them.
  3. Hit probability is preserved exactly at even Body, and is +1/40 for odd Body in the contested range.
  4. Melee damage is uniform over [20, AP + 20].
  5. Ability strikes draw from [20, base + 20], subtract Defense and floor at 20.
  6. Rest ticks are unchanged (100/50/50/10 resting, ×3 idle).
  7. Bleed time is unchanged: 20 HP per tick down to −200, which is 10 ticks.
  8. The power steps are ×20:
     - `PowerPerImprovement` 40;
     - `TierBaselineStep` 200;
     - `BandSpan` 400 and `BandStep` 800;
     - the reference at 200/2000/1000/1000/200 with AttackPower 100 and Defense 50.
  9. Effect magnitudes and ability costs are ×20.
  10. The generation curve is ×20.
  11. Calibration is re-adopted.
  12. R2 holds at the adopted weights.
  13. The B1 items are in-cell and the audit is strict.
  14. The simulator signs off.
  15. The goldens are re-pinned once.
  16. Mechanism tests are frozen at the old scale.
  17. There is no persistence shape change.
  18. Docs and skills are current.
- **Main flow:**
  1. A character is created at the scaled defaults.
  2. `consider` reads the same labels.
  3. A melee round rolls d400 + Body/2 against 181 + Defense and draws damage over [20, AP + 20].
  4. A kick costs 200 of 1000 Stamina and strikes for its ×20 power.
  5. Rest adds 20 per pool per tick.
  6. Bleed-out takes 10 ticks.

## Shipped pieces

| Surface | Location |
|---|---|
| `CombatConstants`: `HitDieSides` 400, `HitThresholdBase` 181, `DamageRollMin` 20, `AbilityStrikeMinDamage` 20 | `Core/Modules/Combat/CombatConstants.cs` |
| Round math on the constants | `Core/Modules/Combat/Systems/CombatSystem.cs` |
| Character defaults ×20 | `CharacterDefaultsOptions`, `AttributesComponent`, `PoolsComponent`, the `AttributeSystem` getters, the `PowerScaling` `byAttunement` fallback, `MobTemplate.Apply`, both `SimCombatantFactory` fallback sets, `Server/` and `Hedron.Web/appsettings.json` |
| Death `HpFloor` −200, `BleedPerTick` 20 | `DeathOptions`, both appsettings |
| `RegenAmount` 20 | `RegenerationSystem` |
| `PowerPerImprovement` 40; `TierBaselineStep` 200 | `ProgressionConstants`, `AscensionConstants` |
| Effect magnitudes and ability costs ×20 | `EffectRegistry`, `AbilityRegistry` |
| Generation curve, HP jitter `[0,200]`, item AP `[0,80]` | `ContentGenerationSystem`, `ScalingCurveExtensions` |
| Oracle anchors ×20 (Defense reference 50); weights AttackPower 33 / Defense 18; mob offset 1.7 | `Core/Systems/PowerBudgetTunables.cs` |
| Dev-world mobs ×20 (boar Body 160); leather vest +2 Defense | `content/dev-world/mobs/mob.b1.*.yaml`, `items/item.b1.leather_vest.yaml` |
| Frozen mechanism harness (pre-5e numbers, explicit) | `Hedron.Tests/Harness/TestTunables.cs` |
| "Converting a pre-5e world" guide | [below](#conversion-guide-pre-5e-worlds) (moved from `world-content.md`) |

## Tests shipped

| Test | Tier | Covers |
|---|---|---|
| `CombatScaleEquivalenceTests` | System unit | P3–P5: Body 2..40 × Defense 0..15 over every d400 face against the closed forms, the damage-draw bounds and the constants |
| `DeathBleedScaleTests` | System unit | P7: 0 HP to `Died` in 10 ticks |
| `RegenerationSystemTests` (additions) | System unit | P6: resting ticks from empty to full are 100/50/50/10, and ×3 idle |
| `AppsettingsParityTests` | Configuration characterization | P1: both appsettings files bind `CharacterDefaults:`/`Death:` equal to the compiled options |
| `DefaultCharacterParityTests` and two `SimCombatantFactoryTests` additions | System unit | P2: every fallback home yields the default block |
| `ContentGenerationSystemTests` (three additions) | System unit | P10: the linear and quadratic curves and the item AP range |
| `GearGranularityTests` | System unit | P12, the R2 ratchet over the shipped standards |
| `TemplateConformanceSystemTests` (one addition) | System unit | The fitter places a ×20 B1-shaped mob authored one band off over the shipped tunables |
| `DevWorldConformanceTests.Band_drift_audit_is_clean` | Dev-world | P13: strict, with no allow-list. The debt list and its "still owed" ratchet were deleted |

**Re-pinned:**
- `SimulationInvariantTests`: equal-cell 108/92 → 111/89, one-band-higher 191/9 → 197/3;
- the mob offset pin 1.6 → 1.7;
- the YamlStore standards golden.

**Re-expressed at the new scale:** the combat, ability, regeneration, relative-power, progression-award and scenario-executor tests. `DevWorldLadderTests` builds its fresh character from the shipped options.

`dotnet test`: 2293 green.

## Decisions

Requirements, advisor and maintainer decisions (2026-12-13):

| # | Decision | Rejected |
|---|---|---|
| 1 | Integer rescale | Fractional scores |
| 2 | ×20, the smallest factor that fits every armor slot | ×10 |
| 3 | A pure units change; pacing stays with PT-2 | — |
| 4, 5 | A hard break with a guide; saves are reset | Migration |
| 6 | Re-author the four B1 items only, with prices unchanged | — |
| 7 | Re-author in place; *K* is not a runtime `StatScale` constant | A runtime `StatScale` constant |
| 8 | A scaled hit die plus named combat constants | A d20 with the stat difference ÷ *K* |
| 9 | Accept truncation drift and retune off-rung mobs | — |
| 10 | No load guard; persistence versioning is backlogged | — |
| 11 | *K* uniform | — |
| 12 | Re-author the default-character block in its ~9 homes, with a parity guard | Consolidating now (backlogged) |
| 13 | If R2 breaks at recalibration, stop and escalate | — |
| 14 | Vest +2, gloves +1 Defense; club +1, sword +2 AP | — |

**Planner refinements:**
- **The hit threshold is 9*K* + 1 = 181.** The brief's 10*K* would have cost 19/400 of hit chance everywhere.
- **One `DamageRollMin` expresses the old floor and headroom.** It makes mean melee damage exactly ×*K*.
- **Truncation drift reaches every fresh character.** Defense = Body/4 at 200 is 50, so the reference Defense is 50, not 40.
- **Generated content scales the range bounds,** not the draws. That keeps same-seed runs stable.

**`TestTunables.Frozen` deliberately stops mirroring the shipped tunables.** It is pinned at `BandStep` 40, `TierBaselineStep` 10 and the old reference, and the `EntityBuilder` defaults stay old-scale. This mechanism harness never moves with a rescale. The few tests that combine the real Ascension contributor with `Frozen` above Tier 0 were re-pinned, and their doc comment explains the split.

### The closing pass

**Neutrality checkpoint.** This was `simulate --all` at the 5d weights after converting the mobs, against the committed seeds:

| Mob | 5d | Now | Rung |
|---|---|---|---|
| rat | 93.5% | 96.0% | pass |
| snake | 87.5% | 80.5% | pass |
| wild dog | 87% | 88% | pass |
| boar | 79.5% | 65.5% | **fail** |

The boar also read *Even* for a fresh character. b1-progression reached its target in 200/200 runs.

The shifts follow decision 9's odd-Body pattern: the snake and boar have Body 9 → 180 and kept the half point of attack truncation used to drop. They are not an inventory miss. The boar was retuned to Body 160, the same effective hit math as before, and reads 86%. The snake stays on its rung.

**Calibration** (DevWorld, anchor (0,1), seed 42, N 400; weights normalized to the tracked sum, 12):

| Round | Configured AP / Defense / *h* | Implied Body / HpMax / AP / Defense / *h* |
|---|---|---|
| 1 | 31 / 19 / 1.6 | 9.82 / 2.18 / 32.94 / 16.09 / 1.70 |
| 2 | 33 / 16 / 1.7 | — / — / 32.75 / 17.41 / 1.70 |
| 3 | 33 / 17 / 1.7 | — / — / — / 18.14 / — |
| 4 | 33 / 18 / 1.7 | 9.82 / 2.18 / 32.75 / 17.23 / 1.70 |

- **Round 1 details:** the normalization factor was 1.123, the yardstick +67 read 1.00 band step, the reference spacing was 1.07, and the gear set read +0.15 against a budget of ≤ 0.22.
- **Round 4 details:** the reference spacing was 1.08 and the gear set read +0.15 against ≤ 0.22.
- **Defense straddles 17.5 at N 400**, so it oscillates between 17 and 18. 18 was adopted: it is within ±1 of either reading and holds R2 with margin.
- **Drift diagnostic:**
  - Body and HpMax reproduced exactly. *h* moved +0.1, which is within ±0.2.
  - AttackPower moved +2, as expected, because its probe got finer (decision: the finer reading is the more trustworthy).
  - Defense first read 16.09, −15.3% from 19, just outside ±15%. The maintainer chose to adopt and iterate (2026-12-13).
- **Why Defense moved:** at the old scale, truncation meant a +2 Body probe bumped Defense by a full point. That inflated raw Body and the normalization factor (0.716 at 5d, 1.123 now). There is also N 400 noise.
- **Three-seed spread (the noise diagnostic):**

  | Seed | Body | HpMax | AP | Defense | *h* | Gear set |
  |---|---|---|---|---|---|---|
  | 43 | 10.40 | 1.60 | 28.67 | 12.48 | 1.65 | +0.07 |
  | 44 | 9.72 | 2.28 | 35.72 | 17.45 | 1.75 | +0.11 |

  Defense and AP carry real sampling noise at N 400. The adopted values sit inside the spread.
- **R2 pre-check at the adopted weights:**
  - Defense 18 ≤ 24 ✓.
  - AttackPower 33 ≤ 33 ✓, with no margin left. A future AP reading above 33 breaks the main hand's +3 step; `GearGranularityTests` will fail and the maintainer decides.
  - The minimum light weight (HpMax 2) ≤ 4 ✓.

**B1 items at the adopted weights:**

| Item | Bonus | Power | Slot rung |
|---|---|---|---|
| Wooden club | +1 AP | 33 | main hand `[0,100)` |
| Short sword | +2 AP | 66 | main hand `[0,100)` |
| Leather vest | +2 Defense | 36 | chest `[0,75)` |
| Padded gloves | +1 Defense | 18 | hands `[0,25)` |

All four are in-cell and their prices are unchanged.

## Deviations / Follow-ups

- **The boar was retuned to Body 160.** Decision 9 anticipated this kind of change, but the plan didn't name the mob in advance.
- **AttackPower sits exactly at R2's envelope (33).** See the pre-check above.
- **The appsettings parity test excludes `StartingAbilities`.** The .NET configuration binder appends a bound array onto the initializer's array, so the bound list reads `[kick, empower, kick, empower]`. This is a pre-existing quirk, not caused by this slice and left as-is. It is parked in the [backlog](../backlog.md) beside the DevWorld unknown-starting-abilities entry.
- **Debt carried:**
  - the default-character block in ~9 homes ([backlog](../backlog.md), "Consolidate the default character stat block");
  - persistence schema versioning (backlog).
- **Harness gotcha recorded for future authors:** `new FakeRandom(1)` binds to the *seed* constructor. Script one value with `new FakeRandom(new[] { 1 })`.
- **Unblocks** the B2/B3 numbers sign-off ([drop plan](../../implementation-plans/phase-5-content-drops.md)).

## Conversion guide (pre-5e worlds)

> Moved here from `features/world/world-content.md` on 2026-12-15 by the [single-game-world](single-game-world.md) slice: with one committed world, a breaking change now migrates the world in the same PR, so the living docs keep no conversion guides. Kept as history.


Gap slice 5e (combat stat scale) multiplied every combat-relevant number by **20**, so one point of a score is fine enough for an in-cell item in every gear slot. It is a pure units change: fights, win rates, rest time and XP play out as before. It is also a **hard break** with no translation layer. A pre-5e world still boots, but its mobs and items read wildly out of cell on the Integrity page and in the audit. That is the signal to convert by hand.

| Where | Multiply by 20 |
|---|---|
| mob templates | `maxHp`, `mind`, `body`, `spirit`, `attunement`, `maxMana`, `maxStamina`, `maxAstra` (a 0 still means "use the default") |
| item templates | every `statBonuses[].magnitude`, then **re-fit to the slot rung**: ×20 puts the item exactly where it was, which for a +1/+2 stat item was over budget (use the fitter, or pick the whole-number bonus inside the editor's build-toward range) |
| inline sim stat blocks | every stat field of an inline combatant (scenarios that name a `ReferenceBuild` or a mob template need nothing) |
| the balance-standards YAML (an operator override) | `tunables.tierBaselineStep`, `tunables.bandSpan`, every `tunables.referenceBaseScores` entry, and each cell's `gearBonuses` |
| config overrides | every stat field under `CharacterDefaults:`, and `Death:HpFloor` / `Death:BleedPerTick` |

**Don't multiply** the oracle `weights`, `contributionLadder`, `scaleOffsets`, `gearSlotUnits`, the hunting ladder, `bandDriftTolerance`, XP amounts and thresholds, currency, prices, or any timing. Those are ratios, band steps or non-combat units.

**Saved characters are reset, not converted.** Delete pre-5e saves. A save you keep loads at its stored old-scale stats, and there is no load guard.

Then run the band-drift audit (Integrity page) and the conformance fitter. If your world overrides the weights, re-run `simulate --calibrate` too (the [`balance-tuning`](../../../.claude/skills/balance-tuning/SKILL.md) recipe).
