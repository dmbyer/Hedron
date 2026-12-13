# Combat stat scale (Phase 5 gap slice 5e)

- **Status:** `planned`. Requirements from `/refine`, the architecture brief from `/advise`, and the full plan from `/new-plan` (all 2026-12-13). Awaiting the spec-mode `architecture-reviewer` gate.
- **Actors:**
  - Player: sees bigger numbers but the same fights.
  - Administrator: authors gear that fits its slot rungs; converts an operator world by hand.
  - System: combat, regeneration, progression and the ascension baseline at the new scale; the simulator and calibration as the acceptance test.
- **Module:** no new module. This is a units change to existing numbers, each re-authored at its current home: `Combat`, `Account` (character defaults), `Ascension`, `Progression`, `Regeneration`, `Death`, `Effects`, `Abilities`, `Authoring` (the generate scaling curve), `Core/Systems/PowerBudgetTunables`, and `content/dev-world/`. The full inventory is in the Architecture brief and the planner's [inventory verification](#inventory-verification-planner).
- **Description:** One point of a combat score is far coarser than the gear budget allows, as gap slice 5d measured. +1 Attack Power is about 0.78 band steps and +1 Defense about 0.48, while an in-cell main hand may carry 0.125 and a 0.5-unit armor slot about 0.03. The B1 gear set measures +2.80 band steps against a budget of ≤ 0.22. This slice multiplies every combat-relevant number by one integer factor (*K* = 20) as a **pure units change**: fights, win rates, rest time and XP play out as before, but a +1 becomes small enough that every armor slot can carry an in-cell +1 Defense and a main hand has room for about three quality steps per band. Calibration is re-run and adopted, the four B1 stat items are re-authored onto their slot rungs, and the pinned item debt is removed. Pre-scale data is a hard break.

## Requirements

*In flight: the planner absorbs this into Preconditions/Postconditions and Main flow, and the file disintegrates on ship.*

### User stories

- **As a player,** I want gear upgrades to be real but incremental, so that I can improve piece by piece and by quality several times within a band instead of one purchase leaping me a band and a half.
- **As a player,** I want fights, deaths and rest to feel the same after the change, so that the rescale is invisible apart from the bigger numbers.
- **As an administrator (designer),** I want an in-cell item for any armor slot to be authorable as a whole-number bonus, so that the editor's "build toward" range for a slot contains at least one integer value of a score that slot can carry.
- **As an administrator (operator),** I want a clear guide to convert a world authored at the old scale, so that my private world keeps working after I upgrade.
- **As the system (balance),** I want the simulator to show the rescale as outcome-neutral, so that any drift in the hunting ladder or honesty check points to a bug, not a tuning change.

### Scope

**In:**
- One integer scale factor applied uniformly to every combat-relevant number. The list is in R1.
- Combat math kept outcome-equivalent at the new scale.
- Rest and regeneration time preserved.
- Calibration re-run and adopted into the compiled defaults.
- The four B1 stat items (leather vest, padded gloves, short sword, wooden club) re-authored onto their slot rungs, the debt pin removed and a ratchet added.
- dev-world content and committed sim scenarios converted.
- Goldens re-pinned once.
- A hand-conversion guide for operator worlds.
- Docs updated.

**Out:**
- **Fight-length and pacing targets.** They belong to PT-2 (`playtestExpectations`); see the [B1 pacing backlog item](../roadmap/backlog.md).
- **Redesigning hit/miss, and combat depth in general** (Phase 6).
- Shop prices and currency.
- The tier step's size (Phase 6 tier tuning).
- New B1 gear. Gear variety is B2/B3 content-drop work.
- An automatic migration of saved characters or a conversion command for operator content.
- Fractional or decimal scores.

### Behavioral requirements

- **R1 — One factor, applied uniformly.** Every combat-relevant number is multiplied by the same integer factor *K*:
  - **attributes:** Mind, Body, Spirit and Attunement, including the character defaults;
  - **pool maxima and current values:** HP, Mana, Stamina and Astra;
  - **derived scores:** Attack Power and Defense;
  - **content:** mob stat blocks and item stat bonuses;
  - **abilities:** offensive power and resource costs;
  - **the per-tick regeneration amount;**
  - **the progression power step** (`PowerPerImprovement`) and the Ascension tier baseline step.

  *K* is **20**, the smallest factor that meets R2, and stays uniform (advisor decision 11 confirms no per-score factor is needed). These do **not** scale:
  - XP amounts and thresholds;
  - currency;
  - the hunting-ladder win-rate targets;
  - relative-power ratios, rung distances and `consider` labels;
  - heartbeat timing.
- **R2 — The granularity criterion** is the load-bearing outcome. After calibration, at the adopted weights:
  - **(a)** Every armor slot, including the 0.5-unit slots (head, legs, feet, hands, arms, waist), can carry an in-cell band-1 item with +1 Defense.
  - **(b)** A main hand has at least three distinct in-cell integer Attack Power values within one band.
  - **(c)** Every accessory slot (neck, fingers, wrists) can carry an in-cell item with +1 of at least one light-weight score, such as HP.
- **R3 — Outcome-neutral combat.** At the new scale, a fight between equivalent builds plays out as it did:
  - the hit probability for equal stats matches;
  - the expected hits-to-kill matches;
  - a fight's length in ticks is unchanged within simulator noise.

  The exception is where old integer truncation rounded away (advisor decision 9).
- **R4 — Rest time preserved.** Resting or idling from empty to full takes the same number of ticks as before; regeneration scales with the pools.
- **R5 — The simulator signs it off.**
  - Every committed B1 hunt passes its hunting-ladder rung at its committed seed (`DevWorldLadderTests`).
  - The reference-vs-reference honesty check holds.
  - The mob band-drift audit stays clean.
- **R6 — Recalibrate and adopt.** `simulate --calibrate` (DevWorld, anchor (0,1), seed 42, N 400) is re-run until it converges, and the measured numbers are adopted into the compiled defaults in the same closing pass, following 5d's recipe:
  - the score weights;
  - the hunting offset *h*;
  - the gear-set row, which should now read within budget.
- **R7 — Clear the B1 item debt.**
  - The four B1 stat items are re-authored to whole-number bonuses inside their slot rungs at the new scale, with prices unchanged.
  - The recorded-debt pin in `DevWorldConformanceTests` is removed, so the band-drift audit is clean for items as well as mobs.
  - A ratchet keeps new item debt from being pinned silently.
- **R8 — Bigger integers on every surface.** `score`, the prompt, `power`/`powerband`, `consider` and the Blazor editors show the scaled integers. No surface shows decimals, and none divides by *K* for display.
- **R9 — Hard break with a guide.**
  - dev-world content is converted in the slice: mobs and items. The committed `sim/` scenarios were checked and need nothing; all five use the `ReferenceBuild` and `MobTemplate` sources, with no inline stat blocks.
  - So are the engine-shipped `generate` example profiles that author stats.
  - A hand-conversion guide for operator worlds lands in the world-content docs, beside the slice-2 spawn conversion guide. It names every field to multiply, including operator overrides of the balance-standards document and of `CharacterDefaults:`/`Death:` config (see the Architecture brief).
  - Saved player characters are **reset** rather than converted. The guide tells the operator to delete pre-scale saves. This is acceptable pre-MVP because there are no live players.
- **R10 — Re-pin once.** The shipped-number goldens are re-pinned in one change: the simulation invariants, the standards characterization and the compiled-weight and offset pins. Frozen mechanism tests change only where their inputs are expressed at the old scale.

### Edge cases and failure behavior

- **Integer truncation in derived formulas.** Attack Power = Body/2 and Defense = Body/4 truncate today, and that truncation is part of the coarseness. At the new scale an odd-Body mob gains the half point truncation used to drop. The ladder grading (R5) decides, and an off-rung mob is retuned in the closing pass (advisor decision 9).
- **Saturated calibration marginals.** 5d saw the +3 marginal saturate at 97.3%. If the new scale changes which marginal is clean, calibration stays the judge and the adopted numbers come from the clean reading.
- **The tier boundary.** The Ascension baseline scales with *K*, so a Tier-1 mob still out-scales a Tier-0 character by the same margin. The step's size is unchanged in band-step terms (Phase 6 owns tuning it).
- **Ability strikes.** Offensive ability power scales with *K*, so ability damage keeps its current ratio to melee. Costs scale with the pools, so an ability costs the same fraction of a pool.
- **A pre-scale world loaded after upgrade.**
  - It boots: no load-time rejection is required.
  - Its mobs and items read as wildly out-of-cell on the Integrity page and in the audit. That is the visible signal, and the guide explains it.
- **A pre-scale saved character.** The guide says to delete it. One that isn't deleted loads at old-scale base stats, which is harmless pre-MVP; there is no load guard (advisor decision 10).

### Sample output

This is illustrative, not the formatting spec; the planner turns it into the Player-facing output section. With *K* = 20, a fresh character's `score`:

```
> score
Body 200   Mind 200   Spirit 200   Attunement 200
HP 2000/2000   Mana 1000/1000   Stamina 1000/1000   Astra 200/200
Attack Power 100   Defense 50
```

What the player sees about the item, before and after:

