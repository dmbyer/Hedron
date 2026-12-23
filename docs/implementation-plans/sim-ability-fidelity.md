# Simulated abilities match live play

- **Status:** planned
- **Review path:** full
- **Actors:** Administrator (designer), System
- **Module:** `Core/Modules/Simulation`, with one shared rule in `Core/Modules/Abilities` and one options type in `Core/Modules/Time`. Feature home: [`docs/features/simulation/`](../features/simulation/simulation.md).

**Description.** The simulator plays ability fights by different rules than the live game, so no ability can be measured with it. This slice makes a simulated ability behave as a live one does: it lands on the right target, its timers run at the live round length, and it comes on top of the melee swing. It changes no balance number and no live behavior. It ships before the [Tier 0 power budget](tier-0-power-budget.md), whose ability prices are measured with it.

## Preconditions

- A valid `Combat` or `Calibration` scenario ([flow 33](../architecture/flows/flow-33-simulation-run.md)).
- `Heartbeat:IntervalMs` is positive, or absent (2000 applies).

## Postconditions

**Ability rules**
- **P1.** In a simulation, a `Targeting.Self` ability lands on its caster, and a `Targeting.Target` ability lands on the opponent. The rule that a self ability lands on its caster exists once, in `IAbilitySystem`; live invocation and the simulator both call it.
- **P2.** One simulated round advances effects and cooldowns by the configured heartbeat interval. The headless `simulate` mode, the web editor and the live server read the same options type.
- **P3.** Each living combatant swings every round. A policy may add at most one ability per round.
- **P4.** Abilities resolve at the top of the round, before timers advance and before either swing. An ability used at the top of round *n* with a 6 s cooldown is ready again at the top of round *n* + 3, and a 30 s buff covers the swings of 14 rounds.
- **P5.** An ability that kills ends the run at once: the user's side wins, and nobody else uses an ability or swings that round.
- **P6.** An ability that can't be used (on cooldown, unaffordable, passive, unknown) spends nothing and doesn't cost the swing.
- **P7.** An offensive ability's strike carries the ability's aspect composition, as it does live.

**What must not move**
- **P8.** A run in which no policy ever picks an ability makes the same `IRandom` calls, with the same bounds and in the same order, as before this slice. Every melee-only result is identical: win counts, ticks to kill and damage.
- **P9.** Live output, events and combat results are unchanged.

**Measuring instrument**
- **P10.** In a calibration run, only character sides carry the anchor's ability kit. The offset grid's opponent, which stands for a hunted mob, carries none.
- **P11.** `cooldown-first` skips a pure heal that would be partly wasted and moves on to the next known ability. A **pure heal** is a `Targeting.Self` ability with at least one effect, whose effects are all `Instant`, target a `*Current` score and have a positive `BaseMagnitude`. It is skipped if, for any of its effects, effective maximum − current is less than `BaseMagnitude`. Every other ability (a periodic heal, a heal with a buff attached, a heal aimed at a target) is never skipped by this rule.

**Failure**
- **P12.** A non-positive `Heartbeat:IntervalMs` fails when the value is first read, with a message naming the key, in the live server, the simulator and a playtest alike. In a simulation it fails that run, not the host's startup, and it doesn't affect a progression run. An executor given a non-positive round length throws.

## Main flow

1. `SimulationRunner.RunBatch`, which combat and calibration share, reads the round length from `IOptions<HeartbeatOptions>` once, before its parallel loop, and passes it, with the ability registry, to each `CombatScenarioExecutor`.
2. At the top of a round, the executor draws initiative from the run's `IRandom`.
3. **Abilities.** In initiative order, each living combatant's policy is asked for an action. For a `UseAbility`, the executor asks `IAbilitySystem.GetFixedTarget`, falls back to the opponent, and calls `Activate`. An offensive ability then goes through `ICombatSystem.ResolveAbilityStrike` with the ability's aspect. If the opponent dies, the run ends. The existing guard, which stops the loop when either side is at 0 HP, applies here and in step 5.
4. **Timers.** `IEffectSystem.AdvanceTick(roundLength)`, due periodic effects, the existing check for a combatant at 0 HP, then `IAbilitySystem.AdvanceCooldowns(roundLength)`.
5. **Swings.** In the same initiative order, each living combatant calls `ICombatSystem.ExecuteRound`. If the opponent dies, the run ends.
6. Regeneration, then pool reconcile, as today.
7. At `maxTicksPerRun` rounds the run is a draw, as today.

