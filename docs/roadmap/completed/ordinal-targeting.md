# Ordinal targeting — playtest-program step 5b-i (completed)

> Implemented on branch `claude/slice-5b-i-ordinal-targeting-332ca2`, 2026-12-17. Living docs: [command-framework.md — Targeting](../../features/commands/command-framework.md#targeting) · [output-standards — stacks and ordinals](../../design/output-standards.md#stacks-and-ordinals) · player help `help targeting` (`content/help/targeting.yaml`).

## Outcome

A player can reach any one of several things that share a keyword: `2.rat` is the second rat in the order the player sees them, and a bare `rat` is the first — entity targeting never answers "ambiguous" again. Every list a player can target into (room view, `inventory`, shop `list`) stacks copies of the same blueprint and name into one `(xN)` line, and ordinals count instances through the stack. One rule serves every player command that names an entity (`get`, `drop`, `wear`, `remove`, `kill`, `consider`, `look`, `buy`, `sell`, `list`, `cast`, bare skill verbs, `power`, and the admin `useability`): the parser binds a `TargetSpec` (syntax only), the command resolves it through a domain finder over the observer's ordered, perceived, stacked view, and an ineligible pick is refused rather than skipped. The room view now reads exits → players → mobs → items, one capitalized sentence per row. `consider`'s refusals became typed, and the playtest walker consider-probes ordinals before it kills. This unblocks content-writing WP3 (the world may reuse ordinary nouns as keywords).

## Behavior digest

**Requirements (from `/refine`, as approved):**

- **R1 — Ordinal syntax.** An argument of the form `N.word`, where `N` is a positive integer (1, 2, …) and `word` is the keyword text, selects the **Nth** entity matching `word` among the command's candidates. A leading `digits.` is always read as an ordinal (keywords are single words with no dot — [world-prose-standards](../../design/world-prose-standards.md#names-and-keywords)).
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
- **R10 — Where stacking applies.** Room-view items, room-view mobs (new — mob stacking is [acknowledged debt](../../features/mobs/mob-system.md) today), the `inventory` readout, and shop `list`. Players never stack. The equipment readout is one row per slot and is unchanged.
- **R11 — Stack rendering.** A stack of N ≥ 2 renders as a leading `(xN)` before the line's normal text; a single instance renders exactly as today. Room view: `(x2) A field rat is here.`; inventory: `  (x3) a longsword`. The format becomes an output-standards rule for every listing.
- **R12 — Shop rows stack only when identical.** In `list`, rows merge only when blueprint, name, price **and** shelf (base stock vs. buy-back) all match; otherwise they are separate lines. One count never hides two prices.
- **R13 — Fighting mobs still stack.** A mob in combat stacks with idle copies of its blueprint (the room view shows no combat state); ordinals still reach each instance.
- **R18 — Acting on one copy affects one copy.** `get 2.longsword` from a stack of three takes one; the stack then shows `(x2)`. Messages to the actor and bystanders name the entity by its name as today — an ordinal never appears in narration.

**Help, bots, persistence**

- **R15 — Help topic.** A how-to-play help topic (engine layer, `content/help/`) explains `N.keyword`, first-match, and the `(xN)` count, and is reachable by an intuitive name (e.g. `help targeting`).
- **R16 — Walker uses ordinals.** When the acceptance walker's intended target shares its keyword with another entity the walker can see, it types the ordinal that reaches the entity it probed, using only player-visible information (INV-32). Mechanism → advisor.
- **R17 — No persistence.** Ordinals and stacks are computed fresh per command/view; nothing new is saved.

**Edge cases & failure behavior**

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

**Sample output**

Illustrative (archetypes per [output-standards](../../design/output-standards.md)). The planner turned this into the full [Player-facing output](#player-facing-output) section below.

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

**Content & authoring needs**

- Authors may give any number of entities the same keyword; nothing in tooling should warn about a shared keyword as an error. (The write-world-prose skill already reports co-spawn keyword collisions as information.)
- No new content fields. Stacking keys on existing data (blueprint id, displayed name).
- One new engine help topic (R15).
- The world-prose standard's "ordinal-targeting gap slice adds this" note becomes present tense when this ships.

**Grounding notes**

- **Maintainer decisions this starts from:** [content-writing-skill.md §Ordinal targeting prerequisite](../../implementation-plans/content-writing-skill.md#ordinal-targeting-prerequisite-maintainer-decision-2026-12-16) — identity stacking, `N.keyword`, bare = first. Its "still open" list is answered here (Resolved decisions).
- **Sequencing:** [playtest-automation-program.md](../../implementation-plans/playtest-automation-program.md) step 5b-i; merges before content-writing WP3, PT-3 and drop B3.
- **Two targeting paths today** ([reference/commands.md](../../reference/commands.md)): `IArgumentResolver` (`get`, `drop`, `wear`, `remove`, `list`, spell names) vs. commands that read `RestOfLine` and match themselves (`kill`/`consider` via `ICombatSystem.TryFindTargetInRoom`, `look`, `buy`, `sell`, `power`, the `AbilityInvocationPipeline` target). `consider`'s entry explicitly says "no ordinals". R6 unifies these.
- **Parser today** ([command-framework.md §Resolver model](../../features/commands/command-framework.md), [item-inventory-system.md](../../features/items/item-inventory-system.md)): candidates are de-duplicated by `CanonicalValue` (a name), so "two different items sharing a keyword *are* ambiguous by design" — the rule this slice reverses.
- **Mob stacking:** not done today ([mob-system.md](../../features/mobs/mob-system.md), "Identical-name mobs are not stacked — stacking is acknowledged debt"). R10 retires that debt.
- **Output:** [output-standards.md](../../design/output-standards.md) A6/A7/A8 have no stack rule; R11 adds one. The known room-view drift (players before items; uncapitalized mob lines) is not this slice's to fix, but R8/R14 follow the *displayed* order, whatever it is when this ships. *(Planner, 2026-12-16: decision 8 and the built room view disagreed, and R14 needs them equal; see F1. **Resolved 2026-12-17 (user):** output-standards D6 is amended to exits → characters (players, then mobs) → items, one row per line; this slice builds that room view, and `look` counts players → mobs → room items → inventory → equipment.)*
- **Neighbor:** backlog "Subtype-based argument matching" — out of scope; it should compose with R6's shared rule later.
- **INV-32:** walker perception = player perception (R16).

**Resolved decisions (user, 2026-12-16; do not relitigate)**

1. **Ordinals count instances**, not displayed lines. Rejected: one number per stack.
2. **Coverage is every in-world target**, through one shared resolution path — the user's direction: "anything that takes an argument [should] be working through the argument resolver for targeting so ordinals work across the board for any targetable entity." Rejected: resolver-only commands.
3. **Stack format `(xN)` prefix.** Rejected: `[xN]` suffix; prose plurals (needs a plural-name field).
4. **All four listings stack:** room items, room mobs, inventory, shop list.
5. **Same base entity = blueprint + displayed name** (S1). Rejected: blueprint alone.
6. **Shop rows stack only when identical** (blueprint + name + price + shelf). Rejected: stack by blueprint regardless.
7. **Fighting mobs stack** with idle copies. Rejected: splitting them out.
8. **`look` reaches mobs and players**, searching players → mobs → room items → inventory → equipment, one ordinal sequence. Rejected: carried-first; room-only-for-creatures. *(Order revised 2026-12-17 with the output-standards D6 amendment, characters first; originally room items → players → mobs.)*
9. **Bad ordinal = existing not-found text**; multi-place search counts straight through; players never stack; help topic in scope; walker types ordinals; no persistence (S2–S9, approved as proposed apart from look, revised above).

**Postconditions (the coverage contract):**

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

**Main flow:**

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

## Shipped pieces

| Surface | Location |
|---|---|
| `TargetSpec(Keyword, Ordinal)` + `Parse` — the one target grammar | `Core/Systems/Selection/TargetSpec.cs` |
| `OrdinalSelector.TrySelect` — Nth prefix match over an ordered sequence | `Core/Systems/Selection/OrdinalSelector.cs` |
| `EntityStacker` / `StackRow<T>` — order-keeping stacking and expansion | `Core/Systems/Selection/EntityStacker.cs` |
| `EntityMatchText` / `StackKeys` — match text and default stack key | `Core/Systems/Selection/EntityMatchText.cs` |
| `IPerceptionSystem` / `PerceptionSystem` — the perceive choke point (always true) | `Core/Systems/Selection/IPerceptionSystem.cs` |
| `IRoomContentsSystem` / `RoomContentsSystem` — room views and finders (core) | `Core/Systems/Selection/` |
| `CommandArgumentParser` binds `TargetSpec` for `Token`/`RestOfLine` arguments | `Core/Commands/CommandArgumentParser.cs` |
| `IItemSystem` — `GetInventoryRows`, `TryFindItemInRoom/InInventory(observer, …, spec)` | `Core/Modules/Items/Systems/` |
| `IEquipmentSystem` — `GetEquippedInOrder`, `TryFindEquippedItem(observer, …, spec)` | `Core/Modules/Items/Systems/` |
| `IShopSystem` — stacked `GetListing(observer, shop)`, `TryFindStockItem`, `TryFindShopkeeper`; `ShopListingRow.Count` | `Core/Modules/Shopping/Systems/` |
| `ILookSystem` / `LookSystem` — the `look` sequence and readout | `Core/Modules/World/Systems/` |
| `ListingRow(Name, Count)`; row-based `RoomDescriptionMessage`/`InventoryListMessage`; `ShopListingLine.Count` | `Core/Output/`, `Core/Modules/Shopping/ShopListingMessage.cs` |
| `TelnetOutputFormatter` — `(xN)` prefix, room order exits → players → mobs → items, `<Name> lies here.`, capitalized rows | `Core/Output/TelnetOutputFormatter.cs` |
| `BroadcastSystem.SendRoomDescriptionAsync` reads the room views | `Core/Systems/BroadcastSystem.cs` |
| Commands migrated to `TargetSpec` + finders; `consider` refusals typed; `look` via `ILookSystem` | `Core/Modules/{Items,Combat,Progression,World,Shopping,Abilities,BalanceInspection}/Commands/` |
| `AcceptanceWalkerPolicy` consider probe (`ProbeOrdinal`, `TargetOrdinal`) | `Core/Modules/Playtest/Policies/AcceptanceWalkerPolicy.cs` |
| Engine help topic `targeting` (aliases `ordinals`, `ordinal`, `stack`, `stacks`) | `content/help/targeting.yaml` |
| **Deleted:** `ItemInRoomResolver`, `ItemInInventoryResolver`, `ItemInEquipmentResolver`, `MobInRoomResolver`, `ICombatSystem.TryFindTargetInRoom`, the string finder overloads, the unstacked `GetListing(shop)` | — |

## Tests shipped

`dotnet test Hedron.sln` green: **2,654** tests (baseline 2,567).

- **Unit (system):** `TargetSpecTests`, `OrdinalSelectorTests`, `EntityStackerTests`, `RoomContentsSystemTests` (incl. a hidden-entity perceive stub), `LookSystemTests`; extended `ItemSystemTests`, `EquipmentSystemTests`, `ShopSystemTests` (stacked listing, stock finder, shopkeeper, perceive stubs), `CommandArgumentParserTests`, `CombatSystemTests` (lookup section removed).
- **Command / characterization:** `ConsiderCommandTests` (typed refusals), `CommandRefusalCharacterizationTests` (+4 `consider` rows), `PowerCommandTests`, `ProtectionTests`, `ProgressionAwardFlowTests`.
- **Flow:** `Commands/OrdinalTargetingFlowTests` (17, over the playtest world with extra blueprints): `get 2.sword` leaves a stack of two; drop/wear/remove pick the Nth instance; `kill 3.rat` counts the stacked room view (and the view's rows match the finder, P6); bad ordinals are the usual not-found; an untargetable first match is refused, not skipped; `consider` misses are typed; `look`'s sequence and player fallback; `buy 2.sword` takes the buy-back copy; an unaffordable pick is refused; `sell` picks the Nth carried copy and refuses a valueless one; `list` with a non-shop mob and on a miss; `kick 3.rat` and `useability kick 2.rat`.
- **Output:** new `TelnetOutputFormatterTests` (rule-level: `(xN)`, room order, one item sentence per row, inventory prefix); extended `AgentOutputFormatterTests` (`name`/`count`, no entity id), `TelnetNarrationParityTests` (stacked shop line), `BroadcastSystemTests` (on-touch ratchet: occupants, stacked rows, perceive stub).
- **Playtest:** `AcceptanceWalkerPolicyTests` (probe past a protected mob and another mob, restart after `targetNotFound` and after a counted kill; older hunt cases updated); `PlaytestDeterminismTests` (`kill 2.rat` over a shared keyword is reproducible and hits the second mob in room order). `GameWorldHubSmokeGolden` stayed green with the probe.
- **Help:** `EngineHelpTopicsTests` — the topic and its four aliases resolve.
- **Architecture guard:** new `TargetingGuardTests` — player-command `string` arguments on a (command, argument) allowlist, no raw-`string` `TryFind*` finder, no `ICombatSystem.TryFindTargetInRoom`, no entity `IArgumentResolver`.
- **Manual smoke** (`dotnet run --project Server`, scripted telnet walk): `(x3) A field rat is here.` and `Scrap of hide lies here.` in the room view; `consider 2.rat` and `kill 2.rat` work; `kill 4.rat` gives "You don't see that here."

## Decisions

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
- **`power` order.** It keeps its own search order (inventory → room items → room mobs) as one sequence (R7: "the command's search order"). Composing that sequence in the command is a recorded INV-8 exception: the concatenation is mechanical, has one consumer and belongs to an admin inspection verb. Promote it to a finder if a second command needs this sequence.
- **`useability`.** An admin command outside R6. Only its mob-keyword branch changes, because the method it called is deleted. It gets ordinals there for free.
- **Typed `consider` refusals.** The walker has to tell an ineligible pick (keep probing) from a miss (stop). Typing the existing text as `CommandRefusalMessage` is the INV-32 way to do that. Telnet output is unchanged.
- **Look fallback.** "You see nothing special about {name}." is used for any looked-at entity with an empty description. Players have no description field, so they always get it.

**Resolved planner forks (2026-12-17, user):**

- ~~**F1 — Fix the room-view drift in this slice?**~~ **Resolved 2026-12-17 (user), mediated by the output standard.** Principle 1 ("one fact per line, as a complete sentence") rules out the `Items: a, b` comma line for any entity type. On order, the user amended **D6 to exits → characters (players, then mobs) → items**, keeping characters together and first. The standard was amended first (INV-15; see Player-facing output). This slice rewrites `FormatRoom` to that order, one `<Name> lies here.` / `<Name> is here.` line per row with `(xN)`, item and mob lines capitalized. `look` counts players → mobs → room items → inventory → equipment (decision 8, revised). Rejected: D6 as originally written (items first); players → items → mobs; keeping the comma line.
- ~~**F2 — Walker item phases (collect / sell / buy / wear).**~~ **Resolved 2026-12-17 (user): deferred.** Item phases keep typing the bare first keyword in this slice; only hunts consider-probe (decision 5). Logged as [Playtest walker: ordinal targeting for item phases](../backlog.md#-playtest-walker-ordinal-targeting-for-item-phases-deferred-from-ordinal-targeting-2026-12-17), with its probe options and trigger. Rejected: a `collect` pickup retry in this slice.

**Code review.** `architecture-reviewer` code mode: needs changes on one stale Flow 17 sentence (INV-17), plus nits (the `power` INV-8 rationale into this record, a `TryFindPlayer` test, a narrower help digit rule, a stale test comment, a retired `Items:` line in the content-writing transcript) — all applied.

**Spec review.** `architecture-reviewer` spec mode: needs changes (skills in WP2; per-package catalog edits; Design-notes home; D6-correct telnet tests; `BroadcastSystemTests` ratchet; a shared `TryFindShopkeeper`), all applied; re-run approved with nits, applied.

## Deviations / Follow-ups

- **No targeted spell for a `cast <spell> 2.rat` flow test.** The registry has no `Targeting.Target` spell today (kick is the only targeted ability), so the cast path is covered by the shared `AbilityInvocationPipeline` through `kick 3.rat` and the `cast` schema by `TargetingGuardTests`. Add the cast flow case when the first targeted spell lands.
- **Flow tests consolidated.** The plan placed flow tests per domain folder; they shipped as one `Hedron.Tests/Commands/OrdinalTargetingFlowTests.cs` sharing one scene builder over the playtest world.
- **Engine help digit rule narrowed.** `EngineHelpTopicsTests` forbade every digit in engine help bodies (the qualitative-tunables rule); the targeting topic must show `2.rat` and `(x3)`, so the check now strips only ordinal syntax (`2.rat`) and stack counts (`(x3)`) before looking for digits — syntax, not tunables (narrowed at code review so a tunable can't hide inside a quoted example).
- **`ListingRow.StackPrefix`** is a static helper (one source for the `(xN) ` format across telnet and the `list` text), so it never reaches agent JSON.
- **Follow-ups (backlog):** [container targeting grammar](../backlog.md#-container-targeting-grammar--put-x-in-y-get-x-from-y-shaped-for-later-by-ordinal-targeting-2026-12-16), [`all.x` and quantity targeting](../backlog.md), [perception rules](../backlog.md#-perception-rules--hiding-stealth-darkness-invisibility-shaped-for-later-by-ordinal-targeting-2026-12-16), [walker item phases](../backlog.md), subtype matching (now a selector predicate). The message catalog (`(xN)`, `lies here`, the look fallback are inline constants, one source each) stays [backlog debt](../backlog.md#-player-facing-message-catalog-configurable-phrasing). The superseded "migrate combat + ability targeting onto `MobInRoomResolver`" entry was removed.
- **Unblocks** content-writing WP3 ([plan](../../implementation-plans/content-writing-skill.md)).
