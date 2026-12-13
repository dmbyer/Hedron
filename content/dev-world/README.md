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

## Band targets

Each band's target numbers are recorded here in prose until the `playtestExpectations` standards family lands with PT-2, which will port them. A number marked *descriptive* records what the band does today. It is not yet a target anyone has signed off.

### Band 1 — the Field (`area.b1`, Tier 0)

Through the onboarding loop: Hub Square → North → Training Yard → Outfitting Lane → General Store → Market Lane → Hub Gate → Field Entrance. The East Road returns from the Gate to the Square.

- **Time to first kill:** under 1 minute of fighting, about 1½ minutes from login. A fresh, unarmed character beats a field rat in about 22 heartbeat ticks (≈45 s; sim mean 22.6). The walk took 41 s.
- **Fresh-character win rate** (the `(0,1)` reference build, melee only, from the `sim/` combat reports): rat 100%, snake 99.5%, wild dog 67%, boar 49%. `consider` reads rat and snake as *easy* and wild dog and boar as *even*. Nothing in the Field reads above *even*.
- **Kills per track improvement:** about 14 snake kills per Body improvement (`b1-progression`, kill XP only). *Descriptive.* Live play also earns use-based XP from damage taken, which the sim can't see yet, so real improvements come sooner.
- **Coin to first upgrade:** **120 copper**, the short sword (70) plus the leather vest (50) from the General Store. Kills pay 3–6 copper (rat), 5–8 (snake), 7–11 (wild dog) and 9–13 (boar), and found junk sells for 1–2 copper. At the walk's pace that's about 20 rat/snake kills, or about an hour of hunting once rest is counted. The price is the target; the hour is *descriptive*.
- **Deaths per hour:** *descriptive*, with no deaths in the walk. Rats and snakes are near-certain wins. Even at full HP, a fresh character wins only about two thirds of wild dog fights and half of boar fights, so deaths come from the Field's east side.
- **Pacing:** a fight is 40–60 s and resting back to full is up to about 2 min (1 HP per 2-second tick). Rest is most of the hunting time. The field refills about 3× faster than one hunter can clear it.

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
