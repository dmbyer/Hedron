# Flow 16 — Heartbeat tick

> [Back to flows index](README.md). **Trigger:** `PeriodicTimer.WaitForNextTickAsync` in `HeartbeatBackgroundService` (interval from `HeartbeatOptions`: `Heartbeat:IntervalMs`, default 2000 ms). A playtest world has a second publisher, `PlaytestTickDriver`, once per `StepAsync` ([playtest world](../../features/playtest/playtest-world.md)).

## Summary

`HeartbeatBackgroundService` increments a monotonic tick counter and posts one game loop item, which captures the timestamp and elapsed duration and publishes `HeartbeatTickEvent` to `IEventBus`. No game logic lives in the service itself — all processing is in subscribed handlers. Priority-20 handlers run effect ticks, ability cooldown decrements, combat rounds, baseline regeneration, bleed-out, and shop restock and expiry. `PoolReconcileTickHandler` (p=30) then writes any pool current above its effective cap back down. `OutputFlushTickHandler` (p=85) runs last among output-producing subscribers, drains all session buffers accumulated during the tick, and appends one prompt per session. `SpawnSystem` (p=95) then fills spawn slots that are due.

```mermaid
sequenceDiagram
    participant HBS as HeartbeatBackgroundService
    participant Loop as GameLoop
    participant Bus as IEventBus
    participant D20 as p=20 tick handlers (Effect, AbilityCooldown, Combat, Regeneration, Death, Shop)
    participant PRTH as PoolReconcileTickHandler (p=30)
    participant OFTH as OutputFlushTickHandler (p=85)
    participant SS as SpawnSystem (p=95)

    HBS->>Loop: post "heartbeat" (awaited)
    Loop->>Bus: PublishAsync(HeartbeatTickEvent{TickId, Timestamp, Elapsed})
    Note over Bus,D20: equal priority runs in subscription order: effects → cooldowns → combat → regen
    Bus->>D20: effect tick (effects) · cooldowns · combat rounds (Flow 17) · regen · bleed-out · shops
    Bus->>PRTH: ReconcileAllPools → stored current above effective cap written down
    Bus->>OFTH: FlushAllPendingAsync → drain buffers + append prompt per session
    Bus->>SS: due respawns
```

## Steps

1. **Tick.** `HeartbeatBackgroundService` increments its tick id and posts one item to the game loop. The item captures `DateTimeOffset.UtcNow`, computes `Elapsed`, and publishes `HeartbeatTickEvent`. Uncaught handler exceptions are caught and logged; the loop continues. In a playtest world `PlaytestTickDriver` publishes instead, after dispatching the step's queued bot lines: it advances the world's `SteppedClock` by the interval, so `Elapsed` is exactly the interval and `Timestamp` is stepped game time, and applies the same catch-and-log (counted as `TickFaults`). Handler order is unchanged.
2. **Effect tick.** `EffectTickHandler` (p=20) advances `Timed`/`Periodic` effects and publishes `EffectExpiredEvent` per expiry. See [effect system](../../features/effects/effect-system.md).
3. **Cooldowns.** `AbilityCooldownTickHandler` (p=20) decrements per-ability cooldown timers via `IAbilitySystem.AdvanceCooldowns`.
4. **Combat tick.** `CombatTickHandler` (p=20) runs combat round processing. See [Flow 17](flow-17-kill-mob-combat-initiation.md).
5. **Regeneration.** `RegenerationTickHandler` (p=20) applies baseline resource regen to all out-of-combat entities via `IRegenerationSystem.ApplyTickRegen`.
5b. **Bleed-out.** `DeathTickHandler` (p=20) bleeds every incapacitated entity by `Death:BleedPerTick` and evaluates the death threshold. See [death system](../../features/combat/death-system.md).
5c. **Shops.** `ShopRestockTickHandler` and `ShopExpiryTickHandler` (both p=20) restock shop inventory and expire buy-back entries.
6. **Pool reconcile.** `PoolReconcileTickHandler` (p=30) calls `IAttributeSystem.ReconcileAllPools()`: any pool whose stored current exceeds its effective cap (a `<Pool>Max` buff expired in step 2, gear came off, a passive was lost) is written down to the cap. Reads were already clamped, so this keeps stored overflow from outliving the tick. Publishes nothing; never consults death (the cap is ≥ 1).
7. **Output flush.** `OutputFlushTickHandler` (p=85) calls `ISessionBufferRegistry.FlushAllPendingAsync`: for each session with pending output, drains the buffer, formats and sends messages, then appends one prompt reflecting post-tick state.
8. **Respawns.** `SpawnSystem` (p=95) checks spawn slots for due respawns. See [death system](../../features/combat/death-system.md).

**Order within priority 20.** Steps 2–5c share priority 20. They run in subscription order (`CompositionRoot.Subscriptions.cs`), which `EventBus` guarantees for handlers of equal priority (INV-7). Gameplay relies on effects → cooldowns → combat → regeneration; `CompositionGuardTests` covers it.

**Overrun.** The service awaits each item before waiting for the next timer tick, so ticks never pile up in the loop's queue. A tick slower than `IntervalMs` is followed by the next one as soon as it ends, behind whatever was posted meanwhile.

## Where to look

- [`Server/HeartbeatBackgroundService.cs`](../../../Server/HeartbeatBackgroundService.cs) — tick loop
- [`Core/Modules/Playtest/PlaytestTickDriver.cs`](../../../Core/Modules/Playtest/PlaytestTickDriver.cs) — the stepped second publisher
- [`Core/Modules/Time/Events/HeartbeatTickEvent.cs`](../../../Core/Modules/Time/Events/HeartbeatTickEvent.cs) — event payload
- [`Core/Handlers/OutputFlushTickHandler.cs`](../../../Core/Handlers/OutputFlushTickHandler.cs) — tick-end flush
- [`Core/Output/ISessionBufferRegistry.cs`](../../../Core/Output/ISessionBufferRegistry.cs) — session buffer registry
- [`Core/Modules/Abilities/Handlers/AbilityCooldownTickHandler.cs`](../../../Core/Modules/Abilities/Handlers/AbilityCooldownTickHandler.cs) — cooldown decrement
- [`Core/Modules/Regeneration/Handlers/RegenerationTickHandler.cs`](../../../Core/Modules/Regeneration/Handlers/RegenerationTickHandler.cs) — regen sweep
- [`Core/Modules/Death/Handlers/DeathTickHandler.cs`](../../../Core/Modules/Death/Handlers/DeathTickHandler.cs) — bleed-out
- [`Core/Modules/Attributes/Handlers/PoolReconcileTickHandler.cs`](../../../Core/Modules/Attributes/Handlers/PoolReconcileTickHandler.cs) — pool clamp write-back
- [`docs/features/world/world.md`](../../features/world/world.md) — time system · [`docs/features/output/output.md`](../../features/output/output.md) — output batching
