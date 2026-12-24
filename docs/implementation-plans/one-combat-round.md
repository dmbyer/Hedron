# One combat round for live play and the simulator

- **Status:** planned (architecture seed from `/advise`, 2026-12-24; awaiting `/new-plan`)
- **Actors:** Player, Mob, System (heartbeat, simulation batch), Administrator (designer reading simulation results)
- **Module:** `Core/Modules/Combat` owns the round. `Core/Modules/Simulation` becomes a caller. Numbers change in `Core/Modules/Abilities` and `Core/Modules/Effects`. Feature home: [`docs/features/combat/`](../features/combat/combat.md).

**Description.** The live round (`CombatTickHandler`) and the simulated one (`CombatScenarioExecutor`) each decide who is paired, who strikes first and when a round stops. They have drifted. This slice moves those rules into `ICombatSystem`, and both call it. It also starts simulated fights the way live ones start, which stops simulated fighters regenerating mid-fight, and trims `kick` and `empower` so the maintainer playtest and new content can be judged fairly.

## Design notes

- **The round is a rule, so it belongs to the combat system.** Pairing, strike order and stopping are decisions. Publishing events, unpairing the dead and opening bleed-out are consequences, and stay in the live handler (INV-1, INV-5).
- **The shared unit is one exchange, not the whole tick.** An exchange is an opening strike plus the counterattack. A mob's death is finished by event handlers, and that can end other pairings in the same tick. A method that resolved every fight at once would have to copy that cleanup into the system.
- **Strike order is decided in exactly one place, which sees both fighters.** Today it is an even coin toss. Skills that grant first strike are expected, so the rule must be changeable for a particular pair without touching either caller.
- **A fight starts through one verb.** The `InCombat` flag and the pairing were set by separate calls. The simulator made neither, so `RegenerationSystem`, which was correct, healed both fighters.
- **The simulator doesn't run the live handlers.** It has no event bus by design (guard-tested), and a full game composition per run would be far too slow for thousands of runs. Sharing the decisions is enough.

## Architecture brief

*(In-flight. The planner folds this into Design notes.)*

### Seams

| Piece | Home | Shape |
|---|---|---|
| Planning the exchanges | `ICombatSystem` | Moves `CombatTickHandler.PlanExchanges` as is: one exchange per mutual pair, one-sided when the opponent names someone else, all decided before any strike. Each planned exchange already carries its strike order. |
| Strike order | One private method in `CombatSystem`, taking both entity ids | An even toss from the injected `IRandom` (INV-26). A one-sided exchange has no order to decide, so it makes no draw. |
| Resolving an exchange | `ICombatSystem` | Takes one planned exchange, returns its one or two strike results in order, and stops after a strike that ends the fight. |
| HP before and after a strike | `CombatRoundResult` | New fields. The handler now publishes after the exchange is resolved, so it can no longer read the earlier HP for `IDeathSystem.OnHpChanged` itself. |
| Starting a fight | `ICombatSystem`, replacing the bare `StartCombat` | Enters `InCombat` for both fighters and pairs them, or refuses with the player-facing reason and changes nothing. Called by `KillCommand`, `AbilityInvocationPipeline` and the simulator. That is the third copy (INV-19). `CombatSystem` gains `IEntityStateService`, as `AbilitySystem` and `DeathSystem` already have. |

`ExecuteRound` resolves a single strike, and "round" now means something larger. Rename it to pair with `ResolveAbilityStrike`.

**Live handler, per exchange:** skip it if an earlier exchange ended the pairing (as today); resolve; then for each strike in order publish `CombatRoundEvent` and route a terminal outcome exactly as now.

**Simulator, per round:** plan (one exchange) → abilities, in the planned order → effects and the 0 HP check → cooldowns → resolve the exchange → regeneration → pool reconcile. The order is still drawn first, so a melee-only round makes the same draws as today. `MeleeOnlyPinTests.Melee_only_round_makes_the_same_draws` should pass unchanged, which is good evidence for the move.

### Ordering

- **Make same-priority handler order a guarantee.** Effects, cooldowns, combat and regeneration all run at priority 20, in subscription order, and the simulator hardcodes that order. `EventBus` sorts with `List.Sort`, which doesn't promise to keep it. Insert each handler after the existing ones of equal or lower priority, and add a composition test for effects → cooldowns → combat → regeneration (INV-7). Update the note in [flow 16](../architecture/flows/flow-16-heartbeat-tick.md).
- **One small live change follows from resolving before publishing.** An improvement earned from the opening strike's damage now applies after the counterattack, not before it. The order of messages doesn't change.

### Family and future work

| Concern | Disposition |
|---|---|
| Skills or a Speed score that change who strikes first | **Shape for later.** One method, both ids. No contributor port until a first source exists; the port would then follow INV-24. |
| Abilities resolved inside the round (action economy, slice 6) | **Shape for later.** Live abilities still fire between ticks, and the simulator still uses them at the top of its round. When slice 6 meters them, they join the exchange. |
| Hit rolls for abilities, dodge, parry, riposte | **Shape for later.** They extend resolving an exchange, and both callers get them at once. |
| Leaving a fight (flee, death, incapacitation) | **Left alone.** Each exit clears state differently, all three were fixed recently, and the simulator never uses them. |
| Several fighters per side in the simulator | **Left alone.** Planning already handles several pairs, so nothing here blocks it. |

