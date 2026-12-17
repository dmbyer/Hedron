# Items journey (pickup · drop · inventory)

> Source: [../../features/items/items.md](../../features/items/items.md)

[Back to flows index](README.md)

## Pickup (`get <item>`)

**Trigger.** Player sends `get <item>`.

```mermaid
sequenceDiagram
    participant Client
    participant CD as CommandDispatcher
    participant Cmd as GetCommand
    participant IS as IItemSystem
    participant Bus as IEventBus
    participant ICH as ItemContextHandler (Domain 20)
    participant SS as SpawnSystem (Domain 20)
    participant IIH as ItemInteractionHandler (Notification 80)

    Client->>CD: "get 2.sword"
    CD->>Cmd: ExecuteAsync — parser binds TargetSpec(sword, 2)
    Cmd->>IS: TryFindItemInRoom(playerId, roomId, spec) — room view order, Nth match
    IS-->>Cmd: itemEntityId
    Cmd->>IS: MoveToInventory(itemEntityId, playerEntityId)
    Cmd->>Bus: Publish(ItemPickedUpEvent)
    Bus->>ICH: AddComponent PersistentEntity → item enters flush pool
    Bus->>SS: vacate the item's rule slot; RespawnAt = now + rule delay
    Bus->>IIH: broadcast pickup messages
```

**Steps.**

1. `CommandDispatcher` routes `get` to `GetCommand` (no privilege requirement).
2. The parser binds the `item` argument as a `TargetSpec` (`sword` = the first match, `2.sword` = the second); no resolver runs.
3. `IItemSystem.TryFindItemInRoom(player, room, spec)` selects over the player's view of the room (`IRoomContentsSystem`: perceived items in entity-id order, the order the room view lists them; a stack counts each instance). Miss → "You don't see that here." [Targeting](../../features/commands/command-framework.md#targeting).
4. `IItemSystem.MoveToInventory` — removes `LocationComponent`, clears `BlueprintComponent` (INV-21), appends to `InventoryComponent.ItemEntityIds`.
5. Publishes `ItemPickedUpEvent`.
6. `ItemContextHandler` (priority 20) adds `PersistentEntity` to the item — it enters the flush pool and survives restarts.
7. `SpawnSystem` (priority 20) vacates the item's **rule slot** `(room, rule id, ordinal)` if the item was a rule-spawned world item, with `RespawnAt = now + rule delay`; a later heartbeat spawns a fresh found item into the room (R12). A player-owned or detached item is not tracked, so its pickup schedules nothing.
8. `ItemInteractionHandler` (priority 80) broadcasts pickup messages to the room (`ItemNarrationMessage`, `PickedUp`, `Others` then `Self`). `get`'s refusals are `CommandRefusalMessage` (`NoLocation`, `MissingArgument`, `TargetNotFound`).

---

## Drop (`drop <item>`)

**Trigger.** Player sends `drop <item>`.

```mermaid
sequenceDiagram
    participant Client
    participant CD as CommandDispatcher
    participant Cmd as DropCommand
    participant IS as IItemSystem
    participant Bus as IEventBus
    participant ICH as ItemContextHandler (Domain 20)
    participant IIH as ItemInteractionHandler (Notification 80)

    Client->>CD: "drop 2.sword"
    CD->>Cmd: ExecuteAsync — parser binds TargetSpec(sword, 2)
    Cmd->>IS: TryFindItemInInventory(playerId, playerId, spec) — carried order
    IS-->>Cmd: itemEntityId
    Cmd->>IS: DropToRoom(itemEntityId, playerEntityId, roomEntityId)
    Cmd->>Bus: Publish(ItemDroppedEvent)
    Bus->>ICH: RemoveComponent PersistentEntity → item leaves flush pool
    Bus->>IIH: broadcast drop messages
```

**Steps.**

1. The parser binds the `item` argument as a `TargetSpec`; no resolver runs.
2. `IItemSystem.TryFindItemInInventory(player, player, spec)` selects over the expanded inventory rows — the order `inventory` lists them. Not found → "You aren't carrying that."
3. `IItemSystem.DropToRoom` — removes item id from `InventoryComponent`, attaches `LocationComponent { RoomEntityId }`.
4. Publishes `ItemDroppedEvent`. Saves player entity only — item is *not* saved (drop-and-vanish policy).
5. `ItemContextHandler` (priority 20) removes `PersistentEntity` — item leaves flush pool and vanishes on restart.
6. `ItemInteractionHandler` (priority 80) broadcasts drop messages (`ItemNarrationMessage`, `Dropped`).

> **Also drives shop trade.** `ItemContextHandler` additionally subscribes to `ItemBoughtEvent` / `ItemSoldEvent` (slice 12c) and applies the same persistence-pool transition for buying/selling: buy → add `PersistentEntity` (**keep** `BlueprintComponent` per INV-21) + clear `ShopStockComponent`; sell → remove `PersistentEntity`. See the [Shopping journey (flow-30)](flow-30-shopping.md). Reusing this one handler (rather than overloading pickup/drop, whose payload carries a *room*, not a shop) keeps the pool-transition logic in a single home (INV-19).

---

## Inventory display (`inventory`)

**Trigger.** Player sends `inventory`, `inv`, or `i`.

```mermaid
sequenceDiagram
    participant Client
    participant CD as CommandDispatcher
    participant Cmd as InventoryCommand
    participant IS as IItemSystem

    Client->>CD: "inv"
    CD->>Cmd: ExecuteAsync
    Cmd->>IS: GetInventoryRows(playerId, playerId)
    alt empty
        Cmd-->>Client: "You are carrying nothing."
    else non-empty
        Cmd-->>Client: InventoryListMessage([ListingRow(name, count)])
    end
```

**Steps.**

1. `IItemSystem.GetInventoryRows` reads `InventoryComponent.ItemEntityIds` in list order, filters through `IPerceptionSystem`, and stacks copies of one blueprint and name into `StackRow`s at the first copy's position.
2. Empty → "You are carrying nothing." Otherwise maps each row to `ListingRow(ItemDataComponent.Name, Count)` and writes `InventoryListMessage` (telnet: `(x2) a rusty sword`). No events fired.

---

**Cross-references.**
- [`Core/Modules/Items/Commands/GetCommand.cs`](../../../Core/Modules/Items/Commands/GetCommand.cs) · [`Core/Modules/Items/Commands/DropCommand.cs`](../../../Core/Modules/Items/Commands/DropCommand.cs) · [`Core/Modules/Items/Commands/InventoryCommand.cs`](../../../Core/Modules/Items/Commands/InventoryCommand.cs)
- [`Core/Modules/Items/Systems/ItemSystem.cs`](../../../Core/Modules/Items/Systems/ItemSystem.cs)
- [`Core/Modules/Spawn/Handlers/ItemContextHandler.cs`](../../../Core/Modules/Spawn/Handlers/ItemContextHandler.cs)
- [`Core/Modules/Items/Handlers/ItemInteractionHandler.cs`](../../../Core/Modules/Items/Handlers/ItemInteractionHandler.cs)
- [`../../features/items/item-inventory-system.md`](../../features/items/item-inventory-system.md) — system design + persistence lifecycle.
