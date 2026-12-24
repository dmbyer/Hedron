<!-- Generated; do not edit. Regenerate: python .claude/skills/manage-docs/gen_catalogs.py handlers -->
# Handlers Reference

Every class that implements `IEventHandler<T>`, by folder. Behavior and design live in the [feature docs](../features/README.md); designs not yet built are in [`handlers-planned.md`](handlers-planned.md).

## Priority tiers

Lower runs first. Defined in [`HandlerPriority.cs`](../../Core/Events/HandlerPriority.cs).

| Tier | Value | Summary |
|---|---|---|
| `State` | 10 | First — clean up the state that caused the event (e.g. remove from combat). |
| `Domain` | 20 | Primary domain response (e.g. apply death penalty, trigger respawn). |
| `Notification` | 80 | Broadcast to interested observers after domain work is done. |
| `OutputFlush` | 85 | Flush session output buffers after all output-producing handlers on any event. |
| `Persistence` | 90 | Write state changes after handlers have settled. |
| `Ai` | 95 | AI / late reactive systems running last (e.g. update NPC threat tables). |

## Core/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`CommandLoggingHandler`](../../Core/Handlers/CommandLoggingHandler.cs) | `CommandExecutedEvent` | Notification (80) | Writes one structured-log line per command dispatch. |
| [`OutputFlushTickHandler`](../../Core/Handlers/OutputFlushTickHandler.cs) | `HeartbeatTickEvent` | OutputFlush (85) | Flushes all session output buffers at the end of each heartbeat tick. |

## Core/Modules/Abilities/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`AbilityCooldownTickHandler`](../../Core/Modules/Abilities/Handlers/AbilityCooldownTickHandler.cs) | `HeartbeatTickEvent` | Domain (20) | — |
| [`AbilityInvocationHandler`](../../Core/Modules/Abilities/Handlers/AbilityInvocationHandler.cs) | `AbilityActivatedEvent` | Notification (80) | Renders narrative for non-offensive ability activations on `AbilityActivatedEvent`. |

## Core/Modules/Account/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`CharacterHydrationHandler`](../../Core/Modules/Account/Handlers/CharacterHydrationHandler.cs) | `WorldContentReadyEvent` | Domain (20) | After world content loads, resolves each persistent entity's `RoomBlueprintId` to the current live `RoomEntityId`. |

## Core/Modules/Admin/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`AdminAuditHandler`](../../Core/Modules/Admin/Handlers/AdminAuditHandler.cs) | `EntitySpawnedByAdminEvent`, `PlayerTeleportedByAdminEvent`, `RoomExitAuthoredByAdminEvent`, `RoomCreatedByAdminEvent`, `RoomPropertySetByAdminEvent`, `ContentReloadedEvent`, `ItemCreatedByAdminEvent`, `ItemPropertySetByAdminEvent`, `MobCreatedByAdminEvent`, `MobPropertySetByAdminEvent`, `PlayerAttributeSetByAdminEvent`, `CombatEndedEvent`, `EffectAppliedByAdminEvent`, `PlayerRespawnSetByAdminEvent`, `AbilityTaughtByAdminEvent`, `RoomAreaAssignedByAdminEvent`, `AreaCreatedByAdminEvent`, `AreaPropertySetByAdminEvent`, `WalletSetByAdminEvent`, `PlayerAscendedByAdminEvent`, `StartingRoomSetByAdminEvent`, `SpawnRuleAuthoredByAdminEvent` | Notification (80) | Cross-cutting handler that writes one structured-log entry per admin action. |

## Core/Modules/Ascension/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`AscensionNarrationHandler`](../../Core/Modules/Ascension/Handlers/AscensionNarrationHandler.cs) | `AscendedEvent` | Notification (80) | Broadcasts a narrative message for `AscendedEvent`. |

## Core/Modules/Attributes/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`PoolReconcileTickHandler`](../../Core/Modules/Attributes/Handlers/PoolReconcileTickHandler.cs) | `HeartbeatTickEvent` | Domain + 10 (30) | Writes each pool's clamp back to storage once per heartbeat: any current above its effective cap (a `<Pool>Max` buff expired, gear came off, a passive was lost) is lowered to the cap. |

## Core/Modules/Chat/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`PlayerSaidHandler`](../../Core/Modules/Chat/Handlers/PlayerSaidHandler.cs) | `PlayerSaidEvent` | Domain (20) | — |

