# Development world

**The primary playable baseline: generic, lore-free, with functional names.**

Acceptance tests, CI goldens, playtest automation and fresh-clone smoke tests run on this world. It grows as development proceeds, and it never carries lore, setting or narrative. Your own world lives under your own `Paths:DataDirectory` (default `data/`, gitignored) and in your own repository.

`world.yaml` declares the starting room (`room.hub.square`, in the non-PvP `area.hub`). Every room carries `x`/`y`/`z` and is reachable from the start and back; `DevWorldFixtureTests` guards both.

## Running against it

Select the committed `DevWorld` profile. It points the host at this directory, gives it its own database (`data/dev-world.db`) so its players never mix with your own world's, reads sim scenarios from `sim/` here, and pins the balance standards to `balance/standards.yaml` here (absent, so the compiled defaults). It works from any directory, and even when your machine sets `HEDRON_Paths__DataDirectory` for your own world:

```bash
DOTNET_ENVIRONMENT=DevWorld dotnet run --project Server
DOTNET_ENVIRONMENT=DevWorld dotnet run --project Hedron.Web
DOTNET_ENVIRONMENT=DevWorld dotnet run --project Server -- generate --profile <path>
```

Only a per-location override (`HEDRON_World__ContentDirectory` / `HEDRON_Persistence__DatabasePath`) beats the profile, so prefer `HEDRON_Paths__DataDirectory` for your own world. While a host points here, the builder verbs (`dig`, `mkmob`, `set*`, `startroom`, …) and the editor write their changes into this committed directory. That's what you want when you are maintaining the baseline, and a mistake otherwise.

## Sim scenarios (`sim/`)