**Edge cases**

| Case | Result |
|---|---|
| The ability kills the opponent | P5. The kill counts in the current round's tick number. |
| Policy picks an ability on cooldown or unaffordable (`round-robin` does; `cooldown-first` never does) | `Activate` returns the failure and spends nothing. The swing still happens. |
| `round-robin` lands on a passive ability | `NotActivatable`. The swing still happens. |
| `blood_pact` takes its caster to exactly 0 HP | The opponent gets no ability or swing. The 0 HP check in step 4 ends the run as a loss for the caster. Live play differs (see Design notes). |
| Caster is "stunned" | No such state exists. `Incapacitated` is the only state that blocks activation, and a sandbox combatant never enters it. |
| Both policies choose melee | Step 3 does nothing and draws nothing. |

## Player-facing output

No player-visible change. No telnet, editor or report layout changes either. In a simulator report only the values of fights that use an active ability change.

`simulate --scenario` on a fresh inline build with `kick` and `cooldown-first`, against the hill bear (seed 1234, N 1000):

```
as-built      side A wins: 659 (65.9%)
proposed      side A wins: 861 (86.1%)
```

Binding: the report's lines, order and JSON fields are unchanged. Illustrative: the numbers. They come from the advisor's throwaway patch, whose ability timing may differ slightly from P4.

## Events fired

None. The simulator has no bus (INV-5), and the live pipeline publishes exactly what it does today.

## Systems / handlers involved

| Piece | Change |
|---|---|
| `IAbilitySystem` / `AbilitySystem` | **New method** `uint? GetFixedTarget(uint actorEntityId, string abilityId)`: the actor for `Targeting.Self`; `null` when the caller must supply a target, or the id is unknown |
| `AbilityInvocationPipeline` | `ResolveTargetAsync` calls `GetFixedTarget` instead of testing `def.Targeting == Targeting.Self` itself |
| `HeartbeatOptions` (`Core/Modules/Time/`) | **New** options class: `IntervalMs`, `const int DefaultIntervalMs = 2000`, `TimeSpan Interval`, and `static HeartbeatOptions FromConfiguration(IConfiguration?)`, which binds the section and throws on a non-positive value. The options validation uses the same check and message |
| `CompositionRoot.Register` | Binds the `Heartbeat` section with a "must be positive" validation |
| `HeartbeatBackgroundService` | Takes `IOptions<HeartbeatOptions>` instead of reading `IConfiguration` |
| `PlaytestWorldFactory` | Calls `HeartbeatOptions.FromConfiguration`, because it reads configuration before a container exists. Its own parse and literal are deleted. An invalid interval now fails the playtest instead of silently becoming 2000 |
| `CombatScenarioExecutor` | New constructor `(TimeSpan roundLength, IAbilityRegistry abilityRegistry)` and the round shape above; `TickElapsed` is deleted |
| `SimulationRunner` | Injects `IOptions<HeartbeatOptions>` and `IAbilityRegistry`; opponent kit per P10. The constructor stores the options and never reads `.Value`: `simulate` and the editor resolve the runner outside their run-failure handling |
| `CalibrationMatchup` | **New** computed property `OpponentIsMob` (`Kind == OffsetGrid`) |
| `CooldownFirstPolicy` | Also takes `IEffectRegistry`; the heal rule (P11) |
| `ISimCombatantPolicy` / `SimAction` | Shape unchanged. The doc comments now say: `MeleeAttack` means "swing only", `UseAbility` means "use this, then swing" |

No new component, handler, event, command or archetype. Persistence: no entity changes domain, no `[Persistent]` shape is touched, and no `SaveEntityAsync` call is added.

