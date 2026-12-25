---
name: add-event
description: Use when adding a new event type to the event bus. Covers naming (past tense, specific), payload shape (thin vs enriched), where to publish, and who subscribes. Invoke when the user asks to add an event, fire a signal, or wire up a cross-cutting notification.
---

# Add an Event

Events are past-tense facts published to the event bus. Handlers subscribe by priority and react. Systems *never* publish events — only Initiators (commands, scheduled ticks) and Handlers do.

Authoritative rules: [docs/architecture/03-events.md](../../../docs/architecture/03-events.md) · pitfalls: [docs/architecture/04-pitfalls.md](../../../docs/architecture/04-pitfalls.md) · comments: [Code comments](../../../docs/architecture/09-documentation.md#code-comments).

## Naming rules

- **Past tense, specific**: `PlayerDiedEvent`, `ItemEquippedEvent`, `MobMovedEvent`.
- **Avoid gerunds and futures**: no `DamageApplyingEvent`, no `WillDieEvent`.
- **Domain-typed actor in name when ambiguous**: `PlayerDeathEvent` + `MobDeathEvent` instead of a shared `DeathEvent` when handlers care which.

## Payload shape — thin vs enriched

**Thin** (default): just IDs and the minimal fact.
```csharp
public record ItemEquippedEvent(uint PlayerId, uint ItemId, ItemSlot Slot) : IEvent;
```

**Enriched**: only when multiple handlers would otherwise re-fetch the same data.
```csharp
public record PlayerDeathEvent(uint PlayerId, uint DeathRoomId, DamageKind FinalBlow) : IEvent;
```
Rule: "enrich" means capture **state at publish time that subscribers can't reconstruct later** (like the death location before respawn moves the player). Don't enrich with convenience lookups.

## Steps

1. Pick the module that owns the event: `Core/Modules/<Feature>/Events/<X>Event.cs`.
2. Name past-tense, specific.
3. Thin payload by default; enrich only for state that changes before handlers run.
4. The **publishing Initiator or Handler** (not a service/system) calls `eventBus.Publish(new XEvent(...))`. Initiators (commands, scheduled ticks) publish when the event is a direct consequence of their action; Handlers publish when the event is a downstream reaction to a prior event.
5. Register each subscribing handler's **type** via its feature's `AddXModule(IServiceCollection)` extension, then **subscribe** it to this event with its priority in the central event-handler wiring, `CompositionRoot.SubscribeGameplayHandlers` in `Server/CompositionRoot.Subscriptions.cs` (`bus.Subscribe<XEvent>(services.GetRequiredService<Handler>())`; the bus reads the handler's own `Priority`) — the bus is wired once per gameplay composition there (the telnet host and every playtest world), not in the module extension. `CompositionGuardTests` fails if a registered handler is left unsubscribed. **Exception:** a playtest-only observer subscribes in `CompositionRoot.SubscribePlaytestObservers` instead — see the playtest-only observer note in the `add-handler` skill.
6. Add the event to [docs/architecture/03-events.md](../../../docs/architecture/03-events.md) under its category (combat, movement, inventory, etc.).
7. If a use case now produces this event, update its "Events fired" section in `docs/implementation-plans/<relevant>.md`.

## Common mistakes

- **Service/system publishing an event.** Systems return results; the Initiator (command or scheduled tick) or Handler that called the system publishes.
- **Logic in an event handler that belongs in a system.** Handlers call systems; systems compute. Keep handlers thin.
- **Over-enriched payloads.** If three handlers each read `player.Name` from the event payload, that's fine. If the payload carries the entire player snapshot, redesign.
- **Missing order intent.** If handler B needs B's effect to happen after handler A's, set priorities. Handlers of equal priority run in subscription order (INV-7): an order gameplay relies on within one tier needs a composition test, and an order across tiers uses `Priority`.

See [docs/architecture/04-pitfalls.md](../../../docs/architecture/04-pitfalls.md) for worked anti-patterns.
