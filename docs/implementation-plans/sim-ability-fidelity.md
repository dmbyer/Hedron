# Simulated abilities match live play

- **Status:** planned
- **Actors:** Administrator (designer), System
- **Module:** `Core/Modules/Simulation`. Feature home: [`docs/features/simulation/`](../features/simulation/simulation.md).

**Description.** The simulator plays ability fights by different rules than the live game, so no ability can be measured with it. This slice makes a simulated ability behave as a live one does. It changes no balance number. It ships before the [Tier 0 power budget](tier-0-power-budget.md), whose ability prices are measured with it.

## Design notes

- **The live game is the reference; the sandbox changes.** Whether an ability *should* come on top of the melee swing is the backlogged [action economy](../roadmap/backlog.md) decision, and this slice doesn't make it.
- **The fix belongs in the executor, not the policies.** A policy decides *which* ability to use. What using one costs in a round is a rule of combat, so it lives in `CombatScenarioExecutor`.

## Architecture brief

### What differs today

| | Live | Simulator | Where |
|---|---|---|---|
| Target of a self ability | The caster | **The opponent**, so `empower` buffs the enemy | `CombatScenarioExecutor.ExecuteAction` passes `opponentId` for every ability; live resolves `Targeting.Self` in `AbilityInvocationPipeline` |
| Time per round | 2 s (`Heartbeat:IntervalMs`) | 1 s, so cooldowns and buffs last twice as many rounds | `CombatScenarioExecutor.TickElapsed` |
| Ability and melee | Both in one round | The ability replaces the swing | the executor's one-action turn |

Fresh character vs. the hill bear (inline build, seed 1234, N 1000, throwaway patch): `empower` goes from 0.2% to 98.3%, `kick` from 65.9% to 86.1%.

### Seams

1. **Self targeting.** An ability with `Targeting.Self` lands on its caster. Prefer one shared resolution over a second copy of the live rule.
2. **Round length** comes from the configured heartbeat interval, not another literal. A change to the interval changes cooldowns in rounds, so both hosts must follow it.
3. **An ability is an extra.** Each living combatant always swings. The policy adds at most one ability per round before the swing. Live play allows several per round, so one per round is a stated simplification.

### Constraints

- **Melee-only results must not move.** The order of `IRandom` draws in a melee-only round stays as it is (INV-26), so every committed scenario and golden without an ability kit is unchanged. A moved melee golden is a bug in this slice, not a re-pin.
- Death is checked between the ability and the swing, as it is live.
- No events, components or persistence. Runs stay confined to their own sandbox world (INV-31).

### Resolved decisions

- This is its own slice, ahead of pricing. The simulator can be fixed without changing a balance number; pricing and retuning can't be separated from each other.

## Open questions

- `RunCalibration` gives **both** sides the anchor's ability kit and policy, including a mob opponent. It is harmless while every kit is empty. Should it be fixed here or in the budget slice, which fills the kits? *(Planner; recommended here.)*
- `cooldown-first` casts `mend` at full health. Is a "heal when hurt" condition needed before `mend` is priced? *(Planner.)*
