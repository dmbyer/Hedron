# Phase 5 content drop B2: Band 2 Woods (completed)

> Implemented on branch `claude/roadmap-priorities-e02529`, 2026-12-13. Run off the drop plan's D21–D27 checklist ([`phase-5-content-drops.md`](../../implementation-plans/phase-5-content-drops.md)); no plan-template sections, no `Core/` change. Living docs: [dev-world README](../../../content/dev-world/README.md#band-2--the-woods-areab2-tier-0) (Band 2 targets) · [world content](../../features/world/world-content.md). B3 runs off the same checklist next.

## Outcome

Dev-world is now playable at Band 2.
- **The Woods** (`area.b2`, Tier 0, Band 2–2) is 12 rooms. The only way in is from the Field's Far Edge, which keeps the chain hub → B1 → B2.
- **Mobs:** four graded hunting mobs pay about twice the Field's coin.
- **Items:** three junk items and two found armor pieces.
- **The General Store** now also stocks a Band 2 weapon and armor pair for 300 copper.

Everything was authored through the Blazor editor in the browser pane, with no YAML written by hand. Five simulation scenarios are committed and all pass, a character walked the loop over telnet, and the CI conformance guard now covers two bands. Its *coin rises by band* rule applies for the first time.

## Behavior digest

Against the drop plan's postconditions:
1. **B2** is 12 rooms on the grid, designated `Tier 0, Band 2–2`, and non-PvP (D1, D3).
2. **Chain (D2).** The only entrance is Far Edge (B1) east to Woods Edge. Woods Edge leads to the 3×3 thicket grid, then Deep Woods, then the Far Trail. All internal exits are two-way.
3. **Boundaries (D5):**
   - Far Edge now warns that the woods to the east are more dangerous.
   - Woods Edge repeats the warning on arrival.
   - The Far Trail warns that the ridge beyond (B3) is far more dangerous.
4. **Hunting mobs.** There are 4, each banded `(0,2)`, with generic names, usable keywords and a coin range whose midpoint rises above every B1 mob's. They fill 11 spawn slots.
5. **Found items.** Three junk items (Value 5–8, untagged), plus two `(0,2)` armor pieces on long delays.
6. **Shop.** One `(0,2)` weapon and one armor piece, stocked ×2 by the shopkeeper. Their summed buy price, 300 copper, is the coin-to-upgrade target.
7. **Conformance guard.** It derives its band list from content: two cells now, with no guard edit (D20).
8. **Scenarios.** One `Combat` scenario per mob (the `(0,2)` reference build against the mob, `melee-only`) and one `ProgressionRate` scenario, all saved and run through the Simulation page.
9. **No `Core/` change.**

## Shipped pieces

