# Items

> Physical objects in the world: picking up and dropping, carrying in inventory, and wearing/wielding as equipment. **Status:** live (slices 6, 7).

## What it is

An item is a physical object that exists on the ground in a room or in a character's inventory. A player picks up an item from the ground, carries it, drops it back to the ground, and can wear wearable items (weapons, armor) in named equipment slots on their character. Items are first-class entities — they carry `ItemDataComponent` for name/description/keywords and `ItemType` for sub-class routing.

From a player's seat: `get <item>` picks up from the room, `drop <item>` sets it back down, `inventory` (or `inv`, `i`) lists what you are carrying, `wear <item>` equips a wearable item into its declared slot(s), `remove <item>` returns a worn item to inventory, and `equipment` (or `eq`) lists all occupied slots.

## How it works

The feature composes two cooperating subsystems:

- **`IItemSystem`** — query and mutation for item entities: list items in a room or inventory (stacked inventory rows), resolve a `TargetSpec` against the room or a holder's inventory, move items between ground and inventory. Pure ECS mutations; no events.
- **`IEquipmentSystem`** — query and mutation for equipment slots: find worn items, equip (with implicit silent displacement of any existing slot occupant), remove back to inventory. Pure ECS mutations; no events.

Commands are the Initiators: they call the appropriate system, publish a past-tense event, then save the player entity. Handlers (priority 80) subscribe for broadcast fan-out only.

**Item location model.** Items on the ground carry `LocationComponent.RoomEntityId`. Items in inventory have *no* `LocationComponent` — tracked exclusively by `InventoryComponent.ItemEntityIds` on the holder. This keeps room queries clean: "items in this room" = entities with both `ItemDataComponent` and a `LocationComponent` pointing to that room.

**Drop-and-vanish persistence policy.** `DropCommand` saves only the player, not the item. The item's last persisted state has no `LocationComponent` (saved during pickup), so it appears nowhere on restart. World items are re-placed by their room spawn rule (`SpawnSystem` refills each slot at boot). If items persisting where dropped is needed, a future slice saves the item on drop. See [completed/slice-6-items-and-inventory.md](../../roadmap/completed/slice-6-items-and-inventory.md) for the full rationale.

**Targeting.** Item commands take a `TargetSpec` and resolve it through the item finders over the player's own ordered view — the room view's item order for `get`, carried order for `drop`/`wear`/`sell`, slot order for `remove` ([Targeting](../commands/command-framework.md#targeting)). A bare keyword is the first match and `2.sword` the second; an item counts once however many of its words match. Copies of one blueprint stack in `inventory` and the room view as `(x2) a rusty sword`, and ordinals count instances, so `get 2.sword` picks the second of the stack.

**Equipment — slot lifecycle.** `ItemDataComponent.WornSlots` declares the slots an item occupies (`MainHand`, `OffHand`, `Head`, `Chest`, `Feet`). `EquipItem` owns the implicit-remove loop: for each declared slot that is already occupied, it silently displaces the existing item back to inventory before placing the new one. `WearCommand` calls only `EquipItem(playerEntityId, itemEntityId)` — the per-slot iteration is the system's job (INV-8). Displacement is silent — no event fires for the displaced item, only `ItemEquippedEvent` for the new one.

**`BlueprintComponent` is an origin record.** Pickup keeps `BlueprintComponent` (INV-21) and promotes the item to persistent; the spawn slot is vacated by `ItemPickedUpEvent`. A worn item is a player-owned instance, so blueprint-keyed admin setters never touch it; `WearCommand` and `EquipmentSystem` need not handle `BlueprintComponent`.

**Item value (the price substrate).** Every item carries an intrinsic `ItemDataComponent.Value` — a non-negative base-unit Coin `long` (the `CurrencyRegistry` ladder's unit; default `0`), authored beside its other designer fields and persisted with them. Value is the single source from which every *economic price is derived* — shop buy/sell/buy-back, salvage, repair, enchanting cost — computed on read as `Value × ratio` by the consumer. **No price is ever stored**, the same discipline as derived stats: storing a price would reintroduce the "did I recompute when value changed?" bug family. `Value == 0` is the "valueless / not saleable" default (items authored before the field deserialize to 0 and are correctly non-saleable until set). Authoring mirrors `SetItemType`: `IItemBuilderSystem.SetItemValue` writes `ItemTemplate.Value` on the in-memory template **and** `ItemDataComponent.Value` on every live world instance (never a `PersistentEntity`) (so the value survives `@reload`); it is a pure setter, with non-negativity enforced at the command/editor edge. The first consumer is Shopping (slice 12c); this feature lands only the substrate.

## Systems

| System | Role |
|---|---|
| [`item-inventory-system.md`](item-inventory-system.md) | Item entity model, room/inventory query + mutation, argument resolvers, persistence lifecycle |
| [`equipment-system.md`](equipment-system.md) | Equipment slot lifecycle: worn slots, equip (implicit swap), remove, display |

## Surfaces

- **Commands** — `get <item>`, `drop <item>`, `inventory`/`inv`/`i`, `wear <item>`, `remove <item>`, `equipment`/`eq`. See [`../../reference/commands.md`](../../reference/commands.md).
- **Events** — `ItemPickedUpEvent`, `ItemDroppedEvent`, `ItemEquippedEvent`, `ItemUnequippedEvent`, `ItemCreatedByAdminEvent`, `ItemPropertySetByAdminEvent`. See [`../../reference/handlers.md`](../../reference/handlers.md).
- **Components** — `ItemDataComponent` (`[Persistent]`, name/description/keywords/type/worn-slots/stat-bonuses/value), `InventoryComponent` (`[Persistent]`, cross-cutting), `EquipmentComponent` (`[Persistent]`, cross-cutting). See [`../../reference/components.md`](../../reference/components.md).
- **Admin commands** — `mkitem [name]`, `setitem <blueprintId> <property> <value>` (properties include `value <n>` — base-unit Coin, non-negative). See [`../../reference/commands.md`](../../reference/commands.md).

## Flows

- [Items journey (pickup · drop · inventory)](../../architecture/flows/flow-09-item-pickup.md) — how `get`, `drop`, and `inventory` execute end-to-end, including persistence lifecycle and spawn slot vacancy.
- [Equipment journey (wear · remove)](../../architecture/flows/flow-13-wear-item.md) — how `wear` and `remove` move items through `EquipmentComponent.Slots`.

## Related

- [`../../architecture/checklist.md`](../../architecture/checklist.md) — INV-8 (command calls one system method), INV-14 (two-level persistence opt-in), INV-21 (blueprint/instance separation at pickup).
- [`../../roadmap/completed/slice-6-items-and-inventory.md`](../../roadmap/completed/slice-6-items-and-inventory.md) · [`../../roadmap/completed/slice-7-equipment.md`](../../roadmap/completed/slice-7-equipment.md) — as-built history and design decisions.
- **Combat stats** — worn gear contributes via `ItemDataComponent.StatBonuses` + `EquipmentEffectContributor` (the INV-24 effect seam), folded into `IStatSystem.Get(AttackPower|Defense)`; see [`equipment-system.md`](equipment-system.md#worn-gear-stat-contributions) and the `EquipmentEffectContributor` row in [`../../reference/systems.md`](../../reference/systems.md).
- **Mobs** (not yet migrated) — `EquipmentComponent` is cross-cutting; mob entities carry it without a domain dependency.