## Implementation plan — work packages

Build order: WP1, then WP2, then WP3. None are independent.

### WP1 — Shared rules on the live side

- **Scope:** `HeartbeatOptions` and its binding; `GetFixedTarget`; the live callers moved onto both. No live behavior changes at a valid interval.
- **Files:**
  - `Core/Modules/Time/HeartbeatOptions.cs` (new)
  - `Server/CompositionRoot.cs`, `Server/HeartbeatBackgroundService.cs`
  - `Core/Modules/Playtest/PlaytestWorldFactory.cs`
  - `Core/Modules/Abilities/Systems/IAbilitySystem.cs`, `AbilitySystem.cs`; `Core/Modules/Abilities/Commands/AbilityInvocationPipeline.cs`
  - the four test fakes of `IAbilitySystem`: three in `Hedron.Tests/Account/AccountSystemTests.cs`, one in `Hedron.Tests/Admin/StartRoomCommandFlowTests.cs`
  - the comment above `AddSingleton<IConfiguration>` in `ArchitectureGuardTests.CompositionRoot_resolves_all_commands_handlers_and_systems`, which names the heartbeat service as an `IConfiguration` reader
- **On-touch cleanup:** `AbilitySystem`'s two pool switches (`GetCurrentPool`, `SpendPool`) collapse onto the keyed `IAttributeSystem.GetCurrent`/`SetCurrent`, per the [backlog ratchet](../roadmap/backlog.md).
- **Out of scope:** anything under `Core/Modules/Simulation/`; `UseAbilityCommand` (the admin verb may aim any ability at anyone, and stays that way).
- **Exit:** WP1's tests in the Test plan are green, and so is the whole existing suite.

### WP2 — The simulator

- **Depends on:** WP1.
- **First step, before any other edit:** add T1 and T2 (below) and get them green against the unchanged executor. T2's expected values are captured from that run and never edited afterwards in this slice.
- **Scope:** the executor's round shape, the runner's wiring, the calibration opponent kit, the heal rule.
- **Files:**
  - `Core/Modules/Simulation/Systems/`: `CombatScenarioExecutor.cs`, `SimulationRunner.cs`, `CalibrationPlanner.cs`, `CooldownFirstPolicy.cs`, `ISimCombatantPolicy.cs` and `RoundRobinPolicy.cs` (comments)
  - `Hedron.Tests/Simulation/SimulationTestFixtures.cs` (runner construction, default options) and `CombatScenarioExecutorTests.cs`
  - every `new CooldownFirstPolicy(...)` in the tests, which gains an `EffectRegistry` argument
- **Comment to correct:** the executor says regeneration is "suppressed while InCombat". It isn't in the sandbox (see Design notes). State what happens.
- **On-touch cleanup:** `CooldownFirstPolicy.CanAfford` and `CombatScenarioExecutor.ApplyPeriodicMagnitude` collapse onto the keyed pool verbs. The heal rule and `ApplyPeriodicMagnitude` share one mapping from a `*Current` score to its `ResourceType`. The heal rule reads the effective maximum, because `toughness` raises it, and `BaseMagnitude` directly, because `mend_heal` uses the `fixed` formula. A comment says that a heal on another formula needs its computed power instead.
- **Out of scope:** `ProgressionScenarioExecutor`; regeneration or combat-state behavior; ability numbers; reference kits; any scenario file.
- **Exit:** WP2's tests are green; T1, T2 and the existing pins (111/89, 197/3 and the 12 committed hunts) pass with no edited expectation.

### WP3 — Docs

