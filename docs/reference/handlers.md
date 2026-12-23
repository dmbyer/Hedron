# Handlers Reference

Living catalog of the event handlers **implemented** in Hedron. Handlers are grouped by **cohesion**, not breadth — related events that share context live together.

> **Frozen until the cleanup PR.** Add nothing; only fix a name or link `doc_drift.py` reports.

> Idealized handlers for features not yet built live in [`handlers-planned.md`](handlers-planned.md) — design intent only; do not assume they exist. Why implemented and planned are separated: [`../architecture/09-documentation.md`](../architecture/09-documentation.md).

## Grouping criteria

Ask:
1. Do these events share enough context that handling them together reduces duplication?
2. Would a developer looking for this logic expect to find it with these other handlers?
3. Do these events represent variations of the same domain concept?

**Do NOT group by** "all player events" (too broad), "everything that touches inventory" (cross-cutting), or alphabetical order.

---

## Handler inventory

### PlayerSessionHandler
**Events:** `PlayerConnectedEvent`, `PlayerDisconnectedEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** On connect: attaches transient `PlayerComponent` (DisplayName, Session) and broadcasts arrival to the room; sends `SendRoomDescriptionAsync` to the connecting player. On disconnect: calls `IAccountSystem.RecordLogout`, then immediately calls `IPersistenceSystem.SaveEntityAsync(characterEntityId)` so the logout timestamp is durable, removes `PlayerComponent` via `EntityService.RemoveComponent<T>`, broadcasts departure, then calls `ISessionBufferRegistry.Release(session.SessionId)` to drop the session's output buffer entry and prevent a memory leak. The character entity is **not** destroyed on disconnect.
**Location:** `Core/Modules/Session/Handlers/PlayerSessionHandler.cs`
**Uses:** `EntityService`, `ISessionManager`, `IBroadcastSystem`, `IAccountSystem`, `IPersistenceSystem`, `ISessionBufferRegistry`

### PlayerMovedHandler
**Events:** `PlayerMovedEvent`, `PlayerTeleportedByAdminEvent` (Phase 3 slice 2)
**Responsibilities:** translate a successful move (player-initiated or admin-teleport) into the visible effects: departure broadcast on source room, arrival broadcast on destination, `look` to the moved player. Both move and teleport events funnel through the same private helper to avoid drift; teleport uses direction-agnostic flavour text.
**Uses:** `IBroadcastSystem`, `EntityService`
> As-built note: `PlayerEnterRoomEvent`/`PlayerExitRoomEvent`, movement triggers (traps/ambushes), and a dedicated `IMovementSystem`/`IVisibilitySystem` are forward-looking — the shipped handler covers the move/teleport broadcasts and `look`.

### CharacterHydrationHandler
**Events:** `WorldContentReadyEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** After world content is fully loaded, builds a `blueprintId → entityId` map from all live `BlueprintComponent`s, then iterates every persistent entity (`PersistentEntity` + `LocationComponent`). Resolves `LocationComponent.RoomBlueprintId` to the current live `RoomEntityId`; if the blueprint cannot be resolved — characters are reset to the resolved starting room — `RoomEntityId` and `RoomBlueprintId` both from **one** read of the `WorldConfiguration.StartingRoom` snapshot (logs warning, saves immediately via `IPersistenceSystem.SaveEntityAsync` so the correction is durable); non-character persistent entities in an unresolvable room are destroyed. Migration guards: attaches empty `InventoryComponent`, `EquipmentComponent`, `AttributesComponent`, and `PoolsComponent` to any character entity that lacks them (for characters persisted before the slices that introduced each component). Runs once at startup; no-op if no persistent entities with `LocationComponent` exist.
**Location:** `Core/Modules/Account/Handlers/CharacterHydrationHandler.cs`
**Uses:** `EntityService`, `WorldConfiguration`, `IPersistenceSystem`, `ILogger`

