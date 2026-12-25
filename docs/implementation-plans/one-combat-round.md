# One combat round for live play and the simulator

- **Status:** planned
- **Review path:** full
- **Actors:** Player, Mob, System (heartbeat, simulation batch), Administrator (designer reading simulation results)
- **Module:** `Core/Modules/Combat` owns the round. `Core/Modules/Simulation` becomes a caller. Numbers change in `Core/Modules/Abilities` and `Core/Modules/Effects`. Feature home: [`docs/features/combat/`](../features/combat/combat.md).

**Description.** The live round (`CombatTickHandler`) and the simulated one (`CombatScenarioExecutor`) each decide who is paired, who strikes first and when a round stops, and they have drifted. This slice moves those rules into `ICombatSystem`, and both call it. Simulated fights also start the way live ones do, which stops simulated fighters regenerating mid-fight. `kick` and `empower` are trimmed so the maintainer playtest and new content can be judged fairly.

## Preconditions

- The [single game loop](../roadmap/completed/single-game-loop.md) has shipped, so live combat runs on one thread.
- The [simulator ability-fidelity slice](../roadmap/completed/sim-ability-fidelity.md) has shipped, so simulated abilities follow live rules.

## Postconditions

- **P1.** Pairing, strike order and stopping are decided only in `CombatSystem`. Neither `CombatTickHandler` nor `CombatScenarioExecutor` holds a copy.
- **P2.** In every mutual exchange an even toss from `IRandom` picks who strikes first, live and simulated. A one-sided exchange makes no toss.
- **P3.** Strikes resolve one at a time, and an exchange stops after one that kills a mob or incapacitates a player. A fighter stopped before striking deals no damage and gets no line.
- **P4.** `TryStartCombat` puts both fighters in `InCombat` and pairs them, or returns a player-facing reason and changes nothing. `KillCommand`, `AbilityInvocationPipeline` and the simulator all use it.
- **P5.** No pool rises from baseline regeneration during a simulated fight.
- **P6.** Handlers of one event with equal priority run in subscription order, guaranteed. INV-7 and the docs and skills that explain it say so.
- **P7.** `kick` deals 150 base damage for 500 stamina. `empower` gives +10 Body. Nothing else about either ability changes.
- **P8.** The same fighters, seed and melee-only policy give the same strikes through the live handler and through the simulator.
- **P9.** Every committed hunt still passes its win-rate window with no mob, weight or offset change.

## Main flow

**Starting a fight** (`kill`, or an offensive ability used outside combat)

1. The command resolves its target and checks `CanBeAttacked`, as today.
2. It calls `ICombatSystem.TryStartCombat`. On a refusal it shows the reason and stops. Today's "proceeding anyway" warnings go, since the fight no longer proceeds.
3. It publishes `CombatStartedEvent`.

**Live tick** (`CombatTickHandler`, priority 20)

1. Call `PlanExchanges()`. Every pairing and strike order is fixed before any strike.
2. For each exchange, skip it if the first striker no longer has a `CombatStateComponent` or has no location. The first striker's room is the event room, as today.
3. Call `ResolveExchange(exchange)`, which applies one or two strikes and returns their results.
4. For each result in order, publish `CombatRoundEvent`, then route a terminal outcome exactly as now. `IDeathSystem.OnHpChanged` gets its HP values from the result.

**Simulated run** (`CombatScenarioExecutor.ExecuteRun`)

1. Once, before round 1, call `TryStartCombat(entityA, entityB)`. A refusal throws `InvalidOperationException` with the reason and both entity ids.
2. Each round: plan (one exchange) → abilities, in the planned order → effects and the 0 HP check → cooldowns → `ResolveExchange` → regeneration → pool reconcile.

## Player-facing output

No new wording except one refusal that can't occur today. Either fighter's line can now come first in a round.

As-built (read from `CombatHandler` and the lower-id rule; a boot-spawned mob always opens)

```
[you]   a field rat hits you for 40 damage.        # A5 narration
[you]   You hit a field rat for 62 damage.         # A5 narration
```

Proposed (the toss favors the player this round, then the mob)

