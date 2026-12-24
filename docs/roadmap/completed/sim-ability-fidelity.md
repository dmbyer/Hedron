# Simulated abilities match live play (Phase 6 opener, slice 1, completed)

> Implemented on branch `claude/lucid-maxwell-9d7409`, 2026-12-23. Living docs: [`simulation-engine.md`](../../features/simulation/simulation-engine.md) · [`ability-system.md`](../../features/abilities/ability-system.md) · [`time-system.md`](../../features/world/time-system.md) · flows [33](../../architecture/flows/README.md#retired-flows), [24](../../architecture/flows/README.md#retired-flows), [16](../../architecture/flows/flow-16-heartbeat-tick.md).

## Outcome

A simulated ability behaves as a live one does: it lands on the right target, its timers run at the live round length, and it comes on top of the melee swing. The simulator can therefore measure an ability, which the Tier 0 power budget needs. No balance number changed, no live behavior changed at a valid heartbeat interval, and every melee-only result is identical to before.

## Behavior digest

The as-specified snapshot (present truth lives in the living docs above).

- **P1.** A `Targeting.Self` ability lands on its caster and a `Targeting.Target` one on the opponent. The rule exists once, in `IAbilitySystem`; live invocation and the simulator both call it.
- **P2.** One simulated round advances effects and cooldowns by the configured heartbeat interval. The headless mode, the editor and the live server read one options type.
- **P3.** Each living combatant swings every round; a policy may add at most one ability.
- **P4.** Abilities resolve at the top of the round, before timers and before either swing. A 6 s cooldown used in round *n* is ready in round *n* + 3; a 30 s buff covers 14 rounds of swings.
- **P5.** An ability that kills ends the run at once.
- **P6.** An ability that can't be used spends nothing and doesn't cost the swing.
- **P7.** An offensive ability's strike carries the ability's aspect composition.
- **P8.** A run in which no policy picks an ability makes the same `IRandom` calls, with the same bounds and order, as before.
- **P9.** Live output, events and combat results are unchanged.
- **P10.** In calibration only character sides carry the anchor's ability kit; the offset grid's opponent (a hunted mob) carries none.
- **P11.** `cooldown-first` skips a pure heal that would be partly wasted and tries the next ability.
- **P12.** A non-positive `Heartbeat:IntervalMs` fails when first read, naming the key. In a simulation it fails that run, not the host's startup, and never a progression run.

**Round:** initiative draw → abilities → effects, 0 HP check, cooldowns → swings → regeneration → pool reconcile.

## Shipped pieces

| Surface | Location |
|---|---|
| `HeartbeatOptions` — interval, default, validity check and message | `Core/Modules/Time/HeartbeatOptions.cs` |
| `Heartbeat` section bound and validated on first read | `Server/CompositionRoot.cs` |
| Readers moved onto it | `Server/HeartbeatBackgroundService.cs`, `Core/Modules/Playtest/PlaytestWorldFactory.cs`, `SimulationRunner` |
| `IAbilitySystem.GetFixedTarget` | `Core/Modules/Abilities/Systems/`; called by `AbilityInvocationPipeline` and `CombatScenarioExecutor` |
| `CombatScenarioExecutor(roundLength, abilityRegistry)` — the round shape above | `Core/Modules/Simulation/Systems/CombatScenarioExecutor.cs` |
| `SimulationRunner` — round length read once per batch; calibration kits | `Core/Modules/Simulation/Systems/SimulationRunner.cs` |
| `CalibrationMatchup.OpponentIsMob` | `Core/Modules/Simulation/Systems/CalibrationPlanner.cs` |
| `CooldownFirstPolicy` — the pure-heal rule | `Core/Modules/Simulation/Systems/CooldownFirstPolicy.cs` |
| `PoolScores` — the simulator's one `*Current` score → pool mapping | `Core/Modules/Simulation/Systems/PoolScores.cs` |

On-touch: `AbilitySystem`'s two pool switches, `CooldownFirstPolicy.CanAfford` and `CombatScenarioExecutor.ApplyPeriodicMagnitude` collapsed onto the keyed `IAttributeSystem` verbs.

## Tests shipped

2901 tests total, all green; no existing expectation changed.

- **Pins, captured from the unchanged executor and committed before it changed:** `MeleeOnlyPinTests` — the exact draw sequence with bounds over six melee-only rounds (also `cooldown-first` with an empty kit), and the full report of two melee-only fights.
- **Flow (`CombatScenarioExecutorTests`):** self target, ability plus swing, order, round length, the 14-swing buff, lethal ability, unusable ability, self-kill, aspect, constructor refusal.
- **Runner (`SimulationRunnerTests`):** the interval moves ability fights only, `empower` helps its caster, calibration kits, an invalid interval fails only a combat run.
- **Policy unit (`SimPolicyTests`):** the pure-heal rule, its boundary, its effective maximum and its exclusions.
- **Live side:** `GetFixedTarget` (system unit), `empower` cast with an explicit mob target (flow), `HeartbeatOptionsTests` and the `Heartbeat` appsettings parity check (composition).
- **Bot check:** none — live combat is unchanged and no playtest scenario uses an ability.

**By hand, base `4c7ab33` against the branch.** `simulate --all`: every committed scenario's JSON report is identical, as is a calibration at anchor (0,2). Fresh inline build against the hill bear (`cooldown-first`, seed 1234, N 1000):

| Kit | Before | After |
|---|---|---|
| none | 21.0% | 21.0% |
| `kick` | 65.9% | 84.1% |
| `empower` | 0.2% | 97.3% |
| `kick` + `empower` | 0.8% | 99.9% |
| `mend` | 0.4% | 99.0% |
| `toughness` (passive) | 55.0% | 55.0% |
| `blood_pact` | 0.0% | 76.2% |

These still include the regeneration gap below, so they are not prices.

## Decisions

- **Its own slice, ahead of pricing.** The simulator can be fixed without changing a balance number; pricing and retuning can't be separated from each other.
- **The live game is the reference and the sandbox changes.** Whether an ability *should* come on top of the swing is the backlogged action-economy decision.
- **What an ability costs in a round is a combat rule**, so it lives in the executor. When to use one is the policy's choice.
- **Self targeting is an `IAbilitySystem` query, not a change to `Activate`.** *Rejected:* forcing the target inside `Activate`, which would stop the admin `useability` verb from aiming a self ability at someone else, a live change.
- **Abilities go before timers** because a live command runs *between* ticks, so the next tick charges it a full round before anyone swings. After the timers, a 30 s buff would get 15 swings, not 14, and run with no gap between casts.
- **The calibration kit was fixed here**, by dropping it from the offset grid's opponent only. It is harmless while kits are empty and wrong the moment one is filled.
- **The heal rule adds no number to tune.** It compares missing health with the heal's size. Casting `mend` at full health wasted the first of about three casts.
- **`SimulationRunner` stores the options and reads `.Value` per batch, before its parallel loop.** `simulate` and the editor resolve the runner outside their run-failure handling, and a throw inside the loop would arrive wrapped in an `AggregateException`.
- **Deliberate differences from live play:** who strikes first is random each round (live: the lower entity id), which removes a side bias; a caster at 0 HP after paying a cost loses at once (live play has a bug there, backlogged).
- **Simplifications kept:** one ability per round (live allows several); `cooldown-first` never casts a heal larger than the caster's whole pool; the simulator uses the nominal interval, while live elapsed time jitters around it.
- **A reproducible run depends on the scenario, the seed and the heartbeat interval.** Old reports with an ability kit aren't comparable with new ones.

## Deviations / Follow-ups

- **Deviation (WP3):** `AbilitySystem` stays in the pool-switch ratchet entry for its third switch, `ApplyInstantMagnitude`. The plan named only two, and collapsing the third needs a shared home for the score-to-pool mapping, which is internal to the simulator today.
- **Unlocked:** the [Tier 0 power budget](../../implementation-plans/tier-0-power-budget.md) can price abilities, once its first work package fixes the regeneration gap. Once kits fill, the offset grid's gap must also count the kit's power.
- **Parked in [`../backlog.md`](../backlog.md):** simulated combatants regenerate mid-fight (assigned to that work package; moved 2026-12-23 to the one-combat-round slice); paying an ability's HP cost down to 0 does not incapacitate (live bug; fixed 2026-12-24).
