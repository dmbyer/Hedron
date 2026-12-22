# Band 1–2 blueprint-id rename — playtest-program step 8a (completed)

> Implemented on branch `claude/next-roadmap-item-f2c85b`, 2026-12-21. A light-path slice with no production C#, planned inline with no implementation-plan file; its scope was the backlog entry deferred from [content-writing-skill](content-writing-skill.md). Living docs: [world README](../../../content/world/README.md) · [world content](../../features/world/world-content.md).

## Outcome

Every authored area now has a themed blueprint id. Band 1 and Band 2 follow the pattern Pale Ridge set in [drop B3](phase-5-content-drop-b3.md) (D33), so the acceptance golden will pin themed ids throughout.

| Old | New | Files |
|---|---|---|
| `area.b1`, `{room,mob,item}.b1.*` | `area.east_fields`, `{room,mob,item}.east_fields.*` | 1 area, 10 rooms, 4 mobs, 7 items |
| `area.b2`, `{room,mob,item}.b2.*` | `area.greywood`, `{room,mob,item}.greywood.*` | 1 area, 12 rooms, 4 mobs, 7 items |

The last segment of every id is unchanged (`room.b1.far_edge` → `room.east_fields.far_edge`). Records written before this slice use the old ids; read them through this table.

## Shipped pieces

| Surface | Location |
|---|---|
| 46 definition files renamed, with every cross-reference (exits, spawn rules, shop stock, area membership) | `content/world/{areas,rooms,mobs,items}/` |
| Scenario references | `content/world/sim/`, `content/world/playtest/` |
| Two area briefs renamed (named after their area id) and their neighbors' links | `content/world/style/areas/` |
| Tests that read the game world or quote its ids | `Hedron.Tests/` (`GameWorldLadderTests`, `PlaytestScenarioStoreTests`, `CommandArgumentParserTests`, `ContentAgnosticEngineGuardTests`) |
| Examples in living docs and skills | `docs/`, `.claude/skills/` |

## Decisions

1. **Only the area segment changed.** Positional suffixes (`center`, `far_edge`) stay, as they did in Pale Ridge. An id then survives a later change to a room's display name.
2. **Scenario file names keep the `b1-`/`b2-` prefix**, as B3's do. They name a band's measurement, not a place.
3. **A scripted sweep, not the editor's rename.** The editor's rename cascades through world YAML only, so the scenarios, briefs, tests and docs needed a sweep regardless. One token replacement over all of them kept the world content diff to ids alone, with no prose or number changed.
4. **Synthetic test ids stay.** Unit fixtures that build their own `area.b1` or `mob.b1` use them as band labels and don't refer to the game world.
5. **Saved state is not migrated.** On the first boot after this change, `CharacterHydrationHandler` resets a character saved in a renamed room to the starting room, and destroys a persistent non-character entity located in one (an item left on the ground there). A saved respawn point (`RespawnComponent.RoomBlueprintId`) in a renamed room no longer resolves, so `DeathSystem` falls back to the starting room with a warning. Items a player already holds keep their old origin id (`BlueprintComponent.BlueprintId`). Rewriting saved ids stays deferred in the [backlog](../backlog.md) ("Live-world / persistent blueprint-id rename").

## Tests

- **No new tests.** The existing game-world guards (fixture, conformance, ladder, scenario resolution) cover the renamed content. `dotnet test` green: 2803 tests.
- **Seeded results did not move.** Files load in name order, and the new ids sort in the same order as the old ones, so entity creation order is unchanged. Neither per-PR golden needed a new pin.
- **Bot check: keep green.** An advisory `die-and-recover` sweep over seeds 1–20 reproduced B3's recorded figures: A6 20/20, A8 20/20, no findings, Band 3 deathsPerHour median 37.5. `b1-progression` and `b2-progression` still read 11.6 mean kills per Body improvement.

## Deviations / Follow-ups

- None. **Next:** the acceptance golden (slice 9).