- **Depends on:** WP2.
- **Files:**
  - `docs/architecture/flows/flow-33-simulation-run.md`: the mermaid's per-tick note and executor construction, step 6, the calibration plan bullet (kits), and the invariants bullet on reproducibility
  - `docs/architecture/flows/flow-24-ability-activation.md`: the pipeline step names `GetFixedTarget`
  - `docs/architecture/flows/flow-16-heartbeat-tick.md`: the interval's source, and the order of effects, cooldowns, combat and regeneration within priority 20. Describe it as current behavior, not a guarantee (`EventBus` sorts with an unstable sort), and keep the group's other subscribers (death, shop restock and expiry)
  - `docs/features/simulation/simulation-engine.md` (policies, executor); `docs/features/abilities/ability-system.md` (`GetFixedTarget`)
  - `docs/features/world/time-system.md`: the interval comes from `HeartbeatOptions`
  - `docs/reference/systems.md`: `IAbilitySystem`, `HeartbeatBackgroundService`, `ISimCombatantPolicy`, `ISimulationRunner` rows
  - `docs/design/balance.md`: `Heartbeat:IntervalMs` is also the simulator's round length
  - `.claude/skills/balance-tuning/SKILL.md`: what a simulated ability round does, one ability per round, and the regeneration caveat
  - `docs/roadmap/backlog.md`: the regeneration entry and the `blood_pact` entry (both in Design notes); `CooldownFirstPolicy`, `CombatScenarioExecutor` and `AbilitySystem` removed from the pool-switch ratchet entry
- **Exit:** the doc-drift gate passes, and no doc still says the sandbox suppresses regeneration.

## Content tooling impact

None needed. No new gameplay state, data-file shape or template. A designer already authors a kit (Standards page, inline build) and a policy (Simulation page); those controls now give live results. `Heartbeat:IntervalMs` stays the one place to set the round length.

## Cross-cutting surfaces stressed

| Surface | Class | Note |
|---|---|---|
| Configuration | **Gap exposed, closed here** | The simulator would be the third reader of `Heartbeat:IntervalMs`, each with its own 2000 fallback. `HeartbeatOptions` gives all of them one shape, one default and one validity check |
| Ability targeting | **Gap exposed, closed here** | The simulator needed a copy of a rule private to a command helper. It moves into `IAbilitySystem` |
| Simulator fidelity: regeneration | **Acknowledged debt** | See Design notes. New backlog entry in WP3 |
| Time | Adequate | A fixed interval is passed in; no wall-clock read (INV-26) |
| Randomness | Adequate | Same per-run `IRandom`. P8 is pinned by a draw trace |
| Concurrency (INV-31) | Adequate | The executor is still per run and confined to its sandbox. The round length and both registries are immutable and shared read-only. Policies hold no mutable state |
| ECS queries, content templates, sessions, modules | Adequate | Existing lookups only; one more section bound in `Register` |
| Commands, output, broadcast, event bus, persistence | Not exercised | Pipeline output and events are unchanged |

## Flows introduced or modified

- [Flow 33 — Simulation run journey](../architecture/flows/flow-33-simulation-run.md) **(modified)**: round order, round length, ability plus swing, calibration kits.
- [Flow 24 — Abilities journey](../architecture/flows/flow-24-ability-activation.md) **(modified)**: target resolution names `GetFixedTarget`. Same runtime path.
- [Flow 16 — Heartbeat tick](../architecture/flows/flow-16-heartbeat-tick.md) **(modified)**: interval read through `HeartbeatOptions`; tick order corrected.
- [Flow 17 — Combat journey](../architecture/flows/flow-17-kill-mob-combat-initiation.md) **(unchanged)**: the reference the simulator mirrors.

## Test plan / Verification

**Must stay green with no edited expectation**
- **T1** (flow, P8) `Melee_only_round_makes_the_same_draws`: a recording `IRandom` captures every call and its bounds over a multi-round melee run. Per round: `Next(2)`; then for each striker `Next(1, 401)` and, on a hit, `Next(20, attackPower + 21)`. Repeated with `cooldown-first` and an empty kit.
- **T2** (flow, P8) `Melee_only_report_is_pinned`: win counts, ticks to kill and both damage distributions for two melee-only fights, one of them against a mob that wins some. Captured before the executor changes.
- Existing: `SimulationInvariantTests` (111/89 and 197/3), `GameWorldLadderTests` (12 hunts), calibration determinism, and the playtest goldens.

