# Tier 0 power budget

- **Status:** planned
- **Actors:** Administrator (designer), Player, System
- **Module:** `Core/Modules/BalanceInspection` (standards, reference builds) with tuning in `Core/Modules/Progression` and `Core/Modules/Abilities`; best guess, the advisor may move it. Feature home: [`docs/features/progression/`](../features/progression/progression.md).

**Description.** Tier 0 gets a stated power budget: how much of a character's growth comes from improvements, gear and skills, how much is held back for features that don't exist yet, and how fast it is earned. New XP sources share that budget instead of adding to it. The slice retunes the two things that break the budget today (the improvement step and `kick`) and makes ability power visible to the balance tools. It is a deliberately flexible starting point: few abilities and little gear exist, so the shares are targets a designer can change, not rules the game enforces.

## Requirements

*(In-flight requirements tier from the `requirements-detailing` intake, 2026-12-22. The advisor extends this file; the planner absorbs this section. Tags: **Grounded** = from a doc, **Measured** = from a run, **Assumption** = proposed here.)*

### User stories

- *As a designer*, I want to know how much power a new ability, item or XP source may add in Tier 0, so that content added later doesn't quietly shorten the tier.
- *As a designer*, I want room left for abilities and special capabilities I haven't designed yet, so that adding them doesn't mean re-cutting gear and improvements.
- *As a player*, I want Tier 0 to last about 10 hours, with Band 3 dangerous until about 5–6 hours in, so that growing into the ridge feels earned.
- *As a player*, I want improvements, gear and skills each to matter, so that no single one makes the others pointless.
- *As a player*, I want `consider` to account for my skills, so that its warning matches how the fight goes.
- *As the system*, I measure every power source on one scale, so that simulation, `power` and `consider` agree.

### Scope

**In:**
1. The Tier 0 budget (shares, reserve, pace, ability counts) recorded as designer-adjustable targets.
2. The shared XP budget rule for present and future sources.
3. Retuning the improvement step and `kick` to fit.
4. Ability power counted by the power model, `power`, `consider` and the simulator's reference characters.
5. Checking the existing hunting mobs against the retuned character, and correcting any that leave their target window.

**Out:**
- New XP sources, new abilities, new gear.
- Ability **rank** granting power (it stays display-only).
- The special tiered capability itself; only its room in the budget is in scope.
- Tier 1+ tuning. Later-tier ability counts are recorded as guidance only.
- Any in-play XP cap.

### Behavioral requirements

**A. The budget**
- **R1.** Tier 0 growth is **2,400 power** (3 bands of 800), from a fresh character at 10,200 to the Tier 1 floor at 12,600. *(Grounded: [power-budget system](../features/progression/power-budget-system.md).)*
- **R2.** The end-of-tier target splits as: improvements **800**, gear **1,000–1,200**, applied skills **400**, and a **reserve of up to 200** taken from the top of the gear range. The four never plan past 2,400.
- **R3.** The reserve is for content not designed yet: more abilities than planned, or a special tiered capability. Until something claims it, gear may fill it.
- **R4.** Growth is planned at a steady **240 power per hour**: 10 hours for the tier, and about 1,360 at 5.7 hours, when the hill bear reads *easy*.
- **R5.** The 10 hours describes a player who hunts, buys gear and uses skills. Hunting alone takes longer.
- **R6.** Shares, reserve and ability counts are targets, not limits. A designer can change them in one place, and going over one is reported, never blocked.

**B. Skills**
- **R7.** Tier 0 aims for **5–6 combat abilities that apply in a given fight**, active and passive together, counting starter abilities.
- **R8.** Only abilities that can apply **together** count, against both the target and the skills share. A character who knows sword and halberd skills but can wield one weapon counts one set: the stronger one.
- **R9.** Guidance for later tiers, as *additional* applied abilities per tier: Tier 1, 5; Tiers 2 and 3, 4–5 each; Tiers 4 and 5, 3–4 each; Tier 6, 2–4. These are expected to change.
- **R10.** `kick` is worth about **200 power**, down from about 1,150.
- **R11.** Every ability that affects combat has a power value that reflects its measured effect on fights. Passive and active abilities are both covered, and an ability with no value is visible to the designer as unpriced rather than silently counted as 0.
- **R12.** `power`, `consider`, challenge scaling of XP and the simulator's reference characters all count ability power the same way.

