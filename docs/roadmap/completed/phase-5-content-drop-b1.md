# Phase 5 content drop B1: hub + Band 1 Field (completed)

> Implemented on branch `claude/resume-from-b1-1c3261`, 2026-11-01 → 2026-12-12. WP1 (guard, profile pins) shipped in #171; the engine bug found by the walk shipped separately in [#173](https://github.com/dmbyer/Hedron/pull/173). Living docs: [dev-world README](../../../content/world/README.md) (layout, conformance rules, band targets) · [world content](../../features/world/world-content.md). B2 and B3 ran off the D21–D27 checklist in the [drops record](phase-5-content-drops.md).

## Outcome

Dev-world is now playable from end to end at Band 1.
- **The hub** is a 9-room onboarding loop whose descriptions teach the core verbs in context. It leads to a General Store with an untargetable, effect-immune shopkeeper and to the Hub Gate.
- **The Field** (`area.b1`, Tier 0, Band 1–1) is 10 rooms past the Gate. It holds four graded hunting mobs with coin loot, found junk and two found gear pieces.
- **The store** sells a Band 1 weapon and armor pair for 120 copper.

All content was authored through the Blazor editor in the browser pane, five simulation scenarios are committed, and a fresh character walked the whole loop over telnet. The CI conformance guard is no longer vacuous, because a designated hunting area now exists.

## Behavior digest

As specified (postconditions 1–11 of the B1 plan):
1. **Hub.** It's non-PvP, places only the shopkeeper, and its onboarding-path descriptions name the D6 verbs. The only way into B1 is the Gate↔Entrance exit.
2. **B1.** About 10 rooms with grid placement, designated `Tier 0, Band 1–1`.
3. **Boundaries.** Each area boundary says plainly that the next area is more dangerous (D5).
4. **Hunting mobs.** At least 3 distinct ones, each banded `(0,1)`, with generic names, usable keywords and a coin range whose `Max > 0`. Each is placed by a spawn rule with a count and a delay.
5. **Found items.** Mostly junk (`Value > 0`, no tag), plus 1–2 `(0,1)` gear slots on longer delays, one of them a basic weapon (D15).
6. **Shop.** One `(0,1)` weapon and one armor piece, stocked by the shopkeeper, with their summed buy price as the coin-to-first-upgrade target.
7. **Conformance guard.** Its band list is derived from the designated hunting areas.
8. **Scenarios.** One `Combat` scenario per mob (the reference build against the mob, `melee-only`) and one `ProgressionRate` scenario, all saved through the Simulation page and run.
9. **Profiles.** Both `DevWorld` profiles pin the scenario directory and the standards path.
10. **Checklist closure (D21–D27).** Includes maintainer sign-off on the numbers.
11. **No `Core/` change in the drop.**

Main flow:
1. Derive the numbers, then checkpoint 1.
2. Lay out the hub, then author B1.
3. Author the mobs, items and shopkeeper, then place them.
4. Simulate.
5. Walk the loop over telnet.
6. Close the checklist, then checkpoint 2.

## Shipped pieces

