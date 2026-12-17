# Ordinal targeting — `N.keyword`, first-match, identity stacking

- **Status:** `planned`. Requirements seeded by `/refine` (2026-12-16). Architecture brief by `/advise` (2026-12-16). Full plan by `/new-plan` (2026-12-16): Preconditions → Test plan, three work packages. Planner forks F1 and F2 resolved by the user (2026-12-17). Spec review 2026-12-17: needs changes (5 blocking, 10 nits), all applied the same day; see [Spec review log](#spec-review-log-2026-12-17). Re-run 2026-12-17: approve with nits, applied. **Next:** `implement-plan`.
- **Actors:** Player, Playtest bot (acceptance walker), System, Administrator (authors the shared keywords this makes safe; `power` and `useability` also use the mob finder)
- **Module:** the command framework ([`features/commands/`](../features/commands/commands.md)) owns the syntax (`Core/Commands/`, which parses a `TargetSpec`). A new core-tier **selection** substrate in `Core/Systems/Selection/` holds `TargetSpec`, `OrdinalSelector`, `EntityStacker`, the perceive check and the room-contents view. Domain views and finders go to Items (`IItemSystem`, `IEquipmentSystem`), Shopping (`IShopSystem`) and World (`ILookSystem`, new). Other touches: Combat (the room lookup leaves `ICombatSystem`), Progression (`consider`), Abilities (pipeline target), BalanceInspection (`power`), Output (rows with counts), Help (one topic) and Playtest (the walker).
- **Description.** Playtest program step **5b-i** ([sequencing](playtest-automation-program.md)). It is the gap slice that must land before the content-writing re-theme (WP3, [decision](content-writing-skill.md#ordinal-targeting-prerequisite-maintainer-decision-2026-12-16)). Today, when two things share a keyword, one of them can become impossible to target. The parser treats a match on several names as ambiguous and fails, it merges same-named entities into one candidate, and there is no `N.` syntax. This slice lets a player reach any one of several entities that share a keyword: `2.rat` is the second rat in display order, and a bare `rat` is the first. Every list also stacks copies of the *same blueprint* into one line with a count, and never merges different things that only share a name. Every player command that names a targetable entity resolves it the same way, so the rule holds everywhere. The world can then reuse ordinary nouns as keywords freely.

## Requirements

*(In-flight. The planner absorbs this into Preconditions/Postconditions and Main flow. The file disintegrates on ship per the [plan lifecycle](README.md).)*

### User stories

- **Player — pick one of many.** *As a player, I want to type `kill 2.rat` or `get 3.sword` so that I can act on exactly the one I mean when several things share a word.* I `look`, see `(x2) A field rat is here.` and `A rat is here.`, type `kill 3.rat`, and fight the rat — not a field rat.
- **Player — no friction for the common case.** *As a player, I want `get sword` to just take a sword even when there are several, so that I'm never stopped by an "ambiguous" error for something any copy would satisfy.*
- **Player — readable crowds.** *As a player, I want three copies of the same rat shown as one line with a count, so that a busy room or a full pack stays short — and I want two different things that happen to share a name kept on separate lines, so I'm never misled into thinking they're the same.*
- **Player — look at anything.** *As a player, I want `look 2.rat` (or `look ann`) to show me that creature's description, so that every targetable thing can be examined the same way an item can.*
- **Playtest bot.** *As the acceptance walker, I want to type an ordinal when my target shares a keyword with something else in the room, so that a re-themed world with shared nouns never makes a scenario target the wrong mob.*
- **Author.** *As a content author, I want keywords to be free to repeat across entities, so that I can name things naturally (the [world prose standard](../design/world-prose-standards.md) already says keywords "need not be unique").*

### Scope

**In:**
- `N.keyword` ordinal syntax and bare-keyword-matches-first, for **every player command that names a targetable entity** (one shared resolution rule — R6).
- `look <target>` extended to mobs and players (R8).
- Identity stacking with an `(xN)` count in four listings: room-view items, room-view mobs, `inventory`, shop `list` (R9–R13).
- A how-to-play help topic on targeting (R15).
- The playtest walker typing an ordinal on a keyword collision (R16).

**Out (confirmed):**
- `all.x`, quantities (`3*x`, `get 3 sword`), and any multi-target verb.
- Subtype matching (`get sword` = any weapon) — stays in the backlog ("Subtype-based argument matching").
- Ordinals on admin targets resolved by character name or entity id (`teach`, `affect`, `setplayer`, `teleport`, …).
- Ordinals on non-entity arguments: spell names (`cast <spell>`), config names, help topics, enum arguments, verbs.
- Stacking players (each player is always their own line and match).
- A plural-name content field / prose plurals ("Three rats are here.").
- Any combat-state cue in the room view.
- Any persistence change.

### Behavioral requirements

**Targeting grammar**

- **R1 — Ordinal syntax.** An argument of the form `N.word`, where `N` is a positive integer (1, 2, …) and `word` is the keyword text, selects the **Nth** entity matching `word` among the command's candidates. A leading `digits.` is always read as an ordinal (keywords are single words with no dot — [world-prose-standards](../design/world-prose-standards.md#names-and-keywords)).
- **R2 — Bare keyword matches the first.** An argument with no ordinal that matches several entities targets the **first** in display order. Entity targeting never answers "ambiguous" again.
- **R3 — Ordinals count instances.** A stacked line `(x3) a longsword` occupies three ordinals; the next line continues the count (`4.`). The numbering a player infers from the stack counts is the numbering the parser uses.
- **R4 — Prefix matching is unchanged.** The keyword part still prefix-matches names and keywords as today, ordinal or not: `2.lon` = `2.longsword`. Several aliases of one entity still count it once.
- **R5 — A bad ordinal is a miss.** `0.rat`, or an `N` past the last match, gets the command's **existing** not-found text ("You don't see that here.", "You aren't carrying that.", …). No new error phrasing.
- **R6 — One targeting rule for every targetable entity.** Every player command that names an entity in the world resolves it through the same shared rule (R1–R5, R7), so ordinals work everywhere a target is typed: `get`, `drop`, `wear`, `remove`, `list [shopkeeper]`, `buy`, `sell`, `kill`, `consider`, `look`, `power`, and the target of `cast` and of skill verbs. Commands that today match their own target text must move onto that shared path (maintainer, 2026-12-16; mechanism → advisor).
- **R7 — Multi-place search counts straight through.** When a command searches more than one place, ordinals count across all of them in the command's search order (e.g. `look`, R8) — one sequence, not one per place.
- **R14 — Order is stable and deterministic.** For an unchanged world, the same argument resolves to the same entity on consecutive commands and in a seeded playtest replay; the ordinal sequence is exactly the order the matching listing displays (room view, inventory, shop list).

**`look`**

- **R8 — `look` reaches every targetable entity.** `look <target>` searches, in order: players → mobs → room items (the A8 room-view order), then the player's inventory, then worn equipment. Looking at a mob or player shows its authored description; a player with no description gets a one-line fallback (wording → planner, under output-standards). Not-found text unchanged.

**Stacking**

- **R9 — Stack identity is blueprint + displayed name.** Two entities share a line only if they come from the same blueprint **and** show the same name. Different blueprints that share a name or keyword never merge (replacing name-keyed collapse); a renamed copy of a blueprint (e.g. a player-owned item that kept an old name after a re-theme, INV-21) lists separately.
- **R10 — Where stacking applies.** Room-view items, room-view mobs (new — mob stacking is [acknowledged debt](../features/mobs/mob-system.md) today), the `inventory` readout, and shop `list`. Players never stack. The equipment readout is one row per slot and is unchanged.
- **R11 — Stack rendering.** A stack of N ≥ 2 renders as a leading `(xN)` before the line's normal text; a single instance renders exactly as today. Room view: `(x2) A field rat is here.`; inventory: `  (x3) a longsword`. The format becomes an output-standards rule for every listing.
- **R12 — Shop rows stack only when identical.** In `list`, rows merge only when blueprint, name, price **and** shelf (base stock vs. buy-back) all match; otherwise they are separate lines. One count never hides two prices.
- **R13 — Fighting mobs still stack.** A mob in combat stacks with idle copies of its blueprint (the room view shows no combat state); ordinals still reach each instance.
- **R18 — Acting on one copy affects one copy.** `get 2.longsword` from a stack of three takes one; the stack then shows `(x2)`. Messages to the actor and bystanders name the entity by its name as today — an ordinal never appears in narration.

**Help, bots, persistence**

- **R15 — Help topic.** A how-to-play help topic (engine layer, `content/help/`) explains `N.keyword`, first-match, and the `(xN)` count, and is reachable by an intuitive name (e.g. `help targeting`).
- **R16 — Walker uses ordinals.** When the acceptance walker's intended target shares its keyword with another entity the walker can see, it types the ordinal that reaches the entity it probed, using only player-visible information (INV-32). Mechanism → advisor.
- **R17 — No persistence.** Ordinals and stacks are computed fresh per command/view; nothing new is saved.

### Edge cases & failure behavior

| Case | Behavior |
|---|---|
| `kill rat` with a field rat and a rat in the room | First in display order (R2). |
| `get 4.sword` with only 3 swords | Usual not-found (R5). |
| `get 0.sword`, `get -1.sword` | `0.` is a miss (R5). `-1.sword` is not ordinal syntax — matched as plain text, so it misses as today. |
| `2.` with an empty keyword | Treated as a miss / missing argument per the command's existing behavior (wording → planner). |
| `look 3.rat`: 1 rat in the room, 2 carried rat-pelts keyed `rat` | Third match across room → inventory → equipment (R7, R8). |
| `kill 2.rat` where #2 is untargetable (a shopkeeper) | The existing "…is not something you can fight." refusal — ordinals change only *which* entity, never the command's rules. |
| `consider 2.rat` where #2 is an item matching `rat` | Unchanged per-command semantics apply to the selected candidate set (the advisor decides whether `consider` counts items at all; R6 only fixes the rule). |
| The world changes between `look` and the command (a rat leaves) | The ordinal resolves against the world at command time; the player may hit a different rat or a miss. No locking. |
| Two different blueprints both named "a longsword" | Two lines, two ordinal ranges (R9). |
| Base-stock and buy-back longswords at different prices | Two shop rows (R12). |

### Sample output

Illustrative (archetypes per [output-standards](../design/output-standards.md)). The planner turned this into the full [Player-facing output](#player-facing-output) section below.

```
> look                                              [A8 room view]

Hub Square
<authored description>
Exits: north, south
(x2) A rusty sword lies here.
Ann is here.
(x2) A field rat is here.
A rat is here.
> get sword                                         [you] first match
You get a rusty sword.
> look 3.rat                                        [A6] third rat: the rat
<the rat's authored description>
> kill 3.rat                                        fights the rat, not a field rat
> inventory                                         [A6 readout]
You are carrying:
  (x2) a rusty sword
  a torch
> drop 5.sword
You aren't carrying that.                           [refusal, existing lexicon]
> list                                              [A7 list]
=== For sale ===
  (x3) a torch           5 copper
  a rusty sword         20 copper
  a rusty sword         12 copper   (buy-back)
Type 'buy <item>' to purchase.
> buy 2.sword                                       only "sword" matches count: 20-copper = 1, buy-back = 2
```

`[room]` lines are unchanged in form: bystanders see "Bob gets a rusty sword.", never an ordinal (R18).

### Content & authoring needs

- Authors may give any number of entities the same keyword; nothing in tooling should warn about a shared keyword as an error. (The write-world-prose skill already reports co-spawn keyword collisions as information.)
- No new content fields. Stacking keys on existing data (blueprint id, displayed name).
- One new engine help topic (R15).
- The world-prose standard's "ordinal-targeting gap slice adds this" note becomes present tense when this ships.

### Grounding notes

- **Maintainer decisions this starts from:** [content-writing-skill.md §Ordinal targeting prerequisite](content-writing-skill.md#ordinal-targeting-prerequisite-maintainer-decision-2026-12-16) — identity stacking, `N.keyword`, bare = first. Its "still open" list is answered here (Resolved decisions).
- **Sequencing:** [playtest-automation-program.md](playtest-automation-program.md) step 5b-i; merges before content-writing WP3, PT-3 and drop B3.
- **Two targeting paths today** ([reference/commands.md](../reference/commands.md)): `IArgumentResolver` (`get`, `drop`, `wear`, `remove`, `list`, spell names) vs. commands that read `RestOfLine` and match themselves (`kill`/`consider` via `ICombatSystem.TryFindTargetInRoom`, `look`, `buy`, `sell`, `power`, the `AbilityInvocationPipeline` target). `consider`'s entry explicitly says "no ordinals". R6 unifies these.
- **Parser today** ([command-framework.md §Resolver model](../features/commands/command-framework.md), [item-inventory-system.md](../features/items/item-inventory-system.md)): candidates are de-duplicated by `CanonicalValue` (a name), so "two different items sharing a keyword *are* ambiguous by design" — the rule this slice reverses.
- **Mob stacking:** not done today ([mob-system.md](../features/mobs/mob-system.md), "Identical-name mobs are not stacked — stacking is acknowledged debt"). R10 retires that debt.
- **Output:** [output-standards.md](../design/output-standards.md) A6/A7/A8 have no stack rule; R11 adds one. The known room-view drift (players before items; uncapitalized mob lines) is not this slice's to fix, but R8/R14 follow the *displayed* order, whatever it is when this ships. *(Planner, 2026-12-16: decision 8 and the built room view disagreed, and R14 needs them equal; see F1. **Resolved 2026-12-17 (user):** output-standards D6 is amended to exits → characters (players, then mobs) → items, one row per line; this slice builds that room view, and `look` counts players → mobs → room items → inventory → equipment.)*
- **Neighbor:** backlog "Subtype-based argument matching" — out of scope; it should compose with R6's shared rule later.
- **INV-32:** walker perception = player perception (R16).

### Resolved decisions (user, 2026-12-16; do not relitigate)

1. **Ordinals count instances**, not displayed lines. Rejected: one number per stack.
2. **Coverage is every in-world target**, through one shared resolution path — the user's direction: "anything that takes an argument [should] be working through the argument resolver for targeting so ordinals work across the board for any targetable entity." Rejected: resolver-only commands.
3. **Stack format `(xN)` prefix.** Rejected: `[xN]` suffix; prose plurals (needs a plural-name field).
4. **All four listings stack:** room items, room mobs, inventory, shop list.
5. **Same base entity = blueprint + displayed name** (S1). Rejected: blueprint alone.
6. **Shop rows stack only when identical** (blueprint + name + price + shelf). Rejected: stack by blueprint regardless.
7. **Fighting mobs stack** with idle copies. Rejected: splitting them out.
8. **`look` reaches mobs and players**, searching players → mobs → room items → inventory → equipment, one ordinal sequence. Rejected: carried-first; room-only-for-creatures. *(Order revised 2026-12-17 with the output-standards D6 amendment, characters first; originally room items → players → mobs.)*
9. **Bad ordinal = existing not-found text**; multi-place search counts straight through; players never stack; help topic in scope; walker types ordinals; no persistence (S2–S9, approved as proposed apart from look, revised above).

## Preconditions

- The invoker is a player with a `LocationComponent` in a room (or, for `inventory`/`equipment`-scoped verbs, an `InventoryComponent`/`EquipmentComponent`).
- Targetable entities carry their existing identity data: items `ItemDataComponent` (`Name`, `Keywords`), mobs `MobDataComponent` (`Name`, `Keywords`, `Description`), players `PlayerComponent` (`DisplayName`).
- Template-spawned entities carry `BlueprintComponent` (INV-21 origin record, never cleared). Entities without one never stack.
- The command framework parses arguments from a declared `CommandArgumentSchema` (Flow 3). Bare skill verbs pass their raw tail to `SkillInvocationCommand`.
- Entity ids are allocated in increasing order, so ordering by id ascending matches the order things arrived.
- No content field, `[Persistent]` component or persistence row is added or changed.

## Postconditions

*(The coverage contract. Each item maps to a named test in the [Test plan](#test-plan--verification).)*

- **P1 — Grammar.** `TargetSpec.Parse` turns `N.word` (N = digits) into `Ordinal = N` and `Keyword = word`. Text without that prefix becomes `Ordinal = 1` with the whole text as the keyword. Examples: `-1.sword` is the keyword `-1.sword`. `0.x` gives `Ordinal = 0`. `2.` gives an empty keyword. Digits too large for an `int` clamp to `int.MaxValue`. RestOfLine targets keep any spaces in the keyword (`2.field rat` → keyword `field rat`).
- **P2 — No ambiguity failure.** No entity-target argument ever fails parsing as ambiguous. The parser no longer runs any entity `IArgumentResolver`. `ItemInRoomResolver`, `ItemInInventoryResolver`, `ItemInEquipmentResolver` and `MobInRoomResolver` are deleted along with their DI registrations. `KnownSpellResolver`, a non-entity resolver, still works through the de-dup rule it has today.
- **P3 — Selection.** `OrdinalSelector` returns the Nth instance in the given order whose name or any keyword prefix-matches the keyword, ignoring case. An instance that matches through several aliases counts once. Bare (`Ordinal = 1`) returns the first match. These are misses: `Ordinal < 1`, an empty keyword, and N past the last match.
- **P4 — Stacking.** `EntityStacker` groups instances by key while keeping order. A row sits at its first member's position. A null key never stacks. The expanded order lists each row's members in turn, and it is the order the selector counts. Default key = (`BlueprintId`, displayed name). Players and entities without a blueprint get a null key. Stacks join only same blueprint *and* same name, so a renamed copy and a different blueprint with the same name each stay separate.
- **P5 — Views are ordered and observer-scoped.** Every view filters through `IPerceptionSystem.CanPerceive(observer, entity)` (always `true` in production this slice). An entity it rejects is missing from both the listing rows and the ordinal sequence. Order rules:
  - Room contents: entity id ascending. The players view leaves out the observer.
  - Inventory and shop stock: list order.
  - Equipment: `WornSlot` enum order, with an item worn in several slots counted once, at its first slot.
- **P6 — Listing = finder.** The room view, `inventory` and `list` render rows from the same view whose expanded order the matching finder counts. So `N.kw` reaches the instance a player counts out from the displayed `(xN)` lines.
- **P7 — Refuse, never skip.** An ineligible pick (an untargetable mob, an unwearable item, a mob without `ShopComponent` for `list`, a failed `TryResolveBuy`/`TryResolveSell`) gets the command's existing refusal and publishes no action event. The command never moves on to the next match.
- **P8 — One copy.** Acting on one member of a stack moves or affects only that entity (`ItemPickedUpEvent` etc. carry its id). Afterwards the listing shows the stack with a count of N−1. Narration names the entity by its name and never by an ordinal.
- **P9 — Room lookup leaves combat.** `ICombatSystem.TryFindTargetInRoom` is deleted. `kill`, `consider`, `power`, `AbilityInvocationPipeline` and `useability` (its mob-keyword branch) all find mobs through `IRoomContentsSystem.TryFindMob`. `ICombatSystem.CanBeAttacked` is still the attack-eligibility rule.
- **P10 — `look` sequence.** `ILookSystem.TryFindTarget` counts one ordinal sequence across players → mobs → room items → inventory → equipment. `look` at a mob shows its name and `Description`. A player, or any entity with an empty description, gets the fallback line.
- **P11 — Messages carry counts.** `RoomDescriptionMessage.Items`/`.Mobs` and `InventoryListMessage.Items` are `IReadOnlyList<ListingRow(Name, Count)>`, and `ShopListingLine` gains `Count`. The agent JSON exposes `count`. No row exposes an entity id (INV-32). On telnet a row with `Count ≥ 2` gets a leading `(xN)`, and `Count = 1` renders as before.
- **P12 — Room view order.** The telnet room view lists exits → players → mobs → items. Each item row is its own line, `<Name> lies here.`, and item and mob lines start with a capital letter (F1).
- **P13 — `consider` refusals are typed.** `consider`'s refusals become `CommandRefusalMessage` with the same text, written through `context.RefuseAsync` (so the dispatch records `CommandOutcome.Rejected`):
  - "Consider whom?" → `MissingArgument`
  - "You don't see that here." and "You can only size up creatures." (both the item case and the `self`/`me` case) → `TargetNotFound`
  - "… is not something you can fight." → `TargetProtected`

  Successful readings remain `ConsiderNarrationMessage`.
- **P14 — Walker probe.** On a hunt the walker sends `consider kw`, then `consider 2.kw`, `3.kw` and so on, moving on only after a `targetProtected` refusal or a `ConsiderNarrationMessage` that names a different mob. It stops at the first `ConsiderNarrationMessage` whose `targetName` equals the probed mob's name and kills with that ordinal (`kill kw` for N = 1, otherwise `kill N.kw`). A `targetNotFound` waits one step and then restarts the probe from 1. A kill counted toward the phase also restarts the probe.
- **P15 — Determinism.** Two identically seeded playtest worlds given the same command script resolve every ordinal to entities with the same blueprint and the same relative position, and produce identical transcripts.
- **P16 — Guard.** An architecture test fails if a `Player`-category command, or `power`, declares a `string` argument that is not on the non-entity allowlist. The allowlist is keyed by **(command, argument)** — e.g. (`say`, `message`), (`help`, `topic`), (`cast`, `spell`), (`config`, `name`), (`config`, `state`) — so a future entity argument that happens to be called `name` can't slip through. It also fails if any public finder on `IItemSystem`, `IEquipmentSystem`, `IShopSystem` (including `TryFindShopkeeper`), `IRoomContentsSystem` or `ILookSystem` takes a raw `string` token, or if an entity `IArgumentResolver` is registered. The guard can't see `SkillInvocationCommand`'s raw tail (it is not an `ICommand` schema); that path is covered by its flow test.
- **P17 — Help.** `help targeting` (aliases `ordinals`, `ordinal`, `stack`, `stacks`) resolves the new engine topic.

## Main flow

1. **Input.** A player sends `kill 2.rat`. `CommandDispatcher` resolves the verb (Flow 3, unchanged).
2. **Syntax.** `CommandArgumentParser.Parse` reaches the `target` argument (`ClrType = TargetSpec`, `RestOfLine`) and binds `TargetSpec.Parse("2.rat")` → `(Keyword "rat", Ordinal 2)`. No resolver runs and nothing can fail as ambiguous. (Skill verbs call `TargetSpec.Parse` on the raw tail in `SkillInvocationCommand`.)
3. **Find.** The command calls its domain finder with `(observer = invoker, place, spec)`, for example `IRoomContentsSystem.TryFindMob(invoker, room, spec, out mob)`.
4. **View.** The finder builds the observer's view for that scope: entities in the place → `CanPerceive` filter → order (id ascending or list order) → `EntityStacker.Stack(…, key)` → `Expand`.
5. **Select.** `OrdinalSelector.TrySelect(expanded, spec, EntityMatchText.Of)` picks the Nth prefix match. On a miss the command sends its existing not-found refusal (`CommandRefusalMessage`, `TargetNotFound`/`NotCarrying`/`NotStocked`) and stops.
6. **Eligibility.** The command applies its own rule through its domain system: `ICombatSystem.CanBeAttacked`, `IEquipmentSystem.GetWornSlots`, `IShopSystem.TryResolveBuy`/`TryResolveSell`, or a `ShopComponent` check. If the pick is ineligible, the command sends its existing refusal naming that entity and stops (no skip).
7. **Act and publish.** The command performs its existing mutation and publishes its existing event (`CombatStartedEvent`, `ItemPickedUpEvent`, `ItemBoughtEvent`, …). Handlers narrate by name, exactly as today.
8. **List.** `BroadcastSystem.SendRoomDescriptionAsync`, `InventoryCommand` and `ListCommand` render rows from the same views (`IRoomContentsSystem.GetItems/GetPlayers/GetMobs`, `IItemSystem.GetInventoryRows`, `IShopSystem.GetListing`) as `ListingRow(Name, Count)`. Telnet adds `(xN)`. Agent JSON carries `count`.
9. **Look.** `look <target>` calls `ILookSystem.TryFindTarget`, which counts one sequence across players → mobs → room items → inventory → equipment. `ILookSystem.Describe` returns `(Name, Description)`, and the command writes the readout or the fallback line.
10. **Walker.** On a hunt phase, `AcceptanceWalkerPolicy` sends consider probes over increasing ordinals until a `ConsiderNarrationMessage` names its probed mob, then sends `kill N.kw` (P14).

## Player-facing output

The transcript below is the design target. The changed surfaces are the room view (stack prefix, order, item lines), `inventory`, `list` (stack prefix), `look` at creatures, and ordinal resolution. The narration wording of every action is unchanged.

**Room view, stacked (A8).** Ids ascending: sword#10, sword#11, Ann, field rat#20, rat#21, field rat#22.

```
> look

Hub Square                                           # A8
<authored description>
Exits: north, south
Ann is here.                                         # A8 · characters first (D6, amended 2026-12-17)
(x2) A field rat is here.                            # A8 · new stack rule; capitalized (F1)
A rat is here.
(x2) A rusty sword lies here.                        # A8 · items last; one line per row (F1)
```

Ordinals in this room: `1.rat`/`rat` = field rat#20, `2.rat` = field rat#22 (stack members in id order), and `3.rat` = rat#21. The rat line sits at its first member's position, after the field-rat stack, because #20 < #21. Within each group (players, mobs, items) rows follow id order; the groups follow D6 (characters, then items), so a `look` count runs Ann → the mobs → the swords.

**Pick one of many.**

```
> get sword
[you]   You pick up a rusty sword.                   # A4 (existing)
[room]  Bob picks up a rusty sword.                  # A4 (existing; never an ordinal)
> look
...
A rusty sword lies here.                             # A8 — stack of 1 renders as before
> kill 3.rat
[you]   You attack a rat!                            # A4/A5 (existing combat entry)
[room]  Bob attacks a rat!                           # A5 (existing)
> kill 4.rat
You don't see that here.                             # A1 lexicon (existing) — R5
> kill 0.rat
You don't see that here.                             # A1 lexicon (existing) — R5
> kill 2.
You don't see that here.                             # A1 — empty keyword is a miss
```

**Refuse, never skip.** A shopkeeper "a rat-catcher" (keyword `rat`, untargetable) is mob #19.

```
> kill rat
a rat-catcher is protected and cannot be attacked.   # A1 (existing text, as built: KillCommand prints the authored name uncapitalized; picks #19, does not skip to #20)
> consider rat
A rat-catcher is not something you can fight.        # A1 (existing text; now a typed refusal)
> consider 2.rat
A field rat should be easy prey.                     # A6 (existing ConsiderNarrationMessage)
> consider sword
You can only size up creatures.                      # A1 (existing text; typed refusal)
```

**Look at anything (A6).** This uses the first room (no rat-catcher), with the player carrying one "a rat pelt" (keyword `rat`). The `look` sequence counts straight through, players → mobs → room items → inventory → equipment (R7). For `rat`, room items and players have no match, the mobs give field rat#20 = 1, field rat#22 = 2 and rat#21 = 3, and the inventory gives the pelt = 4.

```
> look 3.rat
a rat                                                # A6 readout (header = name, as item readouts do today)
<the rat's authored description>
> look 4.rat
a rat pelt                                           # A6 — the carried pelt (R7/R8)
<the pelt's authored description>
> look ann
You see nothing special about Ann.                   # A6 · new — fallback for an entity with no description
> look 9.rat
You don't see that here.                             # A1 lexicon (existing)
```

**Inventory (A6).**

```
> inventory
You are carrying:                                    # A6
  (x2) a rusty sword                                 # A6 · new stack rule
  a torch
> drop 3.sword
You aren't carrying that.                            # A1 lexicon (existing) — R5
> drop 2.sword
[you]   You drop a rusty sword.                      # A4 (existing)
[room]  Bob drops a rusty sword.                     # A4 (existing)
> inventory
You are carrying:
  a rusty sword
  a torch
> inventory
You are carrying nothing.                            # A6 empty state (existing)
```

**Shop list (A7).** As built, the header and row layout differ from the A7 sample (recorded as a known deviation, not fixed here). Only the stack prefix is added.

```
> list
Items for sale:                                      # A7 (as built)
  (x3) a torch — 5 copper                            # A7 · new stack rule (identical rows only)
  a rusty sword — 20 copper
  a rusty sword — 12 copper (buy-back)               # different price/shelf → own row (R12)
> buy 2.sword
[you]   You buy a rusty sword for 12 copper.         # A4 (existing ShopTransaction text) — 2nd "sword" instance = buy-back row
[room]  Bob buys a rusty sword.                      # A4 (existing)
> buy 4.sword
The shopkeeper does not have that.                   # A1 (existing text)
> list 2.keeper
(the room's first shopkeeper's listing)              # list's existing miss behavior: fall back to the first shopkeeper
```

**Empty and single states.** These are unchanged. A room with no items shows no item lines, and a stack of one renders exactly as it does today.

**New rules proposed for [output-standards.md](../design/output-standards.md)** (added in WP3):
- **Stack rule (A6/A7/A8).** "When a list shows several instances of the same thing (same blueprint and displayed name; a shop list also requires the same price and shelf), it shows them once with a leading `(xN)`, N ≥ 2. A single instance renders as normal. Players never stack. A stacked line sits at its first instance's position, and ordinals (`N.keyword`) count instances, not lines."
- **Look fallback (A6).** "You see nothing special about {name}." This is the readout for a looked-at entity with no description. It has one call site in `LookCommand`, so it is a constant there, not a lexicon row.
- **D6 / A8 amendment — already applied 2026-12-17** (user decision, ahead of WP3 per INV-15): A8 now reads exits → characters (players, then mobs) → items, one row per line, with an `(xN)` example; D6's row records the amendment and its reason; the room-view known deviation is reworded to the new target. WP3 still adds the general stack rule above for A6/A7.
- **Known deviations, update.** Delete the room-view order (and comma item line) and the uncapitalized mob line entries, because both are fixed here (F1). Add: "**Shop list layout** is `Items for sale:` / `name — price` rather than the A7 `=== For sale ===` aligned columns."

No new archetype. No new lexicon row. Every refusal uses existing text.

## Events fired

No new events, no new subscribers, and no payload changes. The commands publish what they publish today, now with the id of the instance that was picked:

| Event | Publisher (unchanged) | Note |
|---|---|---|
| `ItemPickedUpEvent` / `ItemDroppedEvent` | `GetCommand` / `DropCommand` | carries the selected instance's id |
| `ItemEquippedEvent` / `ItemUnequippedEvent` | `WearCommand` / `RemoveCommand` | — |
| `ItemBoughtEvent` / `ItemSoldEvent` | `BuyCommand` / `SellCommand` | — |
| `CombatStartedEvent` | `KillCommand`, `AbilityInvocationPipeline` | defender = selected mob |
| `MobConsideredEvent` | `ConsiderCommand` | only on a successful reading, as today |
| `AbilityActivatedEvent`, `EffectAppliedEvent`, `AbilityStrikeResolvedEvent` | `AbilityInvocationPipeline` | — |
| `CommandExecutedEvent` | `CommandDispatcher` | `consider` refusals, written through `context.RefuseAsync`, now record `Rejected` instead of `Success` (P13; `Refused` is the dispatcher's incapacitation gate, not this) |

## Systems / handlers involved

**New (core tier — `Core/Systems/Selection/`, namespace `Hedron.Core.Systems.Selection`):**

| Piece | Shape | Notes |
|---|---|---|
| `TargetSpec` | `public sealed record TargetSpec(string Keyword, int Ordinal = 1) { public static TargetSpec Parse(string text); public bool CanMatch => Ordinal >= 1 && Keyword.Length > 0; }` | A neutral value type, so domain systems don't depend on `Core/Commands`. Later additions such as `All` or `Quantity` become extra init properties with defaults, so existing call sites don't change. |
| `OrdinalSelector` | `static bool TrySelect<T>(IEnumerable<T> ordered, TargetSpec spec, Func<T, IEnumerable<string>> matchTextOf, out T selected)` | Pure. Prefix match, ignoring case. Counts each instance once. |
| `EntityStacker` / `StackRow<T>` | `static IReadOnlyList<StackRow<T>> Stack<T>(IEnumerable<T> ordered, Func<T, object?> keyOf)`; `static IEnumerable<T> Expand<T>(IReadOnlyList<StackRow<T>> rows)`; `sealed record StackRow<T>(T First, IReadOnlyList<T> Members) { int Count => Members.Count; }` | Pure. A null key never stacks. |
| `EntityMatchText` / `StackKeys` | `static IEnumerable<string> EntityMatchText.Of(EntityService, uint id)` (item/mob `Name` + `Keywords`; player `DisplayName`); `static object? StackKeys.Default(EntityService, uint id)` → `(BlueprintId, Name)` or null | Read-only component helpers. There is one match-text rule for all kinds. |
| `IPerceptionSystem` / `PerceptionSystem` | `bool CanPerceive(uint observerEntityId, uint entityId)` → `true` | The single choke point. Future contributors are pulled on read (INV-24 shape). |
| `IRoomContentsSystem` / `RoomContentsSystem` | `IReadOnlyList<StackRow<uint>> GetItems(uint observer, uint room)`, `GetPlayers(…)`, `GetMobs(…)`; `bool TryFindItem(uint observer, uint room, TargetSpec spec, out uint id)`, `TryFindPlayer(…)`, `TryFindMob(…)` | Core tier, because `BroadcastSystem` reads it (INV-2). Id ascending. Players are unstacked and exclude the observer. |

**Changed domain systems:**

| System | Change |
|---|---|
| `IItemSystem` (Items) | `TryFindItemInRoom(uint observer, uint room, TargetSpec, out uint)` delegates to `IRoomContentsSystem`. New `GetInventoryRows(uint observer, uint holder)`. `TryFindItemInInventory(uint observer, uint holder, TargetSpec, out uint)`. The `string` overloads are deleted in WP2. `GetItemsInRoom`/`GetItemsInInventory` stay as raw queries. |
| `IEquipmentSystem` (Items) | New `GetEquippedInOrder(uint observer, uint character)` (slot-enum order, deduplicated). `TryFindEquippedItem(uint observer, uint character, TargetSpec, out uint)`. The `string` overload is deleted in WP2. |
| `IShopSystem` (Shopping) | New overload `GetListing(uint observer, uint shop)` returns stacked rows. `ShopListingRow` gains `int Count = 1` as a **defaulted trailing** parameter, and its `ItemEntityId` is the first member's. The key is (`BlueprintId`, name, price, `IsAcquired`). The existing `GetListing(uint shop)` stays **unstacked** (every row `Count = 1`) until `ListCommand` moves to the observer overload in WP3, then is deleted — so between WP1 and WP3 `list` never merges rows without showing `(xN)`. New `TryFindStockItem(uint observer, uint shop, TargetSpec, out uint)` over the expanded listing order. New **`TryFindShopkeeper(uint observer, uint room, out uint shop)`**: the first mob in `IRoomContentsSystem.GetMobs` (room-view order, perceived) carrying `ShopComponent` — the one home for the "first shopkeeper in the room" rule that `BuyCommand`, `SellCommand` and `ListCommand` each hand-roll today (INV-19). |
| `ILookSystem` / `LookSystem` (World, **new**) | `bool TryFindTarget(uint observer, uint room, TargetSpec, out uint entityId)` searches one sequence: `IRoomContentsSystem` players → mobs → items, then `IItemSystem` inventory, then `IEquipmentSystem` equipment. `LookReadout Describe(uint entityId)` → `record LookReadout(string Name, string Description)`. |
| `ICombatSystem` (Combat) | `TryFindTargetInRoom` **deleted**. `CanBeAttacked` unchanged. |
| `BroadcastSystem` (core) | `SendRoomDescriptionAsync` builds rows from `IRoomContentsSystem` (new constructor dependency). |

**Changed initiators (thin — INV-8):**

| Command | Target arg (kind, CLR) | Finder → eligibility |
|---|---|---|
| `get` | `item` Token, `TargetSpec` | `IItemSystem.TryFindItemInRoom` → none (existing) |
| `drop` | `item` Token, `TargetSpec` | `TryFindItemInInventory` → none |
| `wear` | `item` Token, `TargetSpec` | `TryFindItemInInventory` → `GetWornSlots` non-empty (existing `NotWearable`) |
| `remove` | `item` Token, `TargetSpec` | `IEquipmentSystem.TryFindEquippedItem` → none |
| `list` | `shopkeeper` Token, `TargetSpec`, optional | `IRoomContentsSystem.TryFindMob` → has `ShopComponent` (else existing `NoShopkeeper`). On a miss it falls back to `IShopSystem.TryFindShopkeeper` (existing behavior, now one shared rule). |
| `buy` | `item` Token, `TargetSpec` | `IShopSystem.TryFindShopkeeper` → `IShopSystem.TryFindStockItem` → `TryResolveBuy` |
| `sell` | `item` Token, `TargetSpec` | `IShopSystem.TryFindShopkeeper` → `TryFindItemInInventory` → `TryResolveSell` |
| `kill` | `target` RestOfLine, `TargetSpec` | `TryFindMob` → `CanBeAttacked` |
| `consider` | `target` RestOfLine, `TargetSpec` | `TryFindMob` → `CanBeAttacked`. On a miss the same spec runs over room items → inventory to choose "You can only size up creatures." over "You don't see that here." Refusals become typed (P13). |
| `look` | `target` RestOfLine, `TargetSpec`, optional | `ILookSystem.TryFindTarget` → `Describe` |
| `power` (admin) | `target` RestOfLine, `TargetSpec`, optional | keeps its own search order: inventory → room items → room mobs, as one sequence through `OrdinalSelector` over the concatenated views. `self`/`me` keep their special meaning. *INV-8 exception, recorded:* the concatenation lives in the command body rather than a finder because it is mechanical (no rule, no eligibility), has one consumer, and belongs to an admin inspection verb; promote it to a finder if a second command needs this sequence. |
| `cast` | `spell` Token `string` (`KnownSpellResolver`, unchanged); `target` RestOfLine, `TargetSpec`, optional | `AbilityInvocationPipeline` |
| skill verbs | raw tail → `TargetSpec.Parse` in `SkillInvocationCommand` | `AbilityInvocationPipeline` |
| `AbilityInvocationPipeline` | `InvokeAsync(…, TargetSpec? target, …)` | `TryFindMob` → `CanBeAttacked` for offensive (existing) |
| `useability` (admin) | `target` Token `string` (unchanged) | only its mob-keyword branch switches to `TryFindMob(invoker, room, TargetSpec.Parse(target))`. Name and id branches are unchanged. |
| `inventory` | — | renders `GetInventoryRows` as `ListingRow`s |

**Output:** new `Core/Output/ListingRow.cs` (`sealed record ListingRow(string Name, int Count)`). `RoomDescriptionMessage`, `InventoryListMessage` (`Items` replaces `ItemNames`) and `ShopListingLine` (+`Count`) change shape. `TelnetOutputFormatter.FormatRoom`/`FormatInventoryList` render `(xN)` and the room-view order (F1). `ListCommand` builds the stacked `Text`.

**Handlers:** none new and none changed. `ItemInteractionHandler`, `ShopInteractionHandler` and `CombatHandler` already narrate by the entity id in the event.

**Playtest:** `AcceptanceWalkerPolicy.Fight` adds the consider probe (P14). `PhaseState` gains `ProbeOrdinal` and `TargetOrdinal`.

**Retired:** `ItemInRoomResolver`, `ItemInInventoryResolver`, `ItemInEquipmentResolver`, `MobInRoomResolver` (and their registrations in `ItemsModule`/`CombatModule`); `ICombatSystem.TryFindTargetInRoom`; the `string`-token finder overloads.

## Implementation plan — work packages

Intermediate states between packages exist only on the branch: the PR merges all three together. Each package leaves the build and `dotnet test` green. The **primary agent runs `architecture-reviewer` (code mode)** across the combined diff once all three land.

### WP1 — Selection substrate, views and finders (core + domain systems)

- **Scope:**
  - `Core/Systems/Selection/` (`TargetSpec`, `OrdinalSelector`, `EntityStacker`/`StackRow`, `EntityMatchText`, `StackKeys`, `IPerceptionSystem`/`PerceptionSystem`, `IRoomContentsSystem`/`RoomContentsSystem`), registered as core singletons where `BroadcastSystem` is composed.
  - Parser support for `ClrType == typeof(TargetSpec)` on both `Token` (via `Coerce`) and `RestOfLine`.
  - New `TargetSpec` finder overloads and view methods on `IItemSystem`, `IEquipmentSystem` and `IShopSystem` (the `GetListing(observer, shop)` overload with stacked rows and a defaulted `Count`; `TryFindStockItem`; `TryFindShopkeeper`). The existing `GetListing(shop)` stays unstacked until WP3.
  - New `ILookSystem` in World.
  - Old `string` finders and `ICombatSystem.TryFindTargetInRoom` stay for now.
- **Files:** `Core/Systems/Selection/*.cs` (new); `Core/Commands/CommandArgumentParser.cs`; `Core/Modules/Items/Systems/{IItemSystem,ItemSystem,IEquipmentSystem,EquipmentSystem}.cs`; `Core/Modules/Shopping/Systems/{IShopSystem,ShopSystem,ShopResults}.cs`; `Core/Modules/World/Systems/{ILookSystem,LookSystem}.cs` (new); the composition root / `WorldModule` registration; tests under `Hedron.Tests/Systems/Selection/`, `Items/`, `Shopping/`, `World/`, `Commands/`.
- **Depends on:** nothing.
- **Out of scope:** any command, message, formatter, walker or help change.
- **Exit criterion:** the WP1 unit tests in the Test plan pass, and the existing suite stays green.

### WP2 — Command migration (targeting path unified)

- **Scope:**
  - Every command in the initiator table moves to `TargetSpec` arguments and the WP1 finders, with refuse-not-skip eligibility.
  - `look` gains mobs and players through `ILookSystem`, plus the fallback line.
  - `consider` refusals become typed (P13). `AbilityInvocationPipeline`/`SkillInvocationCommand` take a `TargetSpec`. `useability`'s mob branch uses `TryFindMob`.
  - Deletions: the four entity resolvers and their registrations, `ICombatSystem.TryFindTargetInRoom`, and the `string` finder overloads (existing tests migrate to the `TargetSpec` overloads).
  - The architecture guard (P16).
  - `buy`, `sell` and `list` find the shopkeeper through `IShopSystem.TryFindShopkeeper`; their private `FindShopkeeperInRoom`/fallback helpers are deleted.
  - **Agent tooling (INV-20)**, in the same package as the guard, so the next command written from a skill passes it:
    - `.claude/skills/add-command/SKILL.md`: entity targets are a `TargetSpec` argument resolved through a domain finder; eligibility is the command's own check through its domain system; refuse, never skip; `IArgumentResolver` is for non-entity names only; the guard's (command, argument) allowlist. Replace the raw-`string` example and add `TargetSpec` to the argument-kinds step.
    - `.claude/skills/add-domain-system/SKILL.md`: a listing and its finder read one observer-scoped ordered view through `EntityStacker`/`OrdinalSelector`; finders take a `TargetSpec`, never a raw string.
    - `.claude/skills/add-tests/SKILL.md`: the Tier-5 guard list gains `TargetingGuardTests`.
    - Audit `.claude/skills/add-core-system/SKILL.md` and `.claude/skills/architecture-advisor/SKILL.md` for resolver-era guidance; update any found.
- **Files:**
  - Commands: `Core/Modules/Items/Commands/{Get,Drop,Wear,Remove}Command.cs`, `Core/Modules/Shopping/Commands/{List,Buy,Sell}Command.cs`, `Core/Modules/Combat/Commands/KillCommand.cs`, `Core/Modules/Progression/Commands/ConsiderCommand.cs`, `Core/Modules/World/Commands/LookCommand.cs`, `Core/Modules/BalanceInspection/Commands/PowerCommand.cs`, `Core/Modules/Abilities/Commands/{CastCommand,SkillInvocationCommand,AbilityInvocationPipeline,UseAbilityCommand}.cs`.
  - Systems: `Core/Modules/Combat/Systems/{ICombatSystem,CombatSystem}.cs`.
  - Resolvers (deleted): `Core/Modules/Items/Resolvers/*`, `Core/Modules/Mobs/Resolvers/MobInRoomResolver.cs`.
  - Module registrations.
  - Tests: `Hedron.Tests/Architecture/TargetingGuardTests.cs` (new), flow tests in `Items/`, `Combat/`, `Shopping/`, `World/`, `Abilities/`, `Playtest/CommandRefusalCharacterizationTests.cs`, and migrations in `CombatSystemTests`, `ItemSystemTests`, `EquipmentSystemTests`, `PowerCommandTests`.
  - Skills: `.claude/skills/{add-command,add-domain-system,add-tests}/SKILL.md` (and `add-core-system`/`architecture-advisor` if the audit finds resolver-era text).
- **Depends on:** WP1.
- **Out of scope:** message shapes, telnet/agent rendering, the room-view order, the walker, help.
- **Exit criterion:** the WP2 flow tests and the guard pass, and `grep TryFindTargetInRoom|ItemInRoomResolver|MobInRoomResolver Core/` is empty.

### WP3 — Listings, rendering, help and walker

- **Scope:**
  - `ListingRow`, and the row-based `RoomDescriptionMessage`/`InventoryListMessage`/`ShopListingLine`.
  - `BroadcastSystem.SendRoomDescriptionAsync`, `InventoryCommand` and `ListCommand` render the WP1 views.
  - `TelnetOutputFormatter` gets the `(xN)` prefix, the room-view order exits → players → mobs → items, per-row `<Name> lies here.` item lines, and capitalized item/mob lines (F1).
  - The engine help topic `content/help/targeting.yaml`.
  - The `AcceptanceWalkerPolicy` consider probe (P14).
  - The output-standards stack rule and known-deviation edits.
  - The world-prose standard's "gap slice adds this" note becomes present tense.
  - `ListCommand` moves to `GetListing(observer, shop)`; the unstacked `GetListing(shop)` overload is deleted, and its WP1 `ShopSystemTests` case ("stays unstacked until WP3") is retired with it.
- **Files:** `Core/Output/{ListingRow,RoomDescriptionMessage,InventoryListMessage,TelnetOutputFormatter}.cs`; `Core/Systems/BroadcastSystem.cs`; `Core/Modules/Items/Commands/InventoryCommand.cs`; `Core/Modules/Shopping/{ShopListingMessage.cs,Commands/ListCommand.cs}`; `Core/Modules/Playtest/Policies/AcceptanceWalkerPolicy.cs`; `content/help/targeting.yaml` (new); `docs/design/output-standards.md`; `docs/design/world-prose-standards.md`; tests in `Output/`, `Playtest/`, `Help/`, and `Broadcast/BroadcastSystemTests.cs` (its construction site supplies the new `IRoomContentsSystem` dependency).
- **Depends on:** WP1 (views). The walker part also depends on WP2 (typed `consider` refusals, ordinal `consider`/`kill`).
- **Out of scope:** the A7 shop header/layout fix (recorded as a deviation), walker item phases (F2), any new archetype.
- **Exit criterion:** the WP3 output, broadcast, walker, help and determinism tests pass; **`GameWorldHubSmokeGolden` stays green** (the consider probe spends walker decisions against each phase's `MaxTicks`, so the golden is the gate that the probe still fits the budget); and a manual `dotnet run --project Server` smoke shows a stacked room view and `kill 2.<kw>`.

**Reference catalogs (INV-16/INV-29) — in the same PR, by the package that changes each surface:**
- [reference/commands.md](../reference/commands.md): the Schema and Dependencies rows of `get`, `drop`, `wear`, `remove`, `list`, `buy`, `sell`, `kill`, `consider` (its "no ordinals" note), `look`, `power` and `cast` — `TargetSpec` arguments and the finders, in place of the resolvers and `TryFindTargetInRoom` (WP2); `inventory`/`list` output rows (WP3).
- [reference/systems.md](../reference/systems.md): delete the `MobInRoomResolver` section and the `TryFindTargetInRoom` line in `ICombatSystem` (WP2); add `RoomContentsSystem`, `PerceptionSystem`, `LookSystem` and the `OrdinalSelector`/`EntityStacker` helpers (WP1); update `IItemSystem`, `IEquipmentSystem`, `IShopSystem` (incl. `TryFindShopkeeper`) (WP1) and `BroadcastSystem` (WP3).

**Close-out (sync-roadmap):**
- **Durable Design notes home:** a new **"Targeting"** section in [command-framework.md](../features/commands/command-framework.md) (syntax/perception/eligibility split, refuse-never-skip, one ordered view for listing and finder, perception-is-state, the order rule), replacing its §Resolver model for entity targets (INV-30: durable behavior lives in `features/`). Decisions and as-built record → `roadmap/completed/ordinal-targeting.md`.
- Feature docs that name the old path or behavior:
  - [combat-system.md](../features/combat/combat-system.md) and [combat.md](../features/combat/combat.md): mob lookup leaves `ICombatSystem`; `CanBeAttacked` stays the eligibility rule.
  - [ability-system.md](../features/abilities/ability-system.md): the pipeline takes a `TargetSpec`.
  - [mobs.md](../features/mobs/mobs.md) and [mob-system.md](../features/mobs/mob-system.md): retire "mob stacking is acknowledged debt" and `MobInRoomResolver`.
  - [items.md](../features/items/items.md), [item-inventory-system.md](../features/items/item-inventory-system.md) ("ambiguous by design"), [equipment-system.md](../features/items/equipment-system.md): finders and stacked inventory.
  - [shop-system.md](../features/economy/shop-system.md): stacked listing, `TryFindStockItem`, `TryFindShopkeeper`.
  - [output.md](../features/output/output.md): `ListingRow` and the agent `count`.
  - [playtest.md](../features/playtest/playtest.md) / [playtest-run.md](../features/playtest/playtest-run.md): the walker's consider probe.
- Remove the superseded backlog entry "Migrate combat + ability targeting onto `MobInRoomResolver`".
- Unblock content-writing WP3 in [content-writing-skill.md](content-writing-skill.md), and tick step 5b-i in the [playtest program](playtest-automation-program.md).

## Content tooling impact

- **No new content fields, data-file shapes, admin commands or `TemplateRegistry` entries.** Stacking keys on the existing `BlueprintComponent.BlueprintId` and displayed name. Ordinals are derived per command.
- **Authoring.** Authors may repeat keywords freely, and no tool reports a shared keyword as an error. The write-world-prose skill's co-spawn collision report stays informational.
- **Inspection.** A designer sees stacks and ordinals in-game (room view, `inventory`, `list`) and in playtest transcripts, where agent JSON rows carry `count`. No new gameplay state is added, so INV-18 needs no new editor surface.
- **Help.** There is one new engine topic, `content/help/targeting.yaml`, which the existing Hedron.Web Help topics page can author and preview. Its body stays qualitative and names no tunables.

## Cross-cutting surfaces stressed

| Surface | Classification | Why |
|---|---|---|
| **Commands — argument grammar** | **Gap exposed → closed in this slice** | Entity targets ran on two hand-rolled paths: resolvers with ambiguity failure, and per-command `RestOfLine` matching. This slice *is* the framework fix. `TargetSpec` is the one grammar and the finders are the one lookup path. The P16 guard keeps a second path from coming back. |
| **Commands — `IArgumentResolver`** | **Adequate** | `IArgumentResolver` stays for non-entity names only (`KnownSpellResolver`). With one consumer it stays as is; no change. |
| **Output — message shapes** | **Adequate** | Typed messages swap `string` lists for `ListingRow` lists. The agent formatter serializes reflectively, so `count` appears without any formatter code (INV-32). Telnet rendering is local to two methods. |
| **Output — message catalog** | **Acknowledged debt** | The `(xN)` format, `<Name> lies here.` and the look fallback are inline constants. The catalog doesn't exist yet. It is tracked in [backlog: message catalog](../roadmap/backlog.md#-player-facing-message-catalog-configurable-phrasing) and is expected to be triggered by the damage-verb scale. Each phrasing has exactly one source in code. |
| **Persistence** | **Adequate** | **L1:** no entity construction path is added or changed, and no domain transitions occur. **L2:** no component is added. Components read: `ItemDataComponent`, `MobDataComponent`, `PlayerComponent`, `BlueprintComponent`, `LocationComponent`, `InventoryComponent`, `EquipmentComponent`, `ShopStockComponent`. Their `[Persistent]` status is untouched and correct for their domains. **L3:** no `SaveEntityAsync` call is added. Inventory list order is whatever the persisted `List` order is after load (R14 covers an unchanged world only). |
| **Event bus** | **Adequate** | No new events or subscribers. Commands publish the same events with the selected id. |
| **ECS queries** | **Adequate** | Room contents scans `GetAllComponents<LocationComponent>` per call, exactly as `BroadcastSystem`, `ItemSystem` and `CombatSystem` do today, plus an id sort. There is no per-room index. Cost is unchanged in kind, so no new gap. |
| **Broadcast** | **Adequate** | `BroadcastSystem` (core) gains a core→core dependency on `IRoomContentsSystem`. INV-2 holds because the view is core-tier. |
| **Perception** | **Acknowledged debt (deliberate stub)** | `CanPerceive` returns `true`. Hiding, stealth, darkness and invisibility are tracked in [backlog: perception rules](../roadmap/backlog.md#-perception-rules--hiding-stealth-darkness-invisibility-shaped-for-later-by-ordinal-targeting-2026-12-16). The choke point and the "perception is state, not a roll" constraint are recorded in Design notes. |
| **Time / randomness** | **Not engaged** | No chance and no clock. Order comes from ids and lists (INV-26 not engaged). |
| **Content templates / configuration** | **Adequate** | No new fields or options. |
| **Sessions / concurrency (INV-31)** | **Adequate** | Views are computed on the session or heartbeat path, as reads are today. `PerceptionSystem` and `RoomContentsSystem` are stateless singletons. No new thread and no shared mutable state. |
| **Modules / DI** | **Adequate** | Core singletons are registered beside `BroadcastSystem`. `LookSystem` goes in the World module. The resolver registrations are removed. |
| **Help** | **Adequate** | Existing engine-layer topic loader. |
| **Playtest / bot perception (INV-32)** | **Adequate** | The walker branches only on typed, player-visible facts (`considerNarration.targetName`, `commandRefusal.kind`). The only change it needs, typed `consider` refusals, renders identically on telnet. |
| **Container / dependent targets (future)** | **Shaped for later** | Command code resolves the container first, then searches its contents view. Tracked in [backlog: container targeting grammar](../roadmap/backlog.md#-container-targeting-grammar--put-x-in-y-get-x-from-y-shaped-for-later-by-ordinal-targeting-2026-12-16). |

## Flows introduced or modified

The implementation PR updates each flow's own file (body **and** mermaid). Rows on the [flows index](../architecture/flows/README.md) change only where the summary changes.

- **[Flow 3 — Command journey](../architecture/flows/flow-03-player-command-lifecycle.md):**
  - Step 6 (argument parse): entity-target arguments bind a `TargetSpec` through `TargetSpec.Parse`, with no resolver and no ambiguity failure. Resolvers remain only for non-entity names.
  - A new "target resolution" note covers the finder → view → selector → eligibility chain and refuse-not-skip.
- **[Flow 6 — Output journey](../architecture/flows/flow-06-output-rendering.md):** stacked rows (`ListingRow`), the telnet `(xN)` prefix, agent `count`, and the room-view order exits → players → mobs → items.
- **[Flow 9 — Items journey](../architecture/flows/flow-09-item-pickup.md):** replace the `ItemInRoomResolver`/`ItemInInventoryResolver` steps (mermaid and body) with `TargetSpec` → `IItemSystem.TryFindItemInRoom/InInventory(observer, …, spec)`. `inventory` renders stacked rows.
- **[Flow 13 — Equipment journey](../architecture/flows/flow-13-wear-item.md):** replace the resolver steps with the `TargetSpec` finders. `remove` uses `IEquipmentSystem.TryFindEquippedItem(observer, …, spec)` in slot order.
- **[Flow 17 — Combat journey](../architecture/flows/flow-17-kill-mob-combat-initiation.md):** `consider`/`kill` resolve through `IRoomContentsSystem.TryFindMob`. `CanBeAttacked` is the eligibility gate (refuse, no skip), and `consider` refusals are typed.
- **[Flow 24 — Abilities journey](../architecture/flows/flow-24-ability-activation.md):** in leg C and its mermaid note, `MobInRoomResolver`/`TryFindTargetInRoom` → `TargetSpec` + `IRoomContentsSystem.TryFindMob`. The skill-verb raw tail goes through `TargetSpec.Parse`.
- **[Flow 30 — Shopping journey](../architecture/flows/flow-30-shopping.md):**
  - Step 1's shopkeeper lookup is one rule: `buy`, `sell` and the `list` fallback all resolve the shopkeeper through `IShopSystem.TryFindShopkeeper` (first perceived `ShopComponent` mob in room-view order). A named `list` shopkeeper resolves via `TryFindMob` + a `ShopComponent` check; the "shared `MobInRoomResolver`" wording goes.
  - `buy` uses `IShopSystem.TryFindStockItem` over the stacked listing order, and `sell` uses the inventory view.
  - `GetListing` returns stacked rows.
- **[Flow 34 — Playtest run journey](../architecture/flows/flow-34-playtest-world.md):** the loop leg's walker hunt now consider-probes ordinals before `kill`.

No new flow. Targeting is a leg of Flow 3, not a journey of its own.

## Test plan / Verification

Tiers per [07-testing.md](../architecture/07-testing.md). Assertions are on types, ids, audiences and order, never on exact prose.

**Tier 1 — system unit (WP1):**
- `TargetSpecTests` — P1:
  - `2.sword` → (sword, 2); `sword` → (sword, 1); `0.x` → ordinal 0.
  - `-1.sword` → keyword `-1.sword`, ordinal 1; `2.` → empty keyword.
  - Overflow digits → `int.MaxValue`; `2.field rat` keeps the space.
  - `CanMatch` is false for ordinal < 1 or an empty keyword.
- `OrdinalSelectorTests` — P3: Nth match; bare = first; an alias-heavy instance counts once; prefix (`2.lon`); case-insensitive; misses for ordinal 0, past-end and empty keyword.
- `EntityStackerTests` — P4:
  - rat#1, field#2, rat#3 → rows `[rat×2, field×1]`, and `Expand` = 1, 3, 2.
  - A null key never stacks.
  - A row sits at its first member's position.
- `RoomContentsSystemTests` — P4/P5/P9:
  - Id-ascending order; only this room; the observer is excluded from players; players never stack.
  - Mobs stack by blueprint + name; a renamed copy and a different blueprint with the same name stay separate; a fighting mob (`CombatStateComponent`) stacks with idle copies (R13).
  - `TryFindMob` counts the expanded order.
  - With a stub `IPerceptionSystem` that hides one rat, the rat is missing from the rows **and** takes no ordinal.
- `ItemSystemTests` (extended) — inventory rows in list order and stacked; `TryFindItemInInventory(observer, holder, spec)`; `TryFindItemInRoom` delegates to room order; with the stub `IPerceptionSystem`, a hidden carried item is missing from the inventory rows and takes no ordinal (P5).
- `EquipmentSystemTests` (extended) — `GetEquippedInOrder` follows slot-enum order, and a multi-slot item appears once (P5); `TryFindEquippedItem(spec)`; a stub-hidden worn item takes no ordinal (P5).
- `ShopSystemTests` (extended) — P4/R12: identical rows merge with `Count`; a different price or shelf splits them; `TryFindStockItem` over expanded order picks the buy-back instance for `2.sword` in the sample; a stub-hidden stock item is missing from the rows and takes no ordinal (P5); the old `GetListing(shop)` stays unstacked (every `Count = 1`) until WP3. `TryFindShopkeeper` returns the first perceived `ShopComponent` mob in room-view order, skips non-shop mobs, misses when none (INV-19).
- `LookSystemTests` — P10: one sequence across players → mobs → room items → inventory → equipment (the `look 4.rat` worked example); `Describe` returns the mob `Description`, and empty for a player.
- `CommandArgumentParserTests` (extended) — P1/P2: `TargetSpec` on Token and RestOfLine; a keyword matching two names parses successfully (no ambiguity failure); the `KnownSpellResolver` string path is unchanged.

**Tier 3 — flow (WP2), through the command harness with a recording bus:**
- `get 2.sword` from a stack of 3 → `ItemPickedUpEvent` carries the 2nd instance's id, and `IRoomContentsSystem.GetItems(...)` then returns the sword row with `Count = 2` (P8; asserted through the view because the row-based room message arrives in WP3). The `[room]` audience gets `ItemNarrationMessage` `PickedUp` naming the item. `get 4.sword` → `CommandRefusalMessage(TargetNotFound)`, with no event (R5).
- `kill 3.rat` → `CombatStartedEvent.Defender` = rat#21, not a field rat (R2/R3 ordering).
- `kill rat` where #1 is untargetable → `CommandRefusalMessage(TargetProtected)`, **no** `CombatStartedEvent`, and the target is not skipped to #2 (P7).
- `consider`:
  - an untargetable pick → `CommandRefusalMessage(TargetProtected)`
  - a miss → `TargetNotFound`
  - an item-only match → `TargetNotFound`
  - a success → `ConsiderNarrationMessage` + `MobConsideredEvent` (P13)
- `look 3.rat` → a readout for the mob; `look ann` → a readout for the player with the fallback (actor-only audience); `look 4.rat` → the carried pelt (P10).
- `drop 2.sword`, `wear 2.<kw>` (`NotWearable` refusal when ineligible), `remove 2.<kw>`.
- `buy 2.sword` → `ItemBoughtEvent` for the buy-back instance; `sell 2.<kw>` → `ItemSoldEvent` for the 2nd inventory instance.
- Refuse-never-skip in the shop (P7): `buy 2.sword` that the player can't afford (`TryResolveBuy` fails on the picked instance) → the existing refusal, no `ItemBoughtEvent`, and the cheaper 1st sword is **not** bought instead; `sell` of a valueless pick → the existing refusal, no `ItemSoldEvent`.
- `list 1.<non-shop mob>` → `NoShopkeeper` refusal; `list foo` → the first shopkeeper's listing (fallback kept).
- `cast <spell> 2.rat` and a skill verb `kick 2.rat` → `AbilityActivatedEvent.Target` = the 2nd rat; an untargetable pick → the protected refusal with no `CombatStartedEvent`.
- `useability <id> 2.rat` → resolves the 2nd rat (mob branch).
- `CommandRefusalCharacterizationTests` (extended) — the `consider` refusal kinds and unchanged text.

**Tier 5 — architecture guard (WP2):** `TargetingGuardTests` — P16:
- Reflection over `Player`-category `ICommand` schemas plus `power`: every `string` argument is on an allowlist keyed by **(command, argument)** (e.g. (`say`, `message`), (`help`, `topic`), (`cast`, `spell`), (`config`, `name`), (`config`, `state`)).
- No public method on `IItemSystem`, `IEquipmentSystem`, `IShopSystem`, `IRoomContentsSystem` or `ILookSystem` named `TryFind*` takes a `string` parameter.
- (Not covered by reflection: `SkillInvocationCommand`'s raw tail; its `kick 2.rat` flow test above is the check.)
- `ICombatSystem` has no `TryFindTargetInRoom`.
- DI-smoke: no registered `IArgumentResolver` other than the allowlisted non-entity resolvers.

**Output (WP3):**
- `AgentOutputFormatterTests` (extended) — P11: `roomDescription.items[*]` and `mobs[*]`, and `inventoryList.items[*]`, carry `name` and `count`, and no property ends in `EntityId`.
- `TelnetOutputFormatterTests` (new, rule-level) — P11/P12: a `Count = 2` row starts with `(x2) `, a `Count = 1` row has no prefix; the room-view order is exits → players → mobs → items (D6 as amended 2026-12-17); every item row is its own `… lies here.` line and no `Items:` comma line appears; item and mob lines start with a capital letter. This is a rule check, not a prose fixture.
- `BroadcastSystemTests` (extended; on-touch ratchet, INV-25) — `SendRoomDescriptionAsync`: the observer is excluded from the occupants; item and mob rows come from `IRoomContentsSystem` with the correct `Count`; with a stub `IPerceptionSystem`, a hidden entity is absent from the rows. The existing tests' construction site supplies the new dependency.
- `TelnetNarrationParityTests` (extended) — a `ShopListingMessage` with a stacked line renders exactly as its `Text` (INV-32).
- Flow: the room view after a command contains rows whose expanded counts match the finder (`kill N.rat` hits the instance counted from the rows) — P6.

**Playtest (WP3):**
- `AcceptanceWalkerPolicyTests` (extended) — P14:
  - The probe emits `consider rat` → (`targetProtected`) → `consider 2.rat` → (`considerNarration` naming the probed mob) → `kill 2.rat`.
  - With no collision: `consider rat` → `kill rat`.
  - `targetNotFound` → a wait step, then the probe restarts at 1.
  - A counted `slain` → the probe restarts.
- `PlaytestDeterminismTests` (extended) — P15: two identically seeded worlds with duplicate-keyword mobs plus a scripted `kill 2.<kw>` produce identical transcripts and target the same blueprint position.
- `GameWorldHubSmokeGolden` (existing, Tier 7) — stays green with the probe in the walker's hunt phases; this is the WP3 exit gate that the probe's extra decisions still fit each phase's `MaxTicks`.

**Help (WP3):** `help targeting` and the alias `ordinals` resolve the engine topic (P17). This goes in the existing help-topic test file.

**Persistence round-trip:** none. No `[Persistent]` shape changes.

**Skipped, and why:**
- Exact prose of `(xN)` lines, `lies here.` and the fallback line: presentation, reviewed against the transcript.
- `inventory`/`equipment` command plumbing beyond the flows above: thin.
- `ListingRow`/`StackRow`/`LookReadout`: pure data.
- `PerceptionSystem` returning `true`: trivial. Its *effect* is covered via the stub in the room, inventory, equipment, shop and broadcast tests.
- Telnet colors: unchanged.

**Testability:** no un-injected seam is involved. Everything is ordered by ids and lists, and the perceive check is an injected interface, so hidden-entity tests use a stub (INV-26 not engaged).

## Design notes

*(Durable seam rationale — kept on ship.)*

**Three questions, three homes.** Targeting a thing answers three different questions, and each has one owner:

| Question | Owner | Shared across commands? |
|---|---|---|
| **Syntax** — what did the player type? (`2.sword` → ordinal 2, keyword `sword`) | the command framework's parser | yes — one grammar |
| **Perception + order** — what can *this observer* see in this place, in what order, stacked how? | each domain's ordered view, through one shared selector and stacker | yes — the same view feeds the listing *and* the ordinal |
| **Eligibility** — will *this command* accept the picked entity? (immune, untargetable, not wearable, dead…) | the command, calling its domain system | no — per command, per domain |

The first design put all three behind one declarative resolver in the parser. The maintainer's immunity scenario showed why that fails: eligibility is per command and grows a flag per rule, so it can't live in a shared view or in parser configuration. **The parser owns syntax only; commands own semantics.** Each command resolves its targets through its domain finder and applies its own rules, which also makes multi-argument and dependent targets (`put 2.sword in 3.bag`, `get 2.sword from 3.bag`, where the bag resolves first) ordinary command code rather than parser machinery.

**Ordinals index what the observer perceives, never what the command accepts.** A hidden entity takes no ordinal for an observer who can't see it (it isn't in their listing either); an ineligible entity still takes its ordinal and the command **refuses** it ("…is not something you can fight."), never silently skipping to the next match. So two commands over the **same candidate set** always mean the same entity by the same ordinal (`kill 2.rat` and `consider 2.rat` both count room mobs), eligibility never renumbers anything, and an ordinal never leaks a hidden presence. Commands whose candidate sets differ can count differently: `look` counts players → mobs → room items → carried, so `look 2.rat` and `kill 2.rat` name the same rat only when no player matches `rat` ahead of the mobs.

**Listing and targeting read one ordered view.** Stacking reorders instances (rat#1, field rat#2, rat#3 lists as `(x2) a rat`, `a field rat`, so ordinals run 1, 3, 2). If the listing and the finder each computed their own order they would drift; both consume the same per-domain view, built by the same shared stacker, and the selector counts over that view's **expanded** instance order.

**Finding a mob is not a combat rule.** `ICombatSystem.TryFindTargetInRoom` today hosts a room lookup that `consider`, `power` and the ability pipeline borrow. The lookup moves to the room-contents view; combat keeps the *eligibility* rule (`CanBeAttacked`). Mechanism with the data it reads; consequence with the domain that owns the rule.

**Perception is state, never a per-view roll.** The view takes the observer and passes every entity through one perceive check (always true this slice). When stealth, darkness or invisibility arrive, a skill check must set lasting state ("has noticed X"), not roll on each `look` — otherwise the line a player read and the entity `2.rat` hits could differ between two commands.

**Planner decisions (2026-12-16; settled from the code):**
- **Where the selection substrate lives.** It lives in `Core/Systems/Selection/` (core tier), not `Core/Commands/`. Domain systems take a `TargetSpec`, and a domain → command-layer type dependency would point upward. The namespace is `Selection`, not `Targeting`, because the Abilities `Targeting` enum would collide (CLAUDE.md naming rule).
- **Argument kinds (seed open question 1).** Kinds stay as they are today. `kill`, `consider`, `look`, `power` and the `cast` target remain `RestOfLine` (multi-word keyword text such as `kill a field` keeps working). `get`, `drop`, `wear`, `remove`, `buy`, `sell` and `list` remain `Token`. `cast`'s spell is already a `Token`, so `cast <spell> <target>` already splits on the first token. Only the CLR type changes, from `string` to `TargetSpec`. Skill verbs bypass the schema and call the same `TargetSpec.Parse`.
- **Equipment order (seed open question 2).** `WornSlot` enum order, the order the `equipment` readout uses. An item worn in several slots counts once, at its first slot (R4: one entity, one count). The readout still shows it once per slot (R10: unchanged).
- **Empty keyword (`2.`).** A miss, which gets the command's not-found text. The selector rejects it explicitly, because `StartsWith("")` would otherwise match everything.
- **`consider` and items.** The candidate set stays room mobs. On a miss, the same `TargetSpec` is applied to room items → inventory only to choose between "You can only size up creatures." and "You don't see that here." Both become typed `TargetNotFound` refusals, because the creature sequence had no match either way.
- **`list` miss.** It keeps its existing behavior: a miss falls back to the room's first shopkeeper, so `list shop` still works. A pick that isn't a shopkeeper gets the existing `NoShopkeeper` refusal. `buy`/`sell`/`list` choose the shopkeeper through one shared rule, `IShopSystem.TryFindShopkeeper` (first perceived `ShopComponent` mob in room-view order). That replaces three hand-rolled copies (INV-19) and Dictionary order, so the choice is deterministic.
- **`power` order.** It keeps its own search order (inventory → room items → room mobs) as one sequence (R7: "the command's search order").
- **`useability`.** An admin command outside R6. Only its mob-keyword branch changes, because the method it called is deleted. It gets ordinals there for free.
- **Typed `consider` refusals.** The walker has to tell an ineligible pick (keep probing) from a miss (stop). Typing the existing text as `CommandRefusalMessage` is the INV-32 way to do that. Telnet output is unchanged.
- **Look fallback.** "You see nothing special about {name}." is used for any looked-at entity with an empty description. Players have no description field, so they always get it.

## Architecture brief

*(In-flight; trimmed on ship.)*

**Placement.** Module: the command framework (`Core/Commands/`) for syntax, with domain touches in Items (room items, inventory, equipment views and finders), Mobs/World (room-contents view: players and mobs), Shopping (shop-stock view and `list` rows), Output (row-with-count messages and `(xN)` rendering), Help (one topic) and Playtest (walker). No spine instance — this is command/presentation substrate. No power, balance or progression contribution.

**Seams (recommended homes; the planner names and sizes them):**
1. **`TargetSpec` + grammar — build now (Core/Commands).** A parsed target value (`Ordinal`, `Keyword`) produced uniformly by the parser for target arguments. `N.` with N ≥ 1 is an ordinal; `0.`, negatives and non-digit prefixes follow R1/R5. Shape the record so `All` and a quantity can be added later (`all.x`, `3*x`) without changing call sites. Single-target commands whose target is `RestOfLine` today (`kill`, `consider`, `look`, `power`) keep multi-word keyword text (`kill a field` still prefix-matches a name); `cast`'s target becomes a token after the spell. *Planner:* how the parser types the argument (a `TargetSpec` CLR type is the natural fit for `Coerce`). *(Planner: `TargetSpec` is the CLR type. The record lives in `Core/Systems/Selection/` and the parser in `Core/Commands/` binds it. `cast`'s target stays `RestOfLine` after the spell `Token`, which already splits on the first token. See Design notes.)*
2. **`OrdinalSelector` — build now (pure core helper, precedent `RoomCoordinateCollisions`/`StartingRoomResolver`).** `Select(orderedInstances, spec, matchStringsOf)` → the Nth instance whose name or keyword prefix-matches, or a miss. One implementation; no domain types. Replaces the parser's distinct-canonical ambiguity rule (R2).
3. **`EntityStacker` — build now (pure core helper).** Groups an ordered instance list by a caller-supplied key into rows `(representative, count, members)`; a row sits at its first member's position. Its expanded member order is what the selector counts. Default key: `BlueprintComponent.BlueprintId` + displayed name; an entity without a blueprint, and every player, is its own key (never stacks). The shop supplies a wider key (+ price + shelf, R12). Four consumers this slice — the INV-19 ≥3 bar, so it is shared now.
4. **Per-domain ordered, perceived views + finders — build now.** Each scope has one view query that takes the **observer**, filters through the perceive check, orders by the rule below, and stacks: room items, room players, room mobs, inventory, equipment, shop stock. The listing (room view in `BroadcastSystem`, `inventory`, `list`) and the finders (`IItemSystem.TryFind*`, the room-contents mob/player finder) both read it. Finders take `(observer, …, TargetSpec)` instead of a raw string. **Order rule:** room contents by entity id ascending (≈ arrival order, deterministic across seeded replays); held collections (inventory, shop stock, later containers) by list order. *Planner:* the room view lives at core tier (`BroadcastSystem` is core, INV-2), so the room-contents view must be core-tier too — it only reads components (`LocationComponent`, `ItemDataComponent`, `MobDataComponent`, `PlayerComponent`, `BlueprintComponent`), which is fine.
5. **Perceive check — shape for later.** One core-tier `CanPerceive(observer, entity)` choke point, true for everything this slice. Future stealth/darkness/invisibility/detect enter as contributors pulled on read (INV-24 shape), never as flags materialized on the view. Recorded constraint: perception is state, not a roll (Design notes).
6. **Commands — build now (R6).** Every player command that names an entity (`get`, `drop`, `wear`, `remove`, `list [shopkeeper]`, `buy`, `sell`, `kill`, `consider`, `look`, `power`, `cast`/skill targets via `AbilityInvocationPipeline`) takes a `TargetSpec`, calls its domain finder, then applies its own eligibility through its domain system (INV-8 thin initiator: resolve via domain lookup → domain call → publish). `look` searches players → mobs → room items → inventory → equipment as one sequence (R8) and adds mob (`MobDataComponent.Description`) and player (fallback line) readouts. Entity-target `IArgumentResolver`s (`ItemInRoomResolver`, `ItemInInventoryResolver`, `ItemInEquipmentResolver`, `MobInRoomResolver`) retire; `IArgumentResolver` remains for non-entity names (`KnownSpellResolver`).
7. **Messages — build now.** `RoomDescriptionMessage.Items`/`Mobs`, `InventoryListMessage` and the shop list carry rows with a count instead of bare names; telnet renders `(xN)`; the agent formatter exposes the count (INV-32: player-visible, so both channels see it). Parity tests per INV-32.
8. **Walker — build now (R16).** Consider-probe: on a hunt it steps `consider 1.kw`, `2.kw`, … until the `ConsiderNarrationMessage` names its probed mob, then `kill N.kw` with that N; ~~a refusal or not-found ends the probe~~ *(superseded by P14: `targetProtected` keeps probing; `targetNotFound` waits a step, then restarts at 1)*. It respects perception automatically and uses only player-visible output (INV-32). Typed outputs it must branch on already exist (`ConsiderNarrationMessage`, `commandRefusal`); the untargetable-mob reply in `consider` is still a `PlainMessage`, so if the walker must tell it apart, convert it to a typed refusal on touch. *(Planner: it must tell them apart. A `targetProtected` refusal means "keep probing" and a `targetNotFound` means "wait and restart", so `consider`'s refusals become typed (P13/P14).)*

**Architecture guard — build now.** An architecture-tier test that no player command declares an entity target as a raw `string` argument or calls a finder with a raw string, so a future command can't reintroduce a second targeting path (INV-19, INV-25).

**Family test and dispositions.**

| Future sibling | Disposition |
|---|---|
| Containers: `put 2.sword in 3.bag`, `get 2.sword from 3.bag` (dependent scopes, literal words `in`/`from`) | **Shape for later.** Multi-argument and dependent resolution is plain command code under this design (resolve the bag, then search its contents view); a container is a held collection with list order. The literal-word grammar lands with the containers slice. [Horizon: containers](../design/feature-horizon.md). |
| `all.x`, quantities (`3*x`) | **Shape for later** — `TargetSpec` leaves room for `All`/count; not parsed this slice. |
| Hiding, stealth, darkness, invisibility, detect | **Shape for later** — the perceive choke point (seam 5). [Horizon: darkness, sneaking/stealth, secrets](../design/feature-horizon.md). |
| Subtype matching (`get sword` = any weapon) | **Defer** (already backlog) — it becomes an alternative match predicate inside `OrdinalSelector`, not a new path. |
| Targeting players in PvP, `give x to 2.guard` | **Shape for later** — players are in the room-contents view now (R8); the command's eligibility decides. |
| Tab completion, web-client click-to-target | **Shape for later** — both can read the same ordered views. |

**Observers and contributors.** No new events and no new subscribers: targeting is read-only resolution inside the initiator; the commands publish the same events as today. Contributors: only the future perception port (seam 5).

**Ordering and timing.** No handler-priority or heartbeat impact. Determinism: order is entity-id / list order, no chance involved (INV-26 not engaged); seeded playtest replays stay reproducible.

**Invariants in tension.**
- **INV-1/INV-2** — the room-contents view is read by core-tier `BroadcastSystem`, so it must be core-tier (seam 4); combat eligibility stays domain-tier.
- **INV-8** — commands stay thin: they gain a finder call plus an eligibility call they mostly already make. The `look` multi-scope readout is the largest; keep the sequencing in a finder, not the command body (except `power`, a recorded exception — see the initiator table).
- **INV-19** — stacking (4 consumers) and selection (≈10 commands) are shared helpers now; the architecture guard prevents regression.
- **INV-21** — stack key uses `BlueprintComponent` as an origin record (never cleared), plus the displayed name so a diverged instance lists separately.
- **INV-25** — new pure helpers, changed finders, changed parser and Main Flow → tests: selector and stacker unit tests (ordering, stacks, misses, `0.`), parser grammar tests, per-command flow tests (including immune/untargetable refusal without skip, hidden-entity exclusion via a test perceive stub), formatter parity, walker probe test, a seeded-replay determinism check.
- **INV-31** — not engaged: reads on the session/heartbeat paths as today; no new shared state.
- **INV-32** — counts are player-visible in both channels; the walker uses only player-visible output.
- **INV-33** — no blueprint ids in `Core/`.
- **INV-17** — Flow 3 (player command lifecycle) changes at argument parsing and target resolution; Flow 9 (item pickup) and the room-view journey change at resolution and rendering.

**Resolved decisions (advisor intake, user, 2026-12-16; do not relitigate):**
1. **Shape: parser syntax, command semantics.** The parser binds a `TargetSpec`; commands call domain finders over shared ordered views and apply eligibility. Rejected: parser-bound entity targets with declarative scopes (eligibility and dependencies become configuration); finders-only (grammar and ordering duplicated); last-listing snapshots (stale, per-session state); numbered list lines (breaks convention). *This refines the requirements' "through the argument resolver" wording (Resolved decision 2): the shared path is `TargetSpec` + finders, and entity `IArgumentResolver`s retire.*
2. **Ineligible picks refuse, never skip.** Ordinals and bare-keyword "first" index perceived entities only. Rejected: bare keyword skipping ineligible matches.
3. **Observer parameter now**, one perceive check returning true; contributors later. Rejected: deferring the observer.
4. **Order rule:** room contents by entity id ascending; held collections by list order; stacks at their first member.
5. **Walker consider-probes** `1.kw`, `2.kw`, … until the reply names its mob. Rejected: counting from the room view by guessed keywords.

## Open questions

*The requirements intake's open questions are answered above. The seed's planner questions are resolved in Design notes:*
- *Q1, argument kinds: unchanged; only the CLR type becomes `TargetSpec`.*
- *Q2, equipment order: `WornSlot` enum order, multi-slot items counted once.*
- *Q3, output-standards rows: the stack rule, the look fallback and the deviation edits in [Player-facing output](#player-facing-output).*
- *Q4, backlog entries: done 2026-12-16, user confirmed. See [container targeting grammar](../roadmap/backlog.md#-container-targeting-grammar--put-x-in-y-get-x-from-y-shaped-for-later-by-ordinal-targeting-2026-12-16), [`all.x` and quantity targeting](../roadmap/backlog.md#-allx-and-quantity-targeting-shaped-for-later-by-ordinal-targeting-2026-12-16) and [perception rules](../roadmap/backlog.md#-perception-rules--hiding-stealth-darkness-invisibility-shaped-for-later-by-ordinal-targeting-2026-12-16). Close-out removes the superseded "Migrate combat + ability targeting onto `MobInRoomResolver`" entry.*

**Planner forks for the user (decide before `implement-plan`):**

- ~~**F1 — Fix the room-view drift in this slice?**~~ **Resolved 2026-12-17 (user), mediated by the output standard.** Principle 1 ("one fact per line, as a complete sentence") rules out the `Items: a, b` comma line for any entity type. On order, the user amended **D6 to exits → characters (players, then mobs) → items**, keeping characters together and first. The standard was amended first (INV-15; see Player-facing output). This slice rewrites `FormatRoom` to that order, one `<Name> lies here.` / `<Name> is here.` line per row with `(xN)`, item and mob lines capitalized. `look` counts players → mobs → room items → inventory → equipment (decision 8, revised). Rejected: D6 as originally written (items first); players → items → mobs; keeping the comma line.
- ~~**F2 — Walker item phases (collect / sell / buy / wear).**~~ **Resolved 2026-12-17 (user): deferred.** Item phases keep typing the bare first keyword in this slice; only hunts consider-probe (decision 5). Logged as [Playtest walker: ordinal targeting for item phases](../roadmap/backlog.md#-playtest-walker-ordinal-targeting-for-item-phases-deferred-from-ordinal-targeting-2026-12-17), with its probe options and trigger. Rejected: a `collect` pickup retry in this slice.

*No planner forks remain open.*

### Spec review log (2026-12-17)

`architecture-reviewer` (spec mode): **needs changes**. The layering, determinism, concurrency and content-agnosticism all passed, and every claim about the code was confirmed. All findings were fixes to this document, applied the same day:

- **Blocking:**
  1. INV-20: the skill updates (`add-command`, `add-domain-system`, `add-tests`, plus an audit of `add-core-system` and `architecture-advisor`) now ship in WP2.
  2. INV-16/29/28: the reference-catalog edits are listed per package, the close-out lists every feature doc, and the Design notes get a home (a "Targeting" section in `command-framework.md`).
  3. INV-25: the `TelnetOutputFormatterTests` room order is corrected to D6 as amended, with checks for one line per item and capitalized lines.
  4. INV-25 (ratchet): `BroadcastSystemTests` now covers `SendRoomDescriptionAsync`.
  5. INV-19: a shared `IShopSystem.TryFindShopkeeper` replaces three hand-rolled shopkeeper lookups.
- **Nits:**
  - The WP2 row-count assertion goes through the view.
  - `GetListing(shop)` stays unstacked until WP3, and `Count` has a default.
  - `CommandExecutedEvent` records `Rejected`, not `Refused`.
  - The design note about `look` and `kill` agreeing is narrowed.
  - `power`'s INV-8 exception is recorded.
  - The `self`/`me` refusal kind is named.
  - Each view gets a perceive-stub test, plus a shop refuse-never-skip flow test.
  - The `GameWorldHubSmokeGolden` gate is added.
  - The guard allowlist is keyed by (command, argument).
  - The Status line is updated.
  - The `kill` transcript line now matches the built (uncapitalized) text, so existing wording is unchanged.

**Re-run (2026-12-17): approve with nits.** All prior findings were confirmed resolved, and no new INV issues were found. The three nits were applied: Flow 30's shopkeeper rule now names `TryFindShopkeeper`; WP3 retires the unstacked-`GetListing` test along with the overload; and the brief's seam 8 and INV-8 lines now point to P14 and to the `power` exception. **Cleared for `implement-plan`.**

## Related

- [playtest-automation-program.md](playtest-automation-program.md) — step 5b-i sequencing; PT-3 depends on the walker probe.
- [content-writing-skill.md](content-writing-skill.md) — WP3 (re-theme) waits on this slice; [ordinal targeting prerequisite](content-writing-skill.md#ordinal-targeting-prerequisite-maintainer-decision-2026-12-16).
- [phase-5-content-drops.md](phase-5-content-drops.md) — drop B3 merges after this.
- [features/commands/command-framework.md](../features/commands/command-framework.md) · [reference/commands.md](../reference/commands.md) — the resolver model this replaces for entity targets.
- [features/items/item-inventory-system.md](../features/items/item-inventory-system.md) · [features/items/equipment-system.md](../features/items/equipment-system.md) · [features/mobs/mob-system.md](../features/mobs/mob-system.md) · [features/economy/shop-system.md](../features/economy/shop-system.md) · [features/playtest/playtest.md](../features/playtest/playtest.md)
- [design/output-standards.md](../design/output-standards.md) — A6/A7/A8 stack rule and deviations; [design/world-prose-standards.md](../design/world-prose-standards.md#names-and-keywords) — keywords need not be unique.
- [design/feature-horizon.md](../design/feature-horizon.md) — containers, stealth/darkness (shaped for later).
- [roadmap/backlog.md](../roadmap/backlog.md) — subtype matching, container grammar, `all.x`, perception rules, message catalog.
