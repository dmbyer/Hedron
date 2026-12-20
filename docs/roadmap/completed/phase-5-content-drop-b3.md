# Phase 5 content drop B3: Band 3 Pale Ridge (completed)

> Implemented on branch `claude/phase-5-content-drop-fe784f`, 2026-12-20. Run off the drop plan's D21–D27 checklist plus the B3 requirements D28–D40 ([`phase-5-content-drops.md`](../../implementation-plans/phase-5-content-drops.md)); light path, no production C#, no `Core/` change. Living docs: [world README](../../../content/world/README.md#band-3--pale-ridge-areapale_ridge-tier-0) (Band 3 targets) · [world content](../../features/world/world-content.md).

## Outcome

The game world is now playable at Band 3.
- **Pale Ridge** (`area.pale_ridge`, Tier 0, Band 3–3, non-PvP) is 12 rooms with themed ids, reached only through Greywood's Far Trail (which gained an `East` exit). The Ridge Foot warns plainly that the creatures outmatch the wood; the High Shelf looks out on higher country but has no exit.
- **Mobs:** crag cat, rock boar, ridge hawk and hill bear, all banded `(0,3)` with plain names, at about twice Greywood's coin. Bleed-through is limited to the scenery: pale light, a stone shine the sky does not account for, no named aspect.
- **Items:** three junk items (Value 8–12) and two found armor pieces (horn-studded cap, nailed boots).
- **The General Store** now also stocks a steel spear and a mail shirt for 600 copper the pair.
- **The first bot-checked drop:** `die-and-recover` was retargeted to a B3 death (criteria A6 + A8), with an advisory 20-seed sweep.

Authored through real tooling only (D19): the area brief and prose through the `write-world-prose` skill (approved by the maintainer), then the Blazor editor for the area, rooms, exits, mobs, items, spawn rules and shop rows. Scenario YAML is the documented hand-written exception.

## Shipped pieces

