# Combat System

> Domain system for melee round resolution: target lookup, combat state management, hit/damage formula, and aspect-resolved outcome. **Authoring checkpoint:** slice 9 (aspect integration: slice 11-d). Living document.

## What it is / does

`CombatSystem` is a **domain-tier pure system** that owns combat round resolution. It resolves who a player can fight in a room, attaches and removes the `CombatStateComponent` that pairs two combatants, computes each round's hit check and damage, applies aspect math, mutates HP, and returns a structured result. It never publishes events, never calls persistence (INV-5, INV-8), and never calls `IEntityStateService` — state-flag coordination is the command/handler's job, not the round engine's.

## How it works

### Target lookup

`TryFindTargetInRoom(roomEntityId, token)` prefix-matches `token` against `MobDataComponent.Name` and `Keywords` for every entity with `MobDataComponent` in the given room. First match wins.

### Combat state lifecycle

`StartCombat(attackerId, defenderId)` attaches `CombatStateComponent { OpponentEntityId }` to both entities — the metadata that `CombatTickHandler` uses to find active pairs each tick. `EndCombat` removes the component from both. `CombatStateComponent` is not `[Persistent]` — a crash or restart drops all active combat; mobs respawn at full HP, players reconnect with their last-flushed HP.

### Round deduplication

`CombatTickHandler` processes a pair only when `entityId < opponentEntityId`. This prevents A→B and B→A from each running as separate rounds per tick. The lower entity id only orders the two strikes: it strikes first, and the other entity counterattacks in the same tick unless the first strike ended the fight. Both strikes route their terminal outcome the same way, so a mob dies (and a player is incapacitated) whichever strike lands the blow. This matters because boot-spawned mobs always hold lower ids than players who connect later, so in the live world the player's blow is usually the counterattack.

### Hit and damage formula