**Observers:** no new event. `CombatHandler` and `AdvancementHandler` keep reading `CombatRoundEvent`, once per strike.

### Invariants in tension

- **INV-5:** the shared code returns results and never publishes. The guard that keeps the event bus out of the Simulation module still holds.
- **INV-26:** the toss goes through `IRandom`, so live fights make one more draw per mutual exchange. Seeded live-path tests and playtest goldens will move.
- **INV-17:** flows 16 and 17 both change. Flow 17 states the lower-id rule and `StartCombat` in its body and its diagram.
- **INV-25:** replace a moved exact balance pin with a relationship, or delete it. Don't re-capture it.
- **INV-31:** nothing new. Live code stays on the game loop, and each simulation run keeps its own world.

### Measurements

Throwaway patch, not committed: the simulator with both fighters in `InCombat`. Seed 1234. The planner and builder should re-check these on the real code, not re-derive them.

**The 12 hunts all stay inside their 75–98% window** (N 200), so no mob changes.

| | Band 1 mean | Band 2 mean | Band 3 mean | Lowest hunt |
|---|---|---|---|---|
| Before | 87.6% | 87.4% | 84.5% | bear, 77.0% |
| After | 86.6% | 87.5% | 87.4% | snake, 79.0% |

**Calibration stays as configured** (N 2000, seeds 42 / 7 / 99). The suggested hunting offset is 1.65 / 1.65 / 1.75 after and 1.65 / 1.60 / 1.75 before, against the configured 1.70. The implied weights lean the same way in every seed, before and after:

| Weight | Configured | Implied before | Implied after |
|---|---|---|---|
| Body | 10 | 9.6–9.7 | 9.2–9.6 |
| HpMax | 2 | 2.3–2.4 | 2.5–2.8 |
| AttackPower | 33 | 34–38 | 33–36 |
| Defense | 18 | 21–24 | 19–22 |

HpMax is the one the fix pushes further from its setting. Adopting new weights would re-cut every item and mob cell, so that is left to the balance pass.

**Strike order:** always going first wins 53.1% of even fights, against 46.9% for always going second (N 4000).

**Ability trim:** a fresh character with `cooldown-first`, N 2000.

| Kit | Hill bear (Band 3) | Boar (Band 1) |
|---|---|---|
| none | 24.8% | 85.2% |
| today's `kick` + `empower` | 99.8% | 100% |
| `kick` 60 for 400 stamina, `empower` +5 | 31.5% | 90.3% |
| `kick` 150 for 500 stamina, `empower` +5 | 38.2% | not measured |
| **`kick` 150 for 500 stamina, `empower` +10 (chosen)** | **44.1%** | **95.1%** |

### Resolved decisions

1. **Strike order is a coin toss for every mutual exchange**, live and simulated. The maintainer expects skills that grant first strike or change the rule, so it must be easy to adjust conditionally. *Rejected:* attacker first (mobs never start fights, so it is a standing player bonus, and even simulated fights stop being 50/50); lower id first (an accident of spawn order).
2. **`kick` becomes 150 base damage for 500 stamina; `empower` becomes +10 Body.** Cooldowns, `empower`'s cost and its duration don't change. *Rejected:* the backlog's 60 for 400 and +5. The bear has 59 Defense, so a 60-damage kick deals the 20-damage minimum about 98% of the time, against about 70 for a normal hit. The chosen pair is worth roughly twice the budget's skills target. That is accepted: both must be noticeable in the maintainer playtest, and exact prices wait for the balance pass.
3. **`blood_pact`, `mend` and `toughness` are not retuned.** No player can learn them. `blood_pact` shares `empower`'s effect and becomes a net loss (4.6% against the bear, 24.8% with no ability); the [balance pass](tier-0-power-budget.md) reprices all five.
4. **No mob, score weight or hunting offset changes.** The balance pass revisits the weights, HpMax first.

### Notes for the planner

- **Tests expected to move:** the report pins in `MeleeOnlyPinTests`; the 111/89 and 197/3 pins in `SimulationInvariantTests`, whose verdict assertions already state the relationship; live combat flow tests with scripted dice; and the Tier 7 goldens (`GameWorldHubSmokeGolden`, `GameWorldAcceptanceGolden`).
- **Tests worth having:** through the real composition, a live fight in which either fighter can open. In a sandbox run, no pool rises mid-fight. One seeded fight run through the live handler and through the simulator gives the same strikes, which is the check that would have caught this drift.
- **Player-facing output:** no new wording. Either fighter's hit line can now come first in a round.
- **Backlog:** the slice closes two entries, [one combat round](../roadmap/backlog.md#-one-combat-round-for-live-play-and-the-simulator) and [mid-fight regeneration](../roadmap/backlog.md#-simulated-combatants-regenerate-mid-fight-found-by-the-simulator-ability-fidelity-slice). It unblocks retiring the Simulation page, which stays its own slice.

## Open questions

None.