## Core/Modules/Combat/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`AbilityStrikeHandler`](../../Core/Modules/Combat/Handlers/AbilityStrikeHandler.cs) | `AbilityStrikeResolvedEvent` | Domain (20) | Renders the fused ability-hit narrative for `AbilityStrikeResolvedEvent` and conditionally publishes `CombatEndedEvent` for terminal outcomes, unpairing the fight first when the current opponent died. |
| [`CombatHandler`](../../Core/Modules/Combat/Handlers/CombatHandler.cs) | `CombatStartedEvent`, `CombatRoundEvent`, `CombatEndedEvent` | Domain (20) | Pure output fan-out for all combat events. |
| [`CombatMobDeathHandler`](../../Core/Modules/Combat/Handlers/CombatMobDeathHandler.cs) | `CombatEndedEvent` | Notification (80) | Finalizes the mob death path: ends every other fight against the dead mob, takes a no-longer-paired killer out of combat, publishes `MobDiedEvent` so `SpawnSystem` can mark the slot vacant, then destroys the mob entity. |
| [`CombatReloadHandler`](../../Core/Modules/Combat/Handlers/CombatReloadHandler.cs) | `WorldContentReadyEvent` | Domain (20) | Ends every fight whose opponent no longer exists once the world is (re)built: `reload` destroys world mobs without ending combat. |
| [`CombatTickHandler`](../../Core/Modules/Combat/Handlers/CombatTickHandler.cs) | `HeartbeatTickEvent` | Domain (20) | Bridge between the time system and the combat domain. |

## Core/Modules/Death/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`DeathNarrationHandler`](../../Core/Modules/Death/Handlers/DeathNarrationHandler.cs) | `PlayerIncapacitatedEvent`, `PlayerBleedingEvent`, `PlayerDiedEvent`, `PlayerRespawnedEvent` | Notification (80) | Broadcasts and writes narrative messages for all player death lifecycle events. |
| [`DeathTickHandler`](../../Core/Modules/Death/Handlers/DeathTickHandler.cs) | `HeartbeatTickEvent` | Domain (20) | Applies the bleed-out tick to every incapacitated player on each heartbeat. |
| [`PlayerDeathHandler`](../../Core/Modules/Death/Handlers/PlayerDeathHandler.cs) | `PlayerDiedEvent` | Domain (20) | Responds to `PlayerDiedEvent` by calling `IDeathSystem.Respawn` (which handles state reset, location, effects, and pool restoration), then publishes `PlayerRespawnedEvent`. |

## Core/Modules/Economy/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`CurrencyAwardNarrationHandler`](../../Core/Modules/Economy/Handlers/CurrencyAwardNarrationHandler.cs) | `CurrencyAwardedEvent` | Notification (80) | Writes a "You receive …" narrative line to the recipient after currency is awarded. |
| [`CurrencyLootHandler`](../../Core/Modules/Economy/Handlers/CurrencyLootHandler.cs) | `MobDiedEvent` | Domain (20) | Handles `MobDiedEvent`: rolls the mob's currency loot and deposits each rolled amount into the killer's wallet, then publishes one `CurrencyAwardedEvent` per currency awarded. |

## Core/Modules/Effects/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`EffectTickHandler`](../../Core/Modules/Effects/Handlers/EffectTickHandler.cs) | `HeartbeatTickEvent` | Domain (20) | — |

## Core/Modules/Items/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`EquipmentInteractionHandler`](../../Core/Modules/Items/Handlers/EquipmentInteractionHandler.cs) | `ItemEquippedEvent`, `ItemUnequippedEvent` | Notification (80) | Broadcasts wear and remove events to the room and confirms the action to the actor. |
| [`ItemInteractionHandler`](../../Core/Modules/Items/Handlers/ItemInteractionHandler.cs) | `ItemPickedUpEvent`, `ItemDroppedEvent` | Notification (80) | Broadcasts pickup and drop events to the room and confirms the action to the actor. |

## Core/Modules/Movement/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`PlayerMovedHandler`](../../Core/Modules/Movement/Handlers/PlayerMovedHandler.cs) | `PlayerMovedEvent`, `PlayerTeleportedByAdminEvent` | Domain (20) | Translates a successful move (player-initiated or admin-teleport) into the visible effects: departure broadcast on the source room, arrival broadcast on the destination, and a `look` sent to the moved player. |