**C. Improvements and XP**
- **R13.** One improvement gives **+2** instead of +5. How often improvements arrive does not change.
- **R14.** All XP sources share one budget: together they deliver the improvements share over the tier. A new source changes *how* a player earns it, not how much they have by hour 10.
- **R15.** Each source falls in one class:

  | Class | Examples | Rule |
  |---|---|---|
  | Earned while hunting | kills, damage taken, ability use | together they make up one hunting hour's XP |
  | Instead of hunting | crafting, gathering | pays no more per hour than hunting in the same band |
  | One-time | quests, discoveries, trainers that award XP | all of them together at most **20%** of the tier's XP |

- **R16.** A slice adding an XP source states its class and shows the resulting pace. It can't ship until simulation can model damage-taken and ability-use XP, which it can't today ([backlog](../roadmap/backlog.md)).

**D. Mobs**
- **R17.** After the retune, every hunting mob is still inside the in-cell win-rate window (75–98%) against its band's reference character, which now carries its share of skills. Mobs that fall outside are adjusted.
- **R18.** A fresh character with the starter abilities does not find Band 3 comfortable (no hill bear win rate at or above the 75% in-cell floor) before about 5 hours of planned growth.

### Edge cases & failure behavior

- **Existing characters** keep their improvement counts; each becomes worth less. No migration. The previous curve change set this precedent ([#198](https://github.com/dmbyer/Hedron/pull/198)).
- **Few abilities exist.** The game has five, and a character may fall short of 5–6. That is expected, not a failure.
- **Gear runs short.** Today's best set is 537 power with 5 of 8 slot units filled, so Tier 0 runs longer than 10 hours until more gear ships (see Worked numbers).
- **More abilities than planned.** The extra ones draw on the reserve. Past the reserve, the designer is told; nothing is blocked.
- **Situational abilities** (one enemy type, one weapon) count only where they apply (R8).
- **Early fights** get slightly less forgiving, because each improvement is smaller. The acceptance playtest's Band 1 loss-rate limit (25%) still holds.

### Sample output

**`power` on a fresh character**
```
As-built (telnet walk, 2026-12-22; the character knows kick and empower)
> power
Power: You
  Power : 10200
  Tier/Band  : 0/1

Proposed
> power
Power: You
  Power : 10400
  Tier/Band  : 0/1
```
Binding: ability power is included in the total. Illustrative: 10400 counts `kick` only; `empower` has no measured value yet. Whether the line shows a breakdown is left to the planner.

**`consider`**: no new wording. The labels stay *trivial / easy / even / dangerous / deadly*, with no numbers.

| Character vs. the hill bear | As-built label | As-built wins | Proposed label | Proposed wins |
|---|---|---|---|---|
| `kick`, Band 1 gear, 2 improvements per track | *dangerous* | 77% | *dangerous* | about 38% |

Binding: the label agrees with the fight. Today it says *dangerous* about a fight won three times in four. The as-built label is derived from the documented rule, not captured at the bear; the proposed wins are interpolated from the table below.

**`powerband 0`** (as-built, telnet walk) is unchanged: 10200–11000, 11000–11800 and 11800–12600, with item sets 0–400, 400–800 and 800–1200.

**Simulator:** as-built, `ability kit` on a reference character is empty, so `melee-only` and `cooldown-first` give identical results (79.2% vs. the bear both ways). Binding: a reference character carries its band's skills share.

### Worked numbers

**What each source is worth today**

| Source | Power | Basis |
|---|---|---|
| Improvements | about 2,000 by hour 10; 2,400 by 12.5 h | recorded melee-only baseline ([pacing target](../design/balance.md#pacing-target-provisional)), interpolated |
| Best authored gear | Band 1: 120; Band 2: 312; Band 3: 537 | item bonuses × weights (attack 33, defense 18) |
| `kick` | about 1,150 (the model counts 0) | win rate matched to improvements |
| `toughness` (not a starter ability) | about 900 (the model's value was not checked) | same method |

**Hill bear win rates** (Measured: inline builds, seed 1234, N 1000, melee-only unless `kick` is listed; at today's +5 step)

| Build | Wins |
|---|---|
| fresh | 21% |
| + Band 1 / 2 / 3 gear | 26% / 34% / 43% |
| + 4 / 7 / 10 / 14 improvements per track | 46% / 66% / 83% / 93% |
| + 9 improvements per track | 77% |
| + `kick` | 66% |
| + `toughness` | 55% |
| + `kick`, Band 1 gear, 2 improvements per track | 77% |

The ridge hawk gives the same picture within 4 points. `empower` was **not** measured usefully: the simulated fighter kept recasting it instead of attacking (0.2% wins).

**Improvement step.** One improvement in both tracks is worth 165 power at +5: Body 5 × 10, derived attack 2.5 × 33, derived defense 1.25 × 18, HP 5 × 2. At +2 it is worth 66. Ten hours brings about 12 improvements per track, so about 2,000 power becomes **about 800**.

**Tier 0 at hour 10 under the budget**

| | Improvements | Gear | Skills | Total | Share of tier |
|---|---|---|---|---|---|
| With today's gear | 800 | 537 | 400 | about 1,740 | 72% |
| With a full gear set | 800 | 1,000–1,200 | 400 | 2,200–2,400 | 92–100% |

**Fitting 5–6 abilities.** 120 power moves the bear win rate by about 5 points.

| Skills budget | `kick` | Left for 4–5 more | Each |
|---|---|---|---|
| Share only (400) | 200 | 200 | 40–50 power, about 2 points: hard to notice |
| Share + reserve (600) | 200 | 400 | 80–100 power, about 3–4 points |

So the ability target is likely to use the reserve, leaving little for a special capability in Tier 0. If both are wanted, the skills share is the first number to raise.

**Applied abilities by tier, if they accumulate:** 5–6, 10–11, 14–16, 18–21, 21–25, 24–29, 26–33 (Tiers 0–6).

**Shared XP budget.** If a new source added 50% on top, the improvements share would fill in about 6.7 hours instead of 10. Damage taken already supplies roughly half of early XP: the bot needs a median of 5 kills for a first improvement (`b1-grind`, 20 seeds), against 11.6 on kill XP alone (`b1-progression`).

### Content & authoring needs

- See and change the budget: shares, reserve, pace and ability counts.
- See each ability's power value, and which abilities have none.
- See a loadout's applied ability power against the skills share.
- Preview the budget effect of a new ability or item before shipping it.

### Grounding notes

- Gear as half of each band's growth is decision 22 of [balance calibration](../roadmap/completed/balance-calibration.md). R2 keeps its item ranges unchanged; the reserve sits inside the Band 3 set range (800–1,200).
- An ability's own estimated contribution is an extension the [power model](../design/power-model.md) already allows for.
- Ability potency uses **base** attributes, so `kick` doesn't grow with improvements ([backlog](../roadmap/backlog.md)). Its value relative to melee falls through the tier.
- Mob targets were calibrated with melee-only characters ([game world README](../../content/world/README.md#band-targets)), so `kick` was never counted in a band target.
- The [pacing target](../design/balance.md#pacing-target-provisional) is provisional until the maintainer has playtested it. The budget moves with it.
- Special tiered capabilities have a home in ascension's unlock record, whose table is empty today ([ascension](../features/progression/ascension-system.md)).

### Resolved decisions

1. **Split:** improvements 800 / gear 1,200 / skills 400. *Rejected:* 1,200 / 800 / 400 (re-cuts every item range); equal thirds (needs far more ability design first). The later request for headroom became the reserve in R2–R3, taken from the top of the gear range.
2. **`kick`:** trim to about 200. *Rejected:* keep it and make mobs about 1.4 bands tougher, which punishes anyone not using it.
3. **XP:** one shared budget. *Rejected:* additive sources.
4. **Pace:** 10 hours describes mixed play.
5. **Enforcement:** design targets checked by simulation, with no cap in play.
6. **Ability counts:** R7–R9, stated by the maintainer as a flexible starting point; what counts is what applies in a given fight.

## Open questions

- **`empower`'s value.** Needs a simulated fighter that casts it sensibly. Its +100 Body for 30 s is large next to a 400-power skills share, so it may need trimming too. *(Advisor/planner.)*
- **Does live `kick` replace a melee swing?** The simulator assumes so. If live combat lets a player do both, `kick` is worth more than measured. *(Advisor, with code access.)*
- **How is a loadout's applied set determined** (R8), given that no ability has a weapon requirement yet? *(Advisor.)*
- **How is an active ability priced** when its value depends on cost, cooldown and fight length? *(Advisor.)*
- **Do applied abilities accumulate across tiers?** R9 reads "5 more at tier 1" as additional, which reaches 26–33 in one fight by Tier 6. Replacing older abilities would keep the number lower. Doesn't affect Tier 0. *(User, before Tier 1 work.)*
- **One slice or two?** Pricing abilities and retuning the numbers may be separable. *(Advisor.)*