| Surface | Location |
|---|---|
| CI conformance guard + shared content fixture, profile pins (WP1, #171) | `Hedron.Tests/World/DevWorldConformance*.cs`, `DevWorldContentFixture`, `{Server,Hedron.Web}/appsettings.DevWorld.json` |
| Non-vacuity fact `At_least_one_designated_hunting_area_exists` | `Hedron.Tests/World/DevWorldConformanceTests.cs` |
| Hub: 6 new rooms (Training Yard, Outfitting Lane, General Store, Market Lane, Gate, East Road); Square/North/South descriptions rewritten | `content/dev-world/rooms/room.hub.*.yaml` |
| Band 1 Field: area + 10 rooms (3×3 + Far Edge) | `content/dev-world/areas/area.b1.yaml`, `content/dev-world/rooms/room.b1.*.yaml` |
| Mobs: rat, snake, wild dog, boar; the shopkeeper | `content/dev-world/mobs/mob.b1.*.yaml`, `mob.hub.shopkeeper.yaml` |
| Items: 3 junk, the club, the gloves, the short sword, the leather vest | `content/dev-world/items/item.b1.*.yaml` |
| Sim scenarios (4 combat + 1 progression) | `content/dev-world/sim/b1-*.yaml` |
| Band 1 target numbers (D24) | [`content/dev-world/README.md#band-targets`](../../../content/world/README.md#band-targets) |
| Tuning needs (D25) and findings | [`backlog.md`](../backlog.md) |

## Tests shipped

- **Content-fixture guard:** `DevWorldConformanceTests` now runs every rule, including `AtLeastOneDesignatedHuntingArea`, over the committed content. The predicate tests are in `DevWorldConformanceRulesTests`.
- **Fixture checks:** `DevWorldFixtureTests` (connectivity, grid, non-PvP hub, out-of-designation) passes over the new content.
- **Combat:** the walk's engine fix (#173) shipped its own three `CombatFlowTests` (the mob holds the lower id).
- **Suite:** `dotnet test Hedron.sln` passes 2044/2044 (INV-25). No golden moved.

## Decisions

**Planning decisions (2026-11-01):**
- The conformance guard is a sibling class sharing `GameWorldContentFixture` with `GameWorldFixtureTests`, not an extension of it.
- The maintainer dropped `EveryHuntingMobHasACombatScenario` from the guard. Per-mob scenario coverage stays a D22 checklist item; `EveryCommittedScenarioResolves` stays in the guard.
- One sim subject, the `(0,1)` reference build. No armed `Inline` variant, which would be a second copy of item data.

**Checkpoint 1 (maintainer, 2026-11-04), with additions made on 2026-12-12:**
1. **Graded mobs are approved.** Rat and snake read *easy*, wild dog and boar *even*. The sim's equal-cell expectation (50% ± 10%) is too tight, so the easy mobs' `equalCellWinRate` FAILs are recorded as descriptive. Outcome-defined targets come from gap slice 5d ([`balance-calibration`](balance-calibration.md)).
2. **The derivation sheet stands as the proposal.** Gear was to be re-derived after 5c.
3. **The blocking finding split in two.** Gap slice 5c ([`power-contribution-budget`](power-contribution-budget.md)) measures items as contributions (blocking). 5d calibrates weights against outcomes (not blocking).
4. **Gear approved (2026-12-12)** on 5c's ladder, where one item step is 20 power:
   - the club, gloves and vest each read +8 power (+0.20 band);
   - the sword reads +16 (+0.40 band);
   - all are `(0,1)`.
5. **Checkpoint 2 (2026-12-12): the numbers were signed off as authored.** This covers the mob stats and coin, the gear at 120 copper for the pair, and the sheet's spawn counts and delays.

**The numbers as shipped:**

| Mob | Body / HP / Mind·Spirit·Attunement | Power → `consider` | Coin | Slots × respawn |
|---|---|---|---|---|
| rat | 6 / 50 / 2 | 198 → easy | 3–6 | 3 × 90 s |
| snake | 8 / 70 / 4 | 280 → easy | 5–8 | 2 × 120 s |
| wild dog | 10 / 90 / 6 | 354 → even | 7–11 | 2 × 180 s |
| boar | 10 / 100 / 10 | 386 → even | 9–13 | 2 × 240 s |

- **Shop (Value / buy price):** short sword (+2 attack power) 35 / 70; leather vest (+1 defense) 25 / 50.
- **Found items:** old bone 2, chipped flint 3, hide scrap 4 (300 s respawns); wooden club 10 (+1 attack power, 600 s, Southwest, near the entrance); padded gloves 15 (+1 defense, 900 s, Far Edge).

**Other decisions:**
- **Authoring method (D19).** Everything went through the editor in the browser pane. Unauthorable fields become friction entries, never YAML edits.
- **Game driver.** The game was driven by a throwaway scratchpad telnet script, so no harness was built before PT-1/PT-2.
- **Spawn check (D12).** It was re-derived from real "Simulate vs reference" ticks per fight (rat 22.6, snake 34.1, wild dog 41.2, boar 44.1). The Field refills about 4.2 mobs/min against at most about 1.3 kills/min for one hunter, roughly a 3× margin, so the sheet's delays were kept.
- **Engine bug.** The bug found by the walk was treated as R30: it shipped to master first in its own slice (#173). The drop itself changed no engine code.

## Evidence (WP3)

**Scenarios** (seed 1234, 200 runs, the `(0,1)` reference build as side A):

| Scenario | Side-A win rate | Mean / p90 ticks | Verdict |
|---|---|---|---|
| rat | 100% | 22.6 / 28 | FAIL (descriptive) |
| snake | 99.5% | 34.1 / 42 | FAIL (descriptive) |
| wild dog | 67% | 41.4 / 49 | FAIL (descriptive) |
| boar | 49% | 44.1 / 51 | PASS |

`b1-progression` (against the snake) needs a mean of 14.0 kills per Body improvement, and 200/200 runs reach the target.

**Walk (D27)**, a fresh character, after #173:
- **`consider`:** rat and snake read *easy prey*; wild dog and boar read *an even fight*.
- **Fights:**
  - rat, unarmed: 41 s, 3 copper;
  - with the found club: rat 37 s (3 copper), snake 50 s (6 copper);
  - wild dog, after buying the upgrade: 63 s, ending on 18/100 HP, 11 copper.
- **Rest:** 39 → 100 HP took about 2 min.
- **Trading:** sold the bone (1) and the club (5). Bought and wore the sword and vest (Attack 5→7, Defense 2→3).
- **Coin top-up:** the wallet was set to 125 copper with `setwallet`, recorded in the transcript, instead of grinding about an hour live.
- **Deaths:** none.

The transcript is in the PR.

**Help topics (D18).** All five engine topics read correctly against the layout. Flagged: `combat` mentions abilities that dev-world characters don't have.

## Authoring friction log (D23)

- **Time spent:** about two working sessions of agent time. WP1 was planning plus the guard. WP2 (authoring) and WP3 (scenarios, walk, closure) both ran on 2026-12-12.
- **R30 slices spun out:** gap slice 5c, blocking (shipped #172). The counterattack mob-death fix (shipped #173).
- **Friction:**
  - **Grid.** Create gives `room.adhoc.<rand>` ids that each need a rename. The new-definition id field is prefilled, so typing appends to it. The side form goes stale after a click-to-connect. Grid-created rooms aren't added to the area's `rooms:` list, and no surface writes that list.
  - **Coordinates.** They're per-area local spaces: an empty grid shows only cells −2..2, and the room editor and `dig` set none. Cross-area exits go through the room editor.
  - **Integrity page.** Drift and count read the boot-time registry until you run Apply to live.
  - **Missing views and tools.** There's no per-area spawn overview, no "save as" on the Simulation page, and no admin view of a live mob's pools. The ItemEditor readout splits across accessibility nodes.

The actionable items are filed in [`backlog.md`](../backlog.md), under "Editor friction from the B1 authoring" and the walk findings.

## Deviations / Follow-ups

- **Coordinates are per area.** The Field sits at x 0–2 in `area.b1`, not x 3–5 east of the Gate. The shape is kept.
- **Stale area `rooms:` lists.** `area.hub` lists 3 of its 9 rooms and `area.b1` lists none, because the editor can't write that list. Runtime membership comes from each room's `areaId`.
- **Mob and item `tier:` is left blank** (the editor's serialization, which resolves to 0).
- **Onboarding prose was fixed after the code gate.** The first pass of the hub descriptions only described directions, so D6 verbs and the Gate's danger warning were added in the room editor.
- **The coin top-up.** The walk used `setwallet` for the upgrade purchase. Coin to first upgrade is about an hour of play, which is recorded as descriptive.
- **Follow-ups**, in [`backlog.md`](../backlog.md):
  - B1 pacing (rest downtime, the hour to the first upgrade) goes to 5d;
  - progression narration fires on every XP award;
  - an admin inspector for a live mob;
  - unknown starting abilities on DevWorld;
  - output nits;
  - editor friction;
  - live-evidence note on the use-based progression sim gap.
- **Next:** B2, run off the drop plan's D21–D27 checklist.
