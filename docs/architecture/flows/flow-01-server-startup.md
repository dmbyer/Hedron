# Flow 1 — Server startup

> [Back to flows index](README.md). **Trigger:** process start (`dotnet run --project Server`).

## Summary

The generic host registers DI singletons, builds the container (wiring handler subscriptions), then drives hosted services to completion in registration order so a connection cannot land in a half-built world. Constructing the hosted-service set forces eager resolution of `IBalanceStandardsRegistry` (via `RegistryValidationBootstrap`'s constructor): the store loads the balance-standards file (or compiled defaults if absent), fails boot fast on structural violations, and logs one warning per mirror-drifted field — before any hosted service's `StartAsync` runs. `PersistenceBootstrap` hydrates player/account entities from SQLite and publishes `EntityHydratedEvent` per entity, then `WorldLoadedEvent`. `WorldContentBootstrap` re-scans the content directory, registers templates, spawns missing world entities, links exits, places mobs and items, resolves the starting room (`world.yaml` → config → void → least room), runs the content reload participants (help topics rebuild their engine + world snapshot) and logs their diagnostics, and publishes `WorldContentReadyEvent`; `CharacterHydrationHandler` uses that event to resolve player locations to live room ids. `RegistryValidationBootstrap` sweeps ability/effect/aspect refs and throws on any error (fail-fast, INV-10). Finally, `GameLoop`, `PersistenceFlushTimer`, `TelnetServer`, and `HeartbeatBackgroundService` start in that order.

```mermaid
sequenceDiagram
    participant Host as Generic Host
    participant BSR as IBalanceStandardsRegistry
    participant PB as PersistenceBootstrap
    participant Bus as IEventBus
    participant WCB as WorldContentBootstrap
    participant WCL as WorldContentLoader
    participant Parts as IContentReloadParticipant(s)
    participant Spawn as SpawnSystem
    participant RVB as RegistryValidationBootstrap
    participant TS as TelnetServer

    Host->>Host: construct hosted services (forces DI resolution)
    Host->>BSR: IBalanceStandardsStore.Load() (fail-fast + drift warnings)
    Host->>PB: StartAsync → LoadAllAsync (SQLite hydration)
    PB->>Bus: EntityHydratedEvent × N, then WorldLoadedEvent
    Host->>WCB: StartAsync → LoadAndSpawnAsync
    Note over WCL: staged corpus read — any shape error → ContentLoadException → host start fails
    Note over WCL: register templates → spawn areas/rooms → link → ResolveStartingRoom
    WCL->>Parts: RebuildAsync (help topics) → diagnostics logged (warn-only)
    WCB->>Bus: WorldContentReadyEvent
    Bus->>Spawn: State (10): fill every room rule's slots (mobs, found items)
    Note over Bus: Domain (20): ShopkeeperSpawnHandler seeds rule-placed shops · CharacterHydrationHandler resolves player locations
    Host->>RVB: StartAsync → registry sweep (fail-fast)
    Host->>Host: GameLoop + PersistenceFlushTimer start
    Host->>TS: StartAsync → listener opens
    Note over Host: HeartbeatBackgroundService starts after TS
```

## Steps

1. **DI registration & build.** `Program.Main` configures all singletons (`CompositionRoot.Register`) and hosted services (`AddGameplayHostedServices`, which composes `AddWorldBootstrapHostedServices` — persistence → content → registry validation — then the game loop, flush timer, listener and heartbeat); after `Build()` and before `RunAsync()` it calls `CompositionRoot.SubscribeGameplayHandlers`, the one subscription home every gameplay composition shares (the playtest world composer calls the same three pieces; see [playtest](../../features/playtest/playtest.md)).
2. **Balance standards composition.** The generic host constructs every registered `IHostedService` before calling any of their `StartAsync` methods; `RegistryValidationBootstrap`'s constructor depends on `IBalanceStandardsRegistry`, so this is the point that forces its singleton factory to run: `IBalanceStandardsStore.Load()` reads `Balance:StandardsPath` (default `data/balance/standards.yaml`), falls back to compiled defaults if absent, throws on structural violation (fail-fast), and returns one warning per mirror-drifted field or unknown ability-kit id — logged here, never silently absorbed. `PowerBudgetTunables` and `IPowerBudgetSystem` are then composed from the loaded registry. Applies to both hosts (`Server` and `Hedron.Web`), since `RegistryValidationBootstrap` is registered by both `AddGameplayHostedServices` and `AddContentBootstrapHostedServices`.
3. **Hydration.** `PersistenceBootstrap` calls `PersistenceSystem.LoadAllAsync` — reads SQLite, restores `[Persistent]` components on each entity (no events during hydration), then publishes `EntityHydratedEvent` per entity and `WorldLoadedEvent` when complete. Handlers on `EntityHydratedEvent` must not query other entities; cross-entity startup work belongs on `WorldLoadedEvent`.
4. **World content.** `WorldContentBootstrap` calls `WorldContentLoader.LoadAndSpawnAsync`: a **staged read** deserializes every content file first; if any raised a `ContentShapeException` (a legacy spawn key, a malformed spawn rule, or a malformed or partial area `designation`) it throws `ContentLoadException` listing every offending file — nothing is registered, `WorldContentBootstrap` logs the report critical and rethrows, and **the host does not start** (same on the web host). On a clean read it registers area/room/item/mob templates, spawns every **area and room** with no live counterpart (never mobs/items), links room exits and areas, then `ResolveStartingRoom()` reads the optional root `world.yaml` (read, but not a template kind) and resolves manifest → `World:StartingRoomBlueprintId` → `room.void` → ordinal-least room over the live room set, publishing one `ResolvedStartingRoom` snapshot to `WorldConfiguration.StartingRoom`. Last, the loader runs every `IContentReloadParticipant` in registration order (today: help topics, which read `content/help/` and `<content>/help/`, validate, and publish a new topic snapshot) and logs their diagnostics as one block — the boot report; a participant never fails startup. `WorldContentBootstrap` then publishes `WorldContentReadyEvent`. **Spawn fill:** `SpawnSystem` (State 10) builds its rule-keyed tracker and immediately spawns every rule's `Count` instances into their rooms (with `LocationComponent { RoomEntityId, RoomBlueprintId }`); `ShopkeeperSpawnHandler` (Domain 20) then seeds the rule-placed shopkeepers. World entities carry no `PersistentEntity` — they are never written to SQLite.
5. **Character location resolution.** `CharacterHydrationHandler` (on `WorldContentReadyEvent`) resolves each persistent character's `RoomBlueprintId` to a live `RoomEntityId`, resetting unknowns to the resolved starting room (one snapshot read for both ids), and attaches missing migration components.
6. **Registry validation.** `RegistryValidationBootstrap` asserts ability→effect/aspect refs and `AspectComposition` sums; throws with a full error report on any failure. Warn-not-error findings are logged and never fail boot: coordinate collisions, spawn rules naming an unknown template, and **out-of-designation placements** (`AreaPlacementCheck` over the registry; see [area designation](../../features/world/area-model.md#area-designation)). `reload` does not re-run this step.
7. **Loop, listener and heartbeat open.** `GameLoop` starts, `PersistenceFlushTimer` arms, then `TelnetServer` opens the TCP listener, then `HeartbeatBackgroundService` arms — this ordering guarantees the world is fully assembled before any connection or tick can land.
8. **Shutdown.** Services stop in reverse order. The heartbeat stops waiting on its tick at once; `TelnetServer` closes the listener and waits up to 5 seconds for every session to leave the world; the flush timer stops; `GameLoop` finishes accepted items, waiting up to 5 seconds (then logs an error and faults what remains). Last, `PersistenceBootstrap.StopAsync` calls `PersistenceSystem.FlushAllAsync` — a full sweep of all persistent entities — after the last world change.

## Where to look

- [`Server/Program.cs`](../../../Server/Program.cs) — host build; calls `SubscribeGameplayHandlers`
- [`Server/CompositionRoot.cs`](../../../Server/CompositionRoot.cs) — DI registration and hosted-service ordering (`AddWorldBootstrapHostedServices`)
- [`Server/CompositionRoot.Subscriptions.cs`](../../../Server/CompositionRoot.Subscriptions.cs) — every gameplay subscription
- [`Server/PersistenceBootstrap.cs`](../../../Server/PersistenceBootstrap.cs) — hydration and shutdown flush
- [`Server/GameLoop/GameLoop.cs`](../../../Server/GameLoop/GameLoop.cs) — the single writer of the live world
- [`Server/Sessions/TelnetServer.cs`](../../../Server/Sessions/TelnetServer.cs) — TCP listener
- [`Core/Modules/BalanceInspection/Standards/BalanceStandardsStore.cs`](../../../Core/Modules/BalanceInspection/Standards/BalanceStandardsStore.cs) — standards load/validate; [`BalanceInspectionModule.cs`](../../../Core/Modules/BalanceInspection/BalanceInspectionModule.cs) — the load-once factory + warning logging
- [`docs/architecture/05-configuration.md`](../05-configuration.md) — startup-relevant config keys
- [`docs/architecture/06-persistence.md`](../06-persistence.md) — persistence model
- [`docs/features/world/world.md`](../../features/world/world.md) — world content loading
- [Flow 4](flow-04-persistence-flush-cycle.md) — periodic flush detail · [Flow 16](flow-16-heartbeat-tick.md) — heartbeat detail
