# The game world

**Hedron's one committed world.** A plain `dotnet run --project Server` boots it, and acceptance tests, CI goldens, playtest automation and the editor run on it. Its Band 1–2 content came from the former dev-world. Its prose was re-themed into the world's setting (Faenhold, the East Fields and Greywood) with the [write-world-prose](../../.claude/skills/write-world-prose/SKILL.md) skill. Blueprint ids are themed by area (`<kind>.<area>.<name>`, such as `room.east_fields.center`), while scenario files under `sim/` and `playtest/` keep their band prefix. Lore and setting are allowed.

`world.yaml` declares the starting room (`room.hub.square`, in the non-PvP `area.hub`). Every room carries `x`/`y`/`z` and is reachable from the start and back; `GameWorldFixtureTests` guards both.

## Running against it

No environment setting is needed. The shipped base `appsettings.json` (Server and Web) points content, sim scenarios (`sim/`), playtest scenarios (`playtest/`) and the balance standards (`balance/standards.yaml`, which states only the playtest limits, so every other value is the compiled default) here; the database stays under `data/`:

```bash
dotnet run --project Server
dotnet run --project Hedron.Web
dotnet run --project Server -- generate --profile <path>
```

The builder verbs (`dig`, `mkmob`, `set*`, `startroom`, …), the editor and `generate` write their changes into this committed directory, so they show in `git diff`. Commit them when you mean to change the world; revert them otherwise.

## Style files (`style/`)

The world's prose choices, as markdown for authors and the [`write-world-prose`](../../.claude/skills/write-world-prose/SKILL.md) skill (`/write-prose`):
- `world.md`, the world style guide: setting, tone, lexicon and naming conventions;
- `areas/<areaId>.md`, one brief per area: biome, motifs, landmarks and danger cue. Its YAML front matter lists the area's `important` and `onboarding` room ids.

The craft rules every world follows are in the [world prose standard](../../docs/design/world-prose-standards.md). The world loader never reads this folder. World prose is changed only through the builder verbs or the editor, never by editing YAML by hand; the skill's apply driver scripts the builder verbs.

## Sim scenarios (`sim/`)