| Surface | Location |
|---|---|
| Area brief | `content/world/style/areas/area.pale_ridge.md` |
| Area + 12 rooms | `content/world/areas/area.pale_ridge.yaml`, `content/world/rooms/room.pale_ridge.*.yaml` |
| Far Trail east exit and re-applied prose | `content/world/rooms/room.b2.far_edge.yaml` |
| Mobs | `content/world/mobs/mob.pale_ridge.{cat,boar,hawk,bear}.yaml` |
| Items | `content/world/items/item.pale_ridge.*.yaml` |
| Shop rows (spear ×2, shirt ×2) | `content/world/mobs/mob.hub.shopkeeper.yaml` |
| Sim scenarios (4 combat + 1 progression) | `content/world/sim/b3-*.yaml` |
| Retargeted bot scenario | `content/world/playtest/die-and-recover.yaml` |
| Band 3 targets (D24) | [`content/world/README.md`](../../../content/world/README.md#band-3--pale-ridge-areapale_ridge-tier-0) |

## Tests shipped

No new test code. The existing guards pass without edits (INV-25): the conformance guard derived a third band from content, the ladder guard picked up the four `b3-combat-*` scenarios, and the fixture guard passed connectivity, grid placement and placement findings. Suite: `dotnet test Hedron.sln` 2803/2803; no golden moved. (One earlier full run failed the B1 grind golden's wall-clock budget, 5.5 s against a 3 s share, on a cold first run; it passed alone twice and on a clean re-run of the whole suite.)

## Requirements as built (D28–D40)

- **D28.** The area brief was written first and approved by the maintainer.
- **D29.** Stronger, unnamed Dream bleed-through in the scenery; creatures stay mundane, with plain names and no band in the name.
- **D30.** The Ridge Foot warns that the creatures outmatch the wood; the High Shelf looks out on country beyond but has no exit.
- **D31.** Far Trail gained `East` to Ridge Foot (with `West` back), and its description was re-applied.
- **D32.** 12 rooms, `Tier 0, Band 3–3`, non-PvP, on the grid, two-way connected.
- **D33.** Themed ids (`area.pale_ridge`, `room.pale_ridge.*`, `mob.pale_ridge.*`, `item.pale_ridge.*`); sim scenario file names keep the `b3-` prefix.
- **D34.** Four mobs. **D35.** Coin about 2× Greywood. **D36.** Shop pair at 600 copper. **D37.** Three junk items and two found armor pieces.
- **D38.** `consider` reads *dangerous* for a fresh character (walk and bot run); the `(0,3)` reference sits on the ladder rung.
- **D39.** `die-and-recover` retargeted to a B3 death, criteria `[A6, A8]`, budget 1000, advisory.
- **D40.** Advisory `--seeds 1-20` sweep run; figures quoted under Evidence.

## Decisions

**Checkpoint 1 (maintainer, 2026-12-20):** brief name and theme (Pale Ridge), then the numbers sheet and the prose draft, were approved as drafted. **Checkpoint 2:** the authored spawn counts and delays match the approved sheet unchanged; nothing was re-derived.

| Mob | Body / HP | Power | Coin | Slots × respawn |
|---|---|---|---|---|
| crag cat | 260 / 1370 | 10,800 | 20–28 | 3 × 120 s (Cairn Field, Split Boulder, Gorse Hollow) |
| rock boar | 190 / 2410 | 10,701 | 24–32 | 3 × 150 s (Dry Stream Bed, Seep Hollow, Scree Crossing) |
| ridge hawk | 230 / 1890 | 10,901 | 28–38 | 3 × 180 s (Wind Ledge, Hollow Ledge, Thorn Shelf) |
| hill bear | 236 / 1842 | 11,000 | 32–44 | 1 each × 240 s (High Shelf, Goat Track) |

(Mind, Spirit and Attunement 160 for all four. The mob-scale `(0,3)` cell is 10,440–11,240.)

Shop (Value / buy price): steel spear +7 attack power 170 / 340 (readout +231, rung 200–299); mail shirt +10 defense 130 / 260 (+180, chest rung 150–224). Found: horn-studded cap and nailed boots, +3 defense each, Value 55 (+54, rung 50–74); junk: bleached horn 12, flint core 8, coil of frayed cord 10.

## Evidence

**Scenarios** (seed 1234, 200 runs, `(0,3)` reference; rung 75–98%): cat 91.5% (mean 30.7 ticks), boar 87% (49.8), hawk 82.5% (40.6), bear 77% (39.7), all PASS. `b3-progression` (hawk, 40.6 ticks per kill): 11.6 kills per Body improvement, 200/200 reach the target. Fresh `(0,1)` character (probe runs, not committed): cat 48.5%, boar 31%, hawk 23.5%, bear 23%.

**Integrity page (D21):** no broken references, no out-of-designation placements, no drift. Editor readouts: every mob projects into `(0,3)`; every gear item reads item cell 0/3.

**Bots (D39–D40).** `die-and-recover` walks hub → Greywood → Goat Track, dies to the hill bear (`seekDeath`, tier 0 band 3), respawns, rests, walks back and hunts a rat. Step budget 1000 (one run used 186). Single run, seed 1: A6 pass, A8 pass, no findings, `consider` *Dangerous* for the fresh bot. Sweep `--seeds 1-20`: **A6 20/20, A8 20/20, 0 findings**; Band 3 lossRate median 1 (min 0.5), deathsPerHour median 37.5 (9.2–45); recoveryTime 174 in every run; stuckEvents 0; failedCommandRate max 0.638 (median 0). The scenario stays advisory and out of the per-PR golden.

**Walk (D27)**, plain host, `Admin` character, throwaway local-dev credentials:
- Reached Ridge Foot through the Field and Greywood; the warning prose reads correctly there, and the Far Trail names the stranger country.
- `consider`: hill bear and crag cat *dangerous* for a fresh character.
- Fresh fight: lost to the crag cat (bled out), woke at Faen's Square with the death text.
- Sold a flint core for 4 copper.
- `setwallet` to 600 copper (a shortcut for about 20 kills), then bought and wore the steel spear and mail shirt: Attack 100 → 107, Defense 50 → 60.
- Rested 740 → 2000 HP in about 150 s, walked back, beat the cat with 909/2000 HP left, looted 28 copper.

## Authoring friction log (D23) — agent-observed

- **Time spent:** one long agent session: brief, numbers sheet, prose draft (two approval checkpoints), authoring, scenarios, bot sweep, walk and closure.
- **R30 slices spun out:** none; nothing blocked the drop.
- **Friction.**
  - The grid editor's cell refs shift between renders; one room was created at the wrong cell and kept (renamed Seep Hollow). Verifying the form heading "New room at (x,y,0)" before filling avoided repeats.
  - Every save needs the "Write inverse exits" checkbox ticked by hand (default off); forgetting leaves one-way exits.
  - Accessibility refs change after each form edit, so each room cost a find-then-fill-then-save round trip. The mob and item editors' *Add to room* panels were the best part: one step per spawn rule.
  - The editor's power readout works well for items (cell shown beside the contribution); mob editors show Tier/Band 0/3 directly.
  - Ad-hoc ids from the grid still need a Rename per room (carried from B1/B2).
- **Walk tooling:** the committed `HedronTelnet.psm1` made the walk cheap, but a disconnect mid-fight leaves the character fighting, and `Read-HedronOutput` ends on a quiet window shorter than a combat tick, so long fights need a longer `QuietMs` or an in-session sleep.

## Deviations / Follow-ups

- The area's `rooms:` list stays empty, as for B1/B2.
- Fresh-character deaths at Band 3 are near-certain (lossRate median 1). That matches the design intent (a hunting band for a grown character) but is a PT-2/slice 9 pacing question; no D25 tuning change was made.
- **Next:** the B1–B2 id rename, then the acceptance golden (slice 9).
