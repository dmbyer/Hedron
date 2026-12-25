# Combat System

> Domain system for melee round resolution: target lookup, combat state management, hit/damage formula, and aspect-resolved outcome. **Authoring checkpoint:** slice 9 (aspect integration: slice 11-d). Living document.

## What it is / does

`CombatSystem` is a **domain-tier pure system** that owns combat round resolution. It decides who can be attacked, starts a fight, attaches and removes the `CombatStateComponent` that pairs combatants, plans each tick's exchanges and their strike order, computes each strike's hit check and damage, applies aspect math, mutates HP, and returns structured results. It never publishes events and never calls persistence (INV-5, INV-8). Live combat and the simulator use the same verbs for pairing and strikes.

## How it works

### Target eligibility

Finding the mob is not a combat rule: `kill`, `consider` and the ability pipeline resolve a `TargetSpec` (`kill 2.rat`) through the core-tier `IRoomContentsSystem.TryFindMob` over the observer's room view ([Targeting](../commands/command-framework.md#targeting)). Combat owns only the eligibility rule, `CanBeAttacked(targetEntityId)` — false for a `ProtectionComponent`-`Untargetable` mob — and an ineligible pick is refused, never skipped to the next match.

### Combat state lifecycle

`TryStartCombat(attackerId, defenderId, out failReason)` checks that both fighters can enter `InCombat` before changing either, then enters both and attaches `CombatStateComponent { OpponentEntityId }` to both — the metadata `PlanExchanges` reads each tick. A blocked attacker gets their own state reason; a blocked target gives "You can't do that right now.", since the target's reason is worded for the target. A mob already fighting is re-paired to the newest attacker. `EndCombat` removes the component from both, for a fight that ends with a death.

A component names one opponent, but several fighters can name the same mob, and the mob names only the latest attacker. The rule is that **while anyone names a mob, the mob names one of them**:

- `Disengage(fighterId)` (flee, incapacitation) removes the leaver's component. A mob that named the leaver is re-pointed at a remaining fighter (one in its room first, then lowest id), or loses its component when none remain.
- `DisengageAll(mobId)` removes every component that names the mob: on its death, and after a `reload` has destroyed it (`CombatReloadHandler`).

The caller takes an entity out of `InCombat` when it no longer holds a component. `CombatStateComponent` is not `[Persistent]` — a crash or restart drops all active combat; mobs respawn at full HP, players reconnect with their last-flushed HP.

### Round deduplication

`PlanExchanges` treats a **mutual** pairing (each names the other) as one exchange, so A→B and B→A do not each run as separate rounds per tick. A one-sided pairing (the fighter names a mob that names someone else) is its own exchange with no counterattack, so every attacker swings each tick and the mob swings once, at the fighter it names. The exchanges are planned before the first strike, so re-pointing a mob mid-tick cannot give it a second swing.

Within a mutual pair an even `IRandom` toss picks who strikes first, fresh each tick; a one-sided exchange makes no toss. The toss is made in one private method that takes both ids, which is the place for any condition that should favor a side. `ResolveExchange` resolves the strikes one at a time and stops after one that kills a mob or incapacitates a player (`CombatRoundResult.EndsFight`), so a fighter stopped before striking deals no damage and gets no line. Each result carries `DefenderHpBefore` and `DefenderHpAfter`, so the handler can route a terminal outcome without reading HP before the strike.

### Hit and damage formula