### ItemInteractionHandler
**Events:** `ItemPickedUpEvent`, `ItemDroppedEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Emits `ItemNarrationMessage` (`PickedUp`/`Dropped`, `Others` then `Self`; see [output](../features/output/output.md)). Pure output fan-out — no domain logic, no persistence calls. For pickup: broadcasts `"<PlayerName> picks up <ItemName>."` to all players in the room excluding the picker; writes `"You pick up <ItemName>."` to the picker only (via `SendToRoomAsync` with a filter). For drop: same pattern with drop flavour text. Player name read from `PlayerComponent.DisplayName`; item name from `ItemDataComponent.Name`. Falls back to `"Someone"` / `"something"` if either component is missing.
**Location:** `Core/Modules/Items/Handlers/ItemInteractionHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`

### EquipmentInteractionHandler
**Events:** `ItemEquippedEvent`, `ItemUnequippedEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Emits `ItemNarrationMessage` (`Worn`/`Removed`, `Others` then `Self`). Pure output fan-out — no domain logic, no persistence calls. For equip: broadcasts `"<PlayerName> wears <ItemName>."` to all players in the room excluding the wearer; writes `"You wear <ItemName>."` to the wearer only. For remove: same pattern with remove flavour text. Player name read from `PlayerComponent.DisplayName`; item name from `ItemDataComponent.Name`. Falls back to `"Someone"` / `"something"` if either component is missing. Silently no-ops if the player has no `LocationComponent`.
**Location:** `Core/Modules/Items/Handlers/EquipmentInteractionHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`

### CombatTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Bridge between the time system and the combat domain. On each tick: snapshots all entities with `CombatStateComponent` and deduplicates pairs (processed once, from the lower entity id). Per pair, the lower id strikes first (`ICombatSystem.ExecuteRound`), then the other entity counterattacks unless the first strike ended the fight; each strike publishes `CombatRoundEvent`. Both strikes route terminal outcomes the same way: for `MobDied` — captures the mob name from `MobDataComponent.Name`, calls `ICombatSystem.EndCombat`, publishes `CombatEndedEvent(MobDied)` with the striker as attacker; for `PlayerIncapacitated` — calls `ICombatSystem.EndCombat` + `IEntityStateService.ExitState(InCombat)` on both, publishes `CombatEndedEvent(PlayerIncapacitated)`, then calls `IDeathSystem.OnHpChanged` with the struck entity's HP captured before the strike and publishes `PlayerIncapacitatedEvent` on `BecameIncapacitated`. Boot-spawned mobs hold lower ids than players, so a player's killing blow is usually the counterattack.
**Location:** `Core/Modules/Combat/Handlers/CombatTickHandler.cs`
**Uses:** `EntityService`, `ICombatSystem`, `IEntityStateService`, `IDeathSystem`, `IStatSystem`, `IEventBus`, `ILogger<CombatTickHandler>`