| Surface | Location |
|---|---|
| Band 2 Woods: area + 12 rooms (Woods Edge, 3×3 thickets, Deep Woods, Far Trail) | `content/dev-world/areas/area.b2.yaml`, `content/dev-world/rooms/room.b2.*.yaml` |
| Far Edge → Woods Edge exit; Far Edge boundary prose | `content/dev-world/rooms/room.b1.far_edge.yaml` |
| Mobs: lynx, badger, grey wolf, red stag | `content/dev-world/mobs/mob.b2.*.yaml` |
| Items: 3 junk, the leather cap, the hide boots, the iron hand axe, the studded jerkin | `content/dev-world/items/item.b2.*.yaml` |
| Shop rows (axe ×2, jerkin ×2) | `content/dev-world/mobs/mob.hub.shopkeeper.yaml` |
| Sim scenarios (4 combat + 1 progression) | `content/dev-world/sim/b2-*.yaml` |
| Band 2 target numbers (D24) | [`content/dev-world/README.md`](../../../content/dev-world/README.md#band-2--the-woods-areab2-tier-0) |

## Tests shipped

No new test code. B2 is content the existing guards must pass without edits (INV-25):
- **`DevWorldConformanceTests`.** Every rule holds over two designated hunting areas. `CoinLootRisesByBand` is active for the first time: the mean coin midpoint is 7.75 in B1 and 15.4 in B2.
- **`DevWorldLadderTests`.** It picks up the four new `b2-combat-*` scenarios automatically, and every one passes its rung. The dev-world filter now runs 53 tests, up from 49.
- **`DevWorldFixtureTests`.** Connectivity, grid placement and the out-of-designation check all pass over the new rooms.
- **Suite:** `dotnet test Hedron.sln` passes 2297/2297. No golden moved.

## Decisions

**Checkpoint 1 (maintainer, 2026-12-13).** The derivation sheet was approved unchanged and authored as-is.

**Checkpoint 2 (maintainer, 2026-12-13): the numbers were signed off as authored.** This covers the mob stats, coin and spawns, the gear at 300 copper for the pair, and the found items.

**The numbers as shipped.** Mob power is the oracle readout; the mob-scale `(0,2)` cell is 9,640–10,440.

| Mob | Body / HP / Mind·Spirit·Attunement | Power | Coin | Slots × respawn |
|---|---|---|---|---|
| lynx | 240 / 1280 / 160 | 10,000 | 10–14 | 3 × 120 s (Northwest, North, West) |
| badger | 180 / 2160 / 120 | 9,900 | 12–16 | 3 × 150 s (Southwest, South, Center) |
| grey wolf | 220 / 1640 / 160 | 10,100 | 14–19 | 3 × 180 s (Northeast, East, Southeast) |
| red stag | 200 / 2000 / 200 | 10,200 | 16–22 | 2 × 240 s (Deep Woods, Far Trail) |

- **Design intent.** The four mobs are differentiated by shape, not just size: the lynx hits hard but is fragile; the badger is a slow, sturdy tank; the wolf is the middle; the stag is the toughest all-round.
- **Shop (Value / buy price):**
  - iron hand axe, +4 attack power: 90 / 180. Readout +132 power, main-hand rung 100–199.
  - studded jerkin, +5 defense: 60 / 120. Readout +90, chest rung 75–149.
- **Found items:**
  - bundle of feathers 5 (Southwest), tattered pelt 6 (North), antler tip 8 (East), all on 300 s respawns;
  - leather cap, +2 defense, Value 30: 900 s, South Thicket;
  - hide boots, +2 defense, Value 30: 1200 s, Far Trail (the deepest room).
  - Both armor pieces read +36, inside the head and feet rung of 25–49.
- **Spawn check (D12).**
  - The Woods refills about 4.2 mobs/min.
  - One hunter manages well under 1 kill/min: a fight is about 1–1.5 min, plus up to about 2½ min of rest.
  - That's a margin above 4×, so the sheet's delays were kept.

**Other decisions:**
- **Authoring method (D19).** Everything went through the editor: the grid editor for rooms and internal exits, the room editor for the cross-area exit and descriptions, the mob and item editors (including their *Add to room* spawn panels), the shopkeeper's base-stock rows, and the Simulation page.
- **Game driver.** A throwaway scratchpad telnet script, as for B1.
- **Coin top-up.** The walk used `setwallet` (recorded in the transcript) to buy the 300-copper pair instead of grinding about 18 kills live.

## Evidence

**Scenarios** (seed 1234, 200 runs; side A is the `(0,2)` reference build; ladder rung 75–98%):

| Scenario | Side-A win rate | Mean / p90 ticks | Verdict |
|---|---|---|---|
| `b2-combat-lynx` | 94% | 30.9 / 38 | PASS |
| `b2-combat-badger` | 88.5% | 48.1 / 55 | PASS |
| `b2-combat-wolf` | 87% | 37.9 / 45 | PASS |
| `b2-combat-stag` | 80% | 45.0 / 52 | PASS |

- **`b2-progression`** (against the wolf, 37.94 ticks per kill) needs a mean of 11.6 kills per Body improvement. 200/200 runs reach the target.
- **A fresh `(0,1)` character against each mob** (scratch runs, not committed): lynx 72.5%, badger 65.5%, wolf 60%, stag 50%. That's below the rung, as intended: B2 is for a character who has grown.

**Integrity page (D21)**, after Apply to live:
- no broken references;
- no out-of-designation placements;
- no drift;
- computed counts `(0,1)` 15 and `(0,2)` 8. The three untagged B2 junk items compute to `(0,1)`.

**Walk (D27)**, a fresh character on `DOTNET_ENVIRONMENT=DevWorld`:
- **Route.** Hub Square → Gate → the Field → Far Edge → Woods Edge. All 12 Woods rooms were walked, and every description, exit and spawn matched the layout.
- **`consider`, fresh.** The lynx, badger, grey wolf and red stag all read *an even fight* (rung distance 1 from a `(0,1)` character).
- **Shopping.** `list` shows both B2 pieces (1 g 8 s and 1 g 2 s). With the wallet set to 300 copper, the character bought and wore the axe and jerkin: Attack 100 → 104, Defense 50 → 55. The wolf still read *an even fight*, because the pair is +222 power, well under one band step of 800.
- **Fight.** Wolf, geared: about 40 rounds (≈ 80 s), won on 57/2000 HP, 18 copper. A fresh character in B2 gear survives a wolf, narrowly.
- **Rest.** 777 → 2000 HP in under 150 s.
- **Loop.** Picked up the antler tip and sold it at the store for 4 copper.
- **Deaths:** none.
- **D24 targets.** All five are stated in the [README](../../../content/dev-world/README.md#band-2--the-woods-areab2-tier-0): time to first kill and deaths per hour as *descriptive*, kills per improvement as *descriptive*, coin to upgrade (300 copper) as the target, and the win rates as the ladder rung.

**Help topics (D18).** All five engine topics are qualitative and read correctly for a second band. "The farther you travel … the more dangerous" now has two steps behind it. There are no new flags; `combat`'s mention of abilities is still the B1 note.

## Authoring friction log (D23)

- **Time spent:** one working session of agent time: derivation, checkpoint, authoring, scenarios, walk and closure.
- **R30 slices spun out:** none. Nothing blocked the drop.
- **Friction.** These recurred from B1 and are already in the backlog:
  - adhoc room ids that each need a Rename;
  - the grid shows only −2..2 when empty;
  - cross-area exits go through the room editor;
  - the area file's `rooms:` list stays empty (`area.b2` lists none);
  - the Integrity page reads the boot-time registry until Apply to live;
  - the power readout is unreadable through the accessibility tree;
  - the Simulation page has no "save as", so per-mob scenarios are made by renaming in place.
- **New friction**, added to the backlog's editor-friction entry:
  - **The grid's Notices banner shifts the layout.** After a save, the banner moves the grid down, so a click aimed at one cell lands on another. One room was created at (−1,1) instead of (−2,0); it was kept as the Northwest Thicket, and Woods Edge was created next. Locating cells by their accessible name ("Create a room at (x, y, 0)") instead of screen position avoided it.
  - **Rapid click-to-connect drops connections.** Clicking cells in quick succession lost one exit. Pausing about 1 s between clicks avoided it.
- **What worked well:**
  - The mob and item editors' *Add to room* spawn panel writes the room's spawn rule in one step, without opening the room.
  - The shopkeeper's base-stock rows took two rows and a save.

## Deviations / Follow-ups

- **Coordinates.** The Woods sits at x −2…3 in `area.b2`'s own local space: Woods Edge (−2,0), the thickets −1…1, Deep Woods (2,0) and Far Trail (3,0). Like the Field, it is not offset east of B1.
- **Room descriptions are short and functional**, by design (dev-world stays generic). Only the three boundary rooms carry danger prose.
- **Follow-ups**, in [`backlog.md`](../backlog.md): the new editor friction is folded into the existing entry. No D25 tuning need was found. B2 pacing matches B1's: fights are long and rest dominates, which is still PT-2's question, under the existing [B1 pacing](../backlog.md#-b1-pacing-rest-downtime-and-coin-to-first-upgrade-d25-from-the-phase-5-b1-walk-2026-12-12) entry.
- **Next:** B3, run off the drop plan's D21–D27 checklist.
