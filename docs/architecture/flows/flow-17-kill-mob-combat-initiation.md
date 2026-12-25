# Combat journey (judge the fight · initiation · round pulse · flee)

> [Back to flows index](README.md). **Trigger:** Player sends `consider <target>` (optional, read-only) or `kill <target>`, then `HeartbeatTickEvent` drives rounds; player sends `flee` to exit.

## Summary

Before a fight, `ConsiderCommand` (`consider`, alias `con`) lets the player judge it: the same room lookup and `CanBeAttacked` gate `kill` uses, then one `IRelativePowerSystem.Relate` read, one descriptive label line, and — on a successful label only — a `MobConsideredEvent` observation (no live subscriber; in playtest worlds only, `PlaytestRecorder` records it). It changes no state and starts nothing. `KillCommand` validates state, resolves its `TargetSpec` to a room mob via `IRoomContentsSystem.TryFindMob`, checks `ICombatSystem.CanBeAttacked` (refuse, never skip), calls `ICombatSystem.TryStartCombat` (which puts both fighters in `InCombat` and pairs them, or refuses and changes nothing), and publishes `CombatStartedEvent`. Each heartbeat tick, `CombatTickHandler` (priority 20) calls `ICombatSystem.PlanExchanges` and then `ResolveExchange` for each: in a mutual pair a coin toss picks who strikes first and the other counterattacks unless that strike ended the fight; a fighter whose opponent names someone else strikes without a counterattack. Results route to `CombatRoundEvent` for output; terminal outcomes (mob death, player incapacitation) publish `CombatEndedEvent` and branch to the [death system](../../features/combat/death-system.md). `flee` calls `ICombatSystem.Disengage` for the player, takes the mob out of `InCombat` only if no fighter remains, and publishes `CombatEndedEvent(PlayerFled)`.

```mermaid
sequenceDiagram
    participant Con as ConsiderCommand
    participant RP as IRelativePowerSystem
    participant Cmd as KillCommand / FleeCommand
    participant ESS as IEntityStateService
    participant RC as IRoomContentsSystem
    participant CS as ICombatSystem
    participant CTH as CombatTickHandler (p=20)
    participant Bus as IEventBus
    participant CH as CombatHandler (p=20)
    participant MDH as CombatMobDeathHandler (p=80)

    Note over Con: optional pre-initiation leg — read-only, usable in combat
    Con->>RC: TryFindMob(player, room, spec) → mobEntityId (miss ⇒ same spec matches an item? "creatures only" : "not here", typed TargetNotFound)
    Con->>CS: CanBeAttacked(mobEntityId)
    alt Untargetable
        Con-->>Player: CommandRefusalMessage(TargetProtected) "X is not something you can fight." [return, no event]
    end
    Con->>RP: Relate(player, mob) → RelativePowerReading
    alt Readable
        Con-->>Player: ConsiderNarrationMessage (label + phrase; no numbers, tier or band)
        Con->>Bus: PublishAsync(MobConsideredEvent) [no live subscriber; PlaytestRecorder in playtest worlds only]
    else Unreadable
        Con-->>Player: "You can't tell how dangerous X is." [no event]
    end

    Cmd->>ESS: IsInState(player, InCombat) [guard]
    Cmd->>RC: TryFindMob(player, room, spec) → mobEntityId
    Cmd->>CS: CanBeAttacked(mobEntityId) [Gate A — refuse, never skip]
    alt Untargetable
        Cmd-->>Player: "X is protected and cannot be attacked." [return]
    end
    Cmd->>CS: TryStartCombat(player, mob)
    CS->>ESS: CanEnterState(both, InCombat), then TryEnterState(both)
    alt refused
        Cmd-->>Player: refusal reason [return, nothing changed]
    end
    Cmd->>Bus: PublishAsync(CombatStartedEvent)
    Bus->>CH: HandleAsync → "You attack X!" + room broadcast

    loop HeartbeatTickEvent each tick
        CTH->>CS: PlanExchanges() → pairings and strike order, fixed before any strike
        loop each exchange
            CTH->>CS: ResolveExchange(exchange) → one or two CombatRoundResults, in strike order
            Note over CTH: for each result, in order
            CTH->>Bus: PublishAsync(CombatRoundEvent)
            Bus->>CH: HandleAsync → hit/miss narrative
            alt MobDied
                CTH->>CS: EndCombat
                CTH->>Bus: PublishAsync(CombatEndedEvent MobDied)
                Bus->>CH: HandleAsync (p=20) → "You have slain X!"
                Bus->>MDH: HandleAsync (p=80) → DisengageAll(mob) + ExitState per fighter and unpaired killer + MobDiedEvent + DestroyEntity
            else PlayerIncapacitated
                CTH->>CS: Disengage(player) + ExitState(player) + ExitState(mob) if no fighter remains
                CTH->>Bus: PublishAsync(CombatEndedEvent PlayerIncapacitated)
                CTH->>Bus: PublishAsync(PlayerIncapacitatedEvent) → death journey
            end
        end
    end

    Note over Cmd: flee path
    Cmd->>ESS: IsInState(player, InCombat) [guard]
    Cmd->>CS: Disengage(player)
    Cmd->>ESS: ExitState(player, InCombat) + ExitState(mob, InCombat) if no fighter remains
    Cmd->>Bus: PublishAsync(CombatEndedEvent PlayerFled)
    Bus->>CH: HandleAsync → "You flee!" + room broadcast
```