Hit check: `Random.Next(1, HitDieSides + 1) + Get(Body)/2 >= HitThresholdBase + Get(Defense)`. If hit: raw damage = `Random.Next(DamageRollMin, Get(AttackPower) + DamageRollMin + 1)` — uniform over `[20, AttackPower + 20]`. The literals live in [`CombatConstants`](../../../Core/Modules/Combat/CombatConstants.cs): `HitDieSides` 400, `HitThresholdBase` 181, `DamageRollMin` 20, `AbilityStrikeMinDamage` 20. Every input is an **effective** score read through `IStatSystem.Get`: `Body` folds progression, passives, buffs and tier; `AttackPower`/`Defense` derive from that effective `Body` plus their own modifiers (worn gear included), floored at 0 ([stat-system.md](../character-stats/stat-system.md#formulas)). HP writes go through `IAttributeSystem.SetCurrentHp`, clamped to the defender's effective `HpMax`; the HP ≤ 0 outcome check is independent of max. `IRandom` is the injected seam (INV-26) — no `Random.Shared` calls in the system.

### Aspect resolution

After raw damage is computed, `IAspectSystem.Affinity(attackerId)` returns the attacker's outgoing `AspectComposition` (empty if no `AspectAffinitiesComponent`). `IAspectSystem.Resolve(rawDamage, composition, attackerId, defenderId)` applies the attacker's per-aspect affinity boost and the defender's independent per-aspect resistance, returning the final damage that is passed to `IAttributeSystem.SetCurrentHp`. `CombatRoundResult.AspectComposition` is the point-in-time capture of the composition used (null = untyped).

### Ability strikes

`ResolveAbilityStrike(attackerId, defenderId, basePower, composition?)` is the seam for offensive abilities. It skips the hit/miss roll (abilities don't miss in the current model) and accepts a caller-supplied composition instead of reading the entity's affinity. `AbilityInvocationPipeline` uses this after `IAbilitySystem.Activate` returns an `OffensivePower`.

### Outcomes

`CombatRoundOutcome`: `Hit`, `Miss`, `MobDied` (HP ≤ 0 for a `MobDataComponent` entity), `PlayerIncapacitated` (HP ≤ 0 for a `CharacterComponent` entity). `CombatTickHandler` reads the outcome and routes accordingly — it publishes events; the system returns results.

## Interface

- [`ICombatSystem.cs`](../../../Core/Modules/Combat/Systems/ICombatSystem.cs) — `TryFindTargetInRoom`, `StartCombat`, `EndCombat`, `ExecuteRound`, `ResolveAbilityStrike`. Pure: returns `CombatRoundResult`; never touches the bus or persistence.

## Considerations

- **`CombatStateComponent` is not `[Persistent]`** (INV-14 by exclusion) — see [combat.md](combat.md) § How it works.
- **`ICombatSystem` does not call `IEntityStateService`** — a cohesion choice (Domain→Domain is permitted per INV-2), not an invariant obligation. State-flag coordination belongs in the commands and handlers that bridge peer domain services.
- **`DefenderName` point-in-time capture.** `CombatTickHandler` reads `MobDataComponent.Name` from the mob entity **before** publishing `CombatEndedEvent(MobDied)` so `CombatHandler` can render the kill narrative from the payload without accessing a destroyed entity.
- **`flee` always succeeds.** No fail-chance roll. A skills slice can add a chance-to-fail mechanic if needed.
- **No mob aggro.** `StartCombat` is a public seam; a future mob-AI tick calls it directly when aggro conditions are met.
- **The combat stat scale (gap slice 5e).** Every score is ×20, so +1 is a small step that fits a gear slot's rung. The round's stat-unit literals scale with the scores, which keeps the odds of a fight unchanged.
  - **The hit check is a scaled die,** not a d20 with the stat difference divided by 20. Integer division would make most +1 Defense items do nothing.
  - **The threshold is 181 (9×20 + 1), not 200.** A d20 face *r* maps to the scaled faces `[20(r−1)+1, 20r]`, so "≥ 10 + Defense" becomes "≥ 181 + Defense" exactly. A threshold of 200 would cost 19/400 of hit chance at every stat pair.
  - **Odd attacker Body is the one exception.** It keeps the half point that `Body/2` truncation used to drop: +1/40 hit chance in the contested range.
  - **`DamageRollMin` expresses both the old floor (1) and the old headroom** (+1 over Attack Power), so mean melee damage is exactly ×20.
  - **`CombatScaleEquivalenceTests` pins all of this:** the Body × Defense sweep against the closed forms, and the damage draw bounds.

## Extensibility

- **Armor / weapon stat contribution** — landed via `ItemDataComponent.StatBonuses` + `EquipmentEffectContributor` (INV-24); combat reads `IStatSystem.Get(AttackPower|Defense)`, which folds the worn-gear bonuses. New weapon/armor types are pure data — no combat code change.
- **Weapon types / dual-wielding** — distinct weapon stat profiles are authored bonus rows; `OffHand` already exists for a second wielded item when a dual-wield use-case lands.
- **Group combat** — `CombatStateComponent` is a one-to-one opponent reference. Group combat requires either a list reference or multiple components; combat tick deduplication logic changes accordingly.
- **`MobInRoomResolver`** was extracted to the shared `Core/Modules/Mobs/Resolvers/` home in slice 12-c and is now bound as the optional `shopkeeper` argument resolver on the shopping `list` command (its one active consumer). `KillCommand` and `AbilityInvocationPipeline` still resolve room mobs via the inline `ICombatSystem.TryFindTargetInRoom` path; migrating both onto the resolver — which genuinely crosses the INV-19 ≥3-consumer threshold — is [backlogged](../../roadmap/backlog.md). It remains registered in `CombatModule` to preserve DI composition order.

## Related

- [`combat.md`](combat.md) — the holistic feature view and player surfaces.
- [Combat journey](../../architecture/flows/flow-17-kill-mob-combat-initiation.md) — the runtime path for initiation, round pulse, and flee.
- [`../../reference/systems.md`](../../reference/systems.md) · [`../../reference/components.md`](../../reference/components.md) — `CombatSystem`/`ICombatSystem`, `CombatStateComponent` catalog rows.
- [`../../roadmap/completed/slice-9-combat.md`](../../roadmap/completed/slice-9-combat.md) — as-built record and notable design decisions.
- **Character stats** (not yet migrated) — `IStatSystem` is the stat aggregation seam; see the `StatSystem` row in [`../../reference/systems.md`](../../reference/systems.md).
- [`../effects/effect-system.md`](../effects/effect-system.md) — effect modifiers feed into `IStatSystem.Get`; combat reads effect-modified stats transparently.