**WP1**
- System unit, `GetFixedTarget`: self ability gives the actor; target ability gives null; unknown id gives null (P1).
- Flow, existing: `A_self_cast_empower_publishes_IsOffensive_false_with_the_actor_as_target` stays green (P9). Add a case that casts `empower` with an explicit mob target and still lands on the caster, with the actor as the event's target.
- Composition: `Heartbeat:IntervalMs` binds; absent gives 2000; 0 and −1 throw with the key's name, both through the options and through `FromConfiguration`; `PlaytestWorldFactory` refuses 0 (P12). `AppsettingsParityTests` gains the `Heartbeat` section, so the Server and Web files can't drift apart (P2).

**WP2** (flow tier on `CombatScenarioExecutor` unless noted)
- Self target: after one round with `empower`, the caster has the effect and the opponent doesn't (P1).
- Ability plus swing: with `kick`, the draw trace for the round holds the strike draw **and** that side's hit roll (P3).
- Order: both ability draws come before either hit roll, and the initiative draw comes first (P4).
- Round length: with 2 s rounds `kick` is used in rounds 0, 3 and 6; with 1 s rounds, in rounds 0 and 6 (P2, P4). `empower` covers 14 swings (P4).
- Lethal ability: tick count is that round's, the right side wins, and no hit roll is drawn. The opponent holds a usable ability and acts second; its pools are unchanged (P5).
- Unusable ability: `round-robin` on cooldown, unaffordable, on a passive, and on an id the registry doesn't know. Pools are unchanged and the swing happens (P6).
- Self-kill: `blood_pact` at exactly 200 HP is a loss for the caster, and the opponent neither uses an ability nor swings.
- Aspect: a test registry with a fire-typed strike against an opponent with 100 fire resistance deals 0 strike damage (P7). `AbilityRegistry` is sealed with private rows, so this needs a fake `IAbilityRegistry` given to both the sandbox factory and the executor. `SimCombatantFactory` never adds `AspectAffinitiesComponent`, so the test adds it by hand.
- Runner: a configured 1000 ms interval gives a different ability-fight report from 2000 ms and an identical melee-only one (P2, P8).
- Runner, directional: an inline fighter with `empower` wins more than the same fighter without it, at a fixed seed.
- Runner: a recording combatant factory with a non-empty anchor kit sees the kit on every side except the offset grid's opponent (P10).
- Policy unit: `mend` is skipped at full HP and at 399 missing, chosen at 400 missing, measured against the effective maximum with `toughness` known. A skipped heal falls through to the next ability. A fake ability pairing a heal with a buff is never skipped (P11).
- Throws: executor with a zero or negative round length (P12).
- Runner: with an interval of 0 it still constructs and runs a progression scenario, and a combat run throws, naming the key (P12).

**Skipped:** win rates from the brief's table (balance values the next slice changes); console text (layout unchanged); policy doc comments; `PlaytestWorldFactory` at a valid interval (covered by its existing tests).

**By hand, before the PR:** run `simulate --all` on the base commit and on the branch; every committed scenario's figures match. Re-run the brief's bear fights for `kick` and `empower` and quote them in the PR.

**Bot check:** none — live combat is unchanged, no playtest scenario uses an ability, and the playtest goldens already run in `dotnet test`.

## Design notes

### What differs between live play and the simulator today

| | Live | Simulator | This slice |
|---|---|---|---|
| Target of a self ability | The caster | The opponent | Fixed |
| Time per round | 2 s | 1 s | Fixed |
| Ability and melee | Both in one round | The ability replaces the swing | Fixed |
| Strike aspect | The ability's | None (no shipped ability has one) | Fixed |
| Order of abilities and timers | Commands run between ticks, so before the next tick's timers | Ability runs after the round's timers | Fixed |
| Pool regeneration in combat | None | +20 to every pool every third round | **Not fixed**, see below |
| Caster at 0 HP after paying a cost | Fights on | Loses at once | Deliberate, see below |
| Who strikes first | The lower entity id, always | Random each round | Deliberate: it removes a side bias |

### Live round order, and why abilities go first

