# Flow 24 — Abilities journey

> [Back to flows index](README.md) · Source: [../../features/abilities/abilities.md](../../features/abilities/abilities.md)

Three related paths, sharing the same core activation pipeline:

- **A. Activation** (admin `useability` or any path): `IAbilitySystem.Activate` runs entity-state / cooldown / cost checks → spend costs → apply effects → set cooldown → return result.
- **B. Bare-verb skill invocation** (player in combat): `CommandDispatcher` Phase 3 falls through to `IAbilityVerbResolver`; on a unique Active Skill match routes to `SkillInvocationCommand` → `AbilityInvocationPipeline`.
- **C. Offensive ability opens combat**: an offensive ability resolves a target the actor is not yet fighting — pipeline enters combat first, then activates and routes damage through `ICombatSystem.ResolveAbilityStrike`.

---

## A. Activation pipeline

**Trigger.** Admin sends `useability <abilityId> [target]`, or either player invocation path calls `IAbilitySystem.Activate`.

```mermaid
sequenceDiagram
    participant Cmd as UseAbilityCommand
    participant AS as IAbilitySystem
    participant ATTR as IAttributeSystem
    participant ES as IEffectSystem
    participant Bus as IEventBus

    Cmd->>AS: Activate(actor, abilityId, target?)
    note over AS: 1. ability exists · 2. actor knows it<br/>3. Active activation · 4. entity state ok<br/>5. cooldown ready · 6. all costs affordable (atomic)
    AS->>ATTR: SetCurrentX per ResourceCost (spend)
    AS->>ES: Apply(target, effectDef, actor) per effect id
    AS-->>Cmd: AbilityActivationResult{Activated, AppliedEffects, Spent, CooldownSeconds}
    Cmd->>Bus: PublishAsync(AbilityActivatedEvent{IsOffensive = IsOffensive(abilityId) && target?})
    Cmd->>Bus: PublishAsync(EffectAppliedEvent) per applied effect
```

**Steps.**

1. Command resolves actor and optional target entity ids.
2. Calls `IAbilitySystem.Activate`.
3. `AbilitySystem` validates in order: ability exists → actor knows it → `Active` activation → not Incapacitated → cooldown ready → all costs affordable (atomic, no partial spend).
4. On success: spends each cost via `IAttributeSystem.SetCurrentX`; sets `CooldownRemaining[abilityId]`; calls `IEffectSystem.Apply` per effect id.
5. Returns `AbilityActivationResult`. On failure, returns the failing outcome + `FailReason`.
6. Command publishes `AbilityActivatedEvent` and one `EffectAppliedEvent` per applied effect. No domain logic in the command (INV-5, INV-8, INV-9). The admin `useability` sets `IsOffensive = IAbilitySystem.IsOffensive(abilityId) && target.HasValue` — the flag describes the use, not the code path.

---

## B. Bare-verb skill invocation (player, in combat)

**Trigger.** Player types a skill id or prefix (e.g. `kick`, `ki`) while in combat. No registered command matches.

```mermaid
sequenceDiagram
    participant D as CommandDispatcher
    participant VR as IAbilityVerbResolver
    participant SIC as SkillInvocationCommand
    participant P as AbilityInvocationPipeline
    participant AS as IAbilitySystem
    participant CS as ICombatSystem
    participant Bus as IEventBus

    D->>VR: TryResolve("kick", actorId)
    VR-->>D: true, abilityId="kick"
    D->>SIC: InvokeAsync(session, actorId, "kick", tail, output)
    SIC->>P: InvokeAsync(actorId, "kick", def, tail, output, context)
    note over P: in-combat → CombatStateComponent.OpponentEntityId
    P->>AS: Activate(actorId, "kick", goblinId, resolveOffensiveExternally:true)
    AS-->>P: Activated, OffensivePower=300
    P->>Bus: AbilityActivatedEvent(actor, "kick", goblin, IsOffensive=true)
    P->>CS: ResolveAbilityStrike(actor, goblin, 300)
    CS-->>P: CombatRoundResult{damage=262, ...}
    P->>Bus: AbilityStrikeResolvedEvent(actor, goblin, room, result, "kick", "goblin")
```

**Steps.**