## Steps

0. **Judge the fight (optional, read-only).** `ConsiderCommand` resolves its `TargetSpec` exactly as `kill` does (`IRoomContentsSystem.TryFindMob` over the room view's mob order, so `consider 2.rat` and `kill 2.rat` mean the same rat — [Targeting](../../features/commands/command-framework.md#targeting)): no argument → "Consider whom?"; `self`/`me`, or a miss whose same spec matches a room item or a carried item (`IItemSystem`) → "You can only size up creatures."; anything else unmatched, including another player's name → "You don't see that here.". An untargetable mob (`CanBeAttacked` false) gets "X is not something you can fight." and no label. Otherwise `IRelativePowerSystem.Relate(player, mob)` classifies the reading into one of five labels (trivial · easy · even · dangerous · deadly): *trivial* when the effective-power ratio is under the anti-grind floor, otherwise by the **rung distance** — band steps mob − player plus the oracle's `ScaleOffset(Mob)` — against the integer rung boundaries 1/2/3 (balance-calibration), so *easy* is the in-cell rung, *even* one band up, *dangerous* two and the command prints that label's fixed phrase as a `ConsiderNarrationMessage` (`TargetName`, `Label`; the phrase is its `Text`), then publishes `MobConsideredEvent(PlayerEntityId, MobBlueprintId, DangerLabel)`. An unreadable reading prints "You can't tell how dangerous X is." (a `ConsiderNarrationMessage` with `Label = null`) and publishes nothing. The refusals above are `CommandRefusalMessage`s written through `RefuseAsync` (dispatch outcome `Rejected`): `MissingArgument`, `TargetNotFound` (both "creatures only" and "not here"), `TargetProtected`; the playtest walker's consider probe branches on these kinds. No state transition, round, resource or cooldown is spent; it works mid-fight. See [relative-power-system.md](../../features/progression/relative-power-system.md).

1. **Initiation.** `KillCommand` guards `IsInState(InCombat)`, resolves its `TargetSpec` via `IRoomContentsSystem.TryFindMob` (the Nth mob in room-view order), then calls `ICombatSystem.CanBeAttacked(targetEntityId)` (**Gate A — protection check**): if the target carries `ProtectionFlags.Untargetable`, the command writes "X is protected and cannot be attacked." and returns — no state transition, no `TryStartCombat`, no `CombatStartedEvent`. For unprotected targets it calls `ICombatSystem.TryStartCombat`, which checks both fighters before changing either, puts both in `InCombat` and attaches `CombatStateComponent { OpponentEntityId }` to both. A refusal (the attacker's own reason, or "You can't do that right now." when the target is blocked) is shown and nothing changes. Otherwise the command publishes `CombatStartedEvent`. Every `kill` refusal (no argument, already fighting, no target, protected, state-blocked) and `flee`'s "You are not in combat." is a `CommandRefusalMessage` with its `RefusalKind`; the initiation lines (`CombatHandler`) are `CombatNarrationMessage` (`Engaged`, `Self`/`Others`).

2. **Round pulse.** On each `HeartbeatTickEvent`, `CombatTickHandler` calls `ICombatSystem.PlanExchanges`, which fixes every pairing and strike order before any strike: a mutual pair (each names the other) is one exchange whose opener an even `IRandom` toss picks, and a fighter whose opponent names someone else is its own one-sided exchange with no toss, so a mob swings once per tick however many players attack it. For each exchange (skipping one whose pairing a strike earlier in the same tick has ended) it calls `ICombatSystem.ResolveExchange`, which applies the opening strike and, in a mutual pair, the counterattack unless the opener ended the fight. Each strike is a hit check `d400 + Get(Body)/2 ≥ 181 + Get(Defense)` — `CombatConstants.HitDieSides`/`HitThresholdBase`, the pre-scale d20 chance at the ×20 combat stat scale — damage drawn from `[20, Get(AttackPower) + 20]`, then aspect resolution — every input an **effective** score, so progression, passives, buffs, tier and gear all count; `AttackPower`/`Defense` derive from effective `Body`. The handler then, for each result in strike order, publishes `CombatRoundEvent` (in the player's room, whoever opens, since fighters can walk apart mid-fight) and routes a terminal outcome. `CombatHandler` broadcasts the hit/miss narrative as `CombatNarrationMessage` (`Hit` carries `Damage`; each swing goes to the attacker as `Self`, a player defender as `Target` and everyone else in the third person as `Others`). Slain, fled and incapacitated endings use the same message.

3. **Mob death.** When either strike's `CombatRoundResult.Outcome == MobDied` (the opening strike or the counterattack): `CombatTickHandler` captures `MobDataComponent.Name` (before destruction), calls `EndCombat`, publishes `CombatEndedEvent(MobDied, DefenderName)`. `CombatHandler` (p=20) broadcasts the kill narrative. `CombatMobDeathHandler` (p=80) calls `ICombatSystem.DisengageAll` for the dead mob and exits `InCombat` for every fighter it returns (several players can be paired to one mob, while the mob names only the latest), exits the attacker's `InCombat` state unless the attacker is still paired, publishes `MobDiedEvent` (with `KillerEntityId`), then calls `EntityService.DestroyEntity`. An ability kill (`AbilityStrikeHandler`) takes the same path, but calls `EndCombat` only when the dead mob was the attacker's current opponent: killing a bystander leaves the fight under way. See also the [death system](../../features/combat/death-system.md) for the respawn side.

4. **Player incapacitation.** When `CombatRoundResult.Outcome == PlayerIncapacitated`: `CombatTickHandler` calls `ICombatSystem.Disengage` for the player and exits their `InCombat`; a mob that named them is re-pointed at a remaining fighter (one in its room first, then lowest id), or unpaired and taken out of `InCombat` when none remain. It then publishes `CombatEndedEvent(PlayerIncapacitated)`, then calls `IDeathSystem.OnHpChanged` and publishes `PlayerIncapacitatedEvent` to open the bleed-out lifecycle. See the [death system](../../features/combat/death-system.md).

5. **Flee.** `FleeCommand` guards `IsInState(InCombat)`, reads `CombatStateComponent.OpponentEntityId`, calls `ICombatSystem.Disengage` (same re-pointing as incapacitation) + `IEntityStateService.ExitState` for the player, and for the mob only when no fighter remains, then publishes `CombatEndedEvent(PlayerFled)`. `flee` always succeeds — no fail roll.

## Where to look

- [`Core/Modules/Progression/Commands/ConsiderCommand.cs`](../../../Core/Modules/Progression/Commands/ConsiderCommand.cs) · [`Core/Modules/Progression/Systems/IRelativePowerSystem.cs`](../../../Core/Modules/Progression/Systems/IRelativePowerSystem.cs) — the pre-initiation leg.
- [`Core/Modules/Combat/Commands/KillCommand.cs`](../../../Core/Modules/Combat/Commands/KillCommand.cs) · [`Core/Modules/Combat/Commands/FleeCommand.cs`](../../../Core/Modules/Combat/Commands/FleeCommand.cs)
- [`Core/Modules/Combat/Handlers/CombatTickHandler.cs`](../../../Core/Modules/Combat/Handlers/CombatTickHandler.cs) · [`Core/Modules/Combat/Handlers/CombatHandler.cs`](../../../Core/Modules/Combat/Handlers/CombatHandler.cs)
- [`Core/Modules/Combat/Systems/CombatSystem.cs`](../../../Core/Modules/Combat/Systems/CombatSystem.cs)
- [`../../features/combat/combat.md`](../../features/combat/combat.md) — the feature; [`../../features/combat/combat-system.md`](../../features/combat/combat-system.md) for round internals.