### CombatHandler
**Events:** `CombatStartedEvent`, `CombatRoundEvent`, `CombatEndedEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Emits `CombatNarrationMessage` (`Engaged`/`Missed`/`Hit`/`Slain`/`Fled`/`Incapacitated` with a `NarrationPerspective`; `Hit` carries `Damage`). Pure output fan-out for all combat events. Does not call systems or mutate state. On `CombatStartedEvent`: writes "You attack \<mob\>!" to attacker; broadcasts "\<PlayerName\> attacks \<mob\>!" to other room occupants. On `CombatRoundEvent`: narrates each hit or miss three ways — "You hit/miss \<defender\>" to a player attacker (`Self`), "\<attacker\> hits/misses you" to a player defender (`Target`), and "\<attacker\> hits/misses \<defender\>" to everyone else (`Others`). On `CombatEndedEvent(MobDied)`: broadcasts "You have slain \<mob\>!" / "\<player\> has slain \<mob\>!" using `DefenderName` from payload (captured before destruction). On `CombatEndedEvent(PlayerFled)`: writes "You flee from combat!" to player; broadcasts "\<PlayerName\> flees from combat!" to room. On `CombatEndedEvent(PlayerIncapacitated)`: writes "You have been beaten unconscious!" to player; broadcasts to room. Priority 20 ensures output runs before `CombatMobDeathHandler` (priority 80) destroys the entity.
**Location:** `Core/Modules/Combat/Handlers/CombatHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`

### CombatMobDeathHandler
**Events:** `CombatEndedEvent` (acts only when `Outcome == MobDied`)
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Finalizes the mob death path. Priority 80 — deliberately lower than `CombatHandler` (priority 20) so the death narrative is broadcast before entity destruction. Calls `IEntityStateService.ExitState(attackerEntityId, InCombat)`, publishes `MobDiedEvent` (while entity is still live — `SpawnSystem` observes this to mark the slot vacant), then calls `EntityService.DestroyEntity(mobEntityId)`. Loot drop deferred to slice 10.
**Location:** `Core/Modules/Combat/Handlers/CombatMobDeathHandler.cs`
**Uses:** `EntityService`, `IEntityStateService`, `IEventBus`

### ItemContextHandler
**Events:** `ItemPickedUpEvent`, `ItemDroppedEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Manages item entity persistence lifecycle based on context. On `ItemPickedUpEvent`: calls `EntityService.AddComponent(itemEntityId, new PersistentEntity())` if not already present — the item enters the flush pool and will survive restarts in the player's inventory. On `ItemDroppedEvent`: calls `EntityService.RemoveComponent<PersistentEntity>(itemEntityId)` — the item leaves the flush pool and vanishes on restart. Does not save immediately; the periodic flush handles durability. No spawn slot knowledge — slot vacancy is handled by `SpawnSystem` separately.
**Location:** `Core/Modules/Spawn/Handlers/ItemContextHandler.cs`
**Uses:** `EntityService`

### AbilityInvocationHandler
**Events:** `AbilityActivatedEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Renders narrative for **non-offensive** ability activations only. Offensive abilities are skipped here — `AbilityStrikeHandler` owns their narrative via `AbilityStrikeResolvedEvent`, avoiding duplicate output. On a non-offensive activation: writes `"You {abilityName} [target]."` to the actor; broadcasts `"{ActorName} {abilityName}s [target]."` to all other room occupants. Reads `AbilityDefinition.Name` from `IAbilityRegistry`. Falls back to `"someone"` if player/mob name components are absent. Silently no-ops if the actor has no `LocationComponent`.
**Location:** `Core/Modules/Abilities/Handlers/AbilityInvocationHandler.cs`
**Uses:** `IAbilitySystem`, `IAbilityRegistry`, `IBroadcastSystem`, `EntityService`

### AbilityStrikeHandler
**Events:** `AbilityStrikeResolvedEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Renders fused combat + ability narrative for offensive ability strikes. Writes `"You {abilityName} {defender} for {damage} damage."` to the attacker; broadcasts third-person form to the room. If `CombatRoundOutcome` is terminal (`MobDied` / `PlayerIncapacitated`), also publishes `CombatEndedEvent` so `CombatHandler` and `CombatMobDeathHandler` can finalize the combat state. Does not call systems or mutate state.
**Location:** `Core/Modules/Combat/Handlers/AbilityStrikeHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`, `IEventBus`

### AbilityCooldownTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Bridge between the time system and the abilities domain. On each tick: calls `IAbilitySystem.AdvanceCooldowns(@event.Elapsed)` to decrement all non-zero per-ability cooldown timers. No events published; no persistence calls (INV-5, INV-8).
**Location:** `Core/Modules/Abilities/Handlers/AbilityCooldownTickHandler.cs`
**Uses:** `IAbilitySystem`

### EffectTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Bridge between the time system and the effects domain. On each tick: calls `IEffectSystem.AdvanceTick(elapsed)` to advance all timed effects. For each `PeriodicApplication` in `DueApplications` (sorted Early → Normal → Late by the system), applies the magnitude via `IAttributeSystem.SetCurrentHp` (for `HpCurrent` target) or the appropriate `IAttributeSystem` setter. For each expired effect in `Expired`, publishes `EffectExpiredEvent(targetId, effectId)`.
**Location:** `Core/Modules/Effects/Handlers/EffectTickHandler.cs`
**Uses:** `IEffectSystem`, `IAttributeSystem`, `IEventBus`

### RegenerationTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Bridge between the time system and the regeneration domain. On each tick: calls `IRegenerationSystem.ApplyTickRegen(@event.TickId)`. No events published; no persistence calls — regeneration is a closed mechanical sweep (INV-5, INV-10).
**Location:** `Core/Modules/Regeneration/Handlers/RegenerationTickHandler.cs`
**Uses:** `IRegenerationSystem`

### PoolReconcileTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 30 (`HandlerPriority.Domain + 10`) — a mechanical follow-up of the Domain tier: runs after every p=20 pool writer (effect expiry, combat, regen, bleed-out), before Notification/OutputFlush.
**Responsibilities:** Calls `IAttributeSystem.ReconcileAllPools()` once per tick, writing any pool current above its effective cap back down to the cap (a `<Pool>Max` buff expired, gear came off, a passive was lost). Reads are already clamped, so this only stops stored overflow outliving a tick — which is what prevents a removed-then-reapplied max bonus from refilling current for free. Publishes nothing and never consults death: for any pool with a base max above 0 the cap is at least 1, so it can never cross an HP threshold (INV-5). (A non-positive base max — only reachable through admin pool edits — floors the cap at 0, the same as the pre-slice `SetMaxHp`.) The sandbox executor runs the same reconcile per synthetic tick.
**Location:** `Core/Modules/Attributes/Handlers/PoolReconcileTickHandler.cs`
**Uses:** `IAttributeSystem`

### DeathTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** On each tick: queries all entities with `EntityStateFlags.Incapacitated` set. For each, applies `DeathOptions.BleedPerTick` damage via `IAttributeSystem.SetCurrentHp`. Reads the new HP and calls `IDeathSystem.OnHpChanged`. If the result is `Died`, publishes `PlayerDiedEvent(entityId, roomEntityId)`. Otherwise publishes `PlayerBleedingEvent(entityId, roomEntityId, newHp, hpFloor)` to notify observers of ongoing bleed. Fires after `CombatTickHandler` and `EffectTickHandler` so all pool mutations for a tick are settled before bleed is applied.
**Location:** `Core/Modules/Death/Handlers/DeathTickHandler.cs`
**Uses:** `EntityService`, `IDeathSystem`, `IAttributeSystem`, `IEntityStateService`, `IEventBus`

