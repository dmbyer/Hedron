# Relative-power system

> The one shared measure of how strong a target is relative to a subject, on **effective** power for both sides, and the danger-label rule (*trivial* by the ratio, the rest by hunting-ladder rung distance). Read by `consider`, the admin `power` relation line, and anti-grind. **Authoring checkpoint:** slice relative-power-consider (Phase 5 slice 5). Living document.

## What it is / does

Domain-tier, in the Progression module. `RelativePowerSystem` owns one decision: **how a target compares with a subject**. It measures each live entity's effective power, divides target ÷ subject into a ratio, reads the band-step and rung distance, and classifies the reading into one of five labels — *trivial*, *easy*, *even*, *dangerous*, *deadly* — *trivial* by the ratio, every other label by the **rung distance** (band steps target − subject plus the target scale's offset). It composes the domain `IStatSystem` (effective scores) with the core `IPowerBudgetSystem` oracle ([power-budget-system.md](power-budget-system.md)); it is stateless and pure, and publishes nothing (INV-5, INV-26).

It is a **read**, not a rule about consequences. What the ratio *does* belongs to each consumer: `ProgressionSystem` turns it into an XP scale ([progression-system.md](progression-system.md#anti-grind-ratio-is-supplied-by-the-caller)); `consider` turns its label into a phrase.

## How it works

### Effective power, one way for every consumer

`GetEffectivePower(entity)` snapshots every `ScoreId` through `IStatSystem.Get` — so worn gear, progression improvements, active effects and a player's tier all count — and estimates it with the oracle. Current HP has weight 0, so a wounded mob reads the same as a fresh one. Nothing is cached: each call reads the entity as it is now, so a label changes as soon as gear, improvements, effects or tier change.

**Tier source.** The oracle's tier argument is `MobDataComponent.Tier` for a mob, and 0 for anything else. A player's tier (and a sandbox combatant's) already arrives through `AscensionEffectContributor` inside `IStatSystem.Get`, and a live mob never carries `AscensionComponent`, so tier is never counted twice. The two tier representations agree only while the balance-standards registry's `TierBaselineStep`/`TrackedScores` match `AscensionConstants`; an architecture-guard test pins the defaults, and the standards store warns on an operator-edited drift.

This is the same measurement the admin `power` command prints for a live self or mob target, so `power`, `consider` and anti-grind can never disagree about an entity (INV-19). Item targets stay on `IItemPowerProjectionSystem`.

### Readability is explicit

`IStatSystem` never says "missing": `AttributeSystem` returns reference defaults for an entity with no components, so a destroyed opponent would read as a fresh reference build and produce a plausible ratio. `Relate` therefore checks explicitly. A reading is **unreadable** when either side lacks `AttributesComponent`, or the subject's power is `<= 0`; it then has `IsReadable false`, `Ratio 0.0` and no label. Callers pass `Ratio` through verbatim: at `0.0` the anti-grind floor makes an award ineligible (never a divide-by-zero, never ratio-free XP), and `consider` prints "You can't tell how dangerous …". `GetEffectivePower` itself stays ungated, because it is `power`'s raw readout.

### Reading → label

*Trivial* reads the **ratio**; every other label reads the **rung distance** — the hunting-ladder rung the target sits on relative to the subject (gap slice 5d):

`RungDistance = BandStepDistance + ScaleOffset(target scale)`

`BandStepDistance` is `(target − subject)` in band steps (`IPowerBudgetSystem.BandSteps`); the scale offset is the oracle's `ScaleOffset(Mob)` — the calibrated hunting offset *h* — for a mob target and `0` for a character. Inclusive lower bounds, from `ProgressionConstants`:

| Label | Reads | Bound | Constant | Ladder meaning (reference vs. mob) |
|---|---|---|---|---|
| trivial | ratio | `< 0.25` | `AntiGrindFloorRatio` | the kill awards no XP |
| easy | rung | `< 1` | — | the in-cell rung (≈ 85% win) or below |
| even | rung | `≥ 1` | `RelativeEvenFloorRung` | one band up (≈ 50%) |
| dangerous | rung | `≥ 2` | `RelativeDangerousFloorRung` | two bands up (≤ 20%) |
| deadly | rung | `≥ 3` | `RelativeDeadlyFloorRung` | past the ladder |

**One constant, one meaning.** The trivial boundary **is** `AntiGrindFloorRatio`, never a copy: a mob that reads *trivial* is exactly one whose kill would award no XP. **The offset has one home.** *h* lives only in the standards' `scaleOffsets` (compiled default `PowerBudgetTunables.DefaultScaleOffsets`); the rung boundaries are integers, so adopting a new *h* moves every label with no constant change. Equivalent to cut-points `1 − h`, `2 − h`, `3 − h` on the raw band-step distance — PvP (character targets, offset 0) reads the raw distance.

**Calibration.** Under the calibrated defaults a fresh character is 10200 power and sits at its (0,1) cell floor; every committed B1 Field mob sits in the mob-scale (0,1) cell (≈ 0.5 rungs) and reads *easy*, a mob-scale (0,3) midpoint reads *dangerous*. Fixtures check this against the oracle, not copied numbers (`RelativePowerSystemTests`, `GameWorldLadderTests`). **The label assumes a character near its cell floor:** gear and progression move the subject up within its cell, so a fresh character in the B1 sword and vest (about +0.8 band steps) reads most +1 mobs as *easy*. Because labels read band steps rather than a ratio, they no longer compress at higher tiers. The knob rows live in [balance.md](../../design/balance.md).

### The label belongs to the read; phrases belong to the consumer

Mapping a reading to a label is a game rule with more than one consumer, so it lives here (INV-1, INV-8), not in `consider` or `power`. Presentation stays with each consumer: `ConsiderCommand` owns the label → phrase table, and `power` prints the label's lower-case name.

### Power-keyed overload

The entity overload resolves the target's effective power and scale (`Mob` when it carries `MobDataComponent`, else `Character`) and delegates to `Relate(subject, targetPower, targetScale)`. The power overload exists for later consumers that compare a player against a *cell anchor* rather than an entity (entrance telegraphs, area banners, mob-AI threat). It is built and tested, with no consumer yet.

## Consumers

| Consumer | Uses | Doc |
|---|---|---|
| `consider <mob>` (player) | `Relate` → one fixed phrase per label, written as `ConsiderNarrationMessage` (the label is a structured fact, `null` when unreadable; the phrase is `Text`); publishes `MobConsideredEvent` on a successful label only | [flow-17](../../architecture/flows/flow-17-kill-mob-combat-initiation.md) · [commands.md](../../reference/commands.md#consider--con) |
| `power [target]` (admin) | `GetEffectivePower` for live targets; `Relate(invoker, mob)` for the `vs you` relation line | [power-budget-system.md](power-budget-system.md#consumers-one-function-each-inv-19) |
| `AdvancementHandler` (live anti-grind gather) | `Relate(earner, opponent).Ratio`: kill → victim; offensive ability use → target; damage taken → attacker | [flow-31](../../architecture/flows/flow-31-progression-award.md) |
| `ProgressionScenarioExecutor` (sandbox) | `SandboxWorld.RelativePower.Relate(subject, victim).Ratio`, once per kill | [flow-33](../../architecture/flows/flow-33-simulation-run.md) |

## Interface

- [`IRelativePowerSystem.cs`](../../../Core/Modules/Progression/Systems/IRelativePowerSystem.cs) — `GetEffectivePower` (ungated), the two `Relate` overloads (readability-gated, returning a `RelativePowerReading`), and `Classify`.
- [`RelativePowerLabel.cs`](../../../Core/Modules/Progression/RelativePowerLabel.cs) — the five labels, weakest to strongest.
- [`ProgressionConstants.cs`](../../../Core/Modules/Progression/ProgressionConstants.cs) — the label rung boundaries (1/2/3) beside the anti-grind floor.

## Considerations

- **No DI cycle.** The read depends on `IStatSystem`, and nothing on the `IStatSystem` → `IEffectSystem` → contributors → `IProgressionSystem` chain depends on the read. `ProgressionSystem` must never depend on it; an architecture-guard test pins both directions.
- **Combat agrees with the read.** Since combat-effective-scores, combat derives attack and defense from effective `Body` and caps pools at their effective max, so the progression, gear, effects and tier this read counts also win fights. A side effect: `AttackPower`/`Defense` rise with effective `Body`, so a `Body`-improved or tiered character's power reads higher than before (anti-grind tapers faster; labels shift) — the honest number. A fresh Tier-0 character carries no `Body` modifiers and reads as before.
- **Live vs sandbox above Tier 0.** A live mob's tier only feeds the oracle (which projects the baseline onto `Body`/`HpMax`), while a sandbox combatant's tier folds for real and now also raises its derived scores — so a sandbox tier-1 victim reads stronger than a live tier-1 mob. The parity test pins Tier 0 (all Phase 5 has) and records the tier-1 divergence; closing it is Phase 6 tier tuning ([backlog](../../roadmap/backlog.md#-ascension-tier-tuning-and-the-tier-projection-gap)).
- **Composition.** `ProgressionModule.AddProgressionModule` registers it on both hosts; the balance sandbox builds its own over the sandbox `StatSystem` and the shared oracle (`SandboxWorld.RelativePower`). A live-vs-sandbox parity test pins the two.
- **Concurrency (INV-31).** Stateless; runs on the session and heartbeat paths only.

## Extensibility

A new opponent-bearing XP source joins anti-grind by setting `AppliesAntiGrindPowerRatio` on its rule and gathering one `Relate(...).Ratio` at its orchestration boundary — data plus one call, no new mechanism. A new danger-read surface (a telegraph, a banner, an AI threat check) calls `Relate` — the power overload when comparing against a cell anchor — and owns only its own presentation.

## Related

- [`progression.md`](progression.md) — the feature; [`progression-system.md`](progression-system.md) — what the ratio does to an award; [`power-budget-system.md`](power-budget-system.md) — the oracle underneath.
- Flows: [flow-17](../../architecture/flows/flow-17-kill-mob-combat-initiation.md) (`consider`), [flow-31](../../architecture/flows/flow-31-progression-award.md) (anti-grind gather), [flow-33](../../architecture/flows/flow-33-simulation-run.md) (sandbox gather).
- Reference catalogs: [`systems.md`](../../reference/systems.md), [`commands.md`](../../reference/commands.md).
- [`../../design/balance.md`](../../design/balance.md) — the rung-boundary knob rows and known gaps.
