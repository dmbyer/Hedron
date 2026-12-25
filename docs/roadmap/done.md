# Done

> Short ledger of completed roadmap items. One line per slice, at most 20 words; full detail in [`completed/`](completed/). For what's next, see [`plan.md`](plan.md).

| Phase / slice | Outcome | Detail |
|---|---|---|
| **Phase 1 — Strip** | Removed legacy code, Blazor, `Data` and `Bot` projects; moved to .NET 8. | [phase-1-strip](completed/phase-1-strip.md) |
| **Phase 1.5 — Ticket A (ECS redesign)** | One-world model, `Entity` id wrapper, `TemplateRegistry`, per-component persistence. | [phase-1-strip](completed/phase-1-strip.md) |
| **Phase 2 — Foundation / MVP** | Target architecture built from scratch: multi-user telnet world with `look`, movement and `say`. | [phase-2-mvp](completed/phase-2-mvp.md) |
| **Phase 3 slice 1 — Persistence substrate** | SQLite persistence of `[Persistent]` components with dirty tracking and silent hydration. | [slice-1-persistence-substrate](completed/slice-1-persistence-substrate.md) |
| **Phase 3 slice 2 — World content loading + admin substrate** | YAML world content pipeline and first admin commands. | [slice-2-world-content-and-admin-substrate](completed/slice-2-world-content-and-admin-substrate.md) |
| **Phase 3 slice 3 — Command framework** | Declarative argument schemas, privilege gate and `help`. | [slice-3-command-framework](completed/slice-3-command-framework.md) |
| **Phase 3 slice 3a — Command prefix matching** | Commands resolve by unique prefix (`lo` runs `look`). | [slice-3a-command-prefix-matching](completed/slice-3a-command-prefix-matching.md) |
| **Phase 3 slice 4 — Output framework** | Typed output messages with per-transport formatters and ANSI color. | [slice-4-output-framework](completed/slice-4-output-framework.md) |
| **Phase 3 slice 5 — Account / character creation** | Account login, registration and persistent characters. | [slice-5-account-character-creation](completed/slice-5-account-character-creation.md) |
| **Phase 3 slice 5a — Bare-bones content spawning** | In-game room digging and room name and description editing. | [slice-5a-bare-bones-content-spawning](completed/slice-5a-bare-bones-content-spawning.md) |
| **Phase 3 slice 5b — Persistence two-level model** | Persistence became opt-in per entity and per component type. | [slice-5b-persistence-two-level-model](completed/slice-5b-persistence-two-level-model.md) |
| **Phase 3 slice 6 — Items + inventory + `get`/`drop`/`look <item>`** | Items and inventories with `get`, `drop`, `look` and admin authoring. | [slice-6-items-and-inventory](completed/slice-6-items-and-inventory.md) |
| **Phase 3 slice 7 — Equipment + `wear`/`remove`** | Equipment slots with `wear`, `remove` and `equipment`. | [slice-7-equipment](completed/slice-7-equipment.md) |
| **Phase 3 slice 8 — Mobs (basic entity model and spawn)** | Mob entities authored in YAML, spawned into rooms, with `mkmob` and `setmob`. | [slice-8-mobs](completed/slice-8-mobs.md) |
| **Phase 3 slice 8a — Attributes and vitals** | Attributes and HP pools, `score` command and admin `setplayer`. | [slice-8a-attributes-and-vitals](completed/slice-8a-attributes-and-vitals.md) |
| **Phase 3 slice 9-a — Entity state management** | Transient entity states with rule-checked transitions. | [slice-9a-entity-state-management](completed/slice-9a-entity-state-management.md) |
| **Phase 3 slice 9-b — Time system (heartbeat)** | Heartbeat service publishing tick events. | [slice-9b-time-system](completed/slice-9b-time-system.md) |
| **Phase 3 slice 9-c — Stat computation system** | Effective attack, defense and HP computed from attributes and equipment. | [slice-9c-stat-system](completed/slice-9c-stat-system.md) |
| **Phase 3 slice 9 — Combat** | Melee combat loop with `kill` and `flee`, resolved on the heartbeat. | [slice-9-combat](completed/slice-9-combat.md) |
| **Phase 3 slice 9-d — Stat & resource substrate** | Four attributes, three new resource pools and a `ScoreId`-keyed stat read. | [slice-9d-stat-resource-substrate](completed/slice-9d-stat-resource-substrate.md) |
| **Phase 3 slice 9-e — Effect substrate** | One effect model for timed, periodic and stat-modifying effects. | [slice-9e-effect-substrate](completed/slice-9e-effect-substrate.md) |
| **Phase 3 slice 10 — Death and respawn** | Incapacitation, bleed-out, death and respawn. | [slice-10-death-and-respawn](completed/slice-10-death-and-respawn.md) |
| **Phase 3 slice 11-a — Ability substrate** | Data-defined skills and spells with costs, cooldowns and passives. | [slice-11a-ability-substrate](completed/slice-11a-ability-substrate.md) |
| **Phase 3 slice 11-b — Ability invocation & combat targeting** | Skill verbs and `cast`; offensive abilities open combat. | [slice-11b-ability-invocation](completed/slice-11b-ability-invocation.md) |
| **Phase 3 slice 11-c — Resource regeneration + `rest`** | Out-of-combat pool regeneration with `rest` and `stand`. | [slice-11c-resource-regeneration](completed/slice-11c-resource-regeneration.md) |
| **Phase 3 — Output batching + player prompt** | Per-session output buffering, batched flushes and a player prompt. | [output-batching](completed/output-batching.md) |
| **Phase 3 slice 11-d — Aspect & Registry Foundation** | Generic registries and typed damage aspects with affinity and resistance. | [aspect-foundation](completed/aspect-foundation.md) |
| **Phase 4 — Testing harness & backfill** | `Hedron.Tests` harness, architecture guards, backfilled coverage and CI on every PR. | [testing-harness-and-backfill](completed/testing-harness-and-backfill.md) |
| **`IOptions<T>` sweep — typed config options** | Typed config options replace raw configuration reads. | |
| **Phase 3 — Area model + room–area membership** | Areas link rooms both ways. | [area-model](completed/area-model.md) |
| **Phase 3 — Content-tooling platform** | Shared content catalog and validator, headless generation and a Blazor editor. | [content-tooling-platform](completed/content-tooling-platform.md) |
| **Phase 3 — Wearable equipment expansion** | Worn gear adds stats to effective scores as authored data. | [wearable-equipment-expansion](completed/wearable-equipment-expansion.md) |
| **Phase 3 — Content-editor area filters, referential integrity & delete** | Editor area filters, lookup fields, reference checking and safe delete. | [content-editor-integrity](completed/content-editor-integrity.md) |
| **Phase 3 — Currency foundation** | Wallets, atomic transfers, coin denominations and mob coin loot. | [currency-foundation](completed/currency-foundation.md) |
| **Phase 3 slice 12b — Mob protection** | Protected mobs cannot be attacked or affected. | [mob-protection](completed/mob-protection.md) |
| **Phase 3 slice 12c — Shopping** | `buy`, `sell` and `list` with shopkeepers, restock and a buy-back shelf. | [shopping](completed/shopping.md) |
| **Phase 3 slice 12a — Item value** | Every item carries an authored value that future prices derive from. | [item-value](completed/item-value.md) |
| **Phase 3 slice prog-1 — Progression substrate** | Per-track experience and improvements that raise effective scores, with `progress`. | [progression-substrate](completed/progression-substrate.md) |
| **Phase 3 slice prog-2 — Ascension / character tier** | Character tiers 0-6 with tier baselines and admin `ascend`. | [ascension](completed/ascension.md) |
| **Phase 3 slice prog-3 — Power model + balance inspector** | Weighted power estimate, bands, admin inspection and content audit. | [power-budget-inspector](completed/power-budget-inspector.md) |
| **Phase 3 slice prog-3b — Power model revision (Tier × Band)** | Power classification became two-axis: Tier by Band. | [power-model-revision](completed/power-model-revision.md) |
| **Phase 3 slice sim-1 — Balance standards registry** | Balance criteria moved into a designer-editable YAML standards registry. | [balance-standards-registry](completed/balance-standards-registry.md) |
| **Phase 3 slice sim-2 — Simulation engine core** | Headless combat simulator running isolated sandbox worlds with graded reports. | [simulation-engine-core](completed/simulation-engine-core.md) |
| **Phase 3 slice sim-3 — Blazor editor integration** | Editor Simulation page that composes scenarios and runs them in the background. | [simulation-editor-integration](completed/simulation-editor-integration.md) |
| **Phase 3 slice sim-4 — Progression-rate scenarios** | Simulation of how many kills a progression target takes. | [progression-rate-scenarios](completed/progression-rate-scenarios.md) |
| **Phase 3 slice sim-5 — Template conformance tooling** | Fitter that rescales drifted item and mob templates into their target cell. | [conformance-tooling](completed/conformance-tooling.md) |
| **Phase 3 slice prog-5 — Balance catalog + agentic layer** | Balance knob catalog and balance-tuning skill. | [balance-doc-layer](completed/balance-doc-layer.md) |
| **Visual grid area editor (world-editor-grid)** | Click-driven area grid editor with automatic layout. | [world-editor-grid](completed/world-editor-grid.md) |
| **Blueprint id editing — rename + choose-at-creation** | Blueprint ids can be renamed or chosen at creation. | [blueprint-id-editing](completed/blueprint-id-editing.md) |
| **Authoring editor repair — catalog index + editor UX ratchet** | In-memory content catalog index, safer writes and editor usability fixes. | [authoring-editor-repair](completed/authoring-editor-repair.md) |
| **Use-based progression (progression-use-based-xp)** | Ability use and damage taken award chance-gated, tunable progression. | [progression-use-based-xp](completed/progression-use-based-xp.md) |
| **Authoring seam — component-logic extraction + JSON surface (authoring-api-surface)** | Editor logic moved into systems; narrow loopback JSON API for mobs. | [authoring-api-surface](completed/authoring-api-surface.md) |
| **Persistence reform — Stages A–C** | SQLite component store; world content spawns fresh from YAML at boot. | [persistence-reform](completed/persistence-reform.md) |
| **Admin area authoring — `mkarea` + `listents`** | `mkarea` and `listents` close the telnet area-authoring gap. | [admin-area-authoring](completed/admin-area-authoring.md) |
| **Phase 5 slice 1 — Dev-world foundation** | Worlds declare a starting room in `world.yaml`. | [dev-world-foundation](completed/dev-world-foundation.md) |
| **Phase 5 slice 2 — Spawn authoring** | Room spawn rules became the one spawn source for mobs and found items. | [spawn-authoring](completed/spawn-authoring.md) |
| **Phase 5 slice 3 — Area designation** | Areas gained an optional Tier and band-range designation with placement warnings. | [area-designation](completed/area-designation.md) |
| **Phase 5 slice 4 — Help topics** | `help <topic>` serves engine articles that worlds can override. | [help-topics](completed/help-topics.md) |
| **Phase 5 slice 5 — Relative power + `consider`** | `consider` prints a danger label from effective power; anti-grind uses it. | [relative-power-consider](completed/relative-power-consider.md) |
| **Phase 5 slice 5b — Combat effective scores** | Combat reads effective scores and pools honor effective caps. | [combat-effective-scores](completed/combat-effective-scores.md) |
| **Phase 5 gap slice 5c — Power contribution budget** | Items are measured by their own power contribution on a tunable ladder. | [power-contribution-budget](completed/power-contribution-budget.md) |
| **Phase 5 content drop B1 — Hub + Band 1 Field** | Game world playable at Band 1: onboarding hub and field. | [phase-5-content-drop-b1](completed/phase-5-content-drop-b1.md) |
| **Phase 5 gap slice 5d — Balance calibration** | Simulator judges balance with a hunting ladder and calibrated mob scale. | [balance-calibration](completed/balance-calibration.md) |
| **Phase 5 gap slice 5e — Combat stat scale** | All combat numbers scaled by 20 as a pure units change. | [combat-stat-scale](completed/combat-stat-scale.md) |
| **Phase 5 content drop B2 — Band 2 Woods** | Game world playable at Band 2: the woods area. | [phase-5-content-drop-b2](completed/phase-5-content-drop-b2.md) |
| **Phase 5 content drop B3 — Band 3 Pale Ridge** | Game world playable at Band 3: Pale Ridge. | [phase-5-content-drop-b3](completed/phase-5-content-drop-b3.md) |
| **Playtest PT-1 — Playtest world substrate** | Isolated, seeded, stepped engine worlds that bots drive through real commands. | [playtest-world-substrate](completed/playtest-world-substrate.md) |
| **Playtest PT-2 — Playtest run mode** | `playtest` runs scripted bots and grades player-experience metrics. | [playtest-run-mode](completed/playtest-run-mode.md) |
| **Single game world** | The dev-world became the one committed game world. | [single-game-world](completed/single-game-world.md) |
| **Playtest-program 5b-i — Ordinal targeting** | `N.keyword` targets the Nth match everywhere. | [ordinal-targeting](completed/ordinal-targeting.md) |
| **Playtest-program 5b — Content-writing skill** | World prose standard and a `/write-prose` skill with per-item approval. | [content-writing-skill](completed/content-writing-skill.md) |
| **Playtest-program 5c — Combat round-narration audiences** | Combat swings read differently to attacker, defender and bystanders. | [combat-round-audiences](completed/combat-round-audiences.md) |
| **Playtest PT-3 — Scripted bots** | Bots gained stuck detection, findings files and seeded sweeps. | [scripted-bots](completed/scripted-bots.md) |
| **Playtest-program 8a — Band 1–2 id rename** | Band 1 and 2 blueprint ids renamed to themed ids. | [band-1-2-id-rename](completed/band-1-2-id-rename.md) |
| **Phase 5 slice 9 — Acceptance golden** | One bot session proves A1-A8 per PR; closes Phase 5. | [acceptance-golden](completed/acceptance-golden.md) |
| **Phase 6 slice 1 — Simulated abilities match live play** | Simulated abilities now match live play. | [sim-ability-fidelity](completed/sim-ability-fidelity.md) |
| **Phase 6 — Lean delivery controls** | Lighter doc and test rules, generated catalogs, six flows and a bug-focused review. | [lean-delivery-controls](completed/lean-delivery-controls.md) |
| **Phase 6 slice 2 — Single game loop** | All live-world work runs on one loop; each telnet session has its own outgoing queue. | [single-game-loop](completed/single-game-loop.md) |
| **Phase 6 slice 3 — One combat round** | Live play and the simulator share one combat round; `kick` and `empower` trimmed. | [one-combat-round](completed/one-combat-round.md) |
