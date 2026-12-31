# Commands Reference

Living catalog of every registered command. Commands are the thinnest layer — they declare a schema and delegate to domain systems or events. See [`../features/commands/command-framework.md`](../features/commands/command-framework.md) for the framework design.

**Grouping:** by `CommandCategory`. Within each category, alphabetical by primary verb.

**`MatchingMode`** — every command declares `CommandMatchingMode.Partial` (prefix resolution enabled; player commands) or `CommandMatchingMode.Full` (exact match required; admin commands). See [`../features/commands/command-framework.md`](../features/commands/command-framework.md) for the three-phase lookup rules and `IVerbRegistry` for the read-only interface that exposes the command namespace to `HelpCommand` and future tab-completion.

---

## Player commands

### `affects`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Effects/Commands/AffectsCommand.cs`  
**Description:** Lists all effects currently active on the invoking player, including effect id, category, power (signed), and remaining duration (or `permanent` for `UntilRemoved` effects). Writes "You have no active effects." when the effects list is empty. No events fired.  
**Usage:** `affects`  
**Schema:** no arguments  
**Dependencies:** `IEffectSystem`  
**Events:** none

---

### `abilities`

**Aliases:** none
**MatchingMode:** `Partial`
**Location:** `Core/Modules/Abilities/Commands/AbilitiesCommand.cs`
**Description:** Lists known abilities that are not classified as Skill-kind or Spell-kind (future kinds such as stances, racials, feats). When the known set contains only skills/spells, writes "You have no other abilities. Use 'skills' to see your skills and 'spells' to see your spells." When nothing is known at all, writes "You have no abilities. Use 'skills' or 'spells' to see what can be learned." No events fired.
Each line ends with the **rank block** — the ability track's rank and `xp <earned>/<next threshold>` (prog-6). Rank is display-only: it rises with use but grants no power.
**Usage:** `abilities`
**Schema:** no arguments
**Dependencies:** `IAbilitySystem`, `IAbilityRegistry`, `IProgressionSystem`
**Events:** none

---

### `cast` / `c`

**Aliases:** `c`
**MatchingMode:** `Partial`
**Location:** `Core/Modules/Abilities/Commands/CastCommand.cs`
**Description:** Invokes a known Active Spell. Spell argument is resolved via `KnownSpellResolver` (prefix-matched against known Active Spells by id and display name). Delegates the full invocation pipeline to `AbilityInvocationPipeline`: target resolution (Self → actor, explicit `TargetSpec` → `IRoomContentsSystem.TryFindMob` then `CanBeAttacked`, in-combat → current opponent, offensive + no token → "{spell} whom?" prompt), combat entry for offensive spells not already fighting, `IAbilitySystem.Activate` with `resolveOffensiveExternally: true` for offensive spells, event publication, and `ICombatSystem.ResolveAbilityStrike` for offensive spells. On no spell match: "You don't know that spell."
**Usage:** `cast <spell> [target]`
**Schema:** `Token string "spell"` (required, `KnownSpellResolver`), `RestOfLine TargetSpec "target"` (optional; `cast <spell> 2.rat`)
**Dependencies:** `IAbilityRegistry`, `KnownSpellResolver`, `AbilityInvocationPipeline`
**Events:** `CombatStartedEvent` (offensive, opens combat), `AbilityActivatedEvent`, `EffectAppliedEvent` (per applied effect), `AbilityStrikeResolvedEvent` (offensive only)

---

### `skills`

**Aliases:** none
**MatchingMode:** `Partial`
**Location:** `Core/Modules/Abilities/Commands/AbilitiesCommand.cs`
**Description:** Lists all known Skill-kind abilities. For each Active Skill shows the invocation verb (`[invoke: <id>]`) alongside the standard ability display line (id, Kind, Activation, Targeting, costs, cooldown) and the **rank block** — the ability track's rank and `xp <earned>/<next threshold>` (prog-6). Rank is display-only: it rises with use but grants no power. A skill that has never earned shows rank 0 rather than being omitted. Writes "You know no skills." when empty. Footer cross-reference to `spells` and `help <skill-name>`. No events fired.
**Usage:** `skills`
**Schema:** no arguments
**Dependencies:** `IAbilitySystem`, `IAbilityRegistry`, `IProgressionSystem`
**Events:** none

---

### `spells`

**Aliases:** none
**MatchingMode:** `Partial`
**Location:** `Core/Modules/Abilities/Commands/AbilitiesCommand.cs`
**Description:** Lists all known Spell-kind abilities. For each Active Spell shows the invocation form (`[invoke: cast <id>]`) alongside the standard ability display line. Writes "You know no spells." when empty. Footer cross-reference to `skills` and `help <spell-name>`. No events fired.
Each line ends with the **rank block** — the ability track's rank and `xp <earned>/<next threshold>` (prog-6). Rank is display-only: it rises with use but grants no power.
**Usage:** `spells`
**Schema:** no arguments
**Dependencies:** `IAbilitySystem`, `IAbilityRegistry`, `IProgressionSystem`
**Events:** none

---

### `commands`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** [`Core/Modules/Help/Commands/CommandsCommand.cs`](../../Core/Modules/Help/Commands/CommandsCommand.cs)  
**Description:** Prints a category-grouped one-line index of all commands visible to the caller. Same visibility filtering as `help` (admin commands hidden when their `RequiredPrivileges` are unsatisfied). See [`../features/help/help-system.md`](../features/help/help-system.md).  
**Usage:** `commands`  
**Schema:** no arguments  
**Events:** none  
**UsableWhileIncapacitated:** `true`

---

### `equipment` / `eq`

**Aliases:** `eq`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Items/Commands/EquipmentCommand.cs`  
**Description:** Lists all items currently worn or wielded by the player, grouped by slot. Renders an `EquipmentDisplayMessage` (slot label + item name table, ordered by `WornSlot` enum ordinal). Writes "You are not wearing anything." when all slots are empty. No events fired.  
**Usage:** `equipment`  
**Schema:** no arguments  
**Dependencies:** `EntityService`  
**Events:** none

---

### `drop`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Items/Commands/DropCommand.cs`  
**Description:** Drops a named item from the player's inventory to the ground in the current room. The `TargetSpec` resolves through `IItemSystem.TryFindItemInInventory(invoker, invoker, spec)` over the carried order the `inventory` readout shows (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting)). On no match: "You aren't carrying that." `IItemSystem.DropToRoom` mutates ECS state; the command saves nothing (the periodic flush covers the player); the item entity is **not** saved (drop-and-vanish policy — see [`../features/items/item-inventory-system.md`](../features/items/item-inventory-system.md)). Broadcasts drop messages to the room via `ItemInteractionHandler`.  
**Usage:** `drop <item>`  
**Schema:** `RestOfLine TargetSpec "item"` (required)  
**Dependencies:** `IItemSystem`, `EntityService`, `IEventBus`  
**Events:** `ItemDroppedEvent`

---

### `down` / `d`