Hit check: `Random.Next(1, HitDieSides + 1) + Get(Body)/2 >= HitThresholdBase + Get(Defense)`. If hit: raw damage = `Random.Next(DamageRollMin, Get(AttackPower) + DamageRollMin + 1)` — uniform over `[20, AttackPower + 20]`. The literals live in [`CombatConstants`](../../../Core/Modules/Combat/CombatConstants.cs): `HitDieSides` 400, `HitThresholdBase` 181, `DamageRollMin` 20, `AbilityStrikeMinDamage` 20. Every input is an **effective** score read through `IStatSystem.Get`: `Body` folds progression, passives, buffs and tier; `AttackPower`/`Defense` derive from that effective `Body` plus their own modifiers (worn gear included), floored at 0 ([stat-system.md](../character-stats/stat-system.md#formulas)). HP writes go through `IAttributeSystem.SetCurrentHp`, clamped to the defender's effective `HpMax`; the HP ≤ 0 outcome check is independent of max. `IRandom` is the injected seam (INV-26) — no `Random.Shared` calls in the system.

### Aspect resolution

After raw damage is computed, `IAspectSystem.Affinity(attackerId)` returns the attacker's outgoing `AspectComposition` (empty if no `AspectAffinitiesComponent`). `IAspectSystem.Resolve(rawDamage, composition, attackerId, defenderId)` applies the attacker's per-aspect affinity boost and the defender's independent per-aspect resistance, returning the final damage that is passed to `IAttributeSystem.SetCurrentHp`. `CombatRoundResult.AspectComposition` is the point-in-time capture of the composition used (null = untyped).

### Ability strikes

`ResolveAbilityStrike(attackerId, defenderId, basePower, composition?)` is the seam for offensive abilities. It skips the hit/miss roll (abilities don't miss in the current model) and accepts a caller-supplied composition instead of reading the entity's affinity. `AbilityInvocationPipeline` uses this after `IAbilitySystem.Activate` returns an `OffensivePower`.

### Outcomes

`CombatRoundOutcome`: `Hit`, `Miss`, `MobDied` (HP ≤ 0 for a `MobDataComponent` entity), `PlayerIncapacitated` (HP ≤ 0 for a `CharacterComponent` entity). `CombatTickHandler` reads each result's outcome, in strike order, and routes accordingly — it publishes events; the system returns results.

## Interface

- [`ICombatSystem.cs`](../../../Core/Modules/Combat/Systems/ICombatSystem.cs) — `CanBeAttacked`, `TryStartCombat`, `EndCombat`, `Disengage`, `DisengageAll`, `PlanExchanges`, `ResolveExchange`, `ResolveMeleeStrike`, `ResolveAbilityStrike`. Pure: returns `CombatExchange` and `CombatRoundResult` values; never touches the bus or persistence.

## Considerations

- **`CombatStateComponent` is not `[Persistent]`** (INV-14 by exclusion) — see [combat.md](combat.md) § How it works.
- **`ICombatSystem` calls `IEntityStateService` only to start a fight** (Domain→Domain is permitted per INV-2), so the two flags and the two pairings change together or not at all. Leaving a fight (`ExitState`) stays with the commands and handlers that bridge the two services.
- **`DefenderName` point-in-time capture.** `CombatTickHandler` reads `MobDataComponent.Name` from the mob entity **before** publishing `CombatEndedEvent(MobDied)` so `CombatHandler` can render the kill narrative from the payload without accessing a destroyed entity.
- **`flee` always succeeds.** No fail-chance roll. A skills slice can add a chance-to-fail mechanic if needed.
- **No mob aggro.** `TryStartCombat` is a public seam; a future mob-AI tick calls it directly when aggro conditions are met.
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

## Related

- [`combat.md`](combat.md) — the holistic feature view and player surfaces.
- [Combat journey](../../architecture/flows/flow-17-kill-mob-combat-initiation.md) — the runtime path for initiation, round pulse, and flee.
- [`systems.md`](../../reference/systems.md) · [`components.md`](../../reference/components.md) — `ICombatSystem` and `CombatStateComponent` in the generated indexes.
- [`../../roadmap/completed/slice-9-combat.md`](../../roadmap/completed/slice-9-combat.md) — as-built record and notable design decisions.
- **Character stats** (not yet migrated) — `IStatSystem` is the stat aggregation seam; see [`../character-stats/stat-system.md`](../character-stats/stat-system.md).
- [`../effects/effect-system.md`](../effects/effect-system.md) — effect modifiers feed into `IStatSystem.Get`; combat reads effect-modified stats transparently.