```
before:  short sword        +2 attack power   (≈1.5 band steps — reads well above band 1)
after:   short sword        +2 attack power   (in-cell main hand; +1 and +3 are the other band-1 quality steps)
```

`consider rat` still reads *easy* for a fresh character, and a fight with a field rat still lasts about 45 ticks.

### Content and authoring needs

- The mob and item editors, and `setmob`/`setitem`, accept and validate magnitudes at the new scale. The advisor's survey found no hard-coded stat bounds.
- The item editor's "build toward" range for each slot contains integer values (R2), and its band-step readout shows the re-authored B1 items in-cell.
- The Standards page shows the re-adopted calibration with no recorded debt.
- The world-content docs carry the conversion guide (R9).

### Grounding notes

- **Origin.** 5d decision 25 recorded this slice. Decisions 22–24 defined the gear budget and slot units. The follow-up says it must land before B2/B3 numbers sign-off ([`balance-calibration.md`](../roadmap/completed/balance-calibration.md)).
- **The program.** It is row 5e in the [Phase 5 slice table](phase-5-content-baseline-program.md#slice-decomposition), requirement R30; B2/B3 numbers sign-off waits on it.
- **The math being scaled.**
  - The hit, damage and HP writes: [`combat-system.md`](../features/combat/combat-system.md).
  - The derived formulas and character defaults: [`stat-system.md`](../features/character-stats/stat-system.md).
  - The regeneration constants: [`regeneration-system.md`](../features/character-stats/regeneration-system.md).
  - The improvement step: [`progression-system.md`](../features/progression/progression-system.md).
  - The tier baseline: [`ascension-system.md`](../features/progression/ascension-system.md).
- **The oracle.**
  - Weights, `BandStep`, the contribution ladder and the slot shares: [`power-budget-system.md`](../features/progression/power-budget-system.md).
  - The snapshot-only rule the rescale must not break: [`power-model.md`](../design/power-model.md).
  - "Integer weights stay `int`; scaling by 10 is a tuning move": 5d's planner decisions.
- **Collisions.**
  - Fight length is PT-2's ([B1 pacing backlog item](../roadmap/backlog.md)). This slice is deliberately pace-neutral.
  - Damage-taken XP is awarded per event, not per amount, so it is scale-free ([`progression-system.md`](../features/progression/progression-system.md)).
  - The slice-2 hard break is the precedent for R9 ([world-content conversion guide](../features/world/world-content.md#converting-a-pre-slice-2-world)).

### Resolved decisions

These are the maintainer's choices at requirements intake, 2026-12-13.

1. **Integer rescale.** *Rejected:* fractional scores, which mean a type and persistence change everywhere and decimals in front of players.
2. **×20, sized to fit every armor slot** (R2). *Rejected:* a round ×10, which reads better (Body 100, HP 1000) but can't fit a 0.5-unit armor slot such as the gloves; criterion-only with the advisor picking the factor.
3. **A pure units change.** Fights, win rates and rest stay the same, and pacing stays with PT-2. *Rejected:* also shortening fights in this slice.
4. **A hard break with a guide**, following the slice-2 precedent. *Rejected:* auto-migration plus a conversion tool; auto-migrating characters while converting content by guide.
5. **Saved characters are reset, not converted.** *Rejected:* a guide section for converting saves by hand.
6. **The four existing B1 items are re-authored only**, with prices unchanged. *Rejected:* adding a B1 quality-step item in this slice.

## Preconditions

- Gap slice 5d (balance calibration) has shipped: the compiled weights are Body 10 / HpMax 2 / AttackPower 31 / Defense 19 (Mind/Spirit/Attunement 0), the mob hunting offset *h* is 1.6, the hunting ladder and gear slot units are compiled defaults, and `TestTunables.Frozen` exists.
- B1 content drop has shipped on `content/dev-world/`: four hunting mobs (`mob.b1.rat`, `.snake`, `.boar`, `.wild_dog`), four stat items carried as recorded debt in `DevWorldConformanceTests.RecordedItemDrift`, and four committed `sim/b1-combat-*.yaml` hunts graded by `DevWorldLadderTests`.
- `simulate --calibrate` runs against the DevWorld environment (`DOTNET_ENVIRONMENT=DevWorld`) on the implementer's machine; calibration is a local run, not CI.
- No live players exist (pre-MVP), so a hard break of saved characters is acceptable (decisions 4, 5, 10).

## Postconditions

*The coverage contract: each maps to a named test in the Test plan, or is marked skip-tier with a reason.*

1. **Character defaults ×K.** A new character is created with Mind/Body/Spirit/Attunement 200, HP 2000, Mana 1000, Stamina 1000, Astra 200 (`CharacterDefaultsOptions` compiled defaults), and the shipped `Server/appsettings.json` and `Hedron.Web/appsettings.json` `CharacterDefaults:` sections carry the same values.
2. **Every "default character" fallback agrees.** The `AttributesComponent`/`PoolsComponent` initializers (reached by the `CharacterHydrationHandler` migration guard), the `AttributeSystem` no-component getters, `MobTemplate.Apply`'s unset-stat fallbacks, `SimCombatantFactory`'s two fallback sets and `PowerScaling`'s `byAttunement` fallback all yield the scaled default block of postcondition 1.
3. **Hit probability preserved.** For every attacker Body *B* and defender Defense *D* (old-scale integers), P(hit) at Body 20*B*, Defense 20*D* follows these closed forms, with *x* = *D* − ⌊*B*/2⌋ and old P = clamp((220 − 20*x*)/400, 0, 1):
   - **Even *B*:** the new P = clamp((220 − 20*x*)/400, 0, 1), identical to the old P.
   - **Odd *B*:** the new P = clamp((230 − 20*x*)/400, 0, 1). That is exactly 1/40 higher for −8 ≤ *x* ≤ 11 (the truncation half-point, decision 9), and equal when *x* ≤ −9 (both 1) or *x* ≥ 12 (both 0). At *x* = 11 the old P is 0 and the new one is 10/400.
4. **Melee damage form.** A landed melee round draws raw damage uniformly from [20, AttackPower + 20] (old: [1, AttackPower + 1]) — mean and range exactly ×K.
5. **Ability strike form.** An ability strike draws uniformly from [20, basePower + 20], subtracts Defense, and floors at 20 (old floor 1).
6. **Rest time preserved.** Regeneration adds 20 to every pool per eligible tick; a character at the scaled defaults goes from empty to full in the same tick count as before (HP 100, Mana 50, Stamina 50, Astra 10 resting ticks; ×3 idle).
7. **Bleed time preserved.** An incapacitated character loses 20 HP per tick and dies at −200, so 0 → death takes 10 ticks, as before.
8. **Power steps ×K.** `ProgressionConstants.PowerPerImprovement` = 40; `AscensionConstants.TierBaselineStep` = `PowerBudgetTunables.Default.TierBaselineStep` = 200; `BandSpan` = 400; `TierSpan` = 2400 and `BandStep` = 800 at the tracked weights; `ReferenceBaseScores` = Mind/Body/Spirit/Attunement 200, HpMax 2000, ManaMax/StaminaMax 1000, AstraMax 200, AttackPower 100, Defense **50**; the standards store loads the compiled defaults with no mirror-drift warning.
9. **Effects and costs ×K.** Every `EffectRegistry` magnitude and every `AbilityRegistry` `ResourceCost` is ×20 (table in the [inventory verification](#inventory-verification-planner)); durations, cooldowns and stack policies are unchanged.
10. **Generation curve ×K.** `generate` writes mobs with `HpForLevel`/`StatForLevel` ×20, HP jitter in [0, 200] and item Attack Power in [0, 80]; same-seed runs stay byte-identical.
11. **Calibration re-adopted.** `simulate --calibrate` (DevWorld, anchor (0,1), seed 42, N 400) converges at the new scale; its weights and *h* are adopted into `PowerBudgetTunables.Default`; the old-vs-new readings are recorded in the completed record and pass the drift diagnostic in Design notes.
12. **R2 holds at the adopted weights.** Every armor slot's band-1 item contribution range contains +1 Defense; the main hand's contains at least three distinct integer Attack Power values; every accessory slot's contains +1 of some positively weighted score.
13. **B1 items in-cell, debt cleared.** The four B1 stat items are in-cell at their authored (0,1) with prices unchanged; `RecordedItemDrift` and its "still owed" ratchet are removed; the band-drift audit is strict and clean for mobs **and** items, with no allow-list; that strict audit is the ratchet.
14. **Simulator sign-off.** Every committed B1 hunt passes its ladder rung at its committed seed; a fresh character (built from the shipped defaults) reads every B1 mob as *easy*; the reference-vs-reference honesty check holds.
15. **Goldens re-pinned once.** The simulation invariants, the standards characterization, the compiled weight/offset/shape pins and the Web-tier shipped-number pins move in the closing change and nowhere else.
16. **Mechanism tests frozen.** `TestTunables.Frozen` is pinned explicitly at the pre-5e numbers (it no longer inherits `TierBaselineStep`/`BandSpan`/`ReferenceBaseScores` from the shipped defaults), and the `EntityBuilder` harness defaults stay old-scale; mechanism tests change only where an input feeds a changed formula at the old scale.
17. **No persistence shape change.** No component gains or loses `[Persistent]`; no snapshot field is added; a pre-scale save loads at its stored (old-scale) numbers with no guard.
18. **Docs and agent tooling current.** The formula tables, the stat/regen/death/progression/ascension/power-budget feature docs, flows 17, 20 and 33, the `add-tests` and `balance-tuning` skills (INV-20), and a "Converting a pre-5e world" guide in [`world-content.md`](../features/world/world-content.md) describe the new scale.

## Main flow

1. **Character creation.** `AccountSystem` builds the character from `CharacterDefaultsOptions` (Body 200, HP 2000, …). The player's `score` and prompt show the scaled integers (R8).
2. **Judging a fight.** `consider rat` → `RelativePowerSystem.Relate` compares effective power at the same rung distance as before (power and `BandStep` both moved ×K), so the label is unchanged — *easy*.
3. **A melee round.** `CombatTickHandler` → `CombatSystem.ExecuteRound`: roll `Next(1, HitDieSides + 1) + Body/2` against `HitThresholdBase + Defense` (400 / 181), so the hit chance matches the old d20 check; on a hit, raw damage `Next(DamageRollMin, AttackPower + DamageRollMin + 1)` (DamageRollMin 20), then `AspectSystem.Resolve` (percentage-based, unchanged). `CombatHandler` narrates the ×K damage; `CombatRoundEvent` carries it.
4. **An ability strike.** `AbilityInvocationPipeline` → `AbilitySystem.Activate` captures `kick_damage`'s magnitude (300) → `CombatSystem.ResolveAbilityStrike`: `max(AbilityStrikeMinDamage, Next(20, 300 + 21) − Defense)`. The Stamina cost (200) is the same fraction of the 1000 pool as 10 of 50.
5. **The kill.** `MobDiedEvent` → `AdvancementHandler` awards XP (unchanged amounts; anti-grind reads an effective-power *ratio*, scale-free). An improvement folds `PowerPerImprovement` = 40 through `ProgressionEffectContributor`.
6. **Rest.** `RegenerationTickHandler` → `RegenerationSystem.ApplyTickRegen` adds 20 per pool per eligible tick, so empty → full takes the same ticks.
7. **Incapacitation.** HP ≤ 0 → `DeathTickHandler` bleeds `Death:BleedPerTick` (20) per tick to `Death:HpFloor` (−200) — 10 ticks, as before; respawn restores `RespawnPoolPercent` (a ratio, unchanged).
8. **The closing pass (designer/implementer).** dev-world mobs are converted ×20; `simulate --calibrate` on DevWorld re-measures weights and *h*; the drift diagnostic and an R2 pre-check pass; the numbers are adopted into `PowerBudgetTunables.Default`; off-rung mobs are retuned; the four B1 items are re-authored onto their rungs; the debt pin is removed; goldens are re-pinned.
9. **Authoring check.** In the item editor, the short sword (+2 Attack Power = 62 power) reads in-cell against main hand band 1's `[0, 100)` contribution range; the padded gloves (+1 Defense = 19) read in-cell against the hands' `[0, 25)`.

## Player-facing output

Only magnitudes change; no line's wording, archetype, audience or order changes. No new archetype, lexicon row or catalog key; no deviation from [`output-standards.md`](../design/output-standards.md).

```
> score
[ Hero ]                                  # A6 readout
  Level     : 1                           # A6 readout
  HP        : 2000/2000                   # A6 readout (was 100/100)
  Mana      : 1000/1000                   # A6 readout (was 50/50)
  Stamina   : 1000/1000                   # A6 readout (was 50/50)
  Astra     : 200/200                     # A6 readout (was 10/10)
  Mind      : 200                         # A6 readout (was 10)
  Body      : 200                         # A6 readout
  Spirit    : 200                         # A6 readout
  Attunement: 200                         # A6 readout
  Attack    : 100                         # A6 readout (was 5)
  Defense   : 50                          # A6 readout (was 2 — truncation no longer drops the half point)
  Respawn   : (starting room)             # A6 readout
HP: 2000/2000  Mana: 1000/1000  Stamina: 1000/1000  Astra: 200/200   # A11 prompt

> consider rat
[you]     A field rat should be easy prey.                            # A6 readout (unchanged)

> kill rat
[you]     You hit a rat for 57 damage.                                # A5 narration (magnitude ×K)
[room]    Hero hits a rat for 57 damage.                              # A5 narration
[you]     A rat hits you for 31 damage.                               # A5 narration
HP: 1969/2000  Mana: 1000/1000  Stamina: 1000/1000  Astra: 200/200    # A11 prompt

> kick rat
[you]     You kick a rat for 262 damage.                              # A5 narration (magnitude ×K)
[room]    Hero kicks a rat for 262 damage.                            # A5 narration

> affects
[you]     empower  +100 Body  (…)                                     # A7 list (magnitude ×K; was +5)

> rest
HP: 1989/2000 …  (+20 per tick; the same number of ticks to full)     # A11 prompt
```

Witnessed-act viewpoints, consequence ordering and refusals are untouched (no command gains or loses a refusal). Admin readouts (`power`, `powerband`) show power ×≈K and unchanged band/rung labels; the Blazor editors show the scaled magnitudes and contribution ranges (R8).

## Events fired

None added, removed or reshaped (INV-5, INV-6). Existing events carry scaled magnitudes in their existing fields: `CombatRoundEvent` / `AbilityStrikeResolvedEvent` (damage dealt), `EffectAppliedEvent` (power), `PlayerBleedingEvent` (HP). No subscriber reads a magnitude as anything but an opaque number or a ratio.

## Systems / handlers involved

No new system, handler, component, event or command. Edited in place (catalog rows in [`systems.md`](../reference/systems.md) change only where they quote a formula):

| Home | Change |
|---|---|
| `CombatSystem` (`Core/Modules/Combat/Systems/`) | stat-unit literals become named constants in a new `CombatConstants` static class in `Core/Modules/Combat/`: `HitDieSides = 400`, `HitThresholdBase = 181`, `DamageRollMin = 20`, `AbilityStrikeMinDamage = 20` |
| `StatSystem` | unchanged (divisors 2 and 4 are ratios); docs note the truncation change |
| `AttributeSystem` | no-component getter fallbacks 10 → 200 |
| `RegenerationSystem` | `RegenAmount` 1 → 20 (`IdleIntervalTicks` unchanged) |
| `DeathOptions` / `DeathSystem` / `DeathTickHandler` | `HpFloor` −10 → −200, `BleedPerTick` 1 → 20 |
| `AccountSystem` / `CharacterDefaultsOptions` | defaults ×20 |
| `CharacterHydrationHandler` | unchanged code; reaches the ×20 component initializers |
| `ProgressionEffectContributor` / `ProgressionConstants` | `PowerPerImprovement` 2 → 40 |
| `AscensionEffectContributor` / `AscensionConstants` | `TierBaselineStep` 10 → 200 |
| `EffectSystem` / `EffectRegistry` / `PowerScaling` | magnitudes ×20; `byAttunement` fallback 10 → 200 |
| `AbilitySystem` / `AbilityRegistry` | resource costs ×20 |
| `PowerBudgetSystem` / `PowerBudgetTunables` | `TierBaselineStep`, `BandSpan`, `ReferenceBaseScores` ×20 (WP1); weights and mob offset re-adopted (WP3) |
| `BalanceStandardsStore` | unchanged; its mirror check is the guard (see Design notes) |
| `MobTemplate.Apply` / `SimCombatantFactory` | unset-stat fallbacks ×20 |
| `ContentGenerationSystem` / `ScalingCurveExtensions` | stat functions, HP jitter and item AP roll ×20 |

## Content tooling impact

- **No new gameplay state** (INV-18): no new field, template shape, admin verb or `TemplateRegistry` entry.
- **Authoring at the new magnitudes.** The mob and item editors, `setmob`/`setitem`, `mkmob`/`mkitem` and the authoring JSON API accept any `int`; the planner's survey confirmed no stat bounds in `Hedron.Web` (`min="0"` only) or in the builder systems.
- **Inspection.** The item editor's build-toward range and band-step readout, the Integrity page audit, the Standards page (re-adopted calibration, no recorded debt) and `power`/`powerband` all read through the oracle and need no change.
- **Fitter.** The conformance fitter's closed-form scale plus ±1 nudges (`TemplateConformanceSystem`) works unchanged; at ×K a ±1 nudge is finer, so convergence is easier, not harder. A dev-world-scale fit test covers it.
- **`generate`.** `content/profiles/example.yaml` carries no stat units (verified); the generation curve scales in code.
- **Conversion guide** (R9) in [`world-content.md`](../features/world/world-content.md), "Converting a pre-5e world": multiply by 20 — mob `maxHp`/`mind`/`body`/`spirit`/`attunement`/`maxMana`/`maxStamina`/`maxAstra`; item `statBonuses[].magnitude` (then re-fit to the slot rung, since ×20 lands an item where it was — over budget); inline sim stat blocks; standards-YAML `tunables.tierBaselineStep`, `tunables.bandSpan`, `tunables.referenceBaseScores` and per-cell `gearBonuses`; config `CharacterDefaults:` (all stat fields) and `Death:` (`HpFloor`, `BleedPerTick`). Do **not** multiply weights, `contributionLadder`, `scaleOffsets`, `gearSlotUnits`, the hunting ladder, `bandDriftTolerance`, XP, currency, prices or timings. Delete pre-scale saves. Then run the Integrity audit and the fitter, and re-run calibration if the world overrides weights.

## Cross-cutting surfaces stressed

| Surface | Classification | Note |
|---|---|---|
| Commands | Adequate | No new verb; `score`, `consider`, `power`, `affects`, `rest` read through existing paths. |
| Output | Adequate | Numbers only; no new message type, archetype or lexicon row. |
| Persistence | Adequate (hard break is acknowledged debt) | See the persistence audit below. Persistence schema versioning is already [backlogged](../roadmap/backlog.md). |
| Event bus | Adequate | No event added or reshaped. |
| ECS queries | Adequate | None added. |
| Broadcast | Adequate | Room narration unchanged in shape. |
| Time / heartbeat | Adequate | Tick counts and intervals unchanged; regen and bleed amounts scale instead. |
| Randomness seam (INV-26) | Adequate | Still `IRandom`; only `Next` bounds change. Draw count per round is unchanged. |
| Content templates | Adequate | No shape change; dev-world content converted; fitter adequate. |
| Configuration | **Gap exposed → closed in slice** | `Server/` and `Hedron.Web/appsettings.json` restate the compiled `CharacterDefaults:`/`Death:` defaults, and config overrides the compiled defaults at runtime. A half-converted pair would create old-scale characters while the standards mirror check, which reads the bound options, only warns at boot. The slice adds a config-parity test pinning both files to the compiled defaults. |
| Default-character literal block | **Gap exposed (INV-27)** | The same 8-number block (10/10/10/10/100/50/50/10) is restated in ~9 homes (inventory verification). **Acknowledged debt** (decision 12). This slice re-authors every one (decision 7) and adds a behavioral parity guard. Consolidating them is [backlogged](../roadmap/backlog.md) ("Consolidate the default character stat block"). |
| Balance standards document | Adequate | No shape change; operator overrides are old-scale data, covered by the guide. |
| Test harness | **Gap exposed → closed in slice** | `TestTunables.Frozen` is `Default with { Weights, ScaleOffsets }`, so it inherits `TierBaselineStep`, `BandSpan` and `ReferenceBaseScores` and would **move** with the rescale. That contradicts R10's "frozen mechanism tests". The slice pins it explicitly at the pre-5e numbers. |
| Sessions / modules | Adequate | Untouched. |
| Concurrency (INV-31) | Adequate | No new thread, initiator, web-host call path or shared mutable state; every change is a constant or a compiled default. |

**Persistence audit.**
- *Level 1 — domain classification:* no entity construction path is added or changes domain. Mobs (world content) stay without `PersistentEntity`; characters stay persistent.
- *Level 2 — component inclusion:* `AttributesComponent` and `PoolsComponent` (both `[Persistent]`, player state) change only their **initializer defaults**, which are correct for the domain rules. `MobDataComponent`, `CombatStateComponent` and effect state are untouched. No `[Persistent]` change.
- *Level 3 — save-on-change:* no `SaveEntityAsync` call is added.
- *Hard break:* a stored pre-scale character keeps its stored numbers (snapshots carry every property, so the new initializers don't apply to it). The guide says to delete such saves (decisions 5, 10).

## Flows introduced or modified

- **[Flow 17 — Combat journey](../architecture/flows/flow-17-kill-mob-combat-initiation.md)** — modified: the round-pulse step's hit-check text (`d20`) becomes the `CombatConstants` form, and the damage roll text follows. The mermaid participants and order are unchanged; the body text changes.
- **[Flow 20 — Death & respawn](../architecture/flows/flow-20-mob-death-respawn.md)** — modified: the summary's `HpFloor` value (−10 → −200) and bleed amount.
- **[Flow 33 — Simulation run](../architecture/flows/flow-33-simulation-run.md)** — modified: the calibration-plan step's yardstick sentence ("+3 = 0.90 steps at the defaults") becomes the new-scale figure (*d* = 67 ≈ 1.005 band steps at `TierBaselineStep` 200). The structure is unchanged.
- **Verified no change** (they name constants symbolically): [Flow 16 — Heartbeat](../architecture/flows/flow-16-heartbeat-tick.md), [Flow 24 — Abilities](../architecture/flows/flow-24-ability-activation.md), [Flow 31 — Progression](../architecture/flows/flow-31-progression-award.md), [Flow 32 — Ascension](../architecture/flows/flow-32-ascension.md), [Flow 29 — Content tooling](../architecture/flows/flow-29-bulk-content-generation.md). The implementer re-greps each for numeric literals when editing; any quoted number moves with it.
- No new flow.

## Test plan / Verification

Per the rubric in [`07-testing.md`](../architecture/07-testing.md). All chance-dependent tests stay on the `IRandom` seam (INV-26); no testability gap.

**New tests:**
- **System-unit — hit-probability equivalence** (`Hedron.Tests/Combat/CombatScaleEquivalenceTests.cs`, P3). For every attacker Body *B* in 2..40 and defender Defense *D* in 0..15, it builds an attacker at Body 20*B* and a defender whose effective Defense is 20*D*. It drives `ExecuteRound` once per die face 1..400 (scripted `FakeRandom`) and counts hits.
  - With *x* = *D* − ⌊*B*/2⌋, it asserts count/400 equals **exactly** `clamp((220 − 20x)/400, 0, 1)` for even *B* (the old P) and `clamp((230 − 20x)/400, 0, 1)` for odd *B*. These are postcondition 3's closed forms.
  - The sweep reaches every branch, including odd *B* at *x* = 11 (e.g. *B* = 3, *D* = 12), where the old P is 0 and the new one is 10/400.
  - This is the R3 / decision-8 contract.
- **System-unit — damage-roll form** (P4, P5). A recording `IRandom` captures `Next` bounds. It asserts the melee damage draw is `(20, AP + 21)` and the strike draw is `(20, basePower + 21)`. A strike whose roll is at or below Defense deals exactly 20; a zero-AP attacker's draw is `(20, 21)`.
- **System-unit — regen ticks preserved** (`RegenerationSystemTests`, P6). Starting from empty pools at `new CharacterDefaultsOptions()` maxima, it counts resting ticks to full per pool and asserts 100 / 50 / 50 / 10 (the pre-scale counts), plus ×3 when idle.
- **System/handler — bleed ticks preserved** (`DeathSystemTests` or `DeathTickHandler` tier, P7). With `new DeathOptions()` defaults, 0 HP reaches `Died` after exactly 10 bleed ticks.
- **Architecture-guard / config characterization — appsettings parity** (P1). It binds `CharacterDefaults:` and `Death:` from `Server/appsettings.json` and `Hedron.Web/appsettings.json` and asserts each equals `new CharacterDefaultsOptions()` / `new DeathOptions()` field by field.
- **System-unit — default-character parity** (P2). It asserts each of the following yields the `CharacterDefaultsOptions` block:
  - a `MobTemplate` with all stats 0, spawned via `Apply`;
  - `SimCombatantFactory` resolving a zero-stat mob template, and materializing an empty inline block;
  - `AttributeSystem` getters on a component-less entity;
  - bare `new AttributesComponent()` / `new PoolsComponent()`;
  - `PowerScaling` `byAttunement` on a component-less source (base + 200/5).
- **System-unit — generation curve** (P10). With a fixed-seed profile, generated mob `MaxHp` ∈ [1000 + 200·L, 1200 + 200·L] (Linear) and every attribute = 200 + 40·L. Generated item AP ∈ [0, 80]. The existing same-seed byte-identity tests stay as they are.
- **System-unit — R2 granularity** (`GearGranularityTests`, P12) over the **shipped** standards (`BalanceStandardsDefaults.Document`), at cell (0,1):
  - every armor slot's `ContributionRange(Item, 0, 1, share)` contains `Weights[Defense]`;
  - the main hand's contains `k · Weights[AttackPower]` for k = 1, 2, 3;
  - each accessory slot's contains the weight of at least one positively weighted score.

  This is the ratchet that stops a future recalibration from silently breaking R2.
- **System-unit — fitter at the new scale** (P13 support). Over the shipped tunables, `TemplateConformanceSystem` fits a ×20 B1-shaped mob authored one band off back to its cell (`Fitted`, not `RoundingDidNotConverge`).

**Changed tests:**
- **`DevWorldConformanceTests`** (P13). It deletes `RecordedItemDrift` and `The_recorded_item_drift_is_still_owed`. `Band_drift_audit_is_clean…` becomes strict (mobs and items, with no allow-list) and is renamed to drop "outside the recorded item debt". **The strict audit is the ratchet.** Re-pinning item debt would mean re-introducing an allow-list in a reviewed diff, so no separate empty-list guard is needed.
- **`DevWorldLadderTests`** (P14). `FreshCharacter()` builds from `new CharacterDefaultsOptions()` and `new DeathOptions()` instead of the old-scale `EntityBuilder` defaults and the literal `HpFloor = -10`. The hunts and labels re-grade against the converted content.
- **`TestTunables.Frozen`** (P16). It becomes an explicit `PowerBudgetTunables` literal at the pre-5e numbers: TierBaselineStep 10, BandSpan 20, the old `ReferenceBaseScores`, the old frozen weights and zero offsets. Its doc comment is updated: "band step is the shipped one" no longer holds; it is the pre-5e 40. **`Frozen` deliberately stops mirroring `AscensionConstants` above Tier 0** (Design notes). The real `AscensionEffectContributor` moves to 200 while `Frozen.TierBaselineStep` stays at 10.
- **Harness tests that combine the real Ascension contributor with `Frozen` at tier > 0 are re-pinned in WP1.** Known: `ProgressionAwardFlowTests.Above_tier_0_a_sandbox_combatant_reads_stronger_than_a_live_mob_of_the_same_tier`. Its pinned ratios (1.3108…, 1.4766…) move, because the sandbox arm folds the real contributor while the live arm prices tier through `Frozen`. WP1 greps for any other test that mixes `TestTunables.Frozen` with `AscensionEffectContributor`, `AscensionSystem.TryAscend` or a live tier > 0, and re-pins those as well. These are mechanism re-pins caused by the frozen harness, not shipped-number goldens.
- **Tests that combine real scaled values with old-scale harness inputs.** This covers any test that mixes the real `AbilityRegistry`, `EffectRegistry`, `ProgressionConstants`, `AscensionConstants`, `RegenerationSystem` or `DeathOptions` values with `EntityBuilder`'s old-scale inputs.
  - **Known cases:**
    - `AbilitySystemTests` (`:153-154` 50-point fake pools vs. the empower cost of 200 at `:324-362`; the stale comment at `:376-380`);
    - `SandboxWorldFactoryTests.Create_GraphWiring_TierBaselineFoldsIntoStatSystem` (literals 20 and 110 through the real contributor; it doesn't use `Frozen`);
    - `RelativePowerSystemTests`, `AdvancementHandlerTests` and `ProgressionAwardFlowTests`, where `PowerPerImprovement` 40 folds onto Body-10 entities (they stay green but run in a degenerate range);
    - the stale comment at `RoundTripTests.cs:559`.
  - **Fix rule:** raise the harness inputs to the scale the registry or constant now has, or assert symbolically against the registry or constant. Never re-pin a test to an old-scale number. WP1's exit rule catches any that go red; the degenerate-range ones are fixed on sight.
- **`CombatSystemTests`, `CombatFlowTests`, `CombatEffectiveScoresFlowTests`** — scripted `FakeRandom` values and Body inputs are re-expressed at the new scale (e.g. die face 400 for "hit", damage 20 for "minimum"). The asserted behavior is unchanged. `ResolveAbilityStrike_damage_minimum_is_1` becomes `…_is_AbilityStrikeMinDamage`.
- **Default-value pins** (`AccountSystemTests`, `AttributeSystemTests` fallback cases, any `RoundTripTests` case that relies on initializer defaults) are re-expressed symbolically against `CharacterDefaultsOptions` where possible, else re-pinned.
- **Shipped-number goldens — re-pinned once, in WP3 only** (P15, R10):
  - `SimulationInvariantTests`: equal-cell 108/92, one-band-higher 191/9, and progression kills (expected unchanged — XP doesn't scale — but re-verified);
  - `PowerBudgetSystemTests` shipped-default shape pins: `BandStep` 40 → 800, the `DefaultScaleOffsets[Mob]` 1.6 → adopted *h*, and the weights;
  - `BalanceStandardsStoreTests` / `BalanceStandardsRegistryTests` characterization;
  - `Web/BaselineSweepTests`, `Web/StandardsCalibrationTests`, `Web/SimulationPrefillTests` where they pin shipped numbers;
  - `CalibrationAdoptionTests` if it pins shipped values.

**Existing guards relied on:**
- `ProgressionGuardTests.The_default_tier_baseline_mirrors_AscensionConstants` guards the compiled `TierBaselineStep` pair directly. Inside the test harness, `Frozen` deliberately diverges from it above Tier 0 (see `TestTunables.Frozen` above).
- `BalanceStandardsStoreTests.Missing_file_returns_compiled_defaults_with_no_warnings` guards the `AscensionConstants.TierBaselineStep` ↔ `PowerBudgetTunables.Default.TierBaselineStep` pair **and** `ReferenceBaseScores` ↔ `CharacterDefaultsOptions` (P8). No new test is needed.
- The Ascension and Progression contributor tests read the constants symbolically and pass unchanged.

**Diagnostic (not a test) — recalibration reproduces the weights** (P11). This is recorded in the completed record (see Design notes, "drift diagnostic").

**Skipped:**
- Exact narration prose (presentation).
- The per-row `EffectRegistry`/`AbilityRegistry` magnitudes (pure data; outcome-neutral by construction, and the parity of melee and strikes is covered above).
- The docs and the conversion guide (reviewer-checked).
- The persistence round-trip (no shape change; P17).
- Fight length in ticks (R3's third clause). The sim is the judge, and PT-2 owns pacing targets.

## Implementation plan — work packages

Three packages. WP1 and WP2 can run in parallel; WP3 is the closing pass and must be **one change** (5d precedent: calibrate → adopt → retune → re-author → re-pin together, so the goldens move exactly once). **WP1, WP2 and WP3 ship as one PR** (INV-25; balance maintenance contract #3). WP1's red set is a checkpoint inside the branch and is never merged on its own: every merged state is green, and the tuning change re-pins in the same change. The PR is **squash-merged**, so the contract's "same commit" holds on `master` even though WP1's red checkpoint is its own commit on the branch. The primary agent runs `architecture-reviewer` (code mode) across the combined diff.

### WP1 — Engine units change and mechanism tests (code)

- **Scope.** Re-author every number in the inventory (the brief's table plus the planner's additions), *except* dev-world content, the calibrated weights and the mob offset. Specifically:
  - add `Core/Modules/Combat/CombatConstants.cs` and rewrite the three `CombatSystem` expressions to the forms in Design notes;
  - ×20 in `CharacterDefaultsOptions`, `AttributesComponent`, `PoolsComponent`, the `AttributeSystem` getters, `MobTemplate.Apply`, both `SimCombatantFactory` fallback sets, `PowerScaling`, `EffectRegistry`, `AbilityRegistry`, `RegenerationSystem.RegenAmount`, `DeathOptions`, `ProgressionConstants.PowerPerImprovement`, `AscensionConstants.TierBaselineStep`, `PowerBudgetTunables.Default` (`TierBaselineStep`, `BandSpan`, `ReferenceBaseScores` — Defense **50**), `ScalingCurveExtensions` and `ContentGenerationSystem`'s two rolls;
  - the same values in `Server/appsettings.json` and `Hedron.Web/appsettings.json`.
- **Tests.** Freeze `TestTunables`; re-express the combat mechanism tests; add the new tests listed in the Test plan, *except* the R2 granularity test and the dev-world/golden changes.
- **Files.** The ~20 source files above, the two appsettings files, `Hedron.Tests/Harness/TestTunables.cs`, `Hedron.Tests/Combat/*`, plus new test files.
- **Out of scope.** `content/dev-world/`, weights and `DefaultScaleOffsets`, goldens, docs.
- **Exit criterion.**
  - `dotnet build` is green.
  - `dotnet test` is green **except** the WP3-owned set: `DevWorldLadderTests`, `DevWorldConformanceTests` (debt ratchet and audit), `SimulationInvariantTests`, the shipped-default shape pins, and the Web-tier shipped-number pins.
  - Every other failure is fixed here. The WP's report enumerates the red set by test name, so WP3 starts from a known list.

### WP2 — Docs and conversion guide (docs only)

- **Scope.**
  - **INV-15 doc-first edits:** the formula and default tables in:
    - `features/combat/combat-system.md` and `combat.md` (":9", "bleeding out one HP per tick");
    - `features/combat/death-system.md` (":31", `HpFloor` −10);
    - `features/character-stats/stat-system.md`, `character-stats.md`, `attribute-system.md` (":18", pool defaults 100/50/10) and `regeneration-system.md`;
    - `features/progression/progression-system.md` and `ascension-system.md`;
    - `power-budget-system.md`: the absolute anchors (`BandStep` 800, `BandSpan` 400) and ":104" ("+3 on every tracked score" → the new yardstick);
    - `architecture/05-configuration.md` (":107": the `CombatConstants.cs` description matches its four constants);
    - `content/dev-world/README.md` (":38", "1 HP per 2-second tick" → 20 HP).
  - **`design/balance.md`, named edits (maintenance contract #5):**
    - ":83", the `CombatSystem.cs` row ("Inline in the round-resolution math; promotion candidate") → `Core/Modules/Combat/CombatConstants.cs` and its four constants;
    - ":38", the `Band_drift_audit_is_clean_outside_the_recorded_item_debt` name and "pinned as recorded debt until gap slice 5e";
    - the Known-gaps absolute powers (406, 1106, ≈1624);
    - ":71", "20 power at the defaults";
    - ":110", the `+16 power (+0.40 band)` example;
    - ":112", "one full item set step = 20 power (0.50 band)".
  - **Flows 17, 20 and 33** (Flow 33's yardstick sentence).
  - **`reference/systems.md`** formula mentions.
  - **The "Converting a pre-5e world" guide** in `features/world/world-content.md`.
  - **Agent tooling (INV-20):**
    - `.claude/skills/add-tests/SKILL.md`: re-express the worked example at lines 46–49. `WithBody(20)` with `FakeRandom(rolls: [20, 4])` would now miss, since face 20 + 10 < 181. Also document the split harness: `EntityBuilder` defaults stay old-scale for mechanism tests, while dev-world tests build "a fresh character" from `CharacterDefaultsOptions`.
    - `.claude/skills/balance-tuning/SKILL.md`:
      - ":33", "combat/regen inline math" → `CombatConstants`;
      - remove the ":107–109" "Known debt. Until gap slice 5e…" paragraph;
      - ":171", the debt-named test and "until gap slice 5e";
      - ":133", describe `TestTunables` as frozen at the pre-5e scale.
  - The default-character consolidation backlog item already exists (decision 12), so nothing to add.
- **Dependencies.** None on WP1 code: the constant names and values are fixed in this plan.
- **Out of scope.** The calibrated weights and *h* quoted in `balance.md` / `power-budget-system.md`. WP3 writes those.
- **Exit criterion.** Every doc and skill that quotes a pre-scale number quotes the new one, and the guide lists every field in Content tooling impact. The grep over `docs/`, `.claude/` and `content/dev-world/README.md` covers:
  - **stat literals:** `d20`, `Body 10`, `HP 100`, `HpFloor -10`/`−10`, `one HP per tick`, `1 HP per`;
  - **tunables:** `BandStep 40`, `TierBaselineStep 10`, `20 power`;
  - **yardstick text:** `+3 = 0.90`, `+3 on every tracked`;
  - **absolute powers:** `406`, `493`, `1106`, `1624`, `+16 power`;
  - **debt text:** `recorded item debt`, `until gap slice 5e`;
  - **default-value phrasings:** `RegenAmount = 1`, `default 1`, `default −10`, `0.90 steps`, `hits a fight takes`.

  The grep also covers these files beyond the named list:
  - `docs/reference/systems.md:632` (`RegenAmount = 1`);
  - `docs/reference/commands.md:777` (`+16 power (+0.40 band)`);
  - `docs/roadmap/backlog.md:358`: the B1 pacing entry's "5e … changes how many hits a fight takes" is false after a pure units change (decision 3), so reword it;
  - `.claude/skills/balance-tuning/SKILL.md:116` ("5e's stat scale" as an upcoming recalibration example) becomes historical;
  - `design/balance.md` Known gaps: its "199/1" one-band-higher pin is pre-existing drift (the test pins 191/9), so fix it in the same pass;
  - the backlog consolidation entry: add the `PowerScaling` `byAttunement` fallback to its list of homes.

### WP3 — Closing pass (one change)

- **Depends on** WP1 (and WP2 for the calibrated-number doc edits).
- **Steps, in order:**
  1. **Convert dev-world mobs ×20** (all eight stat fields; `mob.hub.shopkeeper` stays all-zero, so it keeps falling back to the defaults).
  2. **Neutrality checkpoint.** Run `DevWorldLadderTests` at the *old* weights and *h* and record the per-hunt win rates against 5d's. This is diagnostic: a large shift points at an inventory miss before any tuning hides it.
  3. **Calibrate.** Run `DOTNET_ENVIRONMENT=DevWorld dotnet run --project Server -- simulate --calibrate` at anchor (0,1), N 400, seed 42 (flags per Flow 33), iterating until it converges, with the four B1 items listed so the gear-set row is measured.
  4. **Drift diagnostic and R2 pre-check** (Design notes). If either fails, **stop and escalate** (decision 13). Do not adopt.
  5. **Adopt** the weights and *h* into `PowerBudgetTunables.Default` / `DefaultScaleOffsets`, with updated provenance comments ("gap slice 5e, DevWorld seed 42, N 400").
  6. **Retune any off-rung B1 mob** (the ladder grading decides; the fitter or hand edits; decision 9).
  7. **Re-author the four B1 items** at unchanged prices. Recommended: wooden club +1 AP (31 power), short sword +2 AP (62), leather vest +2 Defense (38; the chest rung is `[0, 75)`), padded gloves +1 Defense (19; the hands rung is `[0, 25)`). Confirm each against the adopted weights.
  8. **Clear the debt:** remove `RecordedItemDrift` and its "still owed" test, make the audit strict (that strict audit *is* the ratchet), and add the R2 granularity test.
  9. **Re-pin** every shipped-number golden once.
  10. **Update** the calibrated numbers in `balance.md` / `power-budget-system.md`.
- **Out of scope.** New B1 items, prices, pacing.
- **Exit criterion.**
  - `dotnet build` and `dotnet test` are fully green.
  - A DevWorld smoke boot works (`DOTNET_ENVIRONMENT=DevWorld dotnet run --project Server`, `score` shows 2000 HP).
  - The calibration report's gear-set row reads within budget.

## Design notes

*Durable seam rationale, kept on ship.*

- **The rescale is a units change, not a new concept.** *K* is not a runtime value. Each number is re-authored ×*K* at its existing home, and *K* survives only in the conversion guide and the completed record. A shared `StatScale` constant would couple Death, Regeneration, Effects, Abilities and Combat to one cross-cutting number. It couldn't convert authored YAML anyway, because content is in absolute units. After this slice every number is tuned on its own terms, as before.
- **The oracle's calibrated weights are scale-invariant; only its absolute anchors move.** Calibration normalizes implied weights to keep the tracked sum (Body + HpMax) that defines `BandStep` (5d WP4). Under a uniform ×*K*, every score's per-point effect shrinks by the same 1/*K*. Relative weights are unchanged, so the normalized weights come back unchanged too (Body 10, HpMax 2, AttackPower 31, Defense 19).
  - **What grows ×*K*:** `TierBaselineStep`, hence `TierSpan` and `BandStep` (40 → 800 at *K* = 20), plus `BandSpan` and every cell floor.
  - **What doesn't change:** every quantity measured in band steps. That covers the contribution-ladder fractions, `gearSlotUnits`, the hunting offset *h*, the hunting ladder, rung distances, the `consider` labels, anti-grind ratios, and the calibration planner's probe sizes (already sized in band steps through `UniformTrackedGainBandSteps`).
  - **The payoff:** an item's integer bonus shrinks relative to its slot rung by exactly *K*. That is the whole point of the slice, and it needs no oracle change ([`power-model.md`](../design/power-model.md) holds untouched).
- **Re-running calibration is the outcome-neutrality detector.** If the rescale changed only units, calibration at the new scale reproduces the old weights and *h* within noise. A shifted weight means some number in the inventory below was missed or scaled wrongly. That makes calibration R6's acceptance check as well as its adoption step.
- **Combat formulas separate stat units from probability.** The hit check and damage rolls mix stat-unit literals (the `10 +` threshold, the d20's range, the damage roll's `+2` offset, the ability strike's `max(1, …)` floor) with probability structure. Every stat-unit literal scales by *K*. Unscaled at ×20, Body/2 = 100 against 10 + Defense 50 would always hit, and the damage offset would shrink mean damage by about a third.
  - **The hit check becomes a scaled die**, `d(20K) + Body/2 ≥ (9K + 1) + Defense` (the threshold refined by the planner, below), so hit probability is preserved and every +1 of Defense moves it by 1/(20*K*). *Rejected:* keeping the d20 and dividing the stat difference by *K*, because integer division would make most +1 Defense items do nothing.
  - **The literals become named constants in the Combat module.** That is shaped for Phase 6's hit/miss redesign: the redesign replaces named constants rather than hunting anonymous literals.
- **Truncation in the derived scores is not preserved.** `AttackPower = Body/2` and `Defense = Body/4` truncate today. At ×*K* an odd-Body mob gains the half point truncation used to drop: Body 9 gives AP 90 = 4.5 old points, where it was 4. Removing that coarseness is the slice's purpose. R3's "outcome-neutral" therefore means *except where old truncation rounded away*. R5's ladder grading decides, and an off-rung mob is retuned in the closing pass, following the 5d recipe.

### Planner refinements (2026-12-13)

These refine the brief within its resolved decisions; none relitigates one.

- **The exact hit-check threshold is 9*K* + 1 = 181, not 10*K* = 200** (it refines decision 8; the scaled die stands). A 1-based d20 face *r* corresponds to the scaled faces `[K(r−1)+1, K·r]`, so "*r* ≥ *m*" maps to "*r′* ≥ *K*(*m*−1)+1".
  - **With *m* = 10 + *x*:** the old P = (11 − *x*)/20. The new form `Next(1, 401) + Body/2 ≥ 181 + Defense` gives (401 − 181 − 20*x*)/400 = (11 − *x*)/20, exactly, and the always-hit and never-hit clamps fall at the same *x*.
  - **The brief's `≥ 10K + Defense`** gives (201 − 20*x*)/400, which is 19/400 ≈ 4.75 points **fewer** hits at every stat pair. That would fail R3, and the equivalence test catches it.
  - **Constants:** `HitDieSides = 400`, `HitThresholdBase = 181`.
- **Damage forms.** A single `DamageRollMin = 20` expresses both the old floor (1) and the old headroom (+1 above AP), so melee is `Next(DamageRollMin, AP + DamageRollMin + 1)`: uniform [20, AP′ + 20], mean 20·(AP + 2)/2, exactly ×*K*.
  - **The ability strike** is `max(AbilityStrikeMinDamage, Next(DamageRollMin, basePower + DamageRollMin + 1) − Defense)` with `AbilityStrikeMinDamage = 20`. Its mean is ×*K* up to the floor's finer grain.
  - **No range error.** `AttackPower` is floored at 0 by `StatSystem` and `basePower` is an absolute value, so `max > min` always holds and `Next` never throws.
- **Truncation drift reaches every fresh character, not only odd-Body mobs.** Defense = Body/4 at Body 10 was 2 (2.5 truncated). At Body 200 it is 50 = 2.5 old points, so every default character and every derived reference build gains half an old Defense point (≈ 2.5 points less mob hit chance). Decision 9 already accepts derived-score truncation drift. The consequences for this slice:
  - `ReferenceBaseScores[Defense]` must be **50**, not 40, or the standards mirror check warns;
  - *h* may move slightly at recalibration, and adoption absorbs it.
- **The calibration probes change size, so "reproduces the weights" needs a stated tolerance.** At the new `BandStep` the yardstick goes 3 → 67 points (0.90 → ≈1.005 band steps).
  - **The marginal deltas** become Body 2 → 40 and HpMax 10 → 200 (exactly ×*K*) and Defense 1 → 21 (≈ ×*K*). Attack Power goes 1 → 13, which is **0.65** of its old relative size, because the old +1 was the coarse, partly saturated probe.
  - **The drift diagnostic:**
    - Body, HpMax and Defense must reproduce within ±15% of 5d's values, and *h* within ±0.2 band steps.
    - Attack Power is expected to move, because its probe got finer. Its new reading is the more trustworthy one.
    - Any other out-of-tolerance weight means an inventory miss. Stop, audit, and do not adopt.
- **R2 has a hard numeric envelope.** At `BandStep` 800 and ladder fraction 0.5, the band-1 rungs are main hand `[0, 100)`, chest `[0, 75)`, 0.5-unit slots `[0, 25)` and accessories `[0, 5)`. R2 therefore holds only while the adopted weights satisfy **Defense ≤ 24**, **AttackPower ≤ 33** and **min positive light weight ≤ 4** (HpMax 2 today). AttackPower 31 has the thinnest margin, and it is the weight most likely to move. The pre-check runs before adoption, and a failure stops and escalates (decision 13).
- **The harness split is wider than Ascension.** The old-scale harness (`Frozen`, `EntityBuilder`) also meets the scaled registry data (ability costs, effect magnitudes) and the progression step. The Changed tests fix rule applies to all of them.
- **`Frozen` deliberately stops mirroring `AscensionConstants` above Tier 0.** Freezing `TestTunables.Frozen.TierBaselineStep` at 10 while the real Ascension contributor moves to 200 is a chosen split. Mechanism tests keep `BandStep` 40, and the few harness tests that combine the real contributor with `Frozen` at tier > 0 re-pin in WP1. *Rejected:* tying `Frozen` to `AscensionConstants`, which would move `BandStep` to 800 in every mechanism test.
- **Ascension tier tuning was consulted** (the `balance-tuning` skill's guardrail). The [backlog entry](../roadmap/backlog.md) ("Ascension tier tuning and the tier projection gap") defers the tier step's *magnitude* and the tier-projection asymmetry to Phase 6. This slice keeps the step's magnitude in band steps exactly (200 = 10 × *K*), so the one-band-higher golden moves only by re-pin noise. Neither deferred item is touched or made worse.
- **The B1 items' current integers already sit in-cell at the new scale.** "Re-authoring" therefore means confirming quality steps against price, not shrinking numbers. Each bonus is now worth about 1/20 of its old combat effect: the slice's intended outcome, an incremental edge instead of a band-and-a-half leap.
- **The `TierBaselineStep` mirror is guarded.** `BalanceStandardsStore.CollectDriftWarnings` compares the loaded document's tunables, which are the compiled defaults when no file exists, against `AscensionConstants`. It also compares `ReferenceBaseScores` against the bound `CharacterDefaultsOptions`. `Missing_file_returns_compiled_defaults_with_no_warnings` turns either half-moved pair into a red test.
  - **The limit:** at runtime the check is a non-blocking boot warning, and it reads the *configured* options. That is why the slice adds the appsettings parity test.
- **`TestTunables.Frozen` was not frozen against scale.** It inherited the shipped `TierBaselineStep`, `BandSpan` and `ReferenceBaseScores`. Pinning it explicitly at the pre-5e numbers is what makes R10's "frozen mechanism tests" true. The `EntityBuilder` defaults stay old-scale as the matching mechanism harness. Dev-world-tier tests that mean "a fresh character" build from the shipped options instead.
- **Generated content scales the range bounds, not the draws.** The HP jitter becomes `Next(0, 201)` and the item AP roll `Next(0, 81)`, rather than `Next(0, 11) × 20`, so generated stats get the finer grain too. Each roll still consumes one draw, so the rest of a same-seed run's sequence is unchanged.

## Architecture brief

*In flight; trimmed on ship.*

### Placement and spine

- **Spine:** the stat/score substrate ([`gameplay-model.md`](../design/gameplay-model.md) §3), plus the balance substrate. There is no new verb, state or signal, so there are no new systems, components, events or handlers.
- **Composition shape:** in-place edits at each number's existing single home. Nothing moves between layers (INV-1, INV-2), and `IPowerBudgetSystem` gains nothing (INV-2, [`power-model.md`](../design/power-model.md)).

### The inventory — every stat-unit number that scales by *K*

Found by the advisor's code survey. The planner verifies that it's complete; the recalibration in the design notes is the backstop.

| Home | Numbers | Today |
|---|---|---|
| `CharacterDefaultsOptions` (+ `appsettings*.json` `CharacterDefaults:`) | `AttributeDefault`, `MaxHp`, `MaxMana`, `MaxStamina`, `MaxAstra` | 10 / 100 / 50 / 50 / 10 |
| `CombatSystem` | hit-check die and threshold, damage-roll offset, ability-strike floor | `d20`, `10 +`, `+2`, `max(1, …)` |
| `AscensionConstants.TierBaselineStep` and `PowerBudgetTunables.TierBaselineStep` (default, and its mirror) | the tier baseline | 10 |
| `PowerBudgetTunables.BandSpan` | tier-boundary hysteresis, in power | 20 |
| `ProgressionConstants.PowerPerImprovement` | the per-improvement stat step | 2 |
| `RegenerationSystem.RegenAmount` | the per-tick regen | 1 (`IdleIntervalTicks` is ticks: unchanged) |
| `DeathOptions` (+ `Death:` config) | `HpFloor`, `BleedPerTick` | −10, 1 (`RespawnPoolPercent` is a ratio: unchanged) |
| `EffectRegistry` | every `EffectParams` magnitude: empower/weaken ±5, regen 10, poison −8, minor_curse −3, kick_damage −15, mend_heal 20, toughness_passive 20 | as listed |
| `AbilityRegistry` | every `ResourceCost` amount | 10–15 |
| `ContentGenerationSystem` / `ScalingCurve` | the generated mob stat functions (`HpForLevel` and its siblings) | — |
| `content/dev-world/` mobs and items | stat blocks and bonuses | B1 mobs Body 8–10 / HP 78–108; items +1/+2 |

**Unchanged:**
- the weights;
- `ContributionLadder`, `ScaleOffsets`, `gearSlotUnits` and the hunting ladder;
- XP rules and thresholds;
- currency;
- `RespawnPoolPercent`;
- tick counts and durations;
- the committed `sim/` scenarios (they name templates, not stat blocks);
- `content/profiles/example.yaml` (no stat units).

### Seam and family dispositions

- **Re-author in place — build now.** It is the cheapest shape and closes nothing off.
- **Named combat constants — build now.** This is the only new structure: named constants replace the anonymous stat-unit literals in `CombatSystem`. It is shaped for the Phase 6 combat-depth hit/miss redesign.
- **The balance-standards document — no shape change.** But an operator's standards YAML that overrides `tierBaselineStep`, `bandSpan` or `referenceBaseScores`, or config that overrides `CharacterDefaults:` or `Death:`, is old-scale data. R9's guide must cover all three, not only mob and item templates.
- **Persistence — no change.** There is no guard and no version stamp (decision 10). A pre-scale save that wasn't deleted loads at old-scale base stats, which is harmless pre-MVP. Persistence schema versioning is **deferred** to [`backlog.md`](../roadmap/backlog.md).
- **Future siblings that inherit the scale for free:**
  - elite and boss power scales (offsets in band steps);
  - Mind, Spirit and Attunement re-weighted when spells land (same calibrate-and-adopt recipe);
  - generated loot affixes (Phase 6), authored against `ContributionRange` at the new scale.

### Observers, contributors, ordering, concurrency

- **Events:** none added or changed (INV-5, INV-6).
- **Contributors:** the existing ports (equipment, ability, progression, ascension) fold scaled numbers unchanged (INV-24).
- **Ordering:** no handler order changes (INV-7).
- **Concurrency:** no new thread, initiator or shared state (INV-31).

### Invariants and contracts in tension

- **INV-15 — doc first.** The formula tables in [`stat-system.md`](../features/character-stats/stat-system.md), [`combat-system.md`](../features/combat/combat-system.md), [`regeneration-system.md`](../features/character-stats/regeneration-system.md) and the power-budget and progression docs change before or with the code.
- **INV-25 and INV-26 — tests stay seeded.** The combat-math tests stay on the `IRandom` seam. A test pins hit probability at the new scale against the old formula: for every integer Body and Defense pair in the B1 range, P(hit) is equal at ×*K* (exactly for even Body; for odd Body, only the derived-score truncation differs).
- **INV-27 — one fact, one home.** `TierBaselineStep` is mirrored in `AscensionConstants` and in `PowerBudgetTunables`' default, and both must move together. The existing mirror-check in the standards store covers it; the planner confirms.
- **INV-18 — content tooling.** No new state. The editors and `set*` verbs must accept the new magnitudes; the survey found no hard-coded stat bounds.
- **The balance catalog's maintenance contract** ([`balance.md`](../design/balance.md)): this is a tuning change, so re-validate and re-pin, following the [`balance-tuning`](../../.claude/skills/balance-tuning/SKILL.md) skill. The frozen `TestTunables` harness (5d) keeps mechanism tests at the old scale, so only shipped-number goldens re-pin (R10).

### Resolved decisions (advisor intake, maintainer, 2026-12-13)

7. **Re-author in place; *K* is not a runtime constant.** *Rejected:* a named `StatScale` constant that every default multiplies by.
8. **The hit check is a scaled die**, and the combat literals become named constants. *Rejected:* d20 with the stat difference divided by *K*.
9. **Truncation drift is accepted.** Regrade and retune off-rung mobs in the closing pass. *Rejected:* re-authoring odd-Body mobs to preserve the old truncation.
10. **No load guard for pre-scale saves**; persistence versioning goes to the backlog. *Rejected:* a load-time detect-and-refuse or reset.
11. **(Advisor finding, confirming requirements decision 2.)** *K* = 20, uniform. Because the weights are scale-invariant, R2 holds exactly at the adopted weights: main-hand rung 100 (AP +1/+2/+3 = 31/62/93), 0.5-unit armor rung 25 (+1 Defense = 19), accessory rung 5 (+1 HP = 2). No per-score factor is needed.

## Inventory verification (planner)

The planner checked the advisor's table against the code. It is complete for the homes it names. These homes were **missing** and are added to WP1 (×20 unless stated):

| Home | Numbers | Today → new |
|---|---|---|
| `PowerBudgetTunables.Default.ReferenceBaseScores` | the reference character's base scores (the brief named operator overrides, not the compiled default) | Mind/Body/Spirit/Attunement 10 → 200; HpMax 100 → 2000; ManaMax/StaminaMax 50 → 1000; AstraMax 10 → 200; AttackPower 5 → 100; Defense 2 → **50** (Body/4 of 200; not 40) |
| `AttributesComponent` initializers | Mind/Body/Spirit/Attunement — reached by `CharacterHydrationHandler`'s migration guard | 10 → 200 |
| `PoolsComponent` initializers | Max/Current Hp, Mana, Stamina, Astra — same path | 100/50/50/10 → 2000/1000/1000/200 |
| `AttributeSystem` `GetMind/GetBody/GetSpirit/GetAttunement` | no-component fallback | 10 → 200 |
| `MobTemplate.Apply` | unset-stat fallbacks (≤ 0 → default) | HP 100, attributes 10, Mana/Stamina 50, Astra 10 → 2000 / 200 / 1000 / 200 |
| `SimCombatantFactory.ResolveMobTemplate` and `.Materialize` | the same fallbacks, twice | as `MobTemplate.Apply` |
| `PowerScaling` `byAttunement` | fallback Attunement (the `/5` divisor is a ratio: unchanged) | 10 → 200 |
| `ContentGenerationSystem.BuildMob` / `BuildItem` | HP jitter roll; generated item AP roll | `Next(0, 11)` → `Next(0, 201)`; `Next(0, 5)` → `Next(0, 81)` |
| `ScalingCurveExtensions` (the only generation-side stat functions — confirmed) | `HpForLevel` Linear / Quadratic; `StatForLevel` Linear / Quadratic | `50 + 10L` → `1000 + 200L`; `50 + 2L²` → `1000 + 40L²`; `10 + 2L` → `200 + 40L`; `10 + L²` → `200 + 20L²` |
| `Hedron.Web/appsettings.json` | `CharacterDefaults:` / `Death:` (the brief's `appsettings*.json` covers it; listed so it isn't missed — the `*.DevWorld.json` files carry neither section) | as `Server/appsettings.json` |

The **effect and ability table** in full (WP1):
- **Effects:** empower Body +5 → +100; weaken −5 → −100; regen +10 → +200; poison −8 → −160; minor_curse Mind −3 → −60; kick_damage −15 → −300; mend_heal +20 → +400; toughness_passive HpMax +20 → +400.
- **Ability costs:** kick Stamina 10 → 200; empower Mana 10 → 200; mend Mana 15 → 300; blood_pact HP 10 → 200 and Mana 15 → 300.

**Verified unchanged:**
- `StatSystem` divisors (2, 4) and its 0 floor on derived scores.
- The `AttributeSystem` effective-max floor of 1 when base > 0. It is a degenerate guard, not a balance number.
- `AspectSystem` (percentages).
- `BalanceStandardsDefaults.BandDriftTolerance` (in bands).
- `CalibrationAdoption.OffsetQuantaPerStep` = 20 (a 1/20-band-step quantum; the match with *K* is coincidental).
- `CalibrationScenarioComposer.MaxTicksPerRun`, and every Web `MaxTicksPerRun` / `MaxKillsPerRun`.
- The `TemplateConformanceSystem` iteration counts.
- `Hedron.Web` input bounds (none on stats).
- `content/help/` (qualitative; no numbers).
- XP rows, currency loot and prices.

**Test-harness stat literals:**
- `EntityBuilder` defaults (10/100/50/50/10) stay old-scale on purpose (the mechanism harness).
- `TestTunables.Frozen` is explicitly frozen (WP1).
- `DevWorldLadderTests.FreshCharacter` moves to the shipped options (WP3).

## Open questions

Resolved by the planner (from the seed):
- **The exact damage-formula forms.** Resolved in Design notes → Planner refinements: `HitDieSides = 400`, `HitThresholdBase = 181` (it corrects the brief's 10*K*), `DamageRollMin = 20`, `AbilityStrikeMinDamage = 20`.
- **The generate scaling curve.** `ScalingCurveExtensions.HpForLevel`/`StatForLevel` are the only generation-side stat functions. Two more stat-unit rolls in `ContentGenerationSystem` (the HP jitter and the item AP roll) are added. Scaled forms are in the inventory verification.
- **The `TierBaselineStep` mirror.** Confirmed: `BalanceStandardsStoreTests.Missing_file_returns_compiled_defaults_with_no_warnings` fails if either side of the pair moves alone. It also guards `ReferenceBaseScores` ↔ `CharacterDefaultsOptions`. The runtime check reads configured options, so the slice adds an appsettings parity test.

Resolved by the maintainer (2026-12-13, after planning):

12. **The default-character block is re-authored in its ~9 homes**, with the behavioral parity guard test (INV-27). Consolidating them into one compiled home is backlogged. *Rejected:* consolidating in this slice.
13. **If recalibration breaks R2** (adopted Defense > 24 or AttackPower > 33), WP3 **stops before adopting and escalates** to the maintainer. *Rejected:* pre-authorizing *K* = 25; accepting R2 partially.
14. **B1 item bonuses at the new scale:** leather vest +2 Defense, padded gloves +1 Defense, wooden club +1 AttackPower, short sword +2 AttackPower. Prices are unchanged. *Rejected:* vest +1 or +3.

No open questions remain for the spec gate.

## Related

- [`phase-5-content-baseline-program.md`](phase-5-content-baseline-program.md) — row 5e, R30.
- [`phase-5-content-drops.md`](phase-5-content-drops.md) — B1 content this slice converts; B2/B3 numbers sign-off waits on it.
- [`playtest-run-mode.md`](playtest-run-mode.md) — PT-2 owns fight-length/pacing targets.
- [`../roadmap/completed/balance-calibration.md`](../roadmap/completed/balance-calibration.md) — 5d: calibration recipe, decisions 22–25.
- [`../roadmap/completed/combat-effective-scores.md`](../roadmap/completed/combat-effective-scores.md) — the derived-score path being scaled.
- [`../features/world/world-content.md`](../features/world/world-content.md) — conversion-guide home.
- [`../design/power-model.md`](../design/power-model.md), [`../design/balance.md`](../design/balance.md) — oracle contract and tunables catalog.
- [`../roadmap/backlog.md`](../roadmap/backlog.md) — persistence schema versioning; B1 pacing.