**Aliases:** `d`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Movement/Commands/MoveCommand.cs`  
**Description:** Move down if an exit exists. If the invoker is in the `Resting` state, exits it first with "You stop resting and stand up." before attempting the move.  
**Usage:** `down`  
**Schema:** no arguments  
**Dependencies:** `IMovementSystem`, `IEntityStateService`, `IEventBus`  
**Events:** `PlayerMovedEvent`; `EntityStateChangedEvent` (conditional — only when breaking rest)

---

### `east` / `e`

**Aliases:** `e`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Movement/Commands/MoveCommand.cs`  
**Description:** Move east if an exit exists. If the invoker is in the `Resting` state, exits it first with "You stop resting and stand up." before attempting the move.  
**Usage:** `east`  
**Schema:** no arguments  
**Dependencies:** `IMovementSystem`, `IEntityStateService`, `IEventBus`  
**Events:** `PlayerMovedEvent`; `EntityStateChangedEvent` (conditional — only when breaking rest)

---

### `flee`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Combat/Commands/FleeCommand.cs`  
**Description:** Exits combat immediately. Always succeeds — no fail roll in Phase 3. Checks `IEntityStateService.IsInState(InCombat)`; if not in combat writes "You are not in combat." and returns. Reads `CombatStateComponent.OpponentEntityId`, calls `ICombatSystem.Disengage`, exits `InCombat` for the player and, only when no other fighter remains, for the mob, then publishes `CombatEndedEvent(PlayerFled)`. Output via `CombatHandler`.  
**Usage:** `flee`  
**Typed output:** refusal is a `CommandRefusalMessage` (`NotInCombat`), written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`.  
**Schema:** no arguments  
**Dependencies:** `ICombatSystem`, `IEntityStateService`, `EntityService`, `IEventBus`  
**Events:** `CombatEndedEvent`

---

### `get`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Items/Commands/GetCommand.cs`  
**Description:** Picks up a named item from the ground in the current room and adds it to the player's inventory. The `TargetSpec` resolves through `IItemSystem.TryFindItemInRoom(invoker, room, spec)` over the room view's item order (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting)). On no match: "You don't see that here." `IItemSystem.MoveToInventory` mutates ECS state (removes `LocationComponent` from item, appends to `InventoryComponent`); the command saves nothing; the periodic flush writes both. Broadcasts pickup messages to the room via `ItemInteractionHandler`.  
**Usage:** `get <item>`  
**Typed output:** refusals are `CommandRefusalMessage` (`NoLocation`, `MissingArgument`, `TargetNotFound`), written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`.  
**Schema:** `RestOfLine TargetSpec "item"` (required)  
**Dependencies:** `IItemSystem`, `EntityService`, `IEventBus`  
**Events:** `ItemPickedUpEvent`

---

### `help` / `?`

**Aliases:** `?`  
**MatchingMode:** `Partial`  
**Location:** [`Core/Modules/Help/Commands/HelpCommand.cs`](../../Core/Modules/Help/Commands/HelpCommand.cs)  
**Description:** With no argument, lists all commands visible to the caller grouped by category, then a **Topics** block (`id — title`) when any help topics exist. With an argument (the rest of the line; one pair of surrounding quotes stripped), resolves through `IHelpLookupSystem`: exact verb → exact topic → exact ability, then verb prefix → topic prefix → ability prefix, visibility-gated (admin commands never match for players). A multi-word query tries topics/abilities with the whole query first (`help getting started`), then its first word as a verb (`help kill orc` → `kill`). Ambiguous verb or topic prefixes prompt with candidates; an ambiguous ability prefix is "No help found". A topic writes `HelpTopicMessage`; administrators also get the origin footer (`HelpTopicOriginMessage`). Typing `skills`/`spells`/`abilities` appends a global ability catalog. See [`../features/help/help-system.md`](../features/help/help-system.md).  
**Usage:** `help [<command | topic | ability>]`  
**Schema:** optional `RestOfLine string "topic"`  
**Events:** none  
**UsableWhileIncapacitated:** `true`

---

### `inventory` / `inv` / `i`

**Aliases:** `inv`, `i`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Items/Commands/InventoryCommand.cs`  
**Description:** Lists what the player is carrying, in carried order, identical items stacked (`IItemSystem.GetInventoryRows`): an `InventoryListMessage` of `ListingRow(Name, Count)` rows, rendered as `"You are carrying:"` + one line per row with a leading `(xN)` for a stack. This is the order `drop`/`wear`/`sell` ordinals count. If inventory is empty, writes "You are carrying nothing." No events fired.  
**Usage:** `inventory`  
**Schema:** no arguments  
**Dependencies:** `IItemSystem`, `EntityService`  
**Events:** none

---

### `kill` / `k`

**Aliases:** `k`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Combat/Commands/KillCommand.cs`  
**Description:** Initiates melee combat with a mob in the current room. Guards: if already `InCombat` writes "You are already fighting!" and returns. Resolves the `TargetSpec` via `IRoomContentsSystem.TryFindMob` over the room view's mob order (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting)); on no match writes "You don't see that here."; a pick failing `ICombatSystem.CanBeAttacked` is refused (never skipped to the next match). Calls `ICombatSystem.TryStartCombat`, which puts player and mob in `InCombat` and attaches `CombatStateComponent` on both, or changes nothing and returns a reason the command refuses with (the player's own state reason, or "You can't do that right now." when the target is blocked). Publishes `CombatStartedEvent`; output via `CombatHandler`.  
**Usage:** `kill <target>`  
**Typed output:** refusals are `CommandRefusalMessage` (`MissingArgument`, `AlreadyInCombat`, `TargetNotFound`, `TargetProtected`, `StateBlocked`), written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`.  
**Schema:** `RestOfLine TargetSpec "target"` (required)  
**Dependencies:** `ICombatSystem`, `IRoomContentsSystem`, `IEntityStateService`, `EntityService`, `IEventBus`, `ILogger<KillCommand>`  
**Events:** `CombatStartedEvent`

---

### `consider` / `con`