## Core/Modules/Playtest/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`PlaytestRecorder`](../../Core/Modules/Playtest/Handlers/PlaytestRecorder.cs) (playtest worlds only) | `CommandExecutedEvent`, `PlayerMovedEvent`, `MobDiedEvent`, `ExperienceAwardedEvent`, `TrackImprovedEvent`, `CurrencyAwardedEvent`, `ItemPickedUpEvent`, `ItemEquippedEvent`, `ItemBoughtEvent`, `ItemSoldEvent`, `CombatStartedEvent`, `CombatEndedEvent`, `PlayerIncapacitatedEvent`, `PlayerDiedEvent`, `PlayerRespawnedEvent`, `MobConsideredEvent` | Ai (95) | The playtest measurement observer (Post. 5). |

## Core/Modules/Progression/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`AdvancementHandler`](../../Core/Modules/Progression/Handlers/AdvancementHandler.cs) | `MobDiedEvent`, `AbilityActivatedEvent`, `CombatRoundEvent`, `AbilityStrikeResolvedEvent` | Domain (20) | The single advancement orchestrator: every XP trigger arrives here, is mapped mechanically into a `UseAwardContext` (gathering the opponent's relative power through `IRelativePowerSystem` when the trigger names one), and is resolved by `IProgressionSystem.AwardUseExperience` against the advancement-rule table. |
| [`ProgressionNarrationHandler`](../../Core/Modules/Progression/Handlers/ProgressionNarrationHandler.cs) | `ExperienceAwardedEvent`, `TrackImprovedEvent` | Notification (80) | Writes the "you are getting better" lines — one per XP award, one per improvement — to the earning player and nobody else, each gated on its own `PreferenceId` so a player can silence either class without losing the underlying progression. |

## Core/Modules/Regeneration/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`RegenerationTickHandler`](../../Core/Modules/Regeneration/Handlers/RegenerationTickHandler.cs) | `HeartbeatTickEvent` | Domain (20) | Drives the baseline regeneration sweep on each heartbeat tick. |

## Core/Modules/Session/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`PlayerSessionHandler`](../../Core/Modules/Session/Handlers/PlayerSessionHandler.cs) | `PlayerConnectedEvent`, `PlayerDisconnectedEvent` | Domain (20) | Attaches and detaches the transient session shim for connecting and disconnecting players. |

## Core/Modules/Shopping/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`ShopExpiryTickHandler`](../../Core/Modules/Shopping/Handlers/ShopExpiryTickHandler.cs) | `HeartbeatTickEvent` | Domain (20) | Interval-gated heartbeat sweep that destroys buy-back shelf items whose `ShopStockComponent.ExpiresAt` has passed. |
| [`ShopInteractionHandler`](../../Core/Modules/Shopping/Handlers/ShopInteractionHandler.cs) | `ItemBoughtEvent`, `ItemSoldEvent` | Notification (80) | Narrates buy and sell transactions to the room. |
| [`ShopRestockTickHandler`](../../Core/Modules/Shopping/Handlers/ShopRestockTickHandler.cs) | `HeartbeatTickEvent` | Domain (20) | Interval-gated heartbeat sweep that tops up each shop's base stock to its authored levels. |
| [`ShopkeeperSpawnHandler`](../../Core/Modules/Shopping/Handlers/ShopkeeperSpawnHandler.cs) | `WorldContentReadyEvent` | Domain (20) | Subscribes to `WorldContentReadyEvent` (priority Domain = 20) and seeds every shopkeeper mob that was spawned from a `ShopComponent`-carrying template: |

## Core/Modules/Spawn/Handlers

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`ItemContextHandler`](../../Core/Modules/Spawn/Handlers/ItemContextHandler.cs) | `ItemPickedUpEvent`, `ItemDroppedEvent`, `ItemBoughtEvent`, `ItemSoldEvent` | Domain (20) | Manages the persistence lifecycle of item entities based on their context. |

## Core/Modules/Spawn/Systems

| Handler | Events | Priority | Summary |
|---|---|---|---|
| [`SpawnSystem`](../../Core/Modules/Spawn/Systems/SpawnSystem.cs) | `WorldContentReadyEvent`, `MobDiedEvent`, `ItemPickedUpEvent`, `HeartbeatTickEvent` | `WorldContentReadyEvent`: State (10); `MobDiedEvent`: Domain (20); `ItemPickedUpEvent`: Domain (20); `HeartbeatTickEvent`: Ai (95) | Rule-keyed spawn slot tracker. |
