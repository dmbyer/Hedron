---
name: add-handler
description: Use when adding a new handler or splitting an existing one. Covers responsibilities (orchestration only), priority choice, subscription registration, and the rule that handlers call systems and publish events but never contain domain logic. Invoke when the user asks to add a handler, route an event, or orchestrate a new flow.
---

# Add a Handler

A handler orchestrates. It turns an input (command, event) into calls on domain systems and publishes events. It does **not** contain gameplay rules — those live in systems.

Authoritative rules: [docs/architecture/01-layers.md](../../../docs/architecture/01-layers.md), [docs/architecture/03-events.md](../../../docs/architecture/03-events.md) · catalog: [docs/reference/handlers.md](../../../docs/reference/handlers.md) · comments: [Code comments](../../../docs/architecture/09-documentation.md#code-comments).

## Handler shape

```csharp
public class FooHandler : IEventHandler<BarEvent>
{
    private readonly IFooSystem _foo;
    private readonly IEventBus _bus;

    public FooHandler(IFooSystem foo, IEventBus bus) { _foo = foo; _bus = bus; }

    public void Handle(BarEvent e)
    {
        var result = _foo.Do(e.SubjectId);
        if (result.Success) _bus.Publish(new FooHappenedEvent(e.SubjectId));
    }
}
```

Key properties:
- Dependencies injected; no static singletons.
- One input method; no cross-feature orchestration in one handler.
- Returns void (handlers are fire-and-forget).

## Picking a priority

Use the named tiers in `Core/Events/HandlerPriority.cs`: `State` (10), `Domain` (20), `Notification` (80), `OutputFlush` (85), `Persistence` (90), `Ai` (95). The rule (including when a between-tier value is legitimate) lives in [docs/architecture/03-events.md](../../../docs/architecture/03-events.md#intra-event-tie-breaking--handler-priority).

- **Lower priority = runs earlier.**
- State-mutating handlers (combat state changes, inventory moves) should run before notification handlers.
- Handlers of equal priority run in subscription order (INV-7). If gameplay relies on that order, add a composition test; across tiers, use `Priority`.

In short: a between-tier `HandlerPriority.X + n` only for a no-observer mechanical follow-up of tier X (precedent `PoolReconcileTickHandler`, `Domain + 10`); otherwise split into a phased event, and never use an arbitrary literal (like 37).

## Steps

1. File location: `Core/Modules/<Feature>/Handlers/<X>Handler.cs`.
2. Register the handler **type** in DI via the feature's `AddXModule(IServiceCollection)` extension (e.g. `Core/Modules/<Feature>/<Feature>Module.cs`). Then **subscribe** it to its event in the central event-handler wiring, `CompositionRoot.SubscribeGameplayHandlers` (`Server/CompositionRoot.Subscriptions.cs`) — `bus.Subscribe<Event>(services.GetRequiredService<XHandler>())` (the bus reads the handler's own `Priority`) — alongside the other handler subscriptions, **not** in the module extension. (The bus is wired once per gameplay composition — the telnet host and every playtest world — by that one method; `CompositionRoot.Register` owns the pure DI registrations every host shares, and `Hedron.Web` subscribes nothing. `CompositionGuardTests` fails if a registered handler is left unsubscribed.)
3. Inject only the systems you actually need.
4. **Narration handlers:** a line whose facts a bot or structured client must branch on (who did what to whom, an amount, a kind) is a `NarrationMessage` subclass carrying those facts as typed properties plus the unchanged `Text` and a `NarrationPerspective` — not a `PlainMessage` (the output structuring ratchet, [`output.md`](../../../docs/features/output/output.md#surfaces)); telnet renders it byte-identically. Every public property is player-visible or `[property: JsonIgnore]`, never an `*EntityId` (the agent formatter serializes them all; guarded by `AgentOutputCoverageTests`; INV-32). A witnessed act with a recipient is narrated from up to three viewpoints: `Self` to the actor, `Target` to a player recipient, and `Others` to everyone else, excluding both. Never send one second-person line to the whole room; the precedent is `CombatHandler`'s round lines ([perspective](../../../docs/design/output-standards.md#perspective)).
5. If this handler is the orchestrator for a use case, update the implementation-plan file's "Systems / handlers" section.

### Playtest-only observers

A handler that **measures but must never run in the live host** (today: `PlaytestRecorder`) is a playtest-only observer:

- register it through `PlaytestWorldFactory`'s overrides, never in `CompositionRoot.Register`, `SubscribeGameplayHandlers` or any `Add<Feature>Module`;
- subscribe it in `CompositionRoot.SubscribePlaytestObservers` (called only when the recorder is registered, i.e. in playtest worlds) at `HandlerPriority.Ai`, so it sees every gameplay handler's effects on the same event;
- add its events to G3's expected set (`PlaytestWorldCompositionTests.Playtest_world_subscriptions_equal_live_plus_observers`);
- stamp facts with the step tick (`IPlaytestTickSource`), never the event's `OccurredAt`/`EventId` (guard G2).

Worked example: `MobConsideredEvent` has no live subscriber; the recorder's subscription is the only one, and exists in playtest worlds alone.

## Persistence from a handler

**Handlers never call `IPersistenceSystem` directly.** Persistence lifecycle is owned by `EntityService`:

- **State mutations** (HP changes, movement, inventory, stat changes, effect ticks, crop growth): do nothing. The `PersistenceFlushTimer` performs a full sweep of all `PersistentEntity`-carrying entities on each cycle. No handler involvement required.
- **Entity destruction**: call `EntityService.DestroyEntity(entityId)`. SQLite cleanup is automatic. No separate delete call.

Caller-initiated `SaveEntityAsync` is permitted only at **three** lifecycle boundaries (INV-22): (1) the **account/character creation** path (`SessionEntry.CreateCharacterAsync`, shared by the telnet `LoginFlow` and playtest bots), called once after `AddComponent<PersistentEntity>` to make the new entity ID durable; (2) an **admin boundary save** — an admin-gated mutation command (e.g. `setplayer`, `setrespawn`) that saves once after mutating an already-persistent entity, paired with an audit event; and (3) a **session-end force-save** — a player logout/disconnect/`quit` saving the player as they leave. A handler never calls `SaveEntityAsync` for a runtime gameplay mutation — the **only** legitimate handler save site is the session-end/disconnect handler (`PlayerSessionHandler`); categories (1) and (2) live in commands/initiators. Admin content creation (`dig`, `mkitem`, `mkmob`, etc.) does **not** call `SaveEntityAsync` — the YAML file written by the command is the room/mob/item's sole durable state. World content carries no `PersistentEntity`.

See INV-22 and [docs/architecture/06-persistence.md](../../../docs/architecture/06-persistence.md).

## Don't

- **Don't put domain logic in a handler.** If a rule like "armor reduces damage by X" lives in a handler, move it into the relevant system.
- **Don't create a "god handler"** that handles many unrelated events. Split along feature lines.
- **Don't call other handlers directly.** Publish events instead — that's what the bus is for.
- **Don't skip the event bus** even for "obvious" reactions ("just call the notification code directly"). Every cross-feature effect goes through the bus.

See the god-handler anti-pattern in [docs/architecture/04-pitfalls.md](../../../docs/architecture/04-pitfalls.md).