```
[you]   You hit a field rat for 62 damage.         # A5 narration
[you]   a field rat hits you for 40 damage.        # A5 narration

[you]   a field rat misses you.                    # A5 narration
[you]   You hit a field rat for 58 damage.         # A5 narration
[you]   You have slain a field rat!                # A5 narration
[room]  Ann has slain a field rat!                 # A5 narration
```

`Binding:` lines follow strike order; a kill or incapacitation line comes after the strike that caused it; no line follows from a fighter whose opponent's strike ended the fight; audiences are unchanged.

```
> kill rat
You can't do that right now.                       # A1 refusal
```

`Binding:` shown only when the *target* can't enter combat; a `CommandRefusalMessage` of kind `StateBlocked` from `kill`. It reuses the lexicon phrasing. Only characters can be incapacitated today, so no mob can trigger it. The player's own refusal ("You cannot enter combat while incapacitated.") is unchanged.

An offensive ability shows the same two texts (`kick rat`), still as a `PlainMessage`. The pipeline isn't given the typed verb that a `CommandRefusalMessage` needs, and its other refusals are plain too. They convert together under the [output structuring ratchet](../roadmap/backlog.md#-output-structuring-ratchet).

`skills` and `help kick` show the new stamina cost through the existing cost field. Their layout doesn't change.

