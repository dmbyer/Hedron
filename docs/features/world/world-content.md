# World Content System

> The YAML-driven pipeline that scans content files, registers templates, seeds the live world on startup, and supports whole-or-nothing reload. **Authoring checkpoints:** slice 2 (foundation); persistence-reform Stage B (migration); spawn-authoring (Phase 5 slice 2 — staged fail-fast read, rooms/areas-only spawn). Living document.

## What it is / does

`WorldContentLoader` is the **domain system** that owns the content pipeline: it reads authored YAML files under `World:ContentDirectory`, deserializes each into a typed `IEntityTemplate` via `IContentSerializer` (a kind-dispatcher), registers templates in the cross-cutting `ITemplateRegistry`, and fresh-spawns the **areas and rooms** that have no live counterpart. Mobs and found items are placed only by room spawn rules, which [`SpawnSystem`](spawn-system.md) fills on `WorldContentReadyEvent`. At startup it runs inside `WorldContentBootstrap` (an `IHostedService`) to enforce ordering after `PersistenceBootstrap`. On `reload` it runs the same phases as a **full rebuild** — tearing down and re-spawning all world content while preserving persistent (player-owned) entities.

The world model is blueprint-seeds-world: persisted entities (those carrying `PersistentEntity`) are hydrated by `PersistenceBootstrap` first and never count as world content (the live-blueprint map excludes them).

## How it works

### Startup phases

`LoadAndSpawnAsync` runs these phases in order:

