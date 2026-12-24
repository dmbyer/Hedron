<!-- Generated; do not edit. Regenerate: python .claude/skills/manage-docs/gen_catalogs.py components -->
# Components Reference

Every `IComponent`, by folder. Persisted means the type carries `[Persistent]`; the entity must also carry `PersistentEntity` to be saved ([persistence](../architecture/06-persistence.md)). Designs not yet built are in [`components-planned.md`](components-planned.md).

## Core/ECS/Components

| Component | Persisted | Summary |
|---|---|---|
| [`AbilitiesComponent`](../../Core/ECS/Components/AbilitiesComponent.cs) | yes | — |
| [`AreaComponent`](../../Core/ECS/Components/AreaComponent.cs) | no | Author-facing metadata grouping a set of rooms. |
| [`AspectAffinitiesComponent`](../../Core/ECS/Components/AspectAffinitiesComponent.cs) | yes | Carries an entity's elemental identity/affinity and per-aspect base resistances. |
| [`AttributesComponent`](../../Core/ECS/Components/AttributesComponent.cs) | yes | — |
| [`BlueprintComponent`](../../Core/ECS/Components/BlueprintComponent.cs) | yes | Records the authored blueprint id this entity was spawned from. |
| [`CombatStateComponent`](../../Core/ECS/Components/CombatStateComponent.cs) | no | Transient combat metadata. |
| [`EffectsComponent`](../../Core/ECS/Components/EffectsComponent.cs) | yes | — |
| [`EntityStateComponent`](../../Core/ECS/Components/EntityStateComponent.cs) | no | — |
| [`EquipmentComponent`](../../Core/ECS/Components/EquipmentComponent.cs) | yes | Tracks items worn or wielded by a character, keyed by `WornSlot`. |
| [`InventoryComponent`](../../Core/ECS/Components/InventoryComponent.cs) | yes | Tracks item entities carried by a character. |
| [`ItemDataComponent`](../../Core/ECS/Components/ItemDataComponent.cs) | yes | Core data for an item entity: display name, description, keyword aliases, type classification, and optional wear slots. |
| [`LocationComponent`](../../Core/ECS/Components/LocationComponent.cs) | yes | Tracks which room entity this entity is currently inside. |
| [`MobDataComponent`](../../Core/ECS/Components/MobDataComponent.cs) | yes | — |
| [`PersistentEntity`](../../Core/ECS/Components/PersistentEntity.cs) | yes | Zero-data marker component that opts an entity into persistence. |
| [`PlayerComponent`](../../Core/ECS/Components/PlayerComponent.cs) | no | Identity and live-connection data for a player entity. |
| [`PoolsComponent`](../../Core/ECS/Components/PoolsComponent.cs) | yes | — |
| [`ProtectionComponent`](../../Core/ECS/Components/ProtectionComponent.cs) | no | Carries `ProtectionFlags` on an entity. |
| [`RespawnComponent`](../../Core/ECS/Components/RespawnComponent.cs) | yes | Stores the player's respawn location as a stable blueprint id. |
| [`RoomComponent`](../../Core/ECS/Components/RoomComponent.cs) | no | Static description and exit map for a room entity. |
| [`SpawnConfigComponent`](../../Core/ECS/Components/SpawnConfigComponent.cs) | no | Attached to room entities to declare their spawn rules. |

## Core/Modules/Account/Components

| Component | Persisted | Summary |
|---|---|---|
| [`AccountComponent`](../../Core/Modules/Account/Components/AccountComponent.cs) | yes | Durable identity for a registered account. |
| [`CharacterComponent`](../../Core/Modules/Account/Components/CharacterComponent.cs) | yes | Durable identity for a player character. |

## Core/Modules/Ascension/Components

| Component | Persisted | Summary |
|---|---|---|
| [`AscensionComponent`](../../Core/Modules/Ascension/Components/AscensionComponent.cs) | yes | Holds a player entity's character-wide Tier scalar and the ids of unlocks recorded on ascend. |

## Core/Modules/Economy/Components

| Component | Persisted | Summary |
|---|---|---|
| [`CurrencyLootComponent`](../../Core/Modules/Economy/Components/CurrencyLootComponent.cs) | no | Holds a per-`CurrencyId` loot range (min, max) for a mob entity. |
| [`WalletComponent`](../../Core/Modules/Economy/Components/WalletComponent.cs) | yes | Holds an entity's currency balances as a dictionary of base-unit `long` values, keyed by `CurrencyId`. |

## Core/Modules/Preferences/Components

| Component | Persisted | Summary |
|---|---|---|
| [`PlayerConfigurationComponent`](../../Core/Modules/Preferences/Components/PlayerConfigurationComponent.cs) | yes | A character's configurable settings. |

## Core/Modules/Progression/Components

| Component | Persisted | Summary |
|---|---|---|
| [`ProgressionComponent`](../../Core/Modules/Progression/Components/ProgressionComponent.cs) | yes | Holds an entity's per-track cumulative experience and improvement counts, keyed by `ProgressionTrack` — one vocabulary spanning score tracks (attributes/pools) and ability tracks, over a single improvement engine. |

## Core/Modules/Shopping/Components

| Component | Persisted | Summary |
|---|---|---|
| [`ShopComponent`](../../Core/Modules/Shopping/Components/ShopComponent.cs) | no | Marks a mob entity as a shopkeeper. |
| [`ShopStockComponent`](../../Core/Modules/Shopping/Components/ShopStockComponent.cs) | no | Per-item provenance and expiry marker placed on every item in a shopkeeper's inventory. |

## Core/Modules/World/Components

| Component | Persisted | Summary |
|---|---|---|
| [`AreaDesignationComponent`](../../Core/Modules/World/Components/AreaDesignationComponent.cs) | no | The live form of `Templates.AreaTemplate.Designation`, attached to an area entity by `AreaTemplate.Apply` only when the area is designated (mirrors `AspectAffinitiesComponent`). |