**Aliases:** `con` (an exact alias, so it wins over prefix resolution; `conf`/`config` still reach `config`)  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Progression/Commands/ConsiderCommand.cs`  
**Description:** Sizes up a mob in the current room and prints **one** descriptive line saying how dangerous it is relative to the invoker — never a number, ratio, tier or band. Targets mirror `kill`: `IRoomContentsSystem.TryFindMob` over the room view's mob order (`consider 2.rat` is the rat `kill 2.rat` attacks). No argument → "Consider whom?"; `self`/`me`, or a miss whose same `TargetSpec` matches a room item or a carried item (`IItemSystem`) → "You can only size up creatures."; any other miss, including another player's name → "You don't see that here."; a mob failing `ICombatSystem.CanBeAttacked` (untargetable, e.g. a hub shopkeeper) → "\<Name\> is not something you can fight." with no label. Otherwise `IRelativePowerSystem.Relate(invoker, mob)` labels the reading — *trivial* from the effective-power ratio (the anti-grind floor), every other label from the **rung distance** (band steps target − invoker plus the mob scale's offset; easy < 1 ≤ even < 2 ≤ dangerous < 3 ≤ deadly, so the label means a hunting-ladder outcome) — and the command prints that label's fixed phrase (trivial "…would be no challenge at all." · easy "…should be easy prey." · even "…looks like an even fight." · dangerous "…looks dangerous." · deadly "…would almost certainly kill you."); an unreadable reading prints "You can't tell how dangerous \<Name\> is.". `<Name>` is `MobDataComponent.Name` with its first character upper-cased. Read-only and free: no state change, round, resource or cooldown; usable in combat.  
**Usage:** `consider <target>`  
**Typed output:** the label line is a `ConsiderNarrationMessage` (`TargetName`, `Label`; `null` when unreadable). Refusals are `CommandRefusalMessage` written through `RefuseAsync` (dispatch outcome `Rejected`): `MissingArgument` ("Consider whom?"), `TargetNotFound` (both "You can only size up creatures." and "You don't see that here."), `TargetProtected` (untargetable). The playtest walker's consider probe branches on these kinds.  
**Schema:** `RestOfLine TargetSpec "target"` (optional, so it can answer "Consider whom?")  
**Dependencies:** `IRelativePowerSystem`, `ICombatSystem`, `IRoomContentsSystem`, `IItemSystem`, `EntityService`, `IEventBus`  
**Events:** `MobConsideredEvent(PlayerEntityId, MobBlueprintId, DangerLabel)` — published **only on a successful label**; never on a refusal, not-found, untargetable target or unreadable reading  
**UsableWhileIncapacitated:** `false` (default)

---

### `look` / `l`

**Aliases:** `l`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/World/Commands/LookCommand.cs`  
**Description:** With no argument, displays the current room description, visible exits, other players present, and items on the ground (via `IBroadcastSystem.SendRoomDescriptionAsync`). The room view lists exits → other players → mobs → items, identical mobs and items stacked with a leading `(xN)`. With a target argument, `ILookSystem.TryFindTarget` counts one sequence — players → mobs → room items → carried → worn (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting)) — and prints the target's name and description, or "You see nothing special about {name}." when it has none (a player always). Writes "You don't see that here." on a miss.  
**Usage:** `look [target]`  
**Schema:** `RestOfLine TargetSpec "target"` (optional)  
**Dependencies:** `EntityService`, `IBroadcastSystem`, `ILookSystem`  
**Events:** none

---

### `north` / `n`

**Aliases:** `n`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Movement/Commands/MoveCommand.cs`  
**Description:** Move north if an exit exists. If the invoker is in the `Resting` state, exits it first with "You stop resting and stand up." before attempting the move.  
**Usage:** `north`  
**Schema:** no arguments  
**Dependencies:** `IMovementSystem`, `IEntityStateService`, `IEventBus`  
**Events:** `PlayerMovedEvent`; `EntityStateChangedEvent` (conditional — only when breaking rest)

---

### `remove`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Items/Commands/RemoveCommand.cs`  
**Description:** Takes off a worn or wielded item and returns it to the player's inventory. The `TargetSpec` resolves through `IEquipmentSystem.TryFindEquippedItem(invoker, invoker, spec)` in `WornSlot` order, the order the `equipment` readout uses (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting)). On no match: "You aren't wearing that." `IEquipmentSystem.RemoveItem` clears the slot(s) in `EquipmentComponent` and appends the item id to `InventoryComponent`; player entity is saved immediately. Broadcasts remove messages to the room via `EquipmentInteractionHandler`.  
**Usage:** `remove <item>`  
**Schema:** `RestOfLine TargetSpec "item"` (required)  
**Dependencies:** `IEquipmentSystem`, `IEventBus`, `IPersistenceSystem`  
**Events:** `ItemUnequippedEvent`

---