1. `CommandDispatcher` — Phase 1 (exact) and Phase 2 (prefix) miss.
2. Phase 3: calls `IAbilityVerbResolver.TryResolve("kick", actorId)` → unique hit.
3. Dispatcher routes to `SkillInvocationCommand`, which delegates to `AbilityInvocationPipeline`.
4. Pipeline resolves the target. `IAbilitySystem.GetFixedTarget` returns the actor for a `Targeting.Self` ability, and any typed target is ignored. `kick` has no fixed target, so: actor is `InCombat`, no explicit token → `CombatStateComponent.OpponentEntityId`. Already fighting — no combat-entry step.
5. Calls `Activate(actorId, "kick", goblinId, resolveOffensiveExternally: true)` — spends Stamina, sets cooldown, skips raw damage effect, returns `OffensivePower`.
6. Publishes `AbilityActivatedEvent` with `IsOffensive = true` (the pipeline's already-computed offensive flag). `AbilityInvocationHandler` (p=80) writes room narrative.
7. Calls `ICombatSystem.ResolveAbilityStrike(actorId, goblinId, OffensivePower)` — defense-mitigated HP deduction.
8. Publishes `AbilityStrikeResolvedEvent`. `AbilityStrikeHandler` renders the single fused strike narrative (it does **not** publish `CombatRoundEvent`, so one strike is one `DamageTaken` award, via `AbilityStrikeResolvedEvent`) and, if `Outcome` is terminal, publishes `CombatEndedEvent` (reuses slice-10 death path).

**Why bare skill verbs are not `ICommand`.** Phase 3 is dispatcher-internal routing — the verb is a skill id, not a global command. Abilities are per-actor; making them discoverable via `help`/`commands` would imply they are global verbs. `skills` is the discovery surface.

### The advancement branch off `AbilityActivatedEvent` (slice prog-6)

`AbilityInvocationHandler` is no longer the only subscriber. `AdvancementHandler` (priority 20, `HandlerPriority.Domain`) also receives `AbilityActivatedEvent` and rolls the `XpSource.AbilityUse` advancement rule for the actor — awarding, on a successful chance roll, XP to **the ability's own display-only rank track** and to the ability's configured `XpAttributeTrack` (when it declares one). The two subscribers are independent: one narrates, one progresses, neither orders against the other.

**Payload.** `AbilityActivatedEvent(ActorEntityId, AbilityId, TargetEntityId?, IsOffensive)`. `TargetEntityId` alone cannot tell an opponent from a non-opponent — a `Targeting.Self` ability (e.g. `empower`) resolves to the **actor's own id** — so the publisher adds the thin `IsOffensive` fact (`false` by default). `AdvancementHandler` treats the target as an **opponent only when `IsOffensive`**, and gathers its relative-power ratio through `IRelativePowerSystem` for the `AbilityUse` row's anti-grind; a self, ally or untargeted use names no opponent and keeps its plain chance-decay behaviour.

**Ordering.** The pipeline publishes `AbilityActivatedEvent` **before** `ResolveAbilityStrike`, and the bus awaits each subscriber in turn, so the target is still live and readable when the ratio is gathered — even for a killing-blow `kick`, whose target is destroyed only further down the strike chain (`AbilityStrikeResolvedEvent` → `CombatEndedEvent` → `CombatMobDeathHandler`). An opponent that is nevertheless unreadable is ineligible, never ratio-free XP.

Two properties of the trigger matter here:

- **A failed or blocked invocation cannot award.** The event is published only after costs and targeting resolve, so an insufficient-resource or on-cooldown attempt never reaches the advancement branch — the precondition is structural, not a check in the handler.
- **A passive ability never awards**, because a passive never publishes `AbilityActivatedEvent` at all.

`AbilityStrikeResolvedEvent` and `CombatRoundEvent` (steps 7–8) feed a *different* row — `XpSource.DamageTaken`, earned by the **defender**, not the attacker, with the attacker as its anti-grind opponent. See [flow-31](flow-31-progression-award.md) for the rule table, the chance/decay math, and the RNG draw contract.

---

## C. Offensive ability opens combat

**Trigger.** Player uses `cast <offensive-spell> <mob>` or a skill verb with an explicit target while not in combat.

```mermaid
sequenceDiagram
    participant Cmd as CastCommand / SkillInvocationCommand
    participant P as AbilityInvocationPipeline
    participant ESS as IEntityStateService
    participant RC as IRoomContentsSystem
    participant CS as ICombatSystem
    participant AS as IAbilitySystem
    participant Bus as IEventBus

    Cmd->>P: InvokeAsync(actorId, abilityId, def, TargetSpec("goblin"), output, context)
    P->>RC: TryFindMob(actorId, room, spec) → goblinId
    P->>ESS: IsInState(actorId, InCombat) → false
    P->>CS: CanBeAttacked(goblinId) [Gate A]
    alt Untargetable
        P-->>Player: "X is protected and cannot be attacked." [return]
    end
    P->>ESS: TryEnterState(actorId, InCombat)
    P->>ESS: TryEnterState(goblinId, InCombat)
    P->>CS: StartCombat(actorId, goblinId)
    P->>Bus: CombatStartedEvent(actor, goblin, room)
    P->>AS: Activate(actorId, abilityId, goblinId, resolveOffensiveExternally:true)
    AS-->>P: Activated, OffensivePower=N
    P->>Bus: AbilityActivatedEvent(actor, abilityId, goblin, IsOffensive=true)
    P->>CS: ResolveAbilityStrike(actor, goblin, N)
    CS-->>P: CombatRoundResult
    P->>Bus: AbilityStrikeResolvedEvent(actor, goblin, room, result, abilityId, "goblin")
```

**Steps.**

1. `CastCommand` / `SkillInvocationCommand` delegates to `AbilityInvocationPipeline`.
2. Explicit target → a `TargetSpec` (`cast <spell> 2.goblin` binds it through the schema; a bare skill verb's raw tail goes through `TargetSpec.Parse`, so `kick 2.goblin` works) → `IRoomContentsSystem.TryFindMob` resolves the Nth mob in room-view order ([Targeting](../../features/commands/command-framework.md#targeting)). No match → "You don't see that here." An untargetable pick is refused at Gate A, never skipped.
3. `IAbilitySystem.IsOffensive(abilityId)` → true + actor not `InCombat` → combat-entry path:
   - `ICombatSystem.CanBeAttacked(goblinId)` (**Gate A — protection check**): if the target carries `ProtectionFlags.Untargetable`, write "X is protected and cannot be attacked." and return — no cost spent, no `TryEnterState`, no `StartCombat`, no `CombatStartedEvent`.
   - `TryEnterState(actorId, InCombat)` — blocked → write `failReason`, abort (no cost spent, INV-5).
   - `TryEnterState(goblinId, InCombat)` — mobs never reject; logs warning if they do.
   - `ICombatSystem.StartCombat(actorId, goblinId)` — attaches `CombatStateComponent`.
   - Publish `CombatStartedEvent` → `CombatHandler` renders "You attack goblin!".
4. `Activate(actorId, abilityId, goblinId, resolveOffensiveExternally: true)` — validates, spends costs, skips raw damage effect, returns `OffensivePower`.
5. Publish `AbilityActivatedEvent` (`IsOffensive = true`).
6. `ResolveAbilityStrike(actorId, goblinId, OffensivePower)` — defense-mitigated damage applied.
7. Publish `AbilityStrikeResolvedEvent`. `AbilityStrikeHandler` renders the fused strike narrative (no `CombatRoundEvent`) + conditional `CombatEndedEvent` (reuses slice-10 death path). Subsequent heartbeat ticks drive standard melee via `CombatTickHandler`.

**Invariants.** Combat entry happens before `Activate` — if the actor's `TryEnterState` fails, the pipeline aborts without spending costs or setting a cooldown.

---

## Cross-references

- [`Core/Modules/Abilities/Systems/AbilitySystem.cs`](../../../Core/Modules/Abilities/Systems/AbilitySystem.cs)
- [`Core/Modules/Abilities/Commands/AbilityInvocationPipeline.cs`](../../../Core/Modules/Abilities/Commands/AbilityInvocationPipeline.cs)
- [`Core/Modules/Abilities/Commands/CastCommand.cs`](../../../Core/Modules/Abilities/Commands/CastCommand.cs)
- [`Core/Modules/Abilities/Commands/SkillInvocationCommand.cs`](../../../Core/Modules/Abilities/Commands/SkillInvocationCommand.cs)
- [`Core/Modules/Abilities/Commands/UseAbilityCommand.cs`](../../../Core/Modules/Abilities/Commands/UseAbilityCommand.cs)
- [`Core/Modules/Abilities/AbilityVerbResolver.cs`](../../../Core/Modules/Abilities/AbilityVerbResolver.cs)
- [Flow 16](flow-16-heartbeat-tick.md) — heartbeat trigger (for `AbilityCooldownTickHandler`)
- [Flow 17](flow-17-kill-mob-combat-initiation.md) — `kill` opens combat without an opening strike
- [Flow 21](flow-21-effect-tick.md) — effect tick (downstream consumer of applied effects)
- [Flow 31](flow-31-progression-award.md) — the advancement branch off `AbilityActivatedEvent` (ability-use XP) and off the strike events (damage-taken XP)