This follows round order rule D5 in the [output standards](../design/output-standards.md#combat-narration), amended 2026-12-24: every reader sees the actions in the order they happened.

## Events fired

No new event. `CombatStartedEvent`, `CombatRoundEvent` (once per strike), `CombatEndedEvent` and `PlayerIncapacitatedEvent` keep their publishers, subscribers and payload fields. `CombatRoundEvent` and `AbilityStrikeResolvedEvent` carry the wider `CombatRoundResult`.

## Systems / handlers involved

| Piece | Status | Change |
|---|---|---|
| `CombatExchange(uint FirstStrikerId, uint SecondStrikerId, bool Mutual)` in `Core/Modules/Combat/` | new | `readonly record struct`, a planned exchange |
| `CombatRoundResult` | changed | Required `int DefenderHpBefore`, `int DefenderHpAfter`, placed before the optional `AspectComposition`; on a miss both are the current HP. Computed `bool EndsFight` (`MobDied` or `PlayerIncapacitated`) |
| `ICombatSystem.PlanExchanges()` → `IReadOnlyList<CombatExchange>` | new | Moves the handler's private method and reads the pairings itself. The lower id of a mutual pair only lists the pair once |
| `ICombatSystem.ResolveExchange(CombatExchange)` → `IReadOnlyList<CombatRoundResult>` | new | One or two results, in strike order |
| `ICombatSystem.TryStartCombat(uint attacker, uint defender, out string? failReason)` | replaces `StartCombat` | Checks both fighters before changing either. `failReason` is the attacker's own reason unchanged, or "You can't do that right now." when the target is blocked, because the target's reason is worded for the target. A mob already fighting is re-paired to the newest attacker, as today |
| `ICombatSystem.ResolveMeleeStrike` | renames `ExecuteRound` | Same math |
| `CombatSystem` | changed | Constructor gains `IEntityStateService` before `IRandom`. One private method takes both ids and decides strike order: `_random.Next(2) == 0` means the lower id opens |
| `IEntityStateService.CanEnterState(uint, EntityStateFlags, out string? failReason)` | new | The rule check, without entering. `TryEnterState` uses it |
| `CombatTickHandler` | changed | Loses `PlanExchanges` and its `IStatSystem` dependency |
| `EventBus.Subscribe` | changed | Inserts after the last handler of equal or lower priority, instead of `List.Sort` |
| `KillCommand`, `AbilityInvocationPipeline`, `CombatScenarioExecutor`, `SandboxWorldFactory` | changed | Call the new verbs; the factory builds `EntityStateService` before `CombatSystem`. `KillCommand` and the pipeline lose their loggers, and the pipeline its `loggerContext` parameter, which nothing else uses |

**No DI cycle:** `EntityStateService` depends only on `EntityService`.

## Implementation plan — work packages

**Build order: WP1 → WP2 → WP3.** None are independent: WP2 needs WP1's methods, and WP3 shares test files with WP2 and measures on its result.

### WP1 — The round in the combat system, and the live callers

**Scope.** Every row of the table above, except moving the executor onto the shared round. `CombatScenarioExecutor` gets only the `ResolveMeleeStrike` rename, so the build stays green.

**Production files**
- `Core/Modules/Combat/`: `CombatExchange.cs` (new), `CombatRoundResult.cs`, `Systems/ICombatSystem.cs`, `Systems/CombatSystem.cs`, `Handlers/CombatTickHandler.cs`, `Commands/KillCommand.cs`
- `Core/Modules/Abilities/Commands/`: `AbilityInvocationPipeline.cs`, `CastCommand.cs`, `SkillInvocationCommand.cs` (the last two only drop the `loggerContext` argument)
- `Core/Modules/EntityState/Systems/`: `IEntityStateService.cs`, `EntityStateService.cs`
- `Core/Events/`: `EventBus.cs`, plus the ordering comments in `IEventBus.cs` and `IEventHandler.cs`
- `Core/Modules/Simulation/Systems/`: `SandboxWorldFactory.cs`, `CombatScenarioExecutor.cs` (rename only)
- `Server/CompositionRoot.Subscriptions.cs`: its comment calls the order "dispatch-neutral", which is no longer true

**Existing tests to update** (nothing fakes `ICombatSystem`)
- `new CombatSystem(...)`: `CombatEffectiveScoresFlowTests`, `CombatFlowTests` (3), `CombatScaleEquivalenceTests`, `CombatSystemTests` (3), `CurrencyLootFlowTests`, `ConsiderCommandTests`, `ProgressionAwardFlowTests`, `ProtectionTests`. Several build `EntityStateService` after `CombatSystem`; swap them.
- `new KillCommand(...)` and `new AbilityInvocationPipeline(...)`: drop the logger argument wherever a test builds one.
- `new CombatTickHandler(...)`: `CombatFlowTests`, `CurrencyLootFlowTests`, `ProgressionAwardFlowTests`.
- `StartCombat`, usually after two `TryEnterState` calls that now go: `CombatFlowTests`, `CombatSystemTests`, `CurrencyLootFlowTests`, `ProgressionAwardFlowTests`.
- `ExecuteRound`: `CombatEffectiveScoresFlowTests`, `CombatFlowTests`, `CombatScaleEquivalenceTests`, `CombatSystemTests`.
- `new CombatRoundResult(...)`: `CombatHandlerTests`, `AdvancementHandlerTests` (5), `ProgressionAwardFlowTests`.
- `IEntityStateService` fakes: `CommandDispatcherTests.FakeStates`, `ScoreWalletFlowTests.NoStateService`, `PromptComposerSystemTests.StubEntityStateService`.
- Scripted dice for a live tick in `CombatFlowTests`, `CurrencyLootFlowTests` and `ProgressionAwardFlowTests`: add a leading `0` per mutual exchange (the lower id opens). Reword the comments and test names that state the lower-id rule, including the remarks in `SharedTargetPairingFlowTests`.
- `RecordingEventBus`: use the same insertion as `EventBus`.
- **Playtest tests.** Live draws shift, so a seeded run may unfold differently. Fixture tests may take a new seed. If `GameWorldHubSmokeGolden`, `GameWorldAcceptanceGolden` or `CommittedScenarioTests` fails, follow the [Tier 7 rule](../architecture/07-testing.md#tier-7--playtest-golden): re-pin the scenario's seed only, and quote before-and-after sweep counts in the PR. Never tune content.

**Docs**
- The handler-order rule, before the `EventBus` change (INV-15). [`checklist.md`](../architecture/checklist.md) INV-7 gains: handlers of equal priority run in subscription order; an order that gameplay relies on has a composition test; across tiers, use `Priority`. Then bring into line [`04-pitfalls.md`](../architecture/04-pitfalls.md) ("Explicit handler priorities"), [`01-layers.md`](../architecture/01-layers.md) (heartbeat constraint 2), [`add-event`](../../.claude/skills/add-event/SKILL.md) ("Missing order intent") and [`add-handler`](../../.claude/skills/add-handler/SKILL.md) ("Picking a priority").
- [Flow 16](../architecture/flows/flow-16-heartbeat-tick.md): the "Order within priority 20" note becomes a guarantee, and the diagram gains the same note.
- [Flow 17](../architecture/flows/flow-17-kill-mob-combat-initiation.md): the summary, steps 1–4 and the diagram (`TryEnterState` twice plus `StartCombat`, the `ExecuteRound` loop). The lower-id rule is stated in the summary and in steps 2 and 3.
- [`03-events.md`](../architecture/03-events.md): the `EventBus` sketch and "Handler Priorities & Ordering".
- [`combat.md`](../features/combat/combat.md): the `KillCommand`, `ICombatSystem` and `CombatTickHandler` bullets.
- [`combat-system.md`](../features/combat/combat-system.md): the intro, "Combat state lifecycle", "Round deduplication", "Outcomes", "Interface", and the "does not call `IEntityStateService`" and "No mob aggro" considerations.
- [`entity-state.md`](../features/combat/entity-state.md): the two-layer model, Interface (`CanEnterState`) and Related.
- [`ability-system.md`](../features/abilities/ability-system.md): the "Combat entry" row.
- [`aspect-system.md`](../features/aspects/aspect-system.md): two `ExecuteRound` mentions.
- [`commands.md`](../reference/commands.md): the `kill` description.
- [`07-testing.md`](../architecture/07-testing.md) and [`add-tests`](../../.claude/skills/add-tests/SKILL.md): the example's constructor call and `ExecuteRound`.

**Out of scope.** The executor's round shape, ability numbers, and how a fight is left (`EndCombat`, `Disengage`, `DisengageAll`).

**Exit.** Tests T1–T6 pass, `dotnet test Hedron.sln` is green, and no `StartCombat(` or `ExecuteRound` remains in `Core/`, `Hedron.Tests/` or the docs listed above, apart from `TryStartCombat(`.

### WP2 — The simulator uses the shared round

**Depends on WP1.**

**Scope.** Move `CombatScenarioExecutor` to the simulated run above. Delete its own toss and swing loop, and the comment saying nothing sets `InCombat`. Credit each strike's damage by `AttackerEntityId`.

**Files**
- `Core/Modules/Simulation/Systems/CombatScenarioExecutor.cs`
- `Hedron.Tests/Simulation/MeleeOnlyPinTests.cs`: `Melee_only_round_makes_the_same_draws` passes **unedited**. Delete `Melee_only_report_is_pinned` with its helpers; the draw pin, T7 and the invariant tests cover it.
- `Hedron.Tests/Simulation/SimulationInvariantTests.cs`: drop the exact 111/89/0 and 197/3/0 counts and their history comments, and keep the verdict assertions. The extended-signature test repeats 111/89; compare it with the bare call instead. The progression pins don't move.
- `Hedron.Tests/Combat/LiveAndSimulatedRoundTests.cs` (new) and `Hedron.Tests/Simulation/CombatScenarioExecutorTests.cs` (T7–T9)

**Docs**
- [`simulation-engine.md`](../features/simulation/simulation-engine.md): "The executor" steps 1, 4 and 5.
- [`balance-tuning`](../../.claude/skills/balance-tuning/SKILL.md): remove the regeneration caveat.
- [`content/world/README.md`](../../content/world/README.md#band-targets): re-record the simulated figures for Bands 1–3: win rates per mob, fresh-character win rates, and fight lengths in ticks.

**Measure.** Run `simulate --all`, and `simulate --calibrate --anchor 0,1` at N 2000 with seeds 42, 7 and 99. Compare both with [Measurements](#measurements) and quote them in the PR. If a hunt leaves its 75–98% window, stop and ask the maintainer.

**Exit.** T7–T9 and `GameWorldLadderTests` pass, `dotnet test Hedron.sln` is green, and no content, standards or weight file has changed apart from the README.

### WP3 — Trim `kick` and `empower`

**Depends on WP2.**

**Scope and files**
- `Core/Modules/Abilities/AbilityRegistry.cs`: `kick` costs 500 stamina.
- `Core/Modules/Effects/EffectRegistry.cs`: `kick_damage` −150, `empower` +10.
- `Hedron.Tests/Abilities/AbilitySystemTests.cs`: `Activate_kick_spends_stamina_cost` expects 500 left; fix comments that state old numbers.
- `Hedron.Tests/Simulation/CombatScenarioExecutorTests.cs`:
  - the `KickStrike` draw bound becomes 171, and scripted kick rolls of 200 and 320 move inside it;
  - `Cooldowns_run_on_the_round_length` needs 2,000 stamina, since its third kick is no longer affordable at 1,000;
  - the `empower` tests expect Body 50, and a damage bound of 46 while buffed.
- `Hedron.Tests/Simulation/SimPolicyTests.cs`: the cost comment.
- `Hedron.Tests/Simulation/SimulationRunnerTests.cs`: `A_fighter_with_empower_wins_more_than_without_it` compares 200 runs, and the buff is now a tenth as strong. If it fails, raise the iterations; don't hunt for a seed.

**Docs.** None. No living doc or help topic states the old numbers, and help stays qualitative.

**Measure.** Repeat the chosen row of the ability table (fresh character, `cooldown-first`, N 2000, against the bear and the boar) with throwaway scenario files. Quote it in the PR.

**Out of scope.** `blood_pact`, `mend`, `toughness`, cooldowns, and `empower`'s cost and duration.

**Exit.** `dotnet test Hedron.sln` is green, and the kit's win rate is within 3 points of 44.1% against the bear and 95.1% against the boar.

### Close-out (primary)

- Run the bot check, then `doc_drift.py`. Regenerate the catalogs only if it reports CATALOGS.
- `sync-roadmap` removes two [backlog](../roadmap/backlog.md) entries: "One combat round" and "Simulated combatants regenerate mid-fight". It repoints links to them and to this plan in `backlog.md` (first strike, the Simulation page), `plan.md` and [`tier-0-power-budget.md`](tier-0-power-budget.md). The Measurements tables move to the completed record.

## Content tooling impact

No new state, data shape, command or template. Ability and effect rows stay compiled, and `help kick`, `defs effect kick_damage` and `defs effect empower` show the new numbers. Simulation scenario and report formats don't change.

## Cross-cutting surfaces stressed

| Surface | Class | Why |
|---|---|---|
| Event bus | **Gap exposed, closed here** | Four tick handlers and the simulator rely on equal-priority order that nothing guaranteed. WP1 guarantees and tests it (INV-7) |
| Starting a fight | **Gap exposed, closed here** | The simulator would be the third copy of enter-and-pair, so it becomes one verb (INV-19) |
| Commands | Adequate | Same verbs, arguments and refusal kinds |
| Output | Adequate | Existing messages and audiences. Strike order is what round order rule D5 asks for |
| Persistence | Adequate | No entity construction path or save site changes. `CombatStateComponent` and `EntityStateComponent` stay transient: a restart ends every fight (INV-14, INV-22, INV-23) |
| ECS queries | Adequate | One existing query moves from handler to system |
| Randomness | Adequate | The toss uses the injected `IRandom` (INV-26) |
| Concurrency | Adequate | Nothing new. Live code stays on the game loop, and each simulation run keeps its own world (INV-31) |
| Broadcast, time, templates, configuration, sessions, modules | Adequate | Not changed |

## Flows introduced or modified

- [Flow 16, heartbeat tick](../architecture/flows/flow-16-heartbeat-tick.md) **(modified)** — equal-priority order becomes a guarantee.
- [Flow 17, combat journey](../architecture/flows/flow-17-kill-mob-combat-initiation.md) **(modified)** — starting a fight, and planning and resolving exchanges.

Neither index row changes. The other four flows are not affected.

## Test plan / Verification

**Real composition first**
- **T1 — Either fighter can open** (WP1, playtest world, new `Hedron.Tests/Combat/OpeningStrikeFlowTests.cs`). A bot fights a wolf for up to 40 ticks, with HP topped up each tick, for a boot-spawned and a later-spawned wolf. Both fighters open at least one round, each swings at most once per tick, and the bot's `combatNarration` lines arrive in `CombatRoundEvent` order as `Self` and `Target`.
- **T2 — Handler order** (WP1, `CompositionGuardTests`). In the composed bus, `HeartbeatTickEvent` runs effects → cooldowns → combat → regeneration.
- The existing `SharedTargetPairingFlowTests`, `SharedTargetKillFlowTests` and `AbilityKillCleanupFlowTests` must stay green.

**Unit and flow**
- **T3 — Exchanges** (WP1, `CombatSystemTests`). A toss of 0 and of 1 each give the right opener. A one-sided exchange makes no toss and gives one result. A lethal opening strike gives one result with `EndsFight`. HP before and after are right on a hit and on a miss.
- **T4 — Starting a fight** (WP1, `CombatSystemTests`). Success sets both flags and both pairings. An incapacitated attacker or target is refused with a reason and nothing changes, including a resting attacker who stays resting. A blocked attacker gets their own reason, and a blocked target gives the generic line.
- **T5 — Equal priority** (WP1, `EventBusTests`). At least 20 handlers of one priority keep subscription order. Fewer than 17 would pass on the old sort too.
- **T6 — Consequence order** (WP1, `CombatFlowTests`). Whichever fighter opens, a kill publishes the strike's `CombatRoundEvent`, then `CombatEndedEvent`, with nothing after it from the dead mob.
- **T7 — Live and simulated parity** (WP2, `LiveAndSimulatedRoundTests`). Two sandbox worlds with the same two fighters and seed. One runs through the executor. The other is started with `TryStartCombat` and driven by `CombatTickHandler`, `RegenerationTickHandler` and `CombatMobDeathHandler` on a `RecordingEventBus`. Both make the same random draws and end with the same winner, ticks and damage per side. Its comment states what hid the drift: each side was tested only against itself.
- **T8 — No mid-fight regeneration** (WP2, `CombatScenarioExecutorTests`). Fighters below their maximum in every pool miss for six rounds, and no pool rises.
- **T9 — Refused start** (WP2, `CombatScenarioExecutorTests`). An incapacitated combatant makes `ExecuteRun` throw.

**Balance:** the existing verdicts in `SimulationInvariantTests`, `GameWorldLadderTests`, and "a fighter with `empower` wins more".

**Skipped:** a fixed win count or toss frequency (exact pins), the thin command changes (covered by the flow tests and `CommandRefusalCharacterizationTests`), the new ability numbers beyond the tests that already read them, message wording, and a save round-trip (no saved shape changes).

**Bot check:** run and read — `acceptance.yaml` and `die-and-recover.yaml` — combat is part of the new-player loop, and the opening strike changes for every boot-spawned mob. Quote the verdicts in the PR. The two goldens also run per PR.

## Design notes

- **The round is a rule, so it belongs to the combat system.** Pairing, strike order and stopping are decisions. Publishing events, unpairing the dead and opening bleed-out are consequences, and stay in the live handler (INV-1, INV-5).
- **The shared unit is one exchange, not the whole tick.** A mob's death is finished by event handlers, and that can end other pairings in the same tick. A method that resolved every fight at once would have to copy that cleanup into the system.
- **Strike order is decided in one method that sees both fighters.** Skills that grant first strike are expected, so the rule can change for one pair without touching a caller. No contributor port until a first source exists; it would then follow INV-24.
- **The toss keeps the simulator's draws.** It comes before abilities, and `0` lets the lower id open. Side A is created first and has the lower id, so a melee-only round draws exactly what it does today.
- **Checking before entering needs a read-only query.** Entering `InCombat` also ends `Resting`, so trying one fighter and rolling back would not leave things unchanged. That is why `CanEnterState` exists.
- **`ICombatSystem` now calls `IEntityStateService`.** The docs called keeping them apart a cohesion choice. Every caller needing both steps outweighs it, and `AbilitySystem` and `DeathSystem` already do the same.
- **The simulator doesn't run the live handlers.** It has no event bus by design (guard-tested), and a full game composition per run would be too slow for thousands of runs. Sharing the decisions is enough.
- **Resolving before publishing has two small live effects.** An improvement earned from the opening strike's damage applies after the counterattack, not before it. Experience rolls also come after both strikes' dice, so seeded live runs shift. Message order doesn't change.
- **Today's equal-priority order already holds in practice,** because .NET sorts short lists stably. The change makes it a promise, with no live effect.
- **Later work this leaves room for:** [several strikes per round, interleaved between the sides](../roadmap/backlog.md#-several-strikes-per-round-resolved-in-sequence-requirement-2026-12-24) (slice 6). `ResolveExchange` returns an ordered list and checks for an ending after each strike, so a longer sequence changes what is planned, not how callers read it. Anything that must affect the next strike belongs in resolving, not in an event handler. Also abilities inside the round (slice 6), and hit rolls, dodge, parry and riposte. Each extends resolving an exchange, and both callers get it. Leaving a fight and several fighters per side are left alone.

### Measurements

Throwaway patch, not committed: the simulator with both fighters in `InCombat`. Seed 1234. WP2 and WP3 re-check these on the real code.

**The 12 hunts all stay inside their 75–98% window** (N 200), so no mob changes.

| | Band 1 mean | Band 2 mean | Band 3 mean | Lowest hunt |
|---|---|---|---|---|
| Before | 87.6% | 87.4% | 84.5% | bear, 77.0% |
| After | 86.6% | 87.5% | 87.4% | snake, 79.0% |

**Calibration stays as configured** (N 2000, seeds 42 / 7 / 99). The suggested hunting offset is 1.65 / 1.65 / 1.75 after and 1.65 / 1.60 / 1.75 before, against the configured 1.70. The implied weights lean the same way in every seed:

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

1. **Strike order is a coin toss for every mutual exchange**, live and simulated, and must be easy to adjust conditionally. *Rejected:* attacker first (mobs never start fights, so it is a standing player bonus, and even simulated fights stop being 50/50); lower id first (an accident of spawn order).
2. **`kick` becomes 150 base damage for 500 stamina; `empower` becomes +10 Body.** Cooldowns, `empower`'s cost and its duration don't change. *Rejected:* the backlog's 60 for 400 and +5. The bear has 59 Defense, so a 60-damage kick deals the 20-damage minimum about 98% of the time, against about 70 for a normal hit. The chosen pair is worth roughly twice the budget's skills target. That is accepted: both must be noticeable in the maintainer playtest, and exact prices wait for the balance pass.
3. **`blood_pact`, `mend` and `toughness` are not retuned.** No player can learn them. `blood_pact` shares `empower`'s effect and becomes a net loss (4.6% against the bear, 24.8% with no ability); the [balance pass](tier-0-power-budget.md) reprices all five.
4. **No mob, score weight or hunting offset changes.** The balance pass revisits the weights, HpMax first.
5. **Lines follow the order of the strikes, the same for every reader** (maintainer, 2026-12-24). The output standard was amended to match.
6. **Planning defaults** (2026-12-24): a blocked target is refused, where today the fight goes ahead with a logged warning; equal-priority order becomes part of INV-7, rather than giving the four tick handlers separate priorities, because the between-tier values are reserved for follow-ups with no game rules; exact simulator pins that move are deleted, not re-captured.

## Related

- [Combat](../features/combat/combat.md) · [combat system](../features/combat/combat-system.md) · [simulation engine](../features/simulation/simulation-engine.md) · [ability system](../features/abilities/ability-system.md)
- [Tier 0 power budget](tier-0-power-budget.md), the balance pass that prices what this slice trims
- Backlog entries this closes: [one combat round](../roadmap/backlog.md#-one-combat-round-for-live-play-and-the-simulator) and [mid-fight regeneration](../roadmap/backlog.md#-simulated-combatants-regenerate-mid-fight-found-by-the-simulator-ability-fidelity-slice). It also unblocks [retiring the Simulation page](../roadmap/backlog.md#-retire-the-simulation-page-after-one-combat-round), which stays its own slice.

## Deviations

- WP1: also renamed the one `ExecuteRound` mention in `simulation-engine.md`, which the package's docs list omitted.
- WP1: the `PlaytestRunnerTests.FullPlan` fixture moved from seed 1 to 2 (seeds 1–30 passing: 3 before, 1 after). The plan is fragile, not the change: its walker dies in the back-to-back wolf hunt, respawns and never routes back.
- WP2: renamed two `SimulationInvariantTests` whose names claimed deleted pins (and the one backlog line naming one), and corrected two `balance-tuning` sentences that still said the invariant tests pin win rates.