### PlayerDeathHandler
**Events:** `PlayerDiedEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Orchestrates the full death-to-respawn sequence. Calls `IDeathSystem.Respawn(entityId)` — this exits Incapacitated state, teleports to respawn room, strips impermanent effects, and restores pools. Then calls `IPersistenceSystem.SaveEntityAsync(entityId)` to make the new location and pools durable before the player re-enters the world.
**Location:** `Core/Modules/Death/Handlers/PlayerDeathHandler.cs`
**Uses:** `IDeathSystem`, `IPersistenceSystem`

### DeathNarrationHandler
**Events:** `PlayerIncapacitatedEvent`, `PlayerBleedingEvent`, `PlayerDiedEvent`, `PlayerRespawnedEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Emits `DeathNarrationMessage` (`Incapacitated`/`Bleeding`/`Died`/`Respawned`; the player's bleed line carries `CurrentHp`/`HpFloor`, respawn carries `RoomName`). Pure output fan-out — no domain logic, no persistence. On `PlayerIncapacitatedEvent`: writes "You collapse, bleeding out..." to the player; broadcasts "X collapses!" to the room. On `PlayerBleedingEvent`: writes HP-level bleed status to the player only (severity-coded: critical when HP ≤ floor+5, warning otherwise). On `PlayerDiedEvent`: writes "You have died." to the player; broadcasts death message to the room. On `PlayerRespawnedEvent`: writes respawn room description to the player via `IBroadcastSystem.SendRoomDescriptionAsync`.
**Location:** `Core/Modules/Death/Handlers/DeathNarrationHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`

### AdminAuditHandler
**Events:** `EntitySpawnedByAdminEvent`, `PlayerTeleportedByAdminEvent`, `RoomExitAuthoredByAdminEvent`, `ContentReloadedEvent` (Phase 3 slice 2); `RoomCreatedByAdminEvent`, `RoomPropertySetByAdminEvent` (Phase 3 slice 5a); `ItemCreatedByAdminEvent`, `ItemPropertySetByAdminEvent` (Phase 3 slice 6); `MobCreatedByAdminEvent`, `MobPropertySetByAdminEvent` (Phase 3 slice 8); `PlayerAttributeSetByAdminEvent` (Phase 3 slice 8a); `CombatEndedEvent` (Phase 3 slice 9); `EffectAppliedByAdminEvent` (Phase 3 slice 9-e); `PlayerRespawnSetByAdminEvent` (Phase 3 slice 10); `AbilityTaughtByAdminEvent` (Phase 3 slice 11-a); `RoomAreaAssignedByAdminEvent` (Phase 3 area-model WP-1); `AreaCreatedByAdminEvent` (Phase 3 admin-area-authoring WP-2); `StartingRoomSetByAdminEvent` (Phase 5 dev-world-foundation WP2); `SpawnRuleAuthoredByAdminEvent` (Phase 5 spawn-authoring); `AreaPropertySetByAdminEvent` (Phase 5 area-designation). The `Mob`/`ItemPropertySetByAdminEvent` rows log `BlueprintId` + `InstancesUpdated` (the set fans out to every world instance; no single entity id).
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** writes one structured-log entry per admin action via `ILogger<AdminAuditHandler>`. Uses a stable structured event name (`AdminCommandExecuted`) so log scrapers can filter without parsing free text. No dedicated audit-file sink in this slice.
**Location:** `Core/Modules/Admin/Handlers/AdminAuditHandler.cs`
**Uses:** `EntityService` (display-name resolution), `ILogger<AdminAuditHandler>`

### CurrencyLootHandler
**Events:** `MobDiedEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** On `MobDiedEvent`: if `KillerEntityId == 0`, returns immediately (currency discarded — no deposit, no event). Otherwise calls `ICurrencyLootSystem.RollLoot(mobEntityId)` while the mob is still live (mob is pre-destroy at this point — `CombatMobDeathHandler` awaits `PublishAsync` before `DestroyEntity`). For each non-zero `(currency, amount)` in the result, calls `IWalletSystem.Deposit(KillerEntityId, currency, amount)`, then publishes `CurrencyAwardedEvent(KillerEntityId, currency, amount)`. Pure orchestrator — no game rule held here (INV-8); roll lives in `ICurrencyLootSystem`, mutation lives in `IWalletSystem`. One of three independent `MobDiedEvent` subscribers alongside `SpawnSystem` and `AdvancementHandler` — independent reads, no inter-handler ordering constraint.
**Location:** `Core/Modules/Economy/Handlers/CurrencyLootHandler.cs`
**Uses:** `ICurrencyLootSystem`, `IWalletSystem`, `IEventBus`

### CurrencyAwardNarrationHandler
**Events:** `CurrencyAwardedEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Pure presentation — writes a "You receive …" line (`CurrencyAwardedMessage { Amount, Currency }`) to the recipient entity, formatted up the denomination ladder via `CurrencyFormatter`/`ICurrencyRegistry` (shared with `TelnetOutputFormatter`). Resolves the recipient's room via `LocationComponent` and uses `IBroadcastSystem.SendToRoomAsync` with a filter for the recipient entity id. Silently no-ops if the recipient has no `LocationComponent`.
**Location:** `Core/Modules/Economy/Handlers/CurrencyAwardNarrationHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`, `ICurrencyRegistry`

### OutputFlushTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 85 (`HandlerPriority.OutputFlush`)
**Responsibilities:** Flushes all session output buffers at the end of each heartbeat tick. Runs after all output-producing handlers (priority ≤ 80) so that combat messages, effect messages, and any other tick-batched output are already enqueued before the flush fires. Calls `ISessionBufferRegistry.FlushAllPendingAsync()` — for each session with pending output, atomically drains the buffer, formats and sends each message via the session's transport formatter, then calls `IPromptSource.GetPrompt(playerEntityId)` and appends one `PromptMessage`. Sessions with no pending output are skipped. The result: players see all of a tick's combat/effect lines as a batch followed by a single trailing prompt, not a prompt after every individual message line.
**Location:** `Core/Handlers/OutputFlushTickHandler.cs`
**Uses:** `ISessionBufferRegistry`

### CommandLoggingHandler
**Events:** `CommandExecutedEvent` (Phase 3 slice 3)
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** writes one structured-log line per command dispatch via `ILogger<CommandLoggingHandler>`. Fires for every outcome (Success, ParseFailed, Unauthorized, Threw, Refused, Rejected). Deliberately separate from `AdminAuditHandler` — command logging is low-fidelity and log-level-controllable; admin audit carries richer slice-2 event payloads.
**Location:** `Core/Handlers/CommandLoggingHandler.cs`
**Uses:** `ILogger<CommandLoggingHandler>`

### ShopInteractionHandler
**Events:** `ItemBoughtEvent`, `ItemSoldEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Pure presentation fan-out for trade — writes the "You buy/sell … for …" line as `ShopTransactionMessage` (`Price`/`Currency` on the actor's line only) (price via `CurrencyFormatter`/`ICurrencyRegistry`) to the actor and broadcasts to the room. Also clears `ShopStockComponent` on buy (domain-state cleanup co-located with narration). The persistence-pool transition itself is owned by `ItemContextHandler`, not here.
**Location:** `Core/Modules/Shopping/Handlers/ShopInteractionHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`, `ICurrencyRegistry`

### ShopkeeperSpawnHandler
**Events:** `WorldContentReadyEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Second-pass shop setup after world content loads (the step `MobTemplate.Apply` can't do — needs `IShopSystem`/`ITemplateRegistry`/`ShopOptions`). For each `ShopComponent` mob: seeds the till via `IShopSystem.SeedTill`, then spawns the authored base-stock items into the shopkeeper's `InventoryComponent`, each stamped `ShopStockComponent { Base }`. Adds no `PersistentEntity` (world content, INV-23). Re-runs on `reload` (the rebuild re-publishes `WorldContentReadyEvent`); safe because the shopkeeper is destroyed + re-spawned first. **Ordering dependency (INV-7):** shopkeepers are placed by room spawn rules, so this handler relies on `SpawnSystem` filling every slot first at `State` (10) < `Domain` (20) in the same fan-out. A shopkeeper spawned outside that event (heartbeat respawn, `SyncRoom`) gets no till seed — backlog "Seed shop tills on non-boot spawn".
**Location:** `Core/Modules/Shopping/Handlers/ShopkeeperSpawnHandler.cs`
**Uses:** `EntityService`, `ITemplateRegistry`, `IShopSystem`

### ShopRestockTickHandler · ShopExpiryTickHandler
**Events:** `HeartbeatTickEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** Two independent interval-gated closed sweeps (gate on accumulated `Elapsed` against `ShopOptions.RestockInterval` / `BuyBackRetention`; time via injected `IClock`, INV-26). **Restock:** `IShopSystem.PlanRestock` → spawn each base-stock shortfall via `ITemplateRegistry.Spawn`, stamp `{ Base }` (top-up, never wipe/duplicate). **Expiry:** `IShopSystem.FindExpired(shop, clock.UtcNow)` → `EntityService.DestroyEntity` each past-`ExpiresAt` acquired item. Both **publish nothing** (no game-rule fan-out, INV-10); no inter-handler ordering.
**Location:** `Core/Modules/Shopping/Handlers/ShopRestockTickHandler.cs`, `ShopExpiryTickHandler.cs`
**Uses:** `IShopSystem`, `ITemplateRegistry`, `EntityService`, `IClock`

### AdvancementHandler
**Events:** `MobDiedEvent`, `AbilityActivatedEvent`, `CombatRoundEvent`, `AbilityStrikeResolvedEvent`
**Priority:** 20 (`HandlerPriority.Domain`)
**Responsibilities:** The single orchestrator for every XP trigger (replaced the per-source handler pattern at its third repetition, INV-19). Maps each event's fields into a `UseAwardContext` and calls `IProgressionSystem.AwardUseExperience`, plus **one relative-power read per opponent-bearing trigger** to gather the anti-grind ratio (`IRelativePowerSystem.Relate(earner, opponent).Ratio`, passed verbatim — an unreadable reading's `0.0` is ineligible, never ratio-free XP): kill → `AwardCombatExperience(killer, victim, ratio)` with the **victim** as opponent, read pre-destroy (the `CombatKill` row's wrapper, which resolves the victim's `MobDataComponent.XpScale` system-side); ability activation → earner is the actor, with the definition's `XpScale`/`XpAttributeTrack`, and the **target** as opponent only when the event's `IsOffensive` flag is set with a target (a self, ally or untargeted use passes a `null` ratio — no opponent); combat round / ability strike → earner is the **defender**, magnitude is `Result.DamageDealt`, the **attacker** is the opponent. Opponent selection maps event facts, never a game-rule branch (INV-8). Then publishes one `ExperienceAwardedEvent` per positive-amount row and one `TrackImprovedEvent` per threshold crossed. **Holds no discard branch** — "unattributable killer", "zero damage", and "only characters progress" are `AdvancementEligibility` data on the rule, evaluated in the system (INV-8). One of three independent `MobDiedEvent` subscribers alongside `SpawnSystem` and `CurrencyLootHandler` — independent reads, no inter-handler ordering constraint.
**Location:** `Core/Modules/Progression/Handlers/AdvancementHandler.cs`
**Uses:** `IProgressionSystem`, `IRelativePowerSystem`, `IAbilityRegistry`, `IEventBus`

### ProgressionNarrationHandler
**Events:** `ExperienceAwardedEvent`, `TrackImprovedEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Writes one `ProgressionNarrationMessage` (`XpAwarded`/`Improved`, `Track`, `IsAbility`) to the earning player per award and per improvement, each gated on its own `PreferenceId` via `IPreferenceSystem` (`ProgressionXpMessages` / `ProgressionImprovementMessages`). Ability tracks and score tracks get different wording. Pure output — no state mutation, no domain call beyond the preference read (INV-8). Uses `IBroadcastSystem.SendToEntityAsync` (the direct-to-entity write introduced with this handler) rather than the room-broadcast-with-predicate workaround, so the line arrives even when the earner carries no location.
**Location:** `Core/Modules/Progression/Handlers/ProgressionNarrationHandler.cs`
**Uses:** `IPreferenceSystem`, `IBroadcastSystem`

### AscensionNarrationHandler
**Events:** `AscendedEvent`
**Priority:** 80 (`HandlerPriority.Notification`)
**Responsibilities:** Broadcasts "You ascend to Tier N." to the ascended player and "X ascends to Tier N!" to the rest of the room, via `IBroadcastSystem` room fan-out. Pure output — no state mutation, no system calls beyond `IBroadcastSystem` (INV-8).
**Location:** `Core/Modules/Ascension/Handlers/AscensionNarrationHandler.cs`
**Uses:** `EntityService`, `IBroadcastSystem`

### PlaytestRecorder
**Events:** 16 gameplay events (`CommandExecutedEvent`, `PlayerMovedEvent`, `MobDiedEvent`, `ExperienceAwardedEvent`, `TrackImprovedEvent`, `CurrencyAwardedEvent`, `ItemPickedUpEvent`, `ItemEquippedEvent`, `ItemBoughtEvent`, `ItemSoldEvent`, `CombatStartedEvent`, `CombatEndedEvent`, `PlayerIncapacitatedEvent`, `PlayerDiedEvent`, `PlayerRespawnedEvent`, `MobConsideredEvent` — the authoritative list is `PlaytestRecorder.ObservedEventTypes`)
**Priority:** `HandlerPriority.Ai` (runs after every gameplay handler on the same event)
**Responsibilities:** **playtest worlds only.** Appends one `PlaytestFact` per event whose subject is a registered bot to the world's `PlaytestRecordBuffer`, stamped with the step tick from `IPlaytestTickSource` (never the event's wall clock or id; guard G2). Pure observation — no state mutation, no output. Registered through `PlaytestWorldFactory`'s overrides and subscribed by `CompositionRoot.SubscribePlaytestObservers`; never in the live host.
**Location:** `Core/Modules/Playtest/Handlers/PlaytestRecorder.cs`
**Uses:** `IPlaytestTickSource`, `IPlaytestBotRegistry`, `ITemplateRegistry`, `PlaytestRecordBuffer`

> **`AdminAuditHandler` (Admin module) is extended for ascend.** Beyond its existing subscription list, it also subscribes to `PlayerAscendedByAdminEvent` (slice prog-2), writing one structured audit-log row per admin `ascend` — the same fan-in pattern as `PlayerRespawnSetByAdminEvent`/`WalletSetByAdminEvent`.

> **`ItemContextHandler` (Spawn module) is extended for trade.** Beyond `ItemPickedUpEvent`/`ItemDroppedEvent`, it also subscribes to `ItemBoughtEvent`/`ItemSoldEvent` (slice 12c) and applies the same persistence-pool transition: buy → add `PersistentEntity` + keep `BlueprintComponent` (INV-21) + clear `ShopStockComponent`; sell → remove `PersistentEntity`. One home for the pool transition (INV-19).

---

## File Organization

```
Core/Modules/<Feature>/Handlers/   # feature-owned handlers
  Combat/Handlers/CombatHandler.cs
  Magic/Handlers/SpellHandler.cs

Core/Handlers/                     # cross-cutting handlers
  CommandLoggingHandler.cs
```

Within a module, handlers sit alongside their events and domain systems — see [../architecture/01-layers.md#modules-feature-cohesion](../architecture/01-layers.md#modules-feature-cohesion).

---

## Multiple Handlers for One Event

When several handlers subscribe to the same event, each must have a clearly distinct responsibility. Example — `PlayerDeathEvent` (illustrative; these handlers are planned — see [`handlers-planned.md`](handlers-planned.md)):

| Handler | Responsibility | Priority |
|---|---|---|
| `CombatHandler` | Remove from combat | 10 |
| `PlayerConditionHandler` | Apply death penalty, trigger respawn | 20 |
| `NotificationHandler` | Inform witnesses | 80 |
| `AIHandler` | Update NPC threat tables | 95 |

> Persistence for `PlayerDeathEvent` is handled by the save-on-change model: the handler that applies the state mutation calls `IPersistenceSystem.SaveEntityAsync` directly after the mutation, rather than routing through a cross-cutting `PersistenceHandler` subscription.

If handlers start needing to coordinate, see [../architecture/04-pitfalls.md#handler-ordering-issues](../architecture/04-pitfalls.md#handler-ordering-issues).