### `rest`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Regeneration/Commands/RestCommand.cs`  
**Description:** Enters the `Resting` state, accelerating regeneration of all resource pools (HP/Mana/Stamina/Astra) to every-tick rate. Blocked while `InCombat` or `Incapacitated` (writes the `failReason` from `IEntityStateService`). Writes "You are already resting." if already in `Resting` state. On success writes "You sit down and begin to rest."  
**Usage:** `rest`  
**Schema:** no arguments  
**Typed output:** the two refusals ("already resting", and the state service's `failReason` while in combat) are `CommandRefusalMessage(rest, StateBlocked)`, written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`. Telnet text is unchanged.  
**Dependencies:** `IEntityStateService`, `IEventBus`  
**Events:** `EntityStateChangedEvent`

---

### `list`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Shopping/Commands/ListCommand.cs`  
**Description:** Browses a shopkeeper's wares — base stock and the buy-back shelf together — showing each item's name and compute-on-read buy price (via `CurrencyFormatter`); acquired (buy-back) rows are flagged, and identical rows (same blueprint, name, price and shelf) stack with a leading `(xN)` (`IShopSystem.GetListing(observer, shop)`) — the order `buy` ordinals count. The shopkeeper may be named (`IRoomContentsSystem.TryFindMob`; a pick without a shop gets the `NoShopkeeper` refusal) or, on no argument or a miss, defaults to the room's first shopkeeper (`IShopSystem.TryFindShopkeeper`). No state mutation. (Distinct from the admin `listents` entity inspector.)  
**Usage:** `list [shopkeeper]`  
**Typed output:** a `ShopListingMessage` (one `ShopListingLine` per row); refusals are `CommandRefusalMessage` (`NoLocation`, `NoShopkeeper`), written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`.  
**Schema:** `RestOfLine TargetSpec "shopkeeper"` (optional)  
**Dependencies:** `IShopSystem`, `EntityService`, `ICurrencyRegistry`, `IRoomContentsSystem`  
**Events:** none

---

### `buy`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Shopping/Commands/BuyCommand.cs`  
**Description:** Buys a named item from the shopkeeper in the current room — works for both base stock and buy-back-shelf items (same verb). Resolves the room's shopkeeper (`IShopSystem.TryFindShopkeeper`) and the item (`IShopSystem.TryFindStockItem` over the `list` order (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting)); an unaffordable pick is refused, never swapped for a cheaper match), calls `IShopSystem.TryResolveBuy` (price + affordability), and on success does `IWalletSystem.Transfer(player → till)` + `IItemSystem.MoveBetweenInventories(shop → player)` and publishes `ItemBoughtEvent`. Insufficient funds → refusal, no mutation. All pricing/affordability rules live in `IShopSystem` (INV-8).  
**Usage:** `buy <item>`  
**Typed output:** refusals are `CommandRefusalMessage` (`NoLocation`, `MissingArgument`, `NoShopkeeper`, `NotStocked`, `Declined`), written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`.  
**Schema:** `RestOfLine TargetSpec "item"` (required)  
**Dependencies:** `IShopSystem`, `IItemSystem`, `IWalletSystem`, `EntityService`, `IEventBus`  
**Events:** `ItemBoughtEvent`

---

### `sell`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Shopping/Commands/SellCommand.cs`  
**Description:** Sells a named item from the player's inventory (`IItemSystem.TryFindItemInInventory`, carried order (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting))) to the room's shopkeeper (`IShopSystem.TryFindShopkeeper`). Calls `IShopSystem.TryResolveSell` (price = `Value × SellRatio`; rejects `Value == 0`; checks the till can afford; returns the clock-derived `ExpiresAt`), then `IWalletSystem.Transfer(till → player)` + `IItemSystem.MoveBetweenInventories(player → shop)`, stamps `ShopStockComponent { Acquired, ExpiresAt }`, and publishes `ItemSoldEvent`. Dry till or valueless item → refusal, no mutation.  
**Usage:** `sell <item>`  
**Typed output:** refusals are `CommandRefusalMessage` (`NoLocation`, `MissingArgument`, `NoShopkeeper`, `NotCarrying`, `Declined`), written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`.  
**Schema:** `RestOfLine TargetSpec "item"` (required)  
**Dependencies:** `IShopSystem`, `IItemSystem`, `IWalletSystem`, `EntityService`, `IEventBus`  
**Events:** `ItemSoldEvent`

---

### `score`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Attributes/Commands/ScoreCommand.cs`  
**Description:** Displays the invoking player's Level, HP (`CurrentHp/MaxHp`, effective), Mana, Stamina, Astra, the four attributes (Mind, Body, Spirit, Attunement), the derived `Attack` and `Defense` (effective `Get(AttackPower)`/`Get(Defense)` — the values combat uses), and the current respawn room blueprint id (from `RespawnComponent.RoomBlueprintId`; shows `(starting room)` when null). Also shows a highlighted `** INCAPACITATED — bleeding out **` status line when the player is currently incapacitated (from `IEntityStateService`). If `AttributesComponent` or `PoolsComponent` are absent (pre-hydration edge case), defaults are shown. No events fired.  
**Usage:** `score`  
**Schema:** no arguments  
**Dependencies:** `EntityService`, `IStatSystem`, `IEntityStateService`  
**Events:** none  
**UsableWhileIncapacitated:** `true`

---

### `progress`

**Aliases:** none
**MatchingMode:** `Partial`
**Location:** `Core/Modules/Progression/Commands/ProgressCommand.cs`
**Description:** Displays the invoking player's progression. First a **score-track** block — one row per attribute/pool track ever awarded, showing improvement count, cumulative XP, and XP-to-next-threshold. Then, when any exist, a separate **ability-track** block showing rank, cumulative XP, and XP-to-next per ability (prog-6). The two are shown separately because score improvements grant power and ability rank does not. Empty on both means the player has never earned XP. No events fired.
**Usage:** `progress`
**Schema:** no arguments
**Dependencies:** `IProgressionSystem`
**Events:** none
**UsableWhileIncapacitated:** `true`

---

### `config` / `toggle`

**Aliases:** `toggle`
**MatchingMode:** `Partial`
**Location:** `Core/Modules/Preferences/Commands/ConfigCommand.cs`
**Description:** Lists or changes the invoking player's settings (prog-6). Bare `config` writes a `PreferenceListMessage` — every registered preference with its current state and description. `config <name>` flips one; `config <name> on|off` sets it explicitly. Setting names may be shortened to any **unambiguous** prefix; an ambiguous prefix is rejected rather than guessed. Settings are stored on `PlayerConfigurationComponent` and survive restart. Shipped settings: `progressionxp` (default on), `progressionimprove` (default on) — see [`../features/preferences/preference-system.md`](../features/preferences/preference-system.md).
**Usage:** `config [<name> [on|off]]`
**Schema:** `Token string "name"` (optional), `Token string "state"` (optional — `on`/`yes`/`true`/`enable`/`enabled`/`1` or `off`/`no`/`false`/`disable`/`disabled`/`0`)
**Dependencies:** `IPreferenceSystem`, `IEventBus`
**Events:** `PreferenceChangedEvent` — published on every successful set, including a set to the value the preference already held
**UsableWhileIncapacitated:** `true`

---

### `say`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** [`Core/Modules/Chat/Commands/SayCommand.cs`](../../Core/Modules/Chat/Commands/SayCommand.cs)  
**Description:** Broadcasts a message to all players in the current room. See [`../features/communication/chat-system.md`](../features/communication/chat-system.md) for the pipeline design.  
**Usage:** `say <message>`  
**Schema:** `RestOfLine string "message"` (required)  
**Events:** `PlayerSaidEvent`

---

### `south` / `s`

**Aliases:** `s`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Movement/Commands/MoveCommand.cs`  
**Description:** Move south if an exit exists. If the invoker is in the `Resting` state, exits it first with "You stop resting and stand up." before attempting the move.  
**Usage:** `south`  
**Schema:** no arguments  
**Dependencies:** `IMovementSystem`, `IEntityStateService`, `IEventBus`  
**Events:** `PlayerMovedEvent`; `EntityStateChangedEvent` (conditional — only when breaking rest)

---

### `stand` / `wake`

**Aliases:** `wake`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Regeneration/Commands/StandCommand.cs`  
**Description:** Exits the `Resting` state. Writes "You are already standing." if not currently resting (no `ExitState` call in that path). On success writes "You stand up." and publishes `EntityStateChangedEvent`.  
**Usage:** `stand`  
**Schema:** no arguments  
**Typed output:** the "already standing" refusal is a `CommandRefusalMessage(stand, StateBlocked)`, written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`. Telnet text is unchanged.  
**Dependencies:** `IEntityStateService`, `IEventBus`  
**Events:** `EntityStateChangedEvent`

---

### `up` / `u`

**Aliases:** `u`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Movement/Commands/MoveCommand.cs`  
**Description:** Move up if an exit exists. If the invoker is in the `Resting` state, exits it first with "You stop resting and stand up." before attempting the move.  
**Usage:** `up`  
**Schema:** no arguments  
**Dependencies:** `IMovementSystem`, `IEntityStateService`, `IEventBus`  
**Events:** `PlayerMovedEvent`; `EntityStateChangedEvent` (conditional — only when breaking rest)

---

### `wear`

**Aliases:** none  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Items/Commands/WearCommand.cs`  
**Description:** Puts on a wearable or wieldable item from the player's inventory. The `TargetSpec` resolves through `IItemSystem.TryFindItemInInventory` over the carried order (an ordinal picks the Nth match: [Targeting](../features/commands/command-framework.md#targeting)); an unwearable pick is refused, never skipped. Validates the item has `ItemDataComponent.WornSlots` populated; if not, writes "You can't wear that." `IEquipmentSystem.EquipItem` handles the full slot lifecycle: implicitly removes any item occupying the target slot(s) (silently, no event), then moves the new item from `InventoryComponent` into `EquipmentComponent.Slots`. Player entity is saved immediately. Broadcasts wear messages via `EquipmentInteractionHandler`.  
**Usage:** `wear <item>`  
**Typed output:** refusals are `CommandRefusalMessage` (`MissingArgument`, `NotCarrying`, `NotWearable`), written through `RefuseAsync`, so the dispatch reports `CommandOutcome.Rejected`.  
**Schema:** `RestOfLine TargetSpec "item"` (required)  
**Dependencies:** `IItemSystem`, `IEquipmentSystem`, `IEventBus`, `IPersistenceSystem`  
**Events:** `ItemEquippedEvent`

---

### `west` / `w`

**Aliases:** `w`  
**MatchingMode:** `Partial`  
**Location:** `Core/Modules/Movement/Commands/MoveCommand.cs`  
**Description:** Move west if an exit exists. If the invoker is in the `Resting` state, exits it first with "You stop resting and stand up." before attempting the move.  
**Usage:** `west`  
**Schema:** no arguments  
**Dependencies:** `IMovementSystem`, `IEntityStateService`, `IEventBus`  
**Events:** `PlayerMovedEvent`; `EntityStateChangedEvent` (conditional — only when breaking rest)

---

## Admin commands

All admin commands require `AdminRequirement`. The dispatcher enforces this via `IAuthorizationChecker`; no per-command `IsPrivileged` call is needed or permitted.

---

### `area`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/AreaCommand.cs`  
**Description:** Inspects an area entity. Without an argument, shows the area for the room the invoker is currently in. With a blueprint id, inspects the named area entity. Displays the area name, description, aspect affinities (if any), the designation (or `undesignated`) with the area's out-of-designation placements (`IAreaPlacementSystem.Findings`, one `PlacementFinding.Describe()` line each, or `none`), and the list of rooms assigned to the area (name + blueprint id per room). Writes an error if the current room has no area assignment, or if the given blueprint id is not found. No events fired.  
**Usage:** `area [blueprintId]`  
**Schema:** `Token string "blueprintId"` (optional)  
**Dependencies:** `IAreaSystem`, `IAreaPlacementSystem`, `EntityService`  
**Events:** none  
**RequiredPrivileges:** `AdminRequirement`

---

### `areaset`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/AreaSetCommand.cs`  
**Description:** Sets a property on an area blueprint; the area member of the `setitem`/`setmob` family (`setarea` assigns a room to an area). `name` and `description` take free text. `designation` takes `<tier> <band>` or `<tier> <band>-<band>` (for example `0 1-2`), or `clear`/`none` to remove it (`AreaDesignation.TryParseOrClear`). `IAreaBuilderSystem` updates the registered template and the live area entity (INV-21); the command writes the area YAML via `IAreaContentWriter`, publishes the audit event and echoes the result. A parse error, a malformed designation (`AreaDesignationValidation`), an unknown property or an unknown area writes an error and changes nothing. See [`../features/world/area-model.md`](../features/world/area-model.md#area-designation).  
**Usage:** `areaset <areaBlueprintId> <name|description|designation> <value>`  
**Schema:** `Token string "blueprintId"` (required), `Token string "property"` (required: `name`, `description`, `designation`), `RestOfLine string "value"` (required)  
**Dependencies:** `IAreaBuilderSystem`, `IAreaContentWriter`, `IEventBus`  
**Events:** `AreaPropertySetByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `defs`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/DefsCommand.cs`  
**Description:** Generic inspector over every definition registry. Without an id, lists all defined ids in the family. With an id, dumps the full definition. Families: `aspect`, `ability`, `effect`, `score`. Aspect ids are parsed as `AspectId` enum values (case-insensitive); ability and effect ids are string-keyed; score ids are parsed as `ScoreId` enum values. Returns an error message for unknown families or ids. Admin-gated (`AdminRequirement`).  
**Usage:** `defs <family> [id]`  
**Schema:** `Token string "family"` (required), `RestOfLine string "id"` (optional)  
**Dependencies:** `IAspectRegistry`, `IAbilityRegistry`, `IEffectRegistry`, `IStatRegistry`  
**Events:** none  
**RequiredPrivileges:** `AdminRequirement`

---

### `affect`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Effects/Commands/AffectCommand.cs`  
**Description:** Applies a named effect from the `IEffectRegistry` to the specified target. Target is resolved by character name (connected players only) or by raw `uint` entity id. If an optional `power` integer is provided, the definition's `BaseMagnitude` and `PowerScalingFormula` are overridden — useful for testing effect boundaries. Returns an error if the effect id is not in the registry, the target cannot be resolved, or `HighestWins` blocks application (existing effect has equal or greater power).  
**Usage:** `affect <target> <effectId> [power]`  
**Schema:** `Token string "target"` (required), `Token string "effectId"` (required), `Token string "power"` (optional)  
**Dependencies:** `IEffectSystem`, `IEffectRegistry`, `EntityService`, `IEventBus`, `ISessionManager`  
**Events:** `EffectAppliedEvent`, `EffectAppliedByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `listents`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/ListEntitiesCommand.cs`  
**Description:** Prints a tabular view of all entities of a given type. Accepts `area` or `room` (case-insensitive). Unknown type token → error message. Columns: Name | ShortDesc (first 15 chars) | BlueprintId (entity id if no `BlueprintComponent`). No events fired. (Renamed from `list` in slice 12-c so the player shop-browse verb `list` owns the unqualified verb.)  
**Usage:** `listents <area|room>`  
**Schema:** `Token string "type"` (required: `area` or `room`)  
**Dependencies:** `EntityService`  
**Events:** none  
**RequiredPrivileges:** `AdminRequirement`

---

### `mkarea`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/MkareaCommand.cs`  
**Description:** Creates an ad-hoc area entity. Delegates to `IAreaBuilderSystem.CreateArea`; the area gets `AreaComponent` + `BlueprintComponent` (no `PersistentEntity`). Writes the `AreaTemplate` to YAML via `IAreaContentWriter` before publishing the audit event. Prints the blueprint id (format `area.adhoc.<shortid>`) so the admin can configure it with `setarea`.  
**Usage:** `mkarea [name]`  
**Schema:** `RestOfLine string "name"` (optional, default `"New Area"`)  
**Dependencies:** `IAreaBuilderSystem`, `IAreaContentWriter`, `IEventBus`  
**Events:** `AreaCreatedByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `mkitem`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Items/Commands/MkitemCommand.cs`  
**Description:** Creates an ad-hoc item blueprint placed in the invoker's room. First validates the room (a live room with a registered `RoomTemplate`; on refusal nothing is created), then `IItemBuilderSystem.CreateItem` registers the template (written to YAML), and `IRoomBuilderSystem.AddSpawnRule(room, bp, 1, 300)` adds a count-1 rule — the room template, live component and YAML are updated and the instance spawns now (world content, no `PersistentEntity`, no save). The confirmed entity is that rule's tracked instance: picked up, it respawns after 300 s. Prints the blueprint id (format `item.adhoc.<shortid>`).  
**Usage:** `mkitem [name]`  
**Schema:** `RestOfLine string "name"` (optional, default `"an item"`)  
**Events:** `ItemCreatedByAdminEvent` (the rule's instance), `SpawnRuleAuthoredByAdminEvent` (`Added`)

---

### `mkmob`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Mobs/Commands/MkMobCommand.cs`  
**Description:** Creates an ad-hoc mob blueprint placed in the invoker's room. Same path as `mkitem`: validate the room first → `IMobBuilderSystem.CreateMob` (template only, YAML written) → `IRoomBuilderSystem.AddSpawnRule(room, bp, 1, 300)` (room template, live component, tracker, room YAML). The confirmed mob is the rule's tracked instance and respawns 300 s after it dies. Prints the blueprint id (format `mob.adhoc.<shortid>`).  
**Usage:** `mkmob [name]`  
**Schema:** `RestOfLine string "name"` (optional, default `"a mob"`)  
**Events:** `MobCreatedByAdminEvent` (the rule's instance), `SpawnRuleAuthoredByAdminEvent` (`Added`)

---

### `spawnrule`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/SpawnRuleCommand.cs`  
**Description:** Inspects or authors the invoker's room's spawn rules. With no action it is read-only: per rule, id, blueprint, live/count, respawn delay and next respawn (`ISpawnSystem.DescribeRoom`). `add <blueprintId> [count] [delaySeconds] [id]` (count 1–20, default 1; delay default 300; id minted when omitted), `set <ruleId> <count|delay|blueprint> <value>` and `remove <ruleId>` go through `IRoomBuilderSystem`, which updates the registered `RoomTemplate`, the live `SpawnConfigComponent` and the tracker (`SyncRoom` — new/increased slots spawn now; shrinking detaches surplus instances, which live until they die or the world reloads); the command then writes the room YAML and publishes. After its confirmation it prints any out-of-designation finding the builder attached (`SpawnRuleAuthoringOutcome.WriteFindingsAsync`) as a `Warning:` line; the rule is saved either way. Refusals (not in a registered room, unknown blueprint, a room/area blueprint, unknown rule id, invalid count/delay/id) change nothing and publish nothing. No `SaveEntityAsync`. Wrong arity or a non-integer where one is required writes that sub-action's usage line.  
**Usage:** `spawnrule [add <blueprintId> [count] [delaySeconds] [id] | set <ruleId> <count|delay|blueprint> <value> | remove <ruleId>]`  
**Schema:** `Token SpawnRuleAction "action"` (optional: `Add`, `Set`, `Remove`; prefix-matched), `Token string "arg1"`…`"arg4"` (optional) — per-action arity checked in the command (no parser sub-action support yet).  
**Dependencies:** `EntityService`, `IRoomBuilderSystem`, `ISpawnSystem`, `SpawnRuleAuthoringOutcome` (shared with `mkmob`/`mkitem`: writes the room YAML + publishes the audit event), `IClock`  
**Events:** `SpawnRuleAuthoredByAdminEvent` (`Added`/`Updated`/`Removed`; not for the list form or a refusal)  
**RequiredPrivileges:** `AdminRequirement`

---

### `setitem`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Items/Commands/SetitemCommand.cs`  
**Description:** Sets a property on an item **blueprint**. Validates the id names a registered `ItemTemplate`; `IItemBuilderSystem` updates the template and every live world instance (never a `PersistentEntity`, e.g. a player-owned copy — INV-21); with no live instance only the template changes and the command still succeeds. Writes the template YAML via `IItemContentWriter`; no save. Properties: `name`, `description`, `keywords` (space-separated), `type`, `slot`, `value`, `bonus`, `clearbonus`, `tier` (mechanical Ascension tag, prog-3b), `band` (purely descriptive tag, prog-3b, replacing the one-axis `band` from prog-3).  
**Usage:** `setitem <blueprintId> <property> [value]`  
**Schema:** `Token string "blueprintId"` (required), `Token string "property"` (required: `name`, `description`, `keywords`, `type`, `slot`, `value`, `bonus`, `clearbonus`, `tier`, `band`), `RestOfLine string "value"` (optional — required for every property except `clearbonus`). For `keywords`, value is split on whitespace. For `type`, value must parse as `ItemType` enum. For `slot`, value is a space-separated list of `WornSlot` names (e.g. `mainhand`, `chest`, `legs`, `finger`, `wrist2`); an empty list clears `WornSlots`. For `value`, value must be a non-negative integer (base-unit Coin; 0 = valueless/non-saleable). For `bonus`, value is `<score> <amount>` where `<score>` is a `ScoreId` (e.g. `attackpower`, `defense`) and `<amount>` is an integer (0 removes that score's row; negative allowed for cursed gear) — add-or-replaces one worn-stat bonus row. `clearbonus` removes all bonus rows and takes no value. For `tier`, value must be an integer `0`–`6` (0 = unbanded/base); dual-writes the live `ItemDataComponent.Tier` and `ItemTemplate.Tier`. For `band`, value must be an integer `0`–`3` (0 = unbanded); dual-writes `ItemDataComponent.Band` and `ItemTemplate.Band`.  
**Events:** `ItemPropertySetByAdminEvent(AdminEntityId, BlueprintId, PropertyName, NewValue, InstancesUpdated)`

---

### `setmob`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Mobs/Commands/SetMobCommand.cs`  
**Description:** Sets a property on a mob **blueprint**. Validates the id names a registered `MobTemplate`; `IMobBuilderSystem` updates the template and every live world instance (never a `PersistentEntity` — INV-21); with no live instance only the template changes. Writes the updated template to YAML via `IMobContentWriter`; no save. Properties: `name`, `description`, `keywords` (space-separated), `type`, `level`, `hp`, `mind`, `body`, `spirit`, `attunement`, `maxmana`, `maxstamina`, `maxastra` (positive integer values), `protection` (flags), `tier` (mechanical Ascension tag, prog-2/3b), `band` (purely descriptive tag, prog-3b, replacing the one-axis `band` from prog-2), `xpscale` (per-mob kill-experience scale, prog-6), `shop`.  
**Usage:** `setmob <blueprintId> <property> <value>`  
**Schema:** `Token string "blueprintId"` (required), `Token string "property"` (required: `name`, `description`, `keywords`, `type`, `level`, `hp`, `mind`, `body`, `spirit`, `attunement`, `maxmana`, `maxstamina`, `maxastra`, `protection`, `tier`, `band`, `xpscale`, `shop`), `RestOfLine string "value"` (required). For `keywords`, value is split on whitespace. For `type`, value must parse as `MobType` enum. For numeric properties, value must be a positive integer. For `tier`, value must be an integer `0`–`6` (0 = unbanded/base); dual-writes the live `MobDataComponent.Tier` and `MobTemplate.Tier`. For `band`, value must be an integer `0`–`3` (0 = unbanded); dual-writes `MobDataComponent.Band` and `MobTemplate.Band`.  For `xpscale`, value must be a non-negative number (`1.0` = default, `0` = this mob's kills award nothing); dual-writes `MobDataComponent.XpScale` and `MobTemplate.XpScale`.  
**Events:** `MobPropertySetByAdminEvent(AdminEntityId, BlueprintId, PropertyName, NewValue, InstancesUpdated)`

---

### `setplayer`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Attributes/Commands/SetPlayerCommand.cs`  
**Description:** Sets a stat on a currently-connected player by character name (case-insensitive). Resolves player via `ISessionManager.GetAll()`. `hp` sets `MaxHp` and clamps `CurrentHp` if needed; pool current-value properties (`mana`, `stamina`, `astra`) clamp to their respective max. Attribute setters delegate to `IAttributeSystem`. Saves the player entity immediately. Protected by `AdminRequirement`.  
**Usage:** `setplayer <characterName> <property> <value>`  
**Schema:** `Token string "characterName"` (required), `Token string "property"` (required: `level`, `hp`, `mind`, `body`, `spirit`, `attunement`, `mana`, `maxmana`, `stamina`, `maxstamina`, `astra`, `maxastra`), `Token string "value"` (required, positive integer)  
**Events:** `PlayerAttributeSetByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `setrespawn`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Death/Commands/SetRespawnCommand.cs`  
**Description:** Sets the respawn room blueprint id for a currently-connected player. Resolves the target player by character name via `ISessionManager.GetAll()`. Validates the blueprint exists via `IDeathSystem.SetRespawn` (fails with a descriptive error if the blueprint is not in `ITemplateRegistry`). On success: persists the player entity immediately (admin boundary save, INV-22), then publishes `PlayerRespawnSetByAdminEvent` for the audit log.  
**Usage:** `setrespawn <characterName> <roomBlueprintId>`  
**Schema:** `Token string "characterName"` (required), `Token string "roomBlueprintId"` (required)  
**Dependencies:** `IDeathSystem`, `ISessionManager`, `EntityService`, `IEventBus`, `IPersistenceSystem`  
**Events:** `PlayerRespawnSetByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `ascend`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Ascension/Commands/AscendCommand.cs`  
**Description:** Ascends a currently-connected player one character-wide tier (defaults to the invoker when `characterName` is omitted). Resolves the target by character name via `ISessionManager.GetAll()`. Calls `IAscensionSystem.CanAscend` → `TryAscend`; a non-eligible target (e.g. already at `AscensionConstants.MaxTier`) is rejected with no mutation. On success: persists the player entity immediately (admin boundary save, INV-22), then publishes `AscendedEvent` (milestone) and `PlayerAscendedByAdminEvent` (audit log). The real player-facing Ascension-Objective gate is deferred — this command is the interim trigger.  
**Usage:** `ascend [characterName]`  
**Schema:** `Token string "characterName"` (optional)  
**Dependencies:** `IAscensionSystem`, `ISessionManager`, `EntityService`, `IEventBus`, `IPersistenceSystem`  
**Events:** `AscendedEvent`, `PlayerAscendedByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `setwallet`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Economy/Commands/SetwalletCommand.cs`  
**Description:** Absolute-sets the balance of a given currency in a currently-connected player's wallet. Resolves player by character name via `ISessionManager.GetAll()`. Parses `<currency>` as a `CurrencyId` enum name (case-insensitive, e.g. `Coin`) and `<amount>` as a non-negative `long` in base units (copper for Coin). Calls `IWalletSystem.SetBalance`, performs exactly one admin boundary save (`IPersistenceSystem.SaveEntityAsync(targetEntityId)`, INV-22), then publishes `WalletSetByAdminEvent` for the audit log. Protected by `AdminRequirement`.  
**Usage:** `setwallet <characterName> <currency> <amount>`  
**Schema:** `Token string "characterName"` (required), `Token string "currency"` (required: `Coin`), `Token string "amount"` (required, non-negative integer in base units)  
**Dependencies:** `IWalletSystem`, `ISessionManager`, `EntityService`, `IEventBus`, `IPersistenceSystem`  
**Events:** `WalletSetByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `teach`

**Aliases:** none
**MatchingMode:** `Full`
**Location:** `Core/Modules/Abilities/Commands/TeachCommand.cs`
**Description:** Grants a named ability to a connected player (or entity by raw entity id). Target is resolved by character name (connected players only) then by raw `uint` entity id. Validates the ability id exists in `IAbilityRegistry` and that the target does not already know it. On success: performs an admin boundary save (INV-22) then publishes `AbilityLearnedEvent` and `AbilityTaughtByAdminEvent`.
**Usage:** `teach <target> <abilityId>`
**Schema:** `Token string "target"` (required), `Token string "abilityId"` (required)
**Dependencies:** `IAbilitySystem`, `EntityService`, `IEventBus`, `ISessionManager`, `IPersistenceSystem`
**Events:** `AbilityLearnedEvent`, `AbilityTaughtByAdminEvent`
**RequiredPrivileges:** `AdminRequirement`

---

### `useability`

**Aliases:** none
**MatchingMode:** `Full`
**Location:** `Core/Modules/Abilities/Commands/UseAbilityCommand.cs`
**Description:** Admin testing affordance. Invokes the full ability activation pipeline for the invoker (or an optional target entity). Delegates to `IAbilitySystem.Activate`; returns structured failure reasons (unknown ability, not known, not activatable, state blocked, on cooldown, insufficient resources). On `Activated`: publishes `AbilityActivatedEvent` and one `EffectAppliedEvent` per applied non-null effect.
**Usage:** `useability <abilityId> [target]`
**Schema:** `Token string "abilityId"` (required), `Token string "target"` (optional — character name, entity id, or a mob keyword with an optional ordinal resolved through `IRoomContentsSystem.TryFindMob`)
**Dependencies:** `IAbilitySystem`, `EntityService`, `IEventBus`, `ISessionManager`, `IRoomContentsSystem`
**Events:** `AbilityActivatedEvent`, `EffectAppliedEvent` (per applied effect)
**RequiredPrivileges:** `AdminRequirement`

> **Internal: `SkillInvocationCommand`** (NOT a discoverable `ICommand`). Called by `CommandDispatcher` Phase 3 after `IAbilityVerbResolver` confirms a unique Active Skill match. Its raw tail goes through `TargetSpec.Parse`, so `kick 2.rat` targets the second rat. Delegates to `AbilityInvocationPipeline` for the full target-resolution → combat-entry → Activate → event-publish → strike chain. Location: `Core/Modules/Abilities/Commands/SkillInvocationCommand.cs`.

---

### `dig`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/DigCommand.cs`  
**Description:** Creates a new room entity in the named direction from your current position, wires bidirectional exits, and auto-moves you into the new room. Delegates creation and exit wiring to `IRoomBuilderSystem`. The new room is registered in `ITemplateRegistry` and its blueprint id (format `room.adhoc.<shortid>`) is shown in the confirmation message. Replaces the slice-2 `dig <direction> <targetRoomBlueprintId>` syntax.  
**Usage:** `dig <direction> [name]`  
**Schema:** `Token Direction "direction"` (required), `RestOfLine string "name"` (optional, default `"New Room"`)  
**Events:** `RoomCreatedByAdminEvent`, `PlayerMovedEvent`

---

### `set`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/SetCommand.cs`  
**Description:** Sets a property on the room you are currently standing in. `name` updates `RoomComponent.Name`; `description` updates `RoomComponent.Description`. The room is marked dirty by `PersistenceHandler` on the next flush. Expanding `set` to other entity types is deferred to slices 6+.  
**Usage:** `set <name|description> <value>`  
**Schema:** `Token string "property"` (required, `name` or `description`), `RestOfLine string "value"` (required)  
**Events:** `RoomPropertySetByAdminEvent`

---

### `setarea`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/SetAreaCommand.cs`  
**Description:** Assigns a room entity to an area entity, both identified by blueprint id. Resolves both entities by scanning `BlueprintComponent`; rejects if the room or area blueprint is not found. Calls `IAreaSystem.AssignRoomToArea` to set `RoomComponent.AreaEntityId` and mirrors the `AreaId` to the `RoomTemplate`; writes the updated room template to YAML via `IRoomContentWriter`. Publishes `RoomAreaAssignedByAdminEvent` for the audit log.  
**Usage:** `setarea <roomBlueprintId> <areaBlueprintId>`  
**Schema:** `Token string "roomBlueprintId"` (required), `Token string "areaBlueprintId"` (required)  
**Dependencies:** `IAreaSystem`, `EntityService`, `ITemplateRegistry`, `IRoomContentWriter`, `IEventBus`  
**Events:** `RoomAreaAssignedByAdminEvent`  
**RequiredPrivileges:** `AdminRequirement`

---

### `startroom`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/StartRoomCommand.cs`  
**Description:** Inspects or declares the world's starting room ([world manifest](../features/world/world-content.md#world-manifest--worldyaml)). With no argument it is read-only: shows the resolved room's name and id, its source (`world.yaml`, config fallback, void or any-room fallback, unresolved), and any declared-but-unresolved id. `startroom here` requires the invoker to stand in a world room: it writes `world.yaml` with `startingRoomId` set to that room (keeping `schemaVersion`; unknown keys are not preserved), re-resolves the live snapshot via `IWorldContentLoader.ResolveStartingRoom()`, and publishes `StartingRoomSetByAdminEvent` with the previous **resolved** id. Refuses with an error, changing nothing, outside a world room or while the existing `world.yaml` is malformed; any other token writes the usage line. No `SaveEntityAsync` — existing characters' `RespawnComponent` is untouched (`setrespawn` exists for that). In the Server process the write is not gated: two concurrent `startroom here` are last-writer-wins on the file, and each resolution re-reads it.  
**Usage:** `startroom [here]`  
**Schema:** `Token string "mode"` (optional, `here`)  
**Dependencies:** `EntityService`, `IWorldManifestStore`, `IWorldContentLoader`, `WorldConfiguration`, `IEventBus`  
**Events:** `StartingRoomSetByAdminEvent` (`here` only)  
**RequiredPrivileges:** `AdminRequirement`

---

### `reload`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/ReloadCommand.cs`  
**Description:** Rebuilds the live world from the content directory the same way a restart does, without dropping connected players. Force-saves all persistent state (`IPersistenceSystem.FlushAllAsync`), tears down every world-content entity (rooms, mobs, world/dropped/shop items — anything with a `BlueprintComponent` but no `PersistentEntity`), re-reads the YAML, and re-spawns the world fresh, then re-publishes `WorldContentReadyEvent` so the startup fan-out re-runs (shops re-seed, spawn slots rebuild, fights against destroyed mobs end, players' rooms are re-resolved). **Runtime instance state is reset**: edits to existing rooms/mobs/items take effect, picked-up world items respawn, depleted shops refill, and the buy-back shelf clears. Players whose room was removed from YAML are moved to the starting room. Persistent entities (players and player-owned items/containers) are preserved. **Refusal:** the corpus is staged and validated before teardown; if any file has a content shape error (a legacy spawn key, a `minCount`/`maxCount` rule, a malformed rule) the reload is refused as a whole — one error line per file, nothing torn down, and neither `WorldContentReadyEvent` nor `ContentReloadedEvent` is published, and no content reload participant runs. **Participant diagnostics:** on success the confirmation is followed by one line per diagnostic the content reload participants returned (e.g. `  [warning] world/kill.yaml: …` from help topics) — reported, never a refusal.  
**Usage:** `reload`  
**Schema:** no arguments  
**Events:** on success publishes `WorldContentReadyEvent` (drives spawn-slot fill, shop re-seed, player re-hydration), then `ContentReloadedEvent` (audit); on refusal, none

---

### `spawn`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/SpawnCommand.cs`  
**Description:** Spawns a templated entity into the world. In slice 3 this creates an orphan entity (rooms/areas); use `dig` to wire a new room in. Item and mob placement land with their slices.  
**Usage:** `spawn <blueprintId>`  
**Schema:** `Token string "blueprintId"` (required)  
**Events:** `EntitySpawnedByAdminEvent`

---

### `whois`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Account/Commands/WhoisCommand.cs`  
**Description:** Looks up account and character info for a given character name. Displays character entity id, account entity id, account username, and last login time.  
**Usage:** `whois <characterName>`  
**Schema:** `Token string "characterName"` (required)  
**Events:** none  
**RequiredPrivileges:** `AdminRequirement`

---

### `teleport` / `tp`

**Aliases:** `tp`  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/Admin/Commands/TeleportCommand.cs`  
**Description:** Teleports the invoker to a target room (by blueprint id) or to a player's current room (by display name).  
**Usage:** `teleport <roomBlueprintId|playerName>`  
**Schema:** `Token string "target"` (required)  
**Events:** `PlayerTeleportedByAdminEvent`

---

### `power`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/BalanceInspection/Commands/PowerCommand.cs`  
**Description:** Resolves a runtime-in-world target — self (default, or `self`/`me`), an item in the invoker's inventory/room, or a mob in the invoker's room — to a score snapshot, then prints the target's computed power scalar and classified `(Tier, Band)` via `IPowerBudgetSystem` — self on the character scale, a mob on the **mob scale** (`PowerScale.Mob`, the hunting offset; balance-calibration), the same reading the audit and the mob editor show. Live targets (self and mob) are measured through `IRelativePowerSystem.GetEffectivePower` — every `ScoreId` via `IStatSystem.Get`, folding worn gear/abilities/progression/tier, with tier = the mob's authored `Tier` (0 for self, whose tier is contributor-folded) — the same read `consider` and anti-grind use. An item is a *part*, read through `IItemPowerReadoutSystem` as a **contribution**: its own power with no tier baseline and in band steps, and its cell on the item contribution ladder (`  Contribution : +66 power (+0.08 band)` / `  Item cell    : 0/1  (authored: 0/1, matches)`; power-contribution-budget). For a tagged target, echoes the authored `(Tier, Band)` alongside the computed one (`MISMATCH` on any difference). **A mob target adds a relation line** from `IRelativePowerSystem.Relate(invoker, mob)`: `  vs you : ratio 1.42 (+1.10 band steps) → dangerous` (the ratio to two decimals, the band-step distance — target minus invoker effective power in band steps — and the label `consider` would show the invoker), or `  vs you : unreadable` when either side has no `AttributesComponent`. Self and item targets print no relation line. Blueprint-id/template resolution is deferred to the Blazor editor readout.  
**Usage:** `power [target]`  
**Schema:** `RestOfLine TargetSpec "target"` (optional — omit for self; `self`/`me` too). Other targets count one sequence — carried → room items → room mobs — so `power 2.sword` is the second match in that order.  
**Dependencies:** `IPowerBudgetSystem`, `IRelativePowerSystem`, `IItemSystem`, `IItemPowerReadoutSystem`, `IRoomContentsSystem`, `EntityService`  
**Events:** none  
**RequiredPrivileges:** `AdminRequirement`

---

### `powerband`

**Aliases:** none  
**MatchingMode:** `Full`  
**Location:** `Core/Modules/BalanceInspection/Commands/PowerbandCommand.cs`  
**Description:** With no argument, lists every `(Tier, Band)` cell (tiers 0–6 × bands 1–3, ~21 rows) with its target power range. With a tier argument, lists just that tier's three band rows. Ranges are derived from `IPowerBudgetSystem.TargetRange` — the anchor table's inverse, not hand-authored ranges — the cell's range on each non-character power scale (`mob:` — `TargetRange(t, b, Mob)`, the character range lowered by the hunting offset; balance-calibration), and the cell's **full gear set** contribution range from `ContributionRange(Item, …, share: 1)` (`  Tier 0 Band 2: 426-466   mob: 426-466   item set: 20-40` at a zero mob offset; half-open, like the target column). One item's range is its slot share of the set's (gap slice 5d) — `power <item>` and the ItemEditor show it. Header: `=== Power bands ===`.  
**Usage:** `powerband [tier]`  
**Schema:** `Token string "tier"` (optional — 0–6; omit to list every tier)  
**Events:** none  
**RequiredPrivileges:** `AdminRequirement`

---

## Adding a new command

Use the `add-command` skill (`.claude/skills/add-command/SKILL.md`) for step-by-step guidance on the new `ICommand` shape, argument schema, privilege declaration, and output.