1. **`ReadCorpusAsync` (staged, fail-fast)** — scans every kind subdirectory and deserializes each `*.yaml` file by kind into a **staging list** — nothing is registered yet. A `ContentShapeException` (a legacy or malformed spawn shape — see the [pre-slice-2 conversion guide](../../roadmap/completed/spawn-authoring.md#conversion-guide-pre-slice-2-worlds)) is collected, prefixed `<kind>/<file>: `. If any were collected, `ContentLoadException` is thrown listing **every** offending file, so one boot attempt lists every file to fix. Other per-file failures (e.g. malformed YAML) keep the log-and-skip posture.
2. **Register** — the staged templates are registered in `ITemplateRegistry`.
3. **`SpawnMissingEntities`** — for each registered **area and room** template with no live entity carrying that blueprint, calls `ITemplateRegistry.Spawn(blueprintId)`. Mob and item templates are never spawned here (no "limbo" entities). No per-entity events are published.
4. **`LinkRoomExits`** — a second pass resolves each room's `Direction → blueprintId` exit map into live entity IDs, populating `RoomComponent.Exits`. Done after spawn because exits reference blueprints that may not exist yet at spawn time.
5. **`LinkRoomAreas`** — sweeps all room entities, resolves each room's `RoomTemplate.AreaId` to a live area entity ID via the live blueprint map, and sets `RoomComponent.AreaEntityId`. Unresolvable area refs log a warning and leave `AreaEntityId = 0`.
6. **`ResolveStartingRoom`** — reads the optional [`world.yaml` manifest](#world-manifest--worldyaml) and resolves the starting room over the live **room** set (manifest → `World:StartingRoomBlueprintId` → `room.void` → ordinal-least room id), publishing one immutable `ResolvedStartingRoom` snapshot to `WorldConfiguration.StartingRoom`. Never fails startup: each fallback logs a warning; no rooms at all logs an error and publishes `Source = Unresolved` (entity id 0).
7. **Content reload participants** — see [below](#content-reload-participants).

**Fail-fast boot.** `WorldContentBootstrap` logs the `ContentLoadException` report critical and lets it propagate, so the host does not start — on **both** hosts (Server and the Blazor web host), one posture. `WorldContentReadyEvent` is published only after a clean load; `SpawnSystem` (State) then fills every rule slot ahead of shop seeding (Domain).

`ReloadAsync` is a **full rebuild**, not additive, and **whole-or-nothing**: it first stages and validates the whole corpus (phase 1) — on a shape error it throws before touching anything, so the live world, the registry and the spawn tracker stay unchanged, and `reload` writes the per-file error list and publishes neither `WorldContentReadyEvent` nor `ContentReloadedEvent` (the web host's Apply shows the same message). On a clean read it tears down every world-content entity (`DestroyWorldContent` — anything with a `BlueprintComponent` and no `PersistentEntity`), then swaps in the staged templates and runs the same spawn/link phases to re-spawn the world from scratch, then re-reads `world.yaml` and re-resolves the starting room. Persistent entities (players, player-owned items/containers) are preserved; the `reload` command re-publishes `WorldContentReadyEvent` afterward so shops re-seed, spawn slots rebuild, and players' rooms are re-resolved. This resets runtime instance state (picked-up items respawn, shops refill) and applies edits to existing content. A clean reload also re-runs the content reload participants (phase 7) and returns their diagnostics, which `reload` prints after its confirmation. See [Flow 5](../../architecture/flows/flow-05-content-reload.md).

### Content reload participants

Some **definition families** re-derive whenever world content loads, without being world content themselves. They implement the core-owned `IContentReloadParticipant` port (`Core/Systems/Definitions/`), and the loader invokes every registered participant, in registration order, as the last phase of a **successful** `LoadAndSpawnAsync` or `ReloadAsync` — in every host that loads world content (telnet server, playtest worlds, `Hedron.Web`). The loader owns *when* a family rebuilds; the family owns *how*.

- **Warn-only, the opposite of phase 1.** A participant returns `ContentDiagnostic`s (`Warning` or `Error`, sourced like `world/kill.yaml`) and **never refuses** a load. A participant that throws is reported as one `Error`; the load still succeeds. The loader logs the diagnostics as one block (the boot report) and returns them in `ContentReloadResult.Diagnostics`.
- **A refused reload runs none**, so a family keeps its previous snapshot — consistent with whole-or-nothing.
- **Registrants:** help topics ([help-topics](../help/help-topics.md)), which read `<content>/help/`. The loader never reads `help/` as world content: it only scans the kind subdirectories (`areas/`, `rooms/`, `items/`, `mobs/`). Shaped for later: the world manifest's resolution, standards live-reload, YAML-backed Ability/Effect.

### Content ownership — one game world

Hedron is **one game**: the engine plus its single committed world. The world lives at `content/world/` in this repository, lore and setting included, and it is what a plain `dotnet run --project Server` boots. The shipped base `appsettings.json` (Server and Web) names it explicitly; see [data locations](../../architecture/05-configuration.md#data-locations--one-rule).

| Location | What it is | Committed? |
|---|---|---|
| `content/world/` | **The game world**: `world.yaml`, the kind folders (areas, rooms, items, mobs), its sim scenarios (`sim/`, including the two `example-*.yaml` tooling examples), its playtest scenarios (`playtest/`), its balance standards (`balance/standards.yaml`, which states only the playtest limits; every other value is the compiled default) and its README with the band targets. Acceptance tests, CI goldens, playtest automation and the editor all run on it. | Yes |
| `content/help/` | General how-to-play `help <topic>` articles, shipped with the binaries (install-relative). Lore is allowed; bodies stay qualitative about tunables, because numbers drift. | Yes |
| `content/world/style/` | **The world's prose choices**: `world.md` (setting, tone, lexicon, naming conventions) and `areas/<areaId>.md` (per-area briefs, opening with `important`/`onboarding` room-id front matter). Markdown for authors and the [`write-world-prose`](../../../.claude/skills/write-world-prose/SKILL.md) skill; **no engine code reads it** (the loader scans only the kind folders). | Yes |
| `content/world/help/` | World and lore help topics, layered over `content/help/` (a world topic overrides an engine one with the same id). See [help topics](../help/help-topics.md). | Yes |
| `content/profiles/` | Example `generate` profiles (tooling examples, not a world). | Yes |
| `<Paths:DataDirectory>` (default `data/`) | **Runtime state only**: the database (`hedron.db`), sim and playtest reports, editor scratch. | **No**: `/data/` is gitignored |

Rules for contributors and agents:

- **Lore is allowed.** World content may carry setting, narrative and named places. Content absorbed from the former dev-world keeps its functional names until it is re-themed. The craft rules for world prose (voicing, brevity, accessibility) live in the [world prose standard](../../design/world-prose-standards.md); this world's own choices live in `content/world/style/`; and the [`write-world-prose`](../../../.claude/skills/write-world-prose/SKILL.md) skill drafts and applies prose to both.
- **Breaking changes migrate the world in the same PR.** A change to the world-data format or its units converts `content/world/` in that PR, with its tests green. There are no hand-conversion guides; the old ones are history in [`spawn-authoring`](../../roadmap/completed/spawn-authoring.md#conversion-guide-pre-slice-2-worlds) and [`combat-stat-scale`](../../roadmap/completed/combat-stat-scale.md#conversion-guide-pre-5e-worlds). Saved characters are a separate concern (see the persisted-meaning entry in the [backlog](../../roadmap/backlog.md)).
- **Smoke-test on the game world.** Agents and contributors run the plain hosts. The builder verbs (`dig`, `mkmob`, `set*`, `startroom`, …), the editor and `generate` write into whichever content directory is configured, by default the committed world, so a smoke test's edits show in `git diff`. Revert them, or commit them only when the change intends them.
- **A different content directory** is still a configuration override (`World:ContentDirectory`, or `HEDRON_World__ContentDirectory`); it is plumbing, not a supported second world.

**Why the engine stays content-agnostic.** The repository is coupled to one world; the engine is not. World content is renamed and re-themed as the game is written (the absorbed Band 1–2 content is about to be), and generated content grows it fast. Engine code that named a room, mob or item would break silently at every rename, so world facts reach `Core/` only through content (`world.yaml`, templates) or configuration. The rule and its guard are [INV-33](../../architecture/checklist.md).

### Content file shape

All files are `*.yaml` under the content directory (`World:ContentDirectory`: `content/world/` from the shipped base configuration; with no key set it derives to `<Paths:DataDirectory>/content`):

| Kind | Path | Key fields |
|---|---|---|
| `room` | `rooms/<id>.yaml` | `id`, `name`, `description`, `exits` (`east: room.east_end`), `areaId`, `spawnRules` (see [Spawn rules](#spawn-rules)), `x`/`y`/`z` (optional `int`, authoring-side grid coordinates — see below) |
| `area` | `areas/<id>.yaml` | `id`, `name`, `description`, `respawnRate`, `pvp`, room-id list, `aspectAffinities`, `designation` (optional `{ tier, bandMin, bandMax }`; a malformed or partial block is a fail-fast shape error — see [area designation](area-model.md#area-designation)) |
| `item` | `items/<id>.yaml` | `id`, `name`, `description`, `keywords`, `type`, … — **no spawn location** (placed by room rules) |
| `mob` | `mobs/<id>.yaml` | `id`, `name`, `description`, `keywords`, `type`, attributes, pools, … — **no spawn location** (placed by room rules) |
| world manifest | `world.yaml` (content root, optional) | `schemaVersion`, `startingRoomId` — see [World manifest](#world-manifest--worldyaml) |
| help topic | `help/<id>.yaml` (optional) | `id`, `title`, `aliases`, `seeAlso`, `body` — the world's help layer, overriding or extending the engine's; not world content (read by the help-topic participant, never the loader) — see [help topics](../help/help-topics.md) |

A reserved `schemaVersion: 1` key is logged on mismatch but not enforced.

`x`/`y`/`z` (nullable `int`, omitted when unset) are optional authoring-side grid coordinates — the authored half of the backlogged runtime coordinate system (see [`../../roadmap/backlog.md`](../../roadmap/backlog.md)). East = X+1, North = Y+1, Up = Z+1. They are advisory: `RoomTemplate.Apply` attaches no coordinate-bearing runtime component this slice, and an exit may target a non-adjacent cell or another area without being an error. Authored and visualized by the visual grid area editor (`/area/{id}/grid`) — see [`../admin-authoring/content-tooling.md`](../admin-authoring/content-tooling.md).

### Spawn rules

A room's `spawnRules` is the **only** place a world mob or found item is placed:

```yaml
spawnRules:
  - id: mob.east_fields.rat     # rule identity; optional (default: blueprintId, truncated to 60 chars); required when two rules share a blueprint; always written
    blueprintId: mob.east_fields.rat   # a mob or item template
    count: 3                           # population; default 1; 1..20
    respawnDelaySeconds: 120           # per-slot cooldown; default 300; >= 0
```

A blank blueprint, malformed or duplicate id (including two id-less rules on one blueprint), out-of-range count or negative delay is a load error (`SpawnRuleValidation`); a rule naming an unknown or non-mob/item template is a warning and its slot stays empty. Runtime behavior: [`spawn-system.md`](spawn-system.md).

### World manifest — `world.yaml`

A world declares world-level facts in an optional `world.yaml` at the content root (`<World:ContentDirectory>/world.yaml`). It is **not** a template kind: the per-kind loaders scan only their subdirectories, so a root file is never registered or spawned (INV-12), and it is world-content YAML, never SQLite (INV-23).

```yaml
schemaVersion: 1                 # reserved; logged on mismatch, not enforced
startingRoomId: room.hub.square  # optional; where new characters land and fall back to on respawn
```

- **Resolution.** `WorldContentLoader.ResolveStartingRoom()` runs `StartingRoomResolver` (a pure, case-insensitive function) over the live room ids: `startingRoomId` → `World:StartingRoomBlueprintId` → `room.void` → ordinal-least room id. Only `RoomComponent` entities are candidates, so a declaration naming a mob or item never resolves. With no `world.yaml`, resolution is the config → void → any-room chain, unchanged.
- **Malformed file** → logged as an error and treated as an empty manifest (warn-not-error; the host stays up). Unknown keys are ignored on read and not preserved on write; YAML comments are not preserved either.
- **One snapshot.** The result is published as one immutable `ResolvedStartingRoom(EntityId, BlueprintId, Source, DeclaredId)` reference; character creation, the respawn fallback and the hydration reset each read it once, so an entity id is never paired with a blueprint id from another resolution (INV-31).
- **Store.** `IWorldManifestStore` / `WorldManifestStore` (`Core/Modules/World/Systems/`) reads and atomically writes the file, and its `UpdateAsync` is the one read-modify-write path every writer uses (refuse while malformed, default `schemaVersion`); it is stateless and reads/writes through the shared `YamlDocumentFile` (`Core/Systems/Definitions/`, nulls omitted) — migrated in help-topics WP1, closing slice 1's bounded debt.

### Template registry

`ITemplateRegistry` is a **cross-cutting core system** (`Core/Systems/`) that all content-bearing modules (world, mobs, items) register into. `Spawn(blueprintId)` allocates an entity, attaches `BlueprintComponent`, then invokes `IEntityTemplate.Apply` to add archetype-specific components. No events are published — callers (admin commands, content loader) publish their own past-tense events.

`YamlContentSerializer` is the kind-dispatcher that routes YAML body text to the right `ITemplateDeserializer`. Each module registers its own deserializer via DI; the serializer has no module knowledge.

### Component migration

`WorldContentLoader.MigrateEntityComponentsAsync` uses `IArchetypeRegistry.MissingRequired(entityId, archetype)` to find components an entity is missing (relative to its expected archetype) and adds them without ever removing extras — the data-safety guarantee. This runs at startup and `reload` to keep hydrated entities current with template changes.

### Empty content directory

Missing/empty `World:ContentDirectory` → warn and seed a single hardcoded `room.void` (no exits). The host stays up so an admin can `dig` outward.

## Interface

- [`IWorldContentLoader.cs`](../../../Core/Modules/World/Systems/IWorldContentLoader.cs) — `LoadAndSpawnAsync` / `ReloadAsync(→ ContentReloadResult)`. Pure: returns results; never touches the event bus (INV-5); callers (`ReloadCommand`) publish `ContentReloadedEvent`.
- [`ITemplateRegistry.cs`](../../../Core/Systems/TemplateRegistry.cs) — `Register` / `TryGet` / `Spawn` / `AllBlueprintIds` / `Clear`.
- [`IContentSerializer.cs`](../../../Core/Systems/YamlContentSerializer.cs) — `Deserialize(kind, fileBody)` / `FormatExtension`.

## Considerations

- **Two serializers coexist by design.** `System.Text.Json` for component persistence snapshots; `YamlDotNet` for content authoring. Different audiences, different change cadence, no shared code path.
- **`reload` is a full rebuild.** Tears down all world content and re-spawns from YAML (preserving players), so edits to existing rooms/mobs/items take effect and runtime instance state resets — or is refused as a whole on a shape error, with nothing touched. Documented in `reload`'s help text.
- **Shape errors fail fast; everything else is log-and-skip.** The fail-fast class is opt-in by exception type (`ContentShapeException`), so a stray malformed file doesn't take a server down while a legacy spawn shape — which would otherwise silently change world population — does. Staging the read before teardown is what makes reload refusal free (no half-built world).
- **Reload concurrency (INV-31).** The staging set is a local of one `ReloadAsync` call (confined); the registry and world are mutated only after a clean read, on the caller's thread (session for `reload`, circuit for Apply).
- **Silent startup spawn.** No per-entity events during `LoadAndSpawnAsync` — consistent with the persistence hydration contract.
- **Config keys are Category 1 (operational).** `World:ContentDirectory` and `World:StartingRoomBlueprintId` live in the shipped base `appsettings.json` (the committed world and `room.hub.square`); the compiled defaults are empty or derived, never a world id (INV-33). The starting room is primarily a Category 2 world fact (`world.yaml`); `World:StartingRoomBlueprintId` is the configured **fallback** behind the manifest. See [`../../architecture/05-configuration.md`](../../architecture/05-configuration.md).

## Extensibility

- **New content kinds** register an `ITemplateDeserializer` via DI with no `YamlContentSerializer` change (open/closed property).
- **Content-tooling track** (`IContentDefinitionCatalog`, `IContentGenerationSystem`, offline Blazor editor) builds on the same content writers and `IContentValidator` without touching the runtime pipeline. See [`../../reference/systems.md`](../../reference/systems.md) for those rows.

## Related

- [`world.md`](world.md) — holistic feature view.
- [Server startup (flow-01)](../../architecture/flows/flow-01-server-startup.md) — startup ordering and the spawn phase sequence.
- [Content reload (flow-05)](../../architecture/flows/flow-05-content-reload.md) — the `reload` command path.
- [`../../reference/systems.md`](../../reference/systems.md) · [`../../reference/components.md`](../../reference/components.md) — `WorldContentLoader`, `BlueprintComponent`, `AreaComponent` catalog rows.
- [`../../roadmap/completed/slice-2-world-content-and-admin-substrate.md`](../../roadmap/completed/slice-2-world-content-and-admin-substrate.md) — as-built history and design decisions.