Committed simulation scenarios over this world's own mobs (plus the two `example-*.yaml` reference-build tooling examples), in the `SimScenarioStore` YAML format. The base configuration sets `Simulation:ScenarioDirectory` to this folder, so the editor's Simulation page lists and saves here and `simulate --scenario content/world/sim/<file>.yaml` runs them headless. Convention per band: one `Combat` scenario per hunting mob (the cell's reference build vs. the mob, `melee-only` both sides) plus one `ProgressionRate` scenario. The world loader never reads this folder; reports stay under `data/` (gitignored).

## Playtest scenarios (`playtest/`)

Committed playtest scenarios over this world, in the `playtest` scenario format ([playtest run](../../docs/features/playtest/playtest-run.md)). `hub-smoke.yaml` walks the onboarding loop (Faen's Square → Gate Pasture), kills one field rat, picks up the old bone in the same room and sells it at Brannock's Store — criteria A1, A2, A5 and A8 (no stuck bot); it is a per-PR playtest golden. `acceptance.yaml` plays one fresh character through the whole loop (A1–A8): onboarding, the rat grind, the old bone and the leather vest, a Greywood lynx, a death to a Pale Ridge hill bear and the walk back; it is a per-PR playtest golden. `b1-grind.yaml` onboards, then hunts and rests rats in the Fallen Fence until a track improves and the leather vest is affordable, buys and wears it — criteria A3, A4 and A8; it is advisory. `die-and-recover.yaml` walks through the Woods to Pale Ridge, dies to a hill bear, respawns, rests and hunts again — criteria A6 and A8; it is advisory, run by `CommittedScenarioTests` only. Run any with `playtest --scenario content/world/playtest/hub-smoke.yaml`; the base configuration sets `Playtest:ScenarioDirectory` here, so `playtest --list` finds it. The world loader never reads this folder; reports stay under `data/` (gitignored). A content change that moves something a scenario walks re-pins the scenario (route or seed), never the engine.

## Band targets

Each band's target numbers are recorded here in prose. The signed-off playtest limits live in [`balance/standards.yaml`](balance/standards.yaml), which owns those numbers: time to first kill and first improvement, kills per improvement, the coin price of the first upgrade, recovery time, failed commands, and the Band 1 and Band 3 loss rates. Edit that file by hand, because the editor's Standards page saves every standards value. A number marked *descriptive* records what the band does today. It is not a target anyone has signed off.

### Band 1 — the East Fields (`area.east_fields`, Tier 0)

Through the onboarding loop: Faen's Square → the Ropewalk → Muster Yard → Buckle Row → Brannock's Store → Tallow Row → East Gate → Gate Pasture. Gate Road returns from the gate to the square.

- **Time to first kill:** about 1½ minutes of fighting, about 2¼ minutes from login. A fresh, unarmed character beats a field rat in about 45 heartbeat ticks (≈90 s; sim mean 45.3). The walk took 41 s. *Descriptive* — the fight length is PT-2 pacing scope. Its signed-off limit is `gameTimeToFirstKill` in the standards file.
- **Fresh-character win rate — the hunting ladder's in-cell rung (75–98%, target ≈ 85%).** Every Field mob sits in the mob-scale `(0,1)` cell, so the `(0,1)` reference build (melee only) is graded on that rung by `simulate --all` and guarded by `GameWorldLadderTests`. Committed seeds (N 200), at the combat stat scale (gap slice 5e): rat 96%, snake 80.5%, wild dog 88%, boar 86%. The rat is the easiest prey (aim 90–97%), and the snake, wild dog and boar are harder (aim ≈ 85%). The snake's odd pre-scale Body (9 → 180) kept the half point of attack that truncation used to drop, which moved it from 87.5% to 80.5%. It stays on its rung. `consider` reads all four as *easy* for a fresh character; nothing in the Field reads above *easy*.
- **Kills per track improvement:** about 12 snake kills for the first Body improvement (`b1-progression`, kill XP only; sim mean 11.6). *Descriptive.* Live play also earns use-based XP from damage taken, which the sim can't see yet, so real improvements come sooner. The limits on improvement pace are `gameTimeToFirstImprovement`, `killsToFirstImprovement` and `killsPerImprovement` in the standards file.
- **Coin to first upgrade:** **120 copper**, the short sword (70) plus the leather vest (50) from Brannock's Store. Kills pay 3–6 copper (rat), 5–8 (snake), 7–11 (wild dog) and 9–13 (boar), and found junk sells for 1–2 copper. At the walk's pace that's about 20 rat/snake kills, or about an hour of hunting once rest is counted. The price is the target; the hour is *descriptive*. Its limit is `coinToFirstUpgrade` in the standards file.
- **Deaths per hour:** *descriptive*, with no deaths in the walk. A fresh character at full HP loses about one fight in ten to one in five (the ladder's in-cell rung), so deaths come from hunting without resting. The graded figure is the Band 1 `lossRate` limit in the standards file.
- **Pacing:** a fight is about 75–100 s (37–51 ticks) and resting back to full is up to about 2 min (20 HP per 2-second tick, for a typical post-fight deficit). Rest is still most of the hunting time. *Descriptive* — PT-2 owns pacing. The field refills about 3× faster than one hunter can clear it.

### Band 2 — Greywood (`area.greywood`, Tier 0)

East of the East Fields: Turf Ridge → Woods Edge. That is the only way in, so a character crosses the whole of the fields first. Greywood is 12 rooms: Woods Edge, a 3×3 grid of thickets around the Trampled Clearing, then the Deep Wood and the Far Trail, which warns that the country beyond is more dangerous.

- **Time to first kill:** about 1–1½ minutes of fighting (31–48 heartbeat ticks for the `(0,2)` reference; the walk's geared wolf fight took about 80 s), after a walk of about a minute from the hub through the Field. *Descriptive* — PT-2 pacing scope.
- **Reference win rate — the hunting ladder's in-cell rung (75–98%, target ≈ 85%).**
  - Every Woods mob sits in the mob-scale `(0,2)` cell. The `(0,2)` reference build (melee only) is a fresh character with +20 Body, +102 HP, +6 attack power and +11 defense, about one band of progression and gear.
  - `simulate --all` grades it on that rung, and `GameWorldLadderTests` guards it.
  - Committed seeds (N 200): lynx 94%, badger 88.5%, wolf 87%, stag 80%. The lynx is the quick, fragile prey; the stag is the hardest.
- **Fresh characters:**
  - Against a fresh character, all four read *an even fight* in `consider`.
  - In the sim, a fresh character wins 50% (stag) to 72.5% (lynx).
  - The walk: a fresh character in the two B2 shop pieces beat the wolf with 57 of 2000 HP left. The Woods is meant for a character who has grown in the Field.
- **Kills per track improvement:** about 12 wolf kills for the first Body improvement (`b2-progression`, kill XP only; sim mean 11.6), the same pace as the Field. *Descriptive.*
- **Coin to the band's upgrade:** **300 copper**, the iron hand axe (180) plus the studded jerkin (120) from Brannock's Store.
  - Kills pay 10–14 copper (lynx), 12–16 (badger), 14–19 (wolf) and 16–22 (stag), about twice the Field.
  - Found junk sells for 3–4 copper.
  - That's about 18 kills. The price is the target; the kill count is *descriptive*.
- **Deaths per hour:** *descriptive*, with no deaths in the walk. The `(0,2)` reference loses about one fight in eight; a character entering straight from the Field loses one in four to one in two, so deaths come from entering ungrown or fighting without resting.
- **Found gear:** a leather cap (Stony Stream, 900 s) and hide boots (Far Trail, 1200 s), each +2 defense.
- **Pacing:** a fight is about 60–100 s (31–48 ticks), and a hard fight can cost most of the HP pool. Resting back to full from 777/2000 took under 2½ min. *Descriptive*: PT-2 owns pacing.

### Band 3 — Pale Ridge (`area.pale_ridge`, Tier 0)

East of Greywood: Far Trail → Ridge Foot, up a goat track. It is the only way in, so a character crosses the Field and the Woods first. Pale Ridge is 12 rooms: Ridge Foot, the Goat Track, a 3×3 grid of ridge rooms around the Scree Crossing, and the High Shelf, which looks out on higher country but has no exit.

- **Time to first kill:** about 1–1¼ minutes of fighting (31–50 heartbeat ticks for the `(0,3)` reference), after a walk of about 18 rooms from the hub. *Descriptive*: PT-2 pacing scope.
- **Reference win rate — the hunting ladder's in-cell rung (75–98%, target ≈ 85%).** Every ridge mob sits in the mob-scale `(0,3)` cell (10,440–11,240). Committed seeds (N 200): crag cat 91.5%, rock boar 87%, ridge hawk 82.5%, hill bear 77%. The bear is closest to the floor.
- **Fresh characters:** `consider` reads all four *dangerous*. In the sim a fresh `(0,1)` character wins 48.5% (cat), 31% (boar), 23.5% (hawk) and 23% (bear). The walk: a fresh character lost to the cat and woke in Faen's Square; wearing the shop pair, it beat the cat with 909 of 2000 HP left.
- **Kills per track improvement:** about 12 hawk kills for the first Body improvement (`b3-progression`, kill XP only; sim mean 11.6). *Descriptive.*
- **Coin to the band's upgrade:** **600 copper**, the steel spear (340) plus the mail shirt (260) from Brannock's Store. Kills pay 20–28 copper (cat), 24–32 (boar), 28–38 (hawk) and 32–44 (bear), about twice Greywood. Found junk sells for 4–6 copper. That's about 20 kills. The price is the target; the kill count is *descriptive*.
- **Deaths per hour:** *descriptive*. In the `die-and-recover` sweep (seeds 1–20) a character arriving from the Field loses nearly every Band 3 fight (median lossRate 1, median 37.5 deaths per hour while hunting there). Band 3 is for a character who has grown through Greywood and geared up. The graded figure is the Band 3 `lossRate` limit in the standards file.
- **Found gear:** a horn-studded cap (Dry Stream Bed, 900 s) and nailed boots (High Shelf, 1200 s), each +3 defense.
- **Pacing:** a fight is about 60–100 s (31–50 ticks); resting back to full from about 700 HP took under 150 s. *Descriptive*: PT-2 owns pacing.

## Baseline conformance (CI guard)

`GameWorldConformanceTests` enforces the baseline content policy on every PR. A *hunting mob* is any room-spawned mob that is neither `untargetable` nor a shop; a *hunting area* is an area whose rooms place one. Nothing names a band — the rules derive from content:

- **Every hunting area is designated** — and no hunting mob spawns in an area-less room.
- **Every hunting mob is banded** (`Band ≥ 1`).
- **At least one designated hunting area** exists (non-vacuity).
- **≥3 distinct hunting mobs per designated area** inside its designation.
- **Every hunting mob drops coin** (`Max > 0`, `Min ≤ Max`).
- **Coin rises by band** — the mean coin midpoint strictly increases band to band.
- **Every found and shop item has `Value > 0`** and resolves to an item template.
- **Every item carrying stat bonuses is banded.**
- **The band-drift audit is clean** under the pinned standards.
- **Every committed scenario in `sim/` loads** and names existing mobs.

Connectivity, grid placement, the non-PvP hub and the out-of-designation check stay in `GameWorldFixtureTests`.

Policy: [content ownership](../../docs/features/world/world-content.md#content-ownership--one-game-world).