Committed simulation scenarios over dev-world's own mobs, in the `SimScenarioStore` YAML format. The `DevWorld` profile sets `Simulation:ScenarioDirectory` to this folder, so the editor's Simulation page lists and saves here and `simulate --scenario content/dev-world/sim/<file>.yaml` runs them headless. Convention per band: one `Combat` scenario per hunting mob (the cell's reference build vs. the mob, `melee-only` both sides) plus one `ProgressionRate` scenario. The world loader never reads this folder; reports stay under `data/` (gitignored).

## Playtest scenarios (`playtest/`)

Committed playtest scenarios over this world, in the `playtest` scenario format ([playtest run](../../docs/features/playtest/playtest-run.md)). `hub-smoke.yaml` walks the onboarding loop (Square → Field Entrance), kills one field rat, picks up the old bone in the same room and sells it at the General Store — criteria A1, A2 and A5; it is the per-PR playtest golden. Run it with `playtest --scenario content/dev-world/playtest/hub-smoke.yaml`; the `DevWorld` profile sets `Playtest:ScenarioDirectory` here, so `playtest --list` finds it. The world loader never reads this folder; reports stay under `data/` (gitignored). A content change that moves the rat, the bone or the store re-pins the scenario (route or seed), never the engine.

## Band targets

Each band's target numbers are recorded here in prose. The `playtestExpectations` standards family has landed (PT-2); Phase 5 slice 9 ports these targets into `balance/standards.yaml` (PT-2 resolved decision 5). A number marked *descriptive* records what the band does today. It is not yet a target anyone has signed off.

### Band 1 — the Field (`area.b1`, Tier 0)

Through the onboarding loop: Hub Square → North → Training Yard → Outfitting Lane → General Store → Market Lane → Hub Gate → Field Entrance. The East Road returns from the Gate to the Square.

- **Time to first kill:** about 1½ minutes of fighting, about 2¼ minutes from login. A fresh, unarmed character beats a field rat in about 45 heartbeat ticks (≈90 s; sim mean 45.3). The walk took 41 s. *Descriptive* — the fight length is PT-2 pacing scope.
- **Fresh-character win rate — the hunting ladder's in-cell rung (75–98%, target ≈ 85%).** Every Field mob sits in the mob-scale `(0,1)` cell, so the `(0,1)` reference build (melee only) is graded on that rung by `simulate --all` and guarded by `DevWorldLadderTests`. Committed seeds (N 200), at the combat stat scale (gap slice 5e): rat 96%, snake 80.5%, wild dog 88%, boar 86%. The rat is the easiest prey (aim 90–97%), and the snake, wild dog and boar are harder (aim ≈ 85%). The snake's odd pre-scale Body (9 → 180) kept the half point of attack that truncation used to drop, which moved it from 87.5% to 80.5%. It stays on its rung. `consider` reads all four as *easy* for a fresh character; nothing in the Field reads above *easy*.
- **Kills per track improvement:** about 12 snake kills per Body improvement (`b1-progression`, kill XP only; sim mean 11.6). *Descriptive.* Live play also earns use-based XP from damage taken, which the sim can't see yet, so real improvements come sooner.
- **Coin to first upgrade:** **120 copper**, the short sword (70) plus the leather vest (50) from the General Store. Kills pay 3–6 copper (rat), 5–8 (snake), 7–11 (wild dog) and 9–13 (boar), and found junk sells for 1–2 copper. At the walk's pace that's about 20 rat/snake kills, or about an hour of hunting once rest is counted. The price is the target; the hour is *descriptive*.
- **Deaths per hour:** *descriptive*, with no deaths in the walk. A fresh character at full HP loses about one fight in ten to one in five (the ladder's in-cell rung), so deaths come from hunting without resting.
- **Pacing:** a fight is about 75–100 s (37–51 ticks) and resting back to full is up to about 2 min (20 HP per 2-second tick, for a typical post-fight deficit). Rest is still most of the hunting time. *Descriptive* — PT-2 owns pacing. The field refills about 3× faster than one hunter can clear it.

### Band 2 — the Woods (`area.b2`, Tier 0)

East of the Field: Far Edge → Woods Edge. That is the only way in, so a character crosses the whole Field first. The Woods is 12 rooms: Woods Edge, a 3×3 grid of thickets around the Center Clearing, then Deep Woods and the Far Trail, which warns that the country beyond is more dangerous.

- **Time to first kill:** about 1–1½ minutes of fighting (31–48 heartbeat ticks for the `(0,2)` reference; the walk's geared wolf fight took about 80 s), after a walk of about a minute from the hub through the Field. *Descriptive* — PT-2 pacing scope.
- **Reference win rate — the hunting ladder's in-cell rung (75–98%, target ≈ 85%).**
  - Every Woods mob sits in the mob-scale `(0,2)` cell. The `(0,2)` reference build (melee only) is a fresh character with +20 Body, +102 HP, +6 attack power and +11 defense, about one band of progression and gear.
  - `simulate --all` grades it on that rung, and `DevWorldLadderTests` guards it.
  - Committed seeds (N 200): lynx 94%, badger 88.5%, wolf 87%, stag 80%. The lynx is the quick, fragile prey; the stag is the hardest.
- **Fresh characters:**
  - Against a fresh character, all four read *an even fight* in `consider`.
  - In the sim, a fresh character wins 50% (stag) to 72.5% (lynx).
  - The walk: a fresh character in the two B2 shop pieces beat the wolf with 57 of 2000 HP left. The Woods is meant for a character who has grown in the Field.
- **Kills per track improvement:** about 12 wolf kills per Body improvement (`b2-progression`, kill XP only; sim mean 11.6), the same pace as the Field. *Descriptive.*
- **Coin to the band's upgrade:** **300 copper**, the iron hand axe (180) plus the studded jerkin (120) from the General Store.
  - Kills pay 10–14 copper (lynx), 12–16 (badger), 14–19 (wolf) and 16–22 (stag), about twice the Field.
  - Found junk sells for 3–4 copper.
  - That's about 18 kills. The price is the target; the kill count is *descriptive*.
- **Deaths per hour:** *descriptive*, with no deaths in the walk. The `(0,2)` reference loses about one fight in eight; a character entering straight from the Field loses one in four to one in two, so deaths come from entering ungrown or fighting without resting.
- **Found gear:** a leather cap (South Thicket, 900 s) and hide boots (Far Trail, 1200 s), each +2 defense.
- **Pacing:** a fight is about 60–100 s (31–48 ticks), and a hard fight can cost most of the HP pool. Resting back to full from 777/2000 took under 2½ min. *Descriptive*: PT-2 owns pacing.

## Baseline conformance (CI guard)

`DevWorldConformanceTests` enforces the baseline content policy on every PR. A *hunting mob* is any room-spawned mob that is neither `untargetable` nor a shop; a *hunting area* is an area whose rooms place one. Nothing names a band — the rules derive from content:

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

Connectivity, grid placement, the non-PvP hub and the out-of-designation check stay in `DevWorldFixtureTests`.

Policy: [content ownership](../../docs/features/world/world-content.md#content-ownership--the-engine-ships-no-game-world).