A live tick runs effects, cooldowns, combat, regeneration (all priority 20, currently in subscription order), then pool reconcile (priority 30). A player's ability runs *between* ticks, so the next tick charges it a full 2 s before anyone swings. `PlaytestTickDriver` states the same shape: commands, then a tick. Putting the ability after the timers instead would give a 30 s buff 15 swings, not 14, and let it run with no gap between casts, which would overprice every buff.

### Why melee-only results can't move

- **Draws.** The initiative draw moves ahead of steps that draw nothing, so the sequence is the same. No policy draws, and aspects, effects, cooldowns and regeneration don't either.
- **Round length.** Only `AdvanceTick` and `AdvanceCooldowns` take a time. In a melee-only fight they have nothing to act on: gear and tier bonuses are stored without an expiry or read on demand, and nothing is on cooldown. Regeneration and the time-out count rounds, not seconds.

### What legitimately moves

Nothing committed. All 12 hunts and the calibration composer use `melee-only`. `example-equal-cell.yaml`, the sweep and prefill composers, and the CI pins use `cooldown-first`, but every reference kit is empty, so they swing every round. Only ad-hoc runs with a kit change. Old reports in `data/` with a kit aren't comparable with new ones.

### The regeneration gap

`RegenerationSystem` skips an entity in the `InCombat` state, but nothing in the sandbox sets that state. So both fighters regain 20 of every pool every third round: up to 300 HP each over a 45-round fight, against 2,000 HP. It also funds abilities: a fighter with 1,000 stamina gets a sixth `kick` at about round 28 that a live one never gets.

It is left alone here because fixing it moves every melee result, which this slice promises not to do, and could push hunts out of their win-rate windows. **It must be fixed before any ability is priced.** The backlog entry assigns it to the first work package of the [Tier 0 power budget](tier-0-power-budget.md), which records it as a precondition and already re-checks every hunting mob.

### The `blood_pact` gap in live play

Live, `Activate` spends HP without telling `IDeathSystem`. A caster who pays down to exactly 0 HP fights on and can still win. If the mob then lands a hit, the fight ends, but `OnHpChanged` needs a previous HP above 0, so the player is never incapacitated (unless the hit reaches the HP floor). That is a live bug, not a rule to copy, so the simulator scores 0 HP as a loss. WP3 adds the backlog entry; this slice doesn't fix it.

### Boundary with the Tier 0 power budget

- **Here:** combat rules, round length, who carries a kit, heal timing.
- **There:** ability numbers and prices, filling reference kits, switching committed scenarios off `melee-only`, the regeneration fix, and re-measuring every figure in that plan.
- **There, when kits fill:** the offset grid's gap counts tracked scores only. Once the reference carries a kit and the opponent doesn't, the kit's power must be added to that gap.

### Simplifications kept

- One ability per round. Live play allows several.
- `cooldown-first` never casts a heal larger than the caster's whole pool.
- Live elapsed time is measured, so it jitters around the interval and a timer can last one round more. The simulator uses the nominal value.
- A reproducible run now depends on the scenario, the seed **and** the heartbeat interval.

### Resolved decisions

1. This is its own slice, ahead of pricing. The simulator can be fixed without changing a balance number; pricing and retuning can't be separated from each other.
2. The live game is the reference and the sandbox changes. Whether an ability *should* come on top of the swing is the backlogged [action economy](../roadmap/backlog.md) decision.
3. What an ability costs in a round is a combat rule, so it lives in the executor. When to use one is the policy's choice.
4. **Self targeting is an `IAbilitySystem` query, not a change to `Activate`.** *Rejected:* forcing the target inside `Activate`, which would stop the admin `useability` verb from aiming a self ability at someone else, a live change.
5. **The calibration kit is fixed here**, by dropping it from the offset grid's opponent only. Every other matchup is character against character, and the baseline must stay a mirror. It is harmless now and wrong the moment a kit is filled.
6. **`cooldown-first` gets the heal rule here.** Casting `mend` at full health wastes the first of about three casts, so it would be underpriced. The rule compares missing health with the heal's size, so it adds no number to tune.
