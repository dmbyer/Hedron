# Backlog

> Living list of follow-up work that doesn't belong on the active phase plan. For the phase strategy and current focus, see [`plan.md`](plan.md). For what's already shipped, see [`done.md`](done.md).

Status markers: 🟢 ready · 🟡 blocked · 🔵 deferred

## Docs refinement & cleanup (✅ complete)

Multi-session program restructuring the docs into the feature/system taxonomy, consolidating flows, trimming reference catalogs, and moving to the disintegrate-on-ship plan lifecycle. Governing spec: [`../architecture/09-documentation.md`](../architecture/09-documentation.md). Per-feature packages (WP-3…N) are self-contained and may run in any order once WP-1/WP-2 land.

- [x] **WP-1 — Structure + spec.** `docs/features/` skeleton + README; renamed the use-cases folder to `implementation-plans/`; rewrote `architecture/09-documentation.md` (moved from docs root), `checklist.md` (`INV-28`/`INV-30`), `CLAUDE.md`, `00-overview.md` doc-map, `.claude/README.md`.
- [x] **WP-2 — Templates + `manage-docs` skill + tooling repoint.** 6 templates in `.claude/skills/manage-docs/templates/`; new `manage-docs` skill; repointed `sync-roadmap` (disintegrate-on-ship), `implementation-planner`, `implement-plan`, `architecture-reviewer`, `architecture-advisor`, `.claude/README`, `add-*`. Agent/command *file names* kept (repoint-only); rename later if desired.
- [x] **WP-3…N — Per-feature migration.** All 13 features migrated to `docs/features/<feature>/` (feature + system docs); flows consolidated into feature journeys; reference catalogs trimmed (interface dumps → `.cs` links); every implemented plan disintegrated + deleted with decisions verified in `roadmap/completed/`.
  - [x] **effects** (4.8 exemplar) — `features/effects/effects.md` + `effect-system.md` (← `architecture/effects.md`); flow-21 de-detailed → "Effects journey"; `EffectSystem`/`AbilityEffectContributor` reference interface-dumps trimmed to links; `effect-substrate.md` plan deleted (decisions verified in `completed/slice-9e`).
  - [x] **manifests** authored + consumed (the transient `docs-refinement-manifests.md` map was deleted at WP-Z once all features had migrated).
  - [x] **combat** (4.6) — `features/combat/` (combat.md + combat-system / death-system / entity-state); flow-17 → Combat journey, flow-20 → Death & respawn journey (18/19/22/23 deleted); reference trimmed; 3 plans deleted.
  - [x] **character-stats** (4.6) — `features/character-stats/` (4 docs; stat-system ← subsystems/stats.md); 4 plans deleted; reference trimmed.
  - [x] **items** (4.6) — `features/items/` (items + item-inventory-system + equipment-system); flow-09 → Items journey, flow-13 → Equipment journey (10/11/14 deleted); 2 plans deleted.
  - [x] **world** (4.6) — `features/world/` (world + world-content/movement/area-model/spawn/time-system; added missing MovementSystem ref row); 4 plans deleted; infra flows kept.
  - [x] **mobs** (4.6) — `features/mobs/` (mobs + mob-system); mobs.md plan deleted.
  - [x] **abilities** (4.6, finished by 4.8 after the sub-agent hit a session limit) — `features/abilities/` (abilities + ability-system); flow-24 → Abilities journey (25/26 deleted, broken `.cs` links fixed to real files); 2 plans deleted.
  - [x] **aspects** (4.6) — `features/aspects/` (aspects + aspect-system); aspect-foundation.md plan deleted.
  - [x] **accounts** (4.6) — `features/accounts/` (accounts + account-system + login-flow); Core/Sessions reference gap closed; flow-07 → Login journey; account plan deleted.
  - [x] **admin-authoring** (4.6) — `features/admin-authoring/` (admin-authoring + admin-commands/content-authoring/content-tooling); flow-08 → Admin authoring journey, flow-29 → Content-tooling journey (12/15/27/28/30 deleted); 3 plans deleted (admin-area-authoring + admin-privilege-elevation kept).
  - [x] **output** (4.6) — `features/output/` (output + output-framework ← subsystems/output.md + prompt); flow-06 → Output journey; BroadcastSystem/Output-infra dumps trimmed; 2 plans deleted.
  - [x] **commands** (4.6) — `features/commands/` (commands + command-framework ← subsystems/commands.md); flow-03 → Command journey; INV-11 checklist link fixed; 2 plans deleted.
  - [x] **communication** (4.6) — `features/communication/` (communication + chat-system + help-system); no plans/flows; reference trimmed. **All 13 features migrated.**
- [x] **WP-Z — Closing sweep.** `subsystems/` removed (all 3 docs migrated into `features/`); `Core/Sessions` reference home added; the 3 implemented infra plans (persistence-substrate, persistence-two-level-model, testing-harness-and-backfill) disintegrated into `06-persistence.md`/`07-testing.md` + their `completed/` records and deleted; transient `docs-refinement-manifests.md` removed; `flows/README.md` finalized (feature journeys retitled). Repo-wide link check clean (only the deliberate `plan.md → shopping.md` "to be authored" placeholder remains). The 5 cross-cutting runtime-infra flows (`flow-01/02/04/05/16`) were de-detailed to the systems/events altitude (kept numbered, titles unchanged).

## Phase 4 — Hardening (residual items)

Phase 4's standing concerns resolved into per-slice discipline: **testing + CI shipped and are enforced on every PR** (INV-25, [`../architecture/07-testing.md`](../architecture/07-testing.md)); the **thread-safety review was closed 2026-07-17** by converting it into the standing invariant **INV-31** (declared concurrency posture, reviewer-enforced — see [`../architecture/checklist.md`](../architecture/checklist.md) and [`04-pitfalls.md` "Threading Model"](../architecture/04-pitfalls.md#threading-model--cross-thread-state); the per-session output buffer's three-writer concurrency shipped guarded with output-batching and is a named INV-31 precedent). What remains here are the two bounded engineering items:

### 🟡 Performance: LINQ in hot paths

Becomes meaningful when profiling shows real cost — likely once content volume and population make `LocationSystem`/`CombatSystem` sweeps non-trivial. Nothing measured yet.

### 🟢 World-state threading model (ECS component storage)

The last item left from the retired thread-safety review (the rest became INV-31): live ECS component storage (`ComponentRepository`'s nested `Dictionary`s) is **unguarded**, while per-session command threads and the heartbeat thread both read and mutate live world state concurrently. Ordinary play makes structural changes too: every fight adds and removes `CombatStateComponent`, and kills, pickups, purchases and respawns create, destroy or re-tag entities. In a stress test on 2026-12-23 (8–20 threads starting and ending fights far faster than real players would, plus one thread listing combatants as the tick does), the dictionaries corrupted and nearly every later operation threw. How often this would happen at real play rates is unmeasured.

**Decided 2026-12-23: marshal.** It is slice 2 of the [current focus](plan.md#current-focus) and needs `/advise` first, for the queue's shape and how login, `reload`, persistence flush and output fit on it. The options weighed:

- **Guard:** make `ComponentRepository` internally thread-safe (fine-grained locks or `ConcurrentDictionary`), accepting that logical read-modify-write races (two threads both damaging HP) remain and are handled per-system.
- **Marshal:** funnel all live-world mutation onto a single game-loop/queue (commands enqueue; the heartbeat thread drains), making world state single-writer by construction — the classic MUD model, also the enabler for the deferred live-edit content editor.

Guard was rejected because it leaves two threads free to interleave inside one game action. Until the slice ships, INV-31's "don't widen the exposure" clause holds the line.

**Known instance — reload teardown vs heartbeat respawn** (pre-existing; recorded by spawn-authoring). `reload` runs `DestroyWorldContent` on a session thread while the heartbeat can fire `SpawnSystem.TryRespawn` against the old tracker before `WorldContentReadyEvent` rebuilds it. Mostly closed in-slice: inside the tracker lock a due slot whose room has lost its `RoomComponent` is skipped. What remains — a tick interleaved *between* individual `DestroyEntity` calls (room alive, its mobs already gone) — is closed by this slice. See [Flow 5](../architecture/flows/flow-05-content-reload.md).

### 🔵 Persistence schema versioning (deferred from combat-stat-scale, gap slice 5e)

Saved characters carry no format or scale version, so a breaking change to what a saved number *means* can't be detected at load. Gap slice 5e's ×20 stat rescale is the first such change. It chose a hard break: pre-scale saves are deleted, and one that isn't deleted silently loads at old-scale base stats. That is harmless pre-MVP with no live players, and it follows the slice-2 spawn precedent. **Revisit before the first real players**, or at the next breaking change to persisted meaning. The shape is a version stamp on persisted entities, plus ordered load-time upgraders that convert (or knowingly reset) an older payload. A version check alone isn't enough: it also needs a policy for each old version.

### 🔵 Consolidate the default character stat block (deferred from combat-stat-scale, gap slice 5e)

The default character stats (attributes 10, HP 100 and the other pools, before 5e's ×20) are written out in about nine places:
- `CharacterDefaultsOptions` and both `appsettings` files;
- the `AttributesComponent`/`PoolsComponent` field defaults;
- the `AttributeSystem` no-component fallbacks;
- the unset-stat fallbacks in `MobTemplate.Apply` and `SimCombatantFactory`;
- the `PowerScaling` `byAttunement` fallback;
- `PowerBudgetTunables.Default.ReferenceBaseScores`.

Gap slice 5e re-authors each one in place and adds a parity test, so drift is a red test. Collapsing them into one compiled home was left out to keep 5e a pure units change. **Revisit** when the defaults next change, or when character creation moves to authored content (the `CharacterDefaults` end state in [stat-system.md](../features/character-stats/stat-system.md#configuration)).

## Phase 3+ ideas (not yet a slice)

### 🔵 Crafting & potions (punted out of the MVP, 2026-07-17)

Formerly Phase 3 slice 13 ("Crafting, potions" — content depth on items + inventory). **Deliberately punted out of the MVP scope** when the content-baseline → MVP strategy was set ([`plan.md`](plan.md) Phase 5/6): crafting is content *depth* that doesn't gate the core play loop (explore → fight → progress → trade → die/recover), and its real fan-out (gathering, materials, stacking, recipes, stations — see [`../design/feature-horizon.md`](../design/feature-horizon.md) §9) deserves its own advisor-framed program rather than a single squeezed slice. Potions themselves remain the canonical cheap Spine-C consumer and could ship earlier as a consumables-only slice if healing economy needs them. Re-frame with `/advise` when scheduled — likely during or after Phase 6 (it pairs naturally with loot/salvage and the economy sinks).

### ~~🔵 Heartbeat / TimeSystem~~ — promoted to slice 9-b

Promoted to an active slice and shipped. `IHeartbeatService` + `HeartbeatTickEvent` landed as Phase 3 slice 9-b — see [`done.md`](done.md).

### 🔵 Web / SignalR dual client

If a web client becomes a goal, unify telnet sessions and web sessions behind the existing `ISession` abstraction so handlers don't care about transport. Deferred to the Phase-7 scale-out in [`plan.md`](plan.md). The admin-tooling resolution (in-game commands, not a web UI) makes this strictly optional rather than blocking.

**Update (2026-08).** The client-tier analysis in [`../design/client-tier.md`](../design/client-tier.md) sharpened three things about this item. (1) **The seam is thinner than [`../architecture/08-blazor.md`](../architecture/08-blazor.md) claimed:** `TransportKey` is real, but `IOutputFormatter.Format` returns `string`, so it buys another *text* transport — a rich client needs a structured formatter emitting the typed output messages as JSON, which is additional work either way. (2) **`LoginFlow` is nearly ready:** its only `StreamReader` coupling is a single `ReadLineAsync` call, so an `ILineReader` extraction (~20 LOC) opens the whole login state machine to any transport. (3) **This item is blocked until the [single game loop](#-world-state-threading-model-ecs-component-storage) ships** — a hub invocation mutates the live world from a request thread, which is exactly what INV-31's "don't widen the exposure" clause forbids. That blocker is framework-independent: it applies equally to a Blazor and a React client, which is why the client-tier decision did not depend on resolving it.

### 🔵 "Apply to live" cannot reach a running game server (found by the client-tier analysis, 2026-08)

[`Hedron.Web/Components/Pages/Apply.razor`](../../Hedron.Web/Components/Pages/Apply.razor) documents the limitation in its own callout: the reload runs inside the authoring host's process — a preview/validation world with no heartbeat — so applying authored content to the *actual* running game remains a manual server-side reload or restart. This is the structural cost of the in-process-DI shortcut: because the editor is in-process with *an* engine, it is out-of-process with *the* engine, and there is no transport to point at the game host.

Not a Phase 5 blocker (the authoring workflow tolerates a restart), but it is the editor's headline action failing to do what its name says, and it should be tracked as debt rather than left as a documented limitation. The fix needs a reload trigger exposed on the telnet game host — a genuinely new host shape (the game host gains a web surface) carrying its own auth question, so it warrants `/advise` framing rather than being folded into an authoring slice. The narrow JSON surface in [`completed/authoring-api-surface.md`](completed/authoring-api-surface.md) (shipped) is the client-side half; this item is the server-side half.

### 🔵 Docker deployment (deferred from persistence-reform)

[`../deployment/docker.md`](../deployment/docker.md) is an accepted plan to containerize the game server: a runtime image, `docker-compose.yml`, and named volumes for the database and a content directory. It was meant to ship alongside persistence-reform Stage A, but only the dev/CI `Dockerfile.dev` exists. The config prerequisites (`Persistence:DatabasePath`, `HEDRON_`-prefixed env overrides) shipped with that reform. Pick this up when there's a first real deployment target. Since the [single-world decision](../features/world/world-content.md#content-ownership--one-game-world) the world is an **install artifact**, not a volume: resolved against the Hedron root, copied to the output like `content/help/`, and baked into the image; only the database and reports stay on the data volume. The plan's volume layout needs that rewrite when this is picked up.

### 🔵 Broadcast channel mode (global / newbie chat)

Acknowledged debt from Phase 3 slice 4 ([`../implementation-plans/output-framework.md`](../features/output/output.md)). Slice 4's broadcast expansion ships room-scope-with-audience-filter and system-wide `SendToAllAsync`, but **channel mode** (global/newbie chat membership) is deferred: it requires per-entity channel-membership state that no slice has introduced yet. Lands with whichever later slice introduces channel membership (likely alongside or after account / character creation, slice 5). The `IBroadcastSystem` interface shaped in slice 4 should accommodate a `SendToChannelAsync` addition without breaking the room/system modes.

### 🔵 Command sub-action schema support: promote at the 3rd sub-action verb (trigger recorded by spawn-authoring)

`spawnrule` is the engine's first verb whose argument *arity and types* depend on a sub-action (`add <blueprintId> [count] [delaySeconds] [id]` / `set <ruleId> <field> <value>` / `remove <ruleId>`). The parser has no sub-action schema support, so it declares an optional `SpawnRuleAction` enum token plus four optional string tokens and hand-rolls per-action arity/type checks. Slice 1's `startroom [here]` is a candidate second (a single literal sub-action). **Trigger:** at the **third** verb of this shape, promote sub-action schemas (per-action argument lists, usage lines, help) into the command framework (`CommandArgumentSchema` / `CommandArgumentParser`) and migrate the hand-rolled verbs onto it.

### 🔵 Playtest walker debt (acknowledged at PT-3)

Small items, parked rather than blocking: `BotObservedState` hardcodes the currency id `coin` when it reads the `score` wallet (a world fact in `Core/`, INV-33's spirit; take the currency from content or standards), and a `repeat` with a `kills: N` goal counts every kill by the bot, not only the phase mob. There is also no general interruption framework (ambush, forced teleport): death recovery is one interrupt, nothing else starts a fight today, and a later framework can reuse it and `BotTrail`. Records: [`completed/scripted-bots.md`](completed/scripted-bots.md), [`completed/acceptance-golden.md`](completed/acceptance-golden.md).

### 🔵 Sparse save for the balance standards file (surfaced by the acceptance golden)

`BalanceStandardsStore` reads a partial `standards.yaml` safely: every omitted section takes its compiled default. Its save writes the **full** document, so one edit on the Standards page pins today's weights, ladder, slot units and tolerances in the file. A calibration later adopted into the compiled defaults is then silently ignored by the game world. This starts to matter once `content/world/balance/standards.yaml` exists, holding only `playtestExpectations`. Until it is fixed, edit that file by hand, or trim it after a page save. Proposed fix: save only what differs from the compiled defaults. Decide then how the page shows an inherited value versus one deliberately pinned to the default. **Trigger:** before the next calibration adoption, or the first Standards page save against the game world. Record: [`acceptance-golden`](completed/acceptance-golden.md).

### 🔵 Account-level automation marker for live-server bots (deferred from the playtest program)

Harness worlds are isolated and transport-tagged (`BotSession`, transport `playtest`; every world log line carries a `PlaytestWorld={Label} Seed={Seed}` scope), so nothing today can mistake a bot for a player. When bots ever run against a live server — after the single game loop ships ([above](#-world-state-threading-model-ecs-component-storage)) — accounts carry an automation marker so anti-automation detection (horizon) can tell them apart. Recorded by PT-1 (playtest-world-substrate WP2, Open question 2(a)).

### 🔵 Seed builder-verb ad-hoc id minting through `IRandom` (before PT-4, which is paused)

Builder verbs (`dig`, `mkitem`, `mkmob`, `mkarea`) mint ad-hoc blueprint ids from `Guid.NewGuid()` (`AdhocBlueprintId`, `Room/Area/Item/MobBuilderSystem`), so a world that runs them is not replayable by seed. PT-1's setup verbs mint none and its determinism tests use no builder verb, but PT-4's defect overlays run builder verbs in graded, replayable worlds: route the minting through the `IRandom` seam (INV-26) **before PT-4**. Recorded by PT-1 (playtest-world-substrate WP2).

### 🔵 Output structuring ratchet

The remaining ~170 `PlainMessage` sites convert to `NarrationMessage` subclasses **on touch** — dispatcher refusals, ability-strike prose, arrival/departure, ascension, admin/builder output, `consider`'s refusals. PT-1 converted the bot-critical set (combat, death, progression, currency award, shop transactions/listing, item/equipment narration, `consider`'s label, and 27 command refusals). Rule and conversion recipe: [`output.md`](../features/output/output.md#surfaces) (keep `Text`, add typed facts, keep the audience; telnet parity is by construction). Includes the `RefusalKind` → namespaced-code evolution once its trigger fires (same section). Recorded by PT-1 (playtest-world-substrate WP3).

### 🔵 Seed shop tills on non-boot spawn (acknowledged debt from spawn-authoring)

`ShopkeeperSpawnHandler` seeds the till only on `WorldContentReadyEvent`, so a shopkeeper spawned by `SpawnSystem` outside it starts with an empty till (base stock self-heals via `ShopRestockTickHandler`/`PlanRestock`). That covers a heartbeat respawn of a killed, targetable shopkeeper, and `SyncRoom` via `spawnrule add` or a count increase on a shop mob's rule. Heartbeat path unreachable while shopkeepers are `untargetable` (Phase 5 hub, R3); admin path reachable, and `reload` restores the till. Needs a spawn-completion seam: `SpawnSystem` returns spawned ids but may not publish (INV-5), so either an Initiator-side notification (`spawnrule`/`mk*` can call `IShopSystem.SeedTill` on returned ids) or a heartbeat-side seeding path. Surfaced by spawn-authoring (Phase 5 slice 2).

### 🔵 Command-arg log redaction (acknowledged debt from slice 3)

`CommandExecutedEvent.ArgsSummary` ([`../implementation-plans/command-framework.md`](../features/commands/commands.md)) logs parsed args in plaintext. Slice 3 ships with no redaction — acceptable only because the sole free-text verb is `say` and the logger is local. **Prerequisite for any retained/forwarded log sink.** Proposed fix: a per-command `[NoLogArgs]` / `RedactArgs` declaration the dispatcher honors before building `ArgsSummary`. Lands with whichever slice first adds a non-local logging sink, an auth-bearing verb (`password`, account linking), or `tell`/private channels — whichever comes first.

### 🔵 CommandPipeline middleware refactor (deferred smell from slice 3)

`CommandDispatcher` carries five injected dependencies and owns authorization, parsing, output, event publication, and exception trapping (spec-mode review smell S1). A middleware/pipeline chain would isolate these concerns. Deferred from slice 3 to avoid ballooning the 12-command refactor. Revisit when a sixth concern would be added to the dispatcher, or if testing the dispatcher becomes painful.

### 🔵 Combat action-economy & command queue (acknowledged debt from slice 11-b)

*Slice 6 of the [current focus](plan.md#current-focus), framed by [Tier 0 progression](../implementation-plans/tier-0-progression.md).*

Slice 11-b ([`../implementation-plans/ability-invocation.md`](../features/abilities/abilities.md)) lets an offensive ability fire immediately (cooldown-gated) — so an actor already in combat gets the ability strike **plus** the heartbeat auto-attack in the same ~2s tick (no one-ability-per-round metering). Intentional and bounded for 11-b's "minimal combat touch." The full action economy — a per-actor combat command **queue** (max ~10, with a `clear` verb), one-combat-ability-per-round, immediate-first-then-metered, cooldown-blocks-queue, plus the Speed-attribute / Action-Points scaling that paves the way to an optional real-time combat mode — is its own follow-up use-case (gameplay-model combat depth). Lands when combat depth is scheduled.

### 🔵 Combat depth — resolution & reactions (follow-up to slice 11-b)

*Slice 6 of the [current focus](plan.md#current-focus), framed by [Tier 0 progression](../implementation-plans/tier-0-progression.md).*

The combat-flavored ability mechanics 11-b deliberately deferred: **hit/miss/partial-success** resolution, distinct **offensive vs defensive ratings**, and **triggered** abilities (dodge/parry/riposte) wired into the round with a stat-scaled trigger chance. 11-b ships only a defense-mitigated landed strike (no to-hit roll) and carries the `Triggered` activation mode as data-not-wired. Lands as one or two combat-depth use-cases after the ability cluster.

### 🔵 Configurable / richer resource regeneration (deferred from slice 11-c)

Slice 11-c ([`../implementation-plans/resource-regeneration.md`](../features/character-stats/character-stats.md)) ships flat, **hardcoded** out-of-combat regeneration (idle 1/pool/3-ticks; resting ~3×) so ability resource costs are recoverable. Surfacing the rates as configuration — and the richer model (per-area/terrain rates, stat-derived regen, food/effect interaction, a "fully rested" notification) — is a dedicated regeneration use-case that depends on a more robust configuration model (a separate backlog concern). Until then the constants live isolated in `RegenerationSystem` for a cheap later promotion.

### 🔵 Tabular output helper — defer until third consumer

Acknowledged debt from the admin-area-authoring slice ([`completed/admin-area-authoring.md`](completed/admin-area-authoring.md)). `ListEntitiesCommand` (the admin `listents` verb) hand-rolls `StringBuilder`-based tabular output (header + rows, 15-char description truncation). Two admin commands now share this pattern (`AreaCommand` produces a similar structured listing; `ListEntitiesCommand` is the second). At the third consumer, extract a shared `TableBuilder` or `ColumnFormatter` helper (INV-19: ≥3-consumer threshold). Until then the inline implementation is intentional.

### 🔵 Atomic multi-file content cascade (acknowledged debt from content-reference-integrity slice)

The content-editor reference-integrity slice ([`completed/content-editor-integrity.md`](completed/content-editor-integrity.md)) ships **best-effort** cascade-clear on delete: deleting a referenced definition rewrites every referrer's YAML, then deletes the target file, each write atomic on its own (tmp → rename) but the *set* not transactional. If a rewrite mid-cascade fails (disk error, permissions), earlier rewrites have already landed — leaving a partially-cascaded state. Acceptable for v1: the operation is offline, single-author, loopback-only, and the integrity/health page surfaces any resulting broken link on the next sweep. The full fix — a transactional cascade (stage all edits, commit-or-rollback the set) — lands if/when the editor gains multi-author/concurrent use or the content set grows large enough that a partial cascade is hard to recover by hand.

**Update (blueprint-id-editing).** The blueprint-id rename cascade (`RenameAsync`, [`completed/blueprint-id-editing.md`](completed/blueprint-id-editing.md)) shares this **exact** best-effort posture — it cascade-*rewrites* `oldId → newId` across referrers (the same traversal delete uses, generalized so clear = rewrite-to-empty), writes the new-id file, then deletes the old, none of it transactional. Covered by the same transactional-cascade fix; no separate work.

### 🔵 Server's `appsettings*.json` collide in referencing projects' output (found by dev-world-foundation review)

`Server.csproj` marks `appsettings.json` as `Content` with `CopyToOutputDirectory`, so it flows into every project that references `Server` (`Hedron.Web`, `Hedron.Tests`) and collide with that project's own same-named files in `bin/`. Harmless under `dotnet run` (Web reads its JSON from its content root, the project folder), but `dotnet publish` of `Hedron.Web` can hit NETSDK1152, and a Web host launched with `bin/` as its working directory could load Server's settings. (A second instance, the dev-world launch profile, was deleted by the single-game-world slice.) Fix when publishing `Hedron.Web` is next touched: stop the files flowing transitively (e.g. a `Link`/`CopyToOutputDirectory` scoped to the Server project, or exclude them in the referencing projects).

### 🔵 `reload` skips registry validation, so malformed area affinities pass it (found by the area-designation spec review, 2026-10-31)

`IContentValidator.ValidateRegistry` runs only from `RegistryValidationBootstrap` at host start; `reload` never calls it. `reload` stages content and fails fast on shape errors, which the deserializers throw. But area-affinity normalization (weights must be empty or sum to 100) is a `ValidateRegistry` **error**, not a deserializer shape check. So a hand-edited bad affinity map stops a restart but is accepted by `reload`.

The same boot-only scope applies to `ValidateRegistry`'s **warnings**: room-coordinate collisions, unknown spawn-rule blueprints, and area-designation's out-of-designation findings ([`completed/area-designation.md`](completed/area-designation.md#decisions)). After a `reload` they appear only on the Integrity page and the `area` verb.

Acceptable for now: affinities have no consumer yet ([area-model](../features/world/area-model.md)), and area-designation does not widen the gap. Its malformed designations fail fast in the deserializer on `reload` too.

**Fix**, choose one:
- move affinity normalization into `AreaTemplateDeserializer` as a shape error (the room spawn-rule precedent); or
- have `reload` run `ValidateRegistry` on the staged registry before the swap, and refuse on errors. Printing its warnings would change all of its warning categories at once.

Do it when area auras give affinities a consumer, or when `reload`'s validation is next touched.

**Update (help-topics, 2026-10-31).** Help topics now validate on every boot **and** every reload, through their content reload participant ([world-content](../features/world/world-content.md#content-reload-participants)). That does not fire this entry's "validation next touched" trigger: participants run *after* the swap and only report — they cannot refuse a reload — so running `ValidateRegistry` against the *staged* registry (which can refuse) is still a separate change. Area affinities and `ValidateRegistry`'s warnings remain boot-only.

### 🔵 Cross-process content-cache coherence (acknowledged debt from authoring-editor-repair)

`ContentDefinitionCatalog` now serves reads from an in-memory index that **every catalog mutator invalidates**. That makes the editor coherent with its own writes, but the catalog is *not* the only writer of content YAML: the `generate` CLI runs in a separate process against the same directory ([Flow 29](../features/admin-authoring/content-tooling.md) leg A), and the game host's `mk*`/`set*`/`dig` verbs write through the `I*ContentWriter` family directly. Neither invalidates a running editor host's index, so a long-lived editor can serve a stale listing after an out-of-process write.

Mitigation shipped in the slice: the content browser's **Refresh from disk** action calls `IContentDefinitionCatalog.Invalidate()`. The real fix is a `FileSystemWatcher` on the content directory (debounced, invalidating on any change), which carries its own INV-31 posture — the watcher fires on a threadpool thread and would become a second writer of the index. Deliberately out of scope while authoring is single-author and offline; lands when either the editor host is long-running alongside an active game host, or an author is bitten by the staleness in practice.

### 🔵 Editor form-shell component (acknowledged debt from authoring-editor-repair)

Keyboard-first authoring (autofocus, Enter-to-save, Esc-to-cancel) is implemented **ad hoc in each of the four content editors** — `AreaEditor`, `RoomEditor`, `ItemEditor`, `MobEditor` each carry their own `OnFormKeyDown` + `_focusPending` pair, as does the "Save & create next" button wiring. That is four copies of the same shell — **past INV-19's "repeating a hand-rolled pattern ≥3 times" trigger**, answered here as acknowledged debt rather than extracted, because the client-tier gate ([`../design/client-tier.md`](../design/client-tier.md)) could moot a Blazor-specific form shell entirely. (An earlier draft of this entry claimed the bar was "≥3 *distinct* patterns" and that four instances of one pattern therefore did not reach it. That is wrong — the checklist wins, and distinctness is not part of the rule.) **Extract a shared form-shell component at a fifth editor, or as soon as the gate resolves toward Blazor** (`Hedron.Web/Components/Shared/`) — owning focus, the keyboard contract, and the save/save-next/cancel action row, with each editor supplying its fields. A React port would build its own shell, which is the whole reason to wait.

### 🔵 Widen the authoring JSON API to rooms, areas and items (deferred from content-writing-skill, 2026-12-16)

**What exists.** The loopback authoring API ([authoring-api-surface](completed/authoring-api-surface.md)) writes only **mobs**. It was deliberately narrow, serving one consumer, the client-tier bakeoff page. Areas and rooms are read-only listings, and items have no route.

**Why it's wanted.** The content-writing skill (`.claude/skills/write-world-prose/`) has to apply batches of approved prose (names, descriptions, keywords) across all four kinds. For now it drives the builder verbs over telnet. That works, and it honours D19 and INV-21. But it is one command per field, and it needs an admin session that teleports into each room.

**The proposed widening.** The seam is already generic, so each kind needs only:
- a `*DefinitionDto` and an `IContentDefinitionMapper<TDto>`;
- a `MapWritableKind<TDto>` call;
- OpenAPI regeneration and integration tests in the per-test temp content directory.

No new authoring rule is needed, since the catalog keeps validation and YAML shape.

**Caveat.** The API writes YAML on the web host's catalog only. The live Server still applies the change on `reload` (see "Apply to live" above).

**Trigger.** Pick this up when the telnet apply driver becomes real friction (a large re-theme or generation batch), or when a [React island](../design/client-tier.md#react-islands) needs these routes. The [client-tier decision](../design/client-tier.md) kept the editor on Blazor, so the bakeoff that used the mob routes will not run.

### 🔵 CI prose guard over the game world (deferred from content-writing-skill, 2026-12-16)

**What exists.** The [world prose standard](../design/world-prose-standards.md) (hard rules H1–H8 and the [onboarding exemption](../design/world-prose-standards.md#onboarding-exemption)) is enforced only by the [`write-world-prose`](../../.claude/skills/write-world-prose/SKILL.md) skill's self-check before it presents a draft. The maintainer deferred a CI guard on 2026-12-16. Prose edited by hand in the editor or with the builder verbs is never checked.

**What the guard would check.** The mechanically checkable subset, as a `content/world` fixture test alongside `GameWorldConformanceTests`:
- room description word ceilings, per class, read from each area brief's front matter (normal, `important`, `onboarding`);
- banned phrases, such as "you feel" and "you see";
- ASCII art and symbol runs;
- room names that are duplicated within an area, or longer than four words;
- prose that names a compass direction the room has no exit for. Exempt bearing and landmark phrases
  that offer no way out ("bent east by years of wind", "a ridge in the east"); the re-themed world
  has both (`room.east_fields.northeast`, `room.greywood.far_edge`), so a naive direction match would flag them;
- the banned-phrase list, skipping preserved onboarding verb hints (the standard's exemption).

Voicing and show-don't-tell stay a matter for review.

**Shaped for this.** The area briefs carry their `important` and `onboarding` room lists as YAML front matter precisely so that this guard can read them.

**Trigger.** Pick this up once the first re-theme lands and drift shows up in practice, or when a second author (or bulk generation) starts writing prose outside the skill.

### 🔵 Live-world / persistent blueprint-id rename (deferred from blueprint-id-editing)

The blueprint-id-editing slice ([`completed/blueprint-id-editing.md`](completed/blueprint-id-editing.md)) ships **YAML-only** rename in the offline editor: it rewrites every YAML reference to the old id, and the live world adopts the new ids on the next `reload`. References that live **outside** YAML are deliberately **warned, not rewritten** — `LocationComponent.RoomBlueprintId` (persistent player/item state, SQLite) and `World:StartingRoomBlueprintId` (`appsettings.json`). A player saved in a renamed room falls back to the starting room via `CharacterHydrationHandler`'s existing unresolvable-`RoomBlueprintId` recovery; the config must be hand-updated. This matches the editor's YAML-only posture (INV-22/23) and delete's existing behavior.

The deferred work is a rename that reaches **beyond YAML**: rewriting the saved ids in SQLite (`LocationComponent.RoomBlueprintId`, `RespawnComponent.RoomBlueprintId` and `BlueprintComponent.BlueprintId`) on persistent entities, re-keying the live `TemplateRegistry`, and/or a telnet `rename` command that mutates the running world so a rename lands without a `reload` and without orphaning parked players. It crosses INV-22/23 and the editor's YAML-only boundary, needs its own persistence + concurrency design (it mutates the persistent-entity domain and would add a new live-world writer — relates to the [world-state threading-model decision](#-world-state-threading-model-ecs-component-storage) above), and pairs naturally with the [live / instant-preview editing](#-full-featured-content-editor-transition-from-command-driven-authoring) deferral. Lands when live-world rename (or a config-aware rename) is an actual need rather than a `reload`-tolerable inconvenience.

### 🔵 Player-facing message catalog (configurable phrasing)

From the output standard ([`../design/output-standards.md`](../design/output-standards.md#message-catalog--configurable-phrasing), decided 2026-12-12). Highly repeatable player-facing phrasing — the lexicon (refusals, argument prompts, parse errors) and the combat damage-verb scale — moves out of call sites into one keyed catalog: defaults ship with the binaries (the `content/help/` precedent), the game world overrides any key, tokens and damage bands are validated at load, and an author can inspect each key's effective value and origin (INV-18). **Trigger:** the first slice that needs a configurable phrasing — expected to be the damage-verb scale (D4) — builds it; PT-1's `RefusalKind` is the natural key for refusals. Until then, keep each lexicon meaning in one place in code rather than repeating the literal.

### 🔵 Locale enhancements

Deferred from slice 5a (bare-bones content spawning). Remaining capabilities:

- **Coordinate system** — a `CoordinateComponent` (`int X, int Y, int Z`) on room entities, enabling map generation and cardinal distance queries. The **authoring-side half** (optional `X/Y/Z` on `RoomTemplate` YAML) lands with the visual grid area editor ([`completed/world-editor-grid.md`](completed/world-editor-grid.md)); this item retains the runtime component (reading that same YAML field), cardinal-distance queries, and any exit↔coordinate consistency *enforcement* (the editor treats coordinates as advisory layout).
- **Area-level properties enforcement** — PvP flag, respawn rate, ambient lighting — present on `AreaComponent` but not yet enforced by any slice.

(Room-to-area membership — `RoomComponent.AreaEntityId`, `IAreaSystem`, `setarea`/`area` commands, aspect-affinity YAML, and `RegistryValidationBootstrap` area sweep — landed in the area-model WP-2 slice.)

### 🔵 Multi-area world-view grid editor (deferred from world-editor-grid)

The visual grid area editor ([`completed/world-editor-grid.md`](completed/world-editor-grid.md)) is deliberately scoped to one area at a time, with each area its own local coordinate space. A cross-area "world view" — rendering multiple areas on one map with inter-area exits — needs the runtime coordinate system (above) plus an overworld/locale design decision (per-area origin offsets or a shared world space; see [feature-horizon §1](../design/feature-horizon.md)). Per-area local coordinates compose with a future per-area origin offset, so the deferral forecloses nothing. Revisit when overworld/wilderness travel or the world map is scheduled.

### ✅ Equipment slot expansion — shipped (wearable-equipment-expansion)

Resolved. The wearable-equipment-expansion slice added 9 `WornSlot` values — `Legs`, `Hands`, `Arms`, `Waist`, `Neck`, `Finger`, `Finger2`, `Wrist`, `Wrist2` (doubled rings/wrists are distinct enum values; no model change) — alongside the worn-gear stat-contribution seam. Further slots remain a pure enum + YAML extension if content ever needs them.

### 🔵 In-game item-definition inspector (`defs item` / `iteminfo`)

`DefsCommand` inspects only the registry families (aspect/ability/effect/score); items are `TemplateRegistry` templates with no telnet read-back of authored fields (`StatBonuses`, `WornSlots`, `DamageBonus` before it). Today an item's authored bonuses are inspected via the Blazor content editor + the `setitem` confirmation echo. A dedicated in-game inspector — either a `defs item <blueprintId>` family or an `iteminfo` admin command dumping `ItemDataComponent`/`ItemTemplate` fields — is a small, self-contained follow-up. Surfaced during wearable-equipment-expansion (the parity bar was the Blazor editor, which the slice updated to the new `StatBonuses` rows). Revisit when builders need at-the-keyboard item inspection without the web editor.

### 🔵 Subtype-based argument matching ("get sword" = any sword)

Deferred from slice 6 (`items-and-inventory.md`). `ItemType` enum lands as data on `ItemDataComponent` in slice 6, but no special matching behavior uses it. A future `ItemTypeArgumentResolver` could resolve `"sword"` → all entities of `ItemType.Weapon` with keyword "sword". Requires clarifying whether sub-type matching is a command-level concern (different resolvers per command) or a global upgrade to `IArgumentResolver`. Revisit when content needs it or when the keyword-matching miss rate in play-testing becomes notable.

**Update (ordinal-targeting, 2026-12-16).** The [ordinal-targeting](completed/ordinal-targeting.md) slice (shipped 2026-12-17) answered the "where" question: entity targets are a parsed `TargetSpec` resolved by one shared `OrdinalSelector` over per-domain ordered views, and entity `IArgumentResolver`s retire. Subtype matching lands as an alternative match predicate inside that selector, not as a new resolver or targeting path.

### 🔵 Container targeting grammar — `put X in Y`, `get X from Y` (shaped for later by ordinal-targeting, 2026-12-16)

**What exists after ordinal-targeting.** Every entity target is a `TargetSpec` (ordinal + keyword) that a command resolves through its domain's ordered, observer-scoped view ([plan](completed/ordinal-targeting.md)). A command with several targets resolves them one after another in its own code, so `put 2.sword in 3.bag` needs no parser machinery: find the sword in inventory, find the bag in inventory or room, then apply eligibility.

**What's deferred.**
- **Literal words in the grammar** (`in`, `from`, `into`): the parser has no literal-token argument kind today.
- **Dependent scopes.** In `get 2.sword from 3.bag` the sword's scope is the *contents of the chosen bag*, so the bag resolves first even though it's typed last. Under the shaped design, that's ordinary command sequencing plus a container-contents view (a held collection, so list order).
- The container feature itself (holding, locking, nesting, weight): [feature horizon — containers in the world](../design/feature-horizon.md).

**Trigger.** The containers slice, or the first command that needs two entity targets joined by a word.

### 🔵 `all.x` and quantity targeting (shaped for later by ordinal-targeting, 2026-12-16)

`get all.sword`, `drop all`, `get 3*arrow` (or `get 3 arrow`) act on several matches at once. Ordinal-targeting deliberately parses only `N.keyword` and the bare keyword; its `TargetSpec` record leaves room for an `All` flag and a count, so adding them changes the grammar and the commands that opt in, not the call sites. Open design points for that slice: which verbs accept multi-targets (get/drop/put yes, kill/wear likely no), how a multi-target action narrates (one line per item vs. one summary line, under [output-standards](../design/output-standards.md)), and how eligibility refusals combine (skip the ineligible and report, or refuse the whole action). The `CommandArgumentKind.Quantified` stub ([command-framework](../features/commands/command-framework.md#argument-schema)) is the likely home for the quantity half. **Trigger:** stackable consumables or ammunition, or player feedback that single-item `get`/`drop` is tedious.

### 🔵 Perception rules — hiding, stealth, darkness, invisibility (shaped for later by ordinal-targeting, 2026-12-16)

**What exists after ordinal-targeting.** Every listing and every target lookup reads an **observer-scoped** view that passes each entity through one `CanPerceive(observer, entity)` check, which returns true for everything. An entity the observer can't perceive is absent from their listing **and** takes no ordinal, so `2.rat` never reaches, or leaks, a hidden rat ([plan design notes](completed/ordinal-targeting.md)).

**The deferred work.** Real perception rules enter that check as **contributors pulled on read** (INV-24 shape), never as flags materialized on the view: hidden/sneaking mobs and players, unlit rooms without a light source, invisibility and detect-invisible effects, secret exits. Siblings on the [feature horizon](../design/feature-horizon.md): darkness and light, movement modes (sneak), hidden secrets.

**Constraint already recorded.** Perception is **state, not a per-view roll**. A skill check (search, notice) sets lasting "has noticed X" state; it must not re-roll on each `look` or command, or the line a player read and the entity an ordinal hits could differ between two commands. Eligibility (immunity, untargetable) is a separate, per-command rule and never belongs in this check.

**Trigger.** The first stealth, darkness or invisibility feature.

### 🔵 Playtest walker: ordinal targeting for item phases (deferred from ordinal-targeting, 2026-12-17)

**What exists after ordinal-targeting.** The acceptance walker ([`playtest-run.md`](../features/playtest/playtest-run.md#acceptance-walker)) reaches its probed **mob** when a keyword is shared: it steps `consider 1.kw`, `2.kw`, … until the `ConsiderNarrationMessage` names the mob, then types `kill N.kw` ([plan](completed/ordinal-targeting.md), resolved decision 5).

**The gap.** Its item phases (`collect`, `sell`, `buy`, `wear`) still type the bare first keyword. When an item keyword is shared, in the room, the inventory or the shop list, they act on the **first** match, which may not be the probed item. A miss isn't silent: the pickup, sale or wear narration names the wrong item, and the phase's success check, which keys on names, doesn't pass.

**Why deferred.** Items have no read-only, typed probe as cheap as `consider`. The candidates each cost something:
- a pickup retry: `get N.kw`, drop a wrong pickup, repeat until the `pickedUp` narration names the probed item (mutates the world, `collect` only);
- typing the `look N.kw` readout so the walker can branch on it (INV-32), then probing with `look`;
- counting from the stacked inventory or shop rows, which now carry `count` in the agent JSON. This works only when the keyword appears in the names.

**Trigger.** A playtest scenario, PT-3's or B3's, hits a shared item keyword in a walker item phase, or the re-theme (content-writing WP3) gives a scenario item a keyword that another co-located item shares.

### 🔵 Multi-step command prompts (player config half shipped)

Deferred from slice 7 design notes. Two related capabilities were listed here:
- **State-machine prompts** — *still open*. A command can have confirmation steps (e.g. "You are already wearing X. Replace it? [yes/no]"). Requires per-session prompt state beyond what the current I/O loop supports. Revisit when the number of "are you sure?" flows justifies the infrastructure cost.
- ~~**Player config**~~ — **shipped in slice prog-6.** `PlayerConfigurationComponent` + `PreferenceId`/`PreferenceRegistry` + `IPreferenceSystem` + the `config` (alias `toggle`) verb landed as the `Core/Modules/Preferences/` module. Booleans only for now; non-boolean preferences and the prompt-template field fold into the same component when a slice needs them. See [`../features/preferences/preference-system.md`](../features/preferences/preference-system.md).

### ~~🟢 `IOptions<T>` sweep — typed config options across Core~~ — completed

Surfaced during slice 10 architecture review. Every configuration block with multiple consumers in `Core/` should be bound via a typed options class + `services.Configure<T>(configuration.GetSection("X"))` rather than via raw `IConfiguration["X:Key"]` reads scattered across constructors. Raw reads have no IDE navigation, no compile-time safety, and duplicate default values across files.

**Known sites** (as of slice 10):

| Config section | Files using raw reads | Typed class exists? |
|---|---|---|
| `Death:` | `DeathSystem`, `DeathTickHandler`, `AttributeSystem` | ✅ `DeathOptions` — **wired in slice 10**; `AttributeSystem` cross-module dependency flagged below |
| `World:` | `WorldContentLoader`, `RoomContentWriter`, `ItemContentWriter`, `MobContentWriter` | ✅ `WorldOptions` — **wired; raw reads replaced** |
| `Persistence:` | `PersistenceSystem`, `PersistenceFlushTimer` | ✅ `PersistenceOptions` — **wired; raw reads replaced** |
| `CharacterDefaults:` | `AccountSystem` | ✅ `CharacterDefaultsOptions` — **wired; raw reads replaced** |

**Env-var override for data paths.** `Program.cs` registers the `HEDRON_` environment variable prefix via `cfg.AddEnvironmentVariables("HEDRON_")`. To point all worktrees at a machine-local world outside the git tree set these env vars (using `__` as the section separator on Windows):
```
HEDRON_World__ContentDirectory=C:\Users\dmbye\hedron-world\content\
HEDRON_Persistence__DatabasePath=C:\Users\dmbye\hedron-world\hedron.db
```

**Remaining follow-up: `AttributeSystem` cross-module dependency.** `AttributeSystem` still injects `IOptions<DeathOptions>` to read the HP-floor clamp — a cross-module dependency (`Attributes` → `Death`). Two options remain:
- **(a)** Move `HpFloor` to an `AttributeOptions` class so `AttributeSystem` owns its floor config independently. Requires adding `Attributes:HpFloor` to `appsettings.json` and keeping it in sync with `Death:HpFloor`.
- **(b)** Remove the floor clamp from `AttributeSystem` entirely (`SetCurrentHp` clamps to `[0, MaxHp]`) and have `DeathSystem.OnHpChanged` enforce the floor. Requires updating `DeathTickHandler` (which re-reads HP after the `SetCurrentHp` clamp) and the `AttributeSystem` tests that cover the HpFloor clamp invariant.

Option (b) is the cleaner layer but touches the death pipeline. Not yet resolved.

### 🟢 Persistence save-on-change cleanup + manual `save`/`quit` commands

Follow-up from the death-and-respawn slice (slice 10), where INV-22 was reworded to name **three** permitted `SaveEntityAsync` boundary categories — construction, admin boundary, session-end. Two cleanup items and two new commands remain:

**Cleanup — migrate stray runtime saves to the flush.**
- `WearCommand` and `RemoveCommand` (`Core/Modules/Items/Commands/`, lines ~90/~80) call `SaveEntityAsync` after an equip/unequip. Equipment changes are ordinary runtime inventory mutations and do **not** warrant an immediate save — drop these calls and let the periodic flush cover them.
- Audit `CharacterHydrationHandler` (`Core/Modules/Account/Handlers/`, ~line 70), which calls `SaveEntityAsync` in its startup error-recovery path (unresolvable `RoomBlueprintId` → reset to starting room → persist the correction). Decide whether this is a legitimate startup/hydration boundary (if so, name it as a fourth INV-22 category) or should be restructured. It is currently the one `SaveEntityAsync` site that does not fit the three named categories.

**New `save` command (admin).** An admin-gated command that forces an immediate persistence write, with arguments selecting scope: a specific player and/or the world. Player save → `SaveEntityAsync(playerEntityId)` (admin boundary save, paired with an audit event). "World" save → a full flush (`FlushAllAsync`) and/or YAML write of authored content (exact scope to be designed). Admin-gated; audited.

**New `quit` command (player).** A player command that force-saves the player (session-end boundary save) and then disconnects gracefully. Today a raw disconnect is already force-saved by `PlayerSessionHandler`; `quit` makes the player-initiated graceful exit explicit. **Cross-ref:** when this lands it should be flagged `UsableWhileIncapacitated = true` so an incapacitated/dying player can still quit — the death-and-respawn slice ([`../implementation-plans/death-and-respawn.md`](../features/combat/combat.md)) deliberately omitted `quit` from its allowlist because no `quit` command existed yet.

### 🔵 Mob death / respawn approach (INV-21)

When mob combat death lands (slice 9+), the death/respawn slice must decide:

- **Reset in place:** HP restored on the same entity; `BlueprintComponent` is never touched. Simple; entity ID is reused, so save-file references to the dead entity slot survive.
- **Destroy and re-seed:** The dead entity is destroyed; a new entity is spawned from the `MobTemplate`. `BlueprintComponent` is **not** explicitly cleared before `DestroyEntity` — INV-21 says `BlueprintComponent` is preserved as an origin record and must **not** be cleared on mob death or item pickup; it disappears naturally when the entity is destroyed. Spawn-slot vacancy is tracked by `SpawnSystem` via domain events (`MobDiedEvent`), not by checking `BlueprintComponent` on live entities.

The chosen approach must be called out explicitly in the death/respawn use-case doc's Design Notes.

### 🟢 EffectsComponent persistence — RESOLVED (single list, lifetime-filtered) → slice 9-e

**Decision (2026-05-30).** One `EffectsComponent` with a **single `List<Effect>`** of standalone effects — no `Persistent`/`Transient` component split, and no two-list split. Persistence is **lifetime-filtered**: the component is `[Persistent]`, and a `[JsonConverter]` on it writes only entries whose `Lifetime == UntilRemoved`. `System.Text.Json` (already used by `ComponentSerializer`) honors the attribute natively — **no new persistence infrastructure**. Source-bound effects (`WhileEquipped`/`WhileKnown`/`WhilePresent`) are not stored at all — derived on read from their persisted source. Rationale: two near-identical components were duplication; `Lifetime` is already the single source of truth for what survives a save. Design in [`../design/gameplay-model.md`](../design/gameplay-model.md) Spine C; built in slice 9-e ([`../implementation-plans/effect-substrate.md`](../features/effects/effects.md)).

**Reference-sweep when 9-e lands.** These docs use the old two-component names as examples/stubs and must reconcile to the single `EffectsComponent` (already updated with the decision: the model, `02-ecs.md`, `components-planned.md`, and `.claude/skills/add-archetype/SKILL.md`): `architecture/06-persistence.md` (excluded-component example), `architecture/flows/flow-04-persistence-flush-cycle.md`, `reference/archetypes.md` (Weapon/Armor optional component), `implementation-plans/persistence-substrate.md` (example).

### 🔵 General mob loot table — weighted item + currency drops (Spine D, deferred from currency-foundation)

The currency-foundation slice ([`../features/economy/currency-loot-system.md`](../features/economy/currency-loot-system.md)) ships an **opt-in `CurrencyLootComponent`** — a configurable currency range rolled and auto-awarded to the killer on `MobDiedEvent`. That is a deliberately **narrow instance** of the general **Mob loadouts & loot tables** feature (gameplay-model Spine D; [`../design/feature-horizon.md`](../design/feature-horizon.md) §6): weighted drop tables that roll **items** (with rarity/affixes via the Scaling spine) *and* currency, optionally scaled by mob rarity, optionally landing on a corpse/pile rather than auto-awarded.

The deferred work is the general `LootComponent` + `ILootSystem` (weighted tables, item generation, rarity scaling) and the corpse/pile-and-pickup path it implies. The currency-foundation seam is shaped to keep this **additive, not a rewrite**: its `CurrencyLootHandler` subscribes to `MobDiedEvent` and deposits via the shared `IWalletSystem`, so a future general `LootHandler` slots in as a peer/superset on the same event, with currency loot becoming one contributor to the table. Lands when item drops + the Scaling/rarity spine (slice queue / Spine D) are scheduled; premature before items roll affixes and corpses exist.

### 🔵 Multi-currency item value (deferred from item-value, slice 12a)

`ItemDataComponent.Value` ships as a single base-unit `long` denominated in the launch currency (**Coin**). Items priced in a non-Coin family (faction marks, an Astral currency) need the field to carry a `CurrencyId`. The field is shaped to grow — a later migration adds the currency key **without moving the value off `ItemDataComponent`** or changing the compute-on-read price derivation. Premature while Coin is the sole trade currency; revisit when a second tradeable currency family or a non-Coin vendor is real. See [`completed/item-value.md`](completed/item-value.md) and the [items feature](../features/items/items.md).

### 🔵 Category-granular effect immunity (deferred from mob-protection, slice 12b)

`ProtectionComponent.EffectImmune` is an all-or-nothing axis: an effect-immune entity rejects **every** effect, beneficial or harmful. Selective immunity (immune to curses only, vulnerable to blessings, etc.) aligns with the effect system's "immunity keys off `Category`" note ([`../features/effects/effect-system.md`](../features/effects/effect-system.md)). The two-axis `[Flags]` model is shaped to extend — a per-`EffectCategory` mask replaces the single bool without changing the gate sites (`IEffectSystem.Apply`, the combat check). Lands when content needs an entity protected from a *subset* of effect categories. See [`completed/mob-protection.md`](completed/mob-protection.md) and the [mobs feature](../features/mobs/mobs.md#protection-invulnerability--immunity).

### 🔵 Per-shop pricing overrides (deferred from shopping, slice 12c)

The sell / buy-back price ratio ships as an app-wide `ShopOptions` value — every shop applies the same spread over an item's `Value`. A per-shop override (a luxury vendor that pays less, a black-market fence that pays more) is an optional field on `ShopComponent` the price calc prefers over the global default. Deferred to keep the shopping slice's config surface flat; `ShopComponent` is shaped to carry the override unused. Revisit when shops need to differ economically. See [`../features/economy/shop-system.md`](../features/economy/shop-system.md) and [`completed/shopping.md`](completed/shopping.md).

### ✅ Balance & tuning surface + reference doc — shipped (Progression & Balance program, closed by `prog-5`)

As the gameplay-model spines land (effect Power-scaling, ability costs, rarity/scaling budgets, progression XP curves, character defaults), each introduces tunable numbers — [`../architecture/05-configuration.md`](../architecture/05-configuration.md) **Category 3 (System Math / Balance)**. Today these live as co-located `*Constants` per the config strategy (and `CharacterDefaults`, slice 9-d, is the first set surfaced as settings under the OD-2 promotion trigger). Worth describing as a standalone concern because the knobs accumulate across systems:

- **Reference doc** — a balance catalog (likely `reference/balance.md` or under `design/`) listing every tunable knob, its owning system, current value, and design rationale, so tuning is coherent rather than archaeology across a dozen constant classes.
- **Promotion tracking (OD-2)** — when designer iteration without recompile is needed for a subset, promote those constants to an authored content definition (Category 2), editable by the future content editor.

Not a runtime "module" — balance math stays co-located with its owning system (Category 3); this item is the *documentation + promotion discipline* around it. Becomes worthwhile once 2–3 spines (effects, abilities, scaling) have introduced enough knobs to justify the catalog — likely around slices 11–13.

**Resolved (2026-07-17).** Fulfilled by slice `prog-5` ([`completed/balance-doc-layer.md`](completed/balance-doc-layer.md)): the balance catalog shipped at [`../design/balance.md`](../design/balance.md) (every tunable knob by home, observability surfaces, the maintenance contract) with the `balance-tuning` skill as the operational how-to. The OD-2 promotion-tracking discipline is the catalog's maintenance contract; a planned `run-simulation` skill was deliberately dropped (sim runs are a designer/admin surface — the dev-loop case is a `balance-tuning` recipe).

### 🔵 Simulation harness → real mob-AI adapter (deferred from the progression-and-balance program)

The balance-simulator program's **sim-2 simulation engine** (`Core/Modules/Simulation/`, shipped) drives each actor's per-round choice through a **combatant-policy seam** (`ISimCombatantPolicy`). Sim-2 ships **simple built-in policies only** — `melee-only`, `round-robin`, `cooldown-first` — sufficient for balance sweeps against the current shallow combat model. When mob AI lands (threat tables, behavior trees — see [`../design/feature-horizon.md`](../design/feature-horizon.md) §6), a thin adapter binds the real `IAISystem` behind the same `ISimCombatantPolicy` seam so simulated combatants behave like live ones. Additive by construction (the seam exists from sim-2); premature before any `IAISystem` exists. Lands alongside or after the mob-AI slice.

### 🔵 Ascension tier tuning and the tier projection gap

**History.** Discovered 2026-07-15 by sim-2: the tier baseline had **zero** effect on real combat
(a one-tier-higher reference build won 53% at the fixed CI seed against a 65% design floor). The
*mechanism* was fixed in Phase 5 slice 5b ([`completed/combat-effective-scores.md`](completed/combat-effective-scores.md)):
the real gaps were `StatSystem` deriving `AttackPower`/`Defense` from raw `Body`, and combatants spawning
and respawning at the raw `HpMax` — not the death check. Combat now reads effective `Body` and the effective
`HpMax` cap, so `AscensionEffectContributor`'s `Body`/`HpMax` fold changes fights. Discovery record:
[`completed/simulation-engine-core.md`](completed/simulation-engine-core.md).

**What remains (Phase 6, with Tier 1 content and the player-facing ascension trigger):**
- **Tier step magnitude.** One tier up now wins almost every reference-build fight
  (`SimulationInvariantTests.OneBandHigher_ReferenceBuild_WinRate_Pinned`: 197/3 at seed 2026, N 200;
  2000-run sweep 98.9%, T1B1 vs T0B3 100%), and equal tier-2 fights end in ~15 ticks instead of ~44.
  Tune `AscensionConstants.TierBaselineStep`/`TrackedScores` (and its mirror in the standards
  tunables) and/or `HigherBandWinRateFloor` against Tier-1 content, under the `balance-tuning` skill.
- **The oracle's tier projection asymmetry.** `PowerBudgetMath` projects the tier baseline onto the
  tracked scores (`Body`/`HpMax`) only, but effective `Body` now also raises `AttackPower`/`Defense`.
  Consequences: the oracle under-reads a tiered entity's real combat power, and a **sandbox** tier-1
  combatant (tier folded via `AscensionComponent`) reads stronger than a **live** tier-1 mob (tier only
  on `MobDataComponent.Tier`, oracle-projected). The live/sandbox ratio-parity test is pinned at Tier 0
  and records the Tier-1 divergence (`ProgressionAwardFlowTests.Above_tier_0_a_sandbox_combatant_reads_stronger_than_a_live_mob_of_the_same_tier`).
  Fix by projecting derived scores in the oracle, by folding live mob tier into combat stats, or both.
- **Forward note — mob spawn fill.** A live mob's pools are filled at the template max in
  `MobTemplate.Apply`, which equals the effective cap only because no modifier source exists at spawn.
  The first slice that gives a spawning mob one (mob tier folding, mob gear, mob passives) must route
  that fill through `IAttributeSystem.RestoreAllToFraction(…, 1.0)`.

### 🔵 Collapse pool switches onto the keyed `IAttributeSystem` verbs (on-touch, from combat-effective-scores)

combat-effective-scores added `ResourceType`-keyed pool verbs to `IAttributeSystem` (`GetEffectiveMax`,
`GetCurrent`, `SetCurrent`, `SetMax`, `RestoreToFraction`, `ReconcilePools`) and kept the typed
per-pool members as wrappers. Several callers still switch on `ResourceType`/pool `ScoreId` to pick a
typed member: `AbilitySystem.ApplyInstantMagnitude`, `EffectTickHandler`, `AffectCommand`,
`SetPlayerCommand`. They are correct today (the wrappers route through the keyed verbs).
**On-touch ratchet:** a slice that edits one of them collapses its switch onto the keyed verb. No
dedicated slice.

### 🟡 Simulated combatants regenerate mid-fight (found by the simulator ability-fidelity slice)

`RegenerationSystem` skips an entity in the `InCombat` state, but nothing in the sandbox sets that state. Both sides of a simulated fight regain 20 of every pool every third round: up to 300 HP each over a 45-round fight, against 2,000 HP. It also funds abilities: a fighter with 1,000 stamina gets a sixth `kick` at about round 28 that a live one never gets. Live combatants regenerate nothing in combat.

Fixing it moves every melee result and could push hunts out of their win-rate windows. **It must be fixed before any ability is priced.** **Assigned to** [one combat round](#-one-combat-round-for-live-play-and-the-simulator), below, which re-checks every hunting mob.

### 🟢 One combat round for live play and the simulator

The live round (`CombatTickHandler`) and the simulated one (`CombatScenarioExecutor`) are separate copies, and they have drifted:
- **Abilities** followed different rules until [the ability-fidelity slice](completed/sim-ability-fidelity.md): `empower` won 0.2% of simulated fights before it and 97.3% after.
- **Regeneration** still differs (the entry above).
- **Strike order** differs: live, the lower entity id strikes first; simulated, a coin toss decides each round.
- **A live-only bug** hid behind the split: mobs didn't die on a counterattack kill ([#173](https://github.com/dmbyer/Hedron/pull/173)).

**Slice 3 of the [current focus](plan.md#current-focus).** Put the round in one place that both call. The live handler keeps the events and the simulator keeps batching, seeds and grading. Decide which strike-order rule is right. Then re-run the sweep, replace any moved exact pin in the melee goldens with a relationship or delete it, re-check the 12 hunts against their win-rate windows and re-run calibration.

**Includes a rough trim of the starting abilities,** so the maintainer playtest and new content can be judged fairly. Start from the [power budget's figures](../implementation-plans/tier-0-power-budget.md#new-facts-that-change-the-requirements): `kick` at 60 damage for 400 stamina, `empower` at about +5 Body (`blood_pact` shares that effect, so it shrinks too). They were measured before the regeneration fix, so check them once against the hill bear. Close is good enough: exact prices wait for the balance pass.

### 🟡 Retire the Simulation page (after one combat round)

The simulator is a back-end tool. The 583-line page asks a designer to compose scenarios that the CLI and the committed YAML already cover. Remove it and show the answer where the mob is authored: one line in the mob editor, such as "reference build wins 84%, target 85%". The CLI, the scenarios and the Standards page's calibration stay. The page, its report history and the mob editor's "Simulate vs reference" button go. Two things need a new home first: the run status of jobs started from the Standards page, which links here for it, and whatever the item editor should show in place of its own "Simulate vs reference" button.

### 🟡 Paying an ability's HP cost down to 0 does not incapacitate (live bug)

`AbilitySystem.Activate` spends HP (`blood_pact`) without telling `IDeathSystem`. A player who pays down to exactly 0 HP fights on and can still win. If the mob then lands a hit, the fight ends, but `OnHpChanged` needs a previous HP above 0, so the player is never incapacitated unless the hit reaches the HP floor. The simulator scores a combatant at 0 HP as a loss, so it does not copy this.

### 🔵 Ability/effect power on effective stats (deferred from combat-effective-scores, Phase 5 slice 5b)

Phase 5 slice 5b ([`combat-effective-scores`](completed/combat-effective-scores.md)) makes melee and the pool caps read **effective** scores, so progression, passives, buffs and tier change fight outcomes. **Ability and effect potency are excluded:**
- an offensive ability's `OffensivePower` (`kick`);
- a buff's applied magnitude (`empower`).

`EffectSystem` computes effect power from **base** stats on purpose, to keep `Effect → Stat` a DAG ([stat-system.md](../features/character-stats/stat-system.md), "Acyclic by construction"). So a character's `Body` improvements raise melee damage but not `kick` damage.

**The deferred decision:** should ability and effect potency scale with effective attributes, and if so, how without the cycle? The likely shape is the anti-grind precedent ([progression-system.md](../features/progression/progression-system.md#anti-grind-ratio-is-supplied-by-the-caller)): the **caller gathers** the effective attribute through `IStatSystem` at the orchestration boundary (`AbilityInvocationPipeline`) and passes it into activation as an input, so `EffectSystem` stays stat-free.

Deferred because:
- it's a balance change to every offensive ability and buff, with its own sweep;
- the shipped starter set (`kick`, `empower`, `toughness`) works acceptably on base stats for Tier-0 content.

Revisit when the ability authoring pipeline lands or when balance closure (Phase 5 R24–R25) shows ability damage falling behind melee for progressed characters.

### ~~🔵 Equal-cell outcome target is too tight~~ — shipped in gap slice 5d (2026-12-13)

Recorded at Phase 5 B1 checkpoint 1 (2026-11-04): in-cell forces every B1 mob to be a coin flip for an unarmed new player, and within-tier reference builds are identical under the compiled standards. Promoted into [`balance-calibration`](completed/balance-calibration.md) (outcome-defined band targets + weight calibration), shipped 2026-12-13: a hunting ladder grades reference-vs-mob fights, and the old tolerances are the reference-vs-reference honesty check.

### 🔵 B1 pacing: rest downtime and coin to first upgrade (D25, from the Phase 5 B1 walk, 2026-12-12)

Measured on the game world's Field (then the dev-world):
- A fight takes about 75–100 s since gap slice 5d's closing pass (was 40–60 s): every Field mob now sits in the mob-scale (0,1) cell, so the rat and snake grew from 50/70 HP to ≈ 95. Resting back to full takes up to about 2 min (20 HP per 2-second tick while resting, for a typical post-fight deficit), so rest is most of the hunting time.
- The band's first upgrade (short sword + leather vest, 120 copper) is about 20 rat/snake kills — now well over an hour of play at the longer fights.

Neither number is wrong yet; both are recorded *descriptive* in the [game world README](../../content/world/README.md#band-targets). Gap slice 5d fixed the **difficulty** targets (the hunting ladder) and deliberately left **pacing** out of scope (R21): decide fight length, rest and coin-per-hour with the `playtestExpectations` standards family in **PT-2**, with [configurable regeneration](#-configurable--richer-resource-regeneration-deferred-from-slice-11-c) for the rest rate. Gap slice 5e (combat stat scale) was a pure units change: it multiplied every combat number by 20 and left fight length and rest time where they were. So pacing is still entirely PT-2's question.

### 🔵 Further power scales: elite and boss (shaped for later, from balance-calibration)

The oracle classifies wholes on a `PowerScale` (`Character`, `Mob`), each an offset in band steps below the character scale (`tunables.scaleOffsets`); labels and the audit read the scale from the target. An elite or boss tier is a new scale member plus its offset — measured by a calibration run against a group or a stronger reference, not guessed — and a way for a template to name its scale (today: any mob is `Mob`). Build it when the first elite or boss content lands; until then a deliberately hard mob is authored a band or two up on the `Mob` scale.

### 🔵 Progression narration fires on every XP award (found by the Phase 5 B1 walk)

"You feel your Body grow stronger." prints on each `ExperienceAwardedEvent`, which can be several times in one fight, while `progress` still shows 0 improvements. The line should mark a `TrackImprovedEvent`; an XP award should be silent or say something weaker. Players get a false sense of growth, and the line drowns the combat log. Fix in `ProgressionNarrationHandler`, with a flow test asserting one line per improvement.

### 🔵 Admin inspector for a live mob's pools and state (found by the Phase 5 B1 walk)

No builder verb shows a live mob's current HP/pools, combat state or entity id; `power` shows only power and cell. Diagnosing the counterattack mob-death bug ([#173](https://github.com/dmbyer/Hedron/pull/173)) took code reading and a throwaway test. Pair it with the [item-definition inspector](#-in-game-item-definition-inspector-defs-item--iteminfo) as one `inspect <target>` family.

### 🔵 Player-facing output nits from the B1 walk

- The shop `list` prints one line per stocked instance (two identical "short sword" rows) instead of grouping by item with a count.
- The room occupant line uses the mob name verbatim at the start of a sentence ("the shopkeeper is here.").
- `wear` on a weapon says "You wear short sword." ("wield" would read better).

Fold them into the [player-facing message catalog](#-player-facing-message-catalog-configurable-phrasing) or the next shop/output touch.

### 🔵 Editor friction from the B1 authoring (D23 log, 2026-12-12)

Agent-observed while authoring B1 in the browser pane; none blocked the drop:
- Grid-created rooms get `room.adhoc.<rand>` ids, and each needs a Rename. The new-item/new-area id field is prefilled with an adhoc id that looks like a placeholder, so typing appends to it.
- After a click-to-connect in the grid, the side form shows stale exits, and saving that form can drop the new exit.
- Grid-created rooms aren't appended to the area file's `rooms:` list, and no editor surface writes that list. Runtime membership comes from each room's `areaId`, so only the file drifts, but `ContentReferenceIndex` reads `Area.Rooms[]` as a reference edge. Dev-world ships with `area.hub` listing 3 of its 9 rooms and `area.east_fields` listing none, until an editor surface can fix them (D19: not by hand).
- An empty grid shows only cells −2..2. Neither the room editor nor `dig` sets coordinates, and cross-area exits go through the room editor (see [multi-area grid](#-multi-area-world-view-grid-editor-deferred-from-world-editor-grid)).
- The Integrity page's drift and count section reads the boot-time live registry and shows "clean" until **Apply to live** runs.
- There's no per-area spawn overview; checking a band's density means opening every room.
- The ItemEditor power readout splits across accessibility nodes.
- The Simulation page has no "save as / duplicate". Per-mob scenarios are made by editing the name, so it's easy to overwrite the previous one.
- *Added by the B2 authoring (2026-12-13), where every item above recurred:* the grid's Notices banner shifts the layout after a save, so a click aimed at one cell lands on another; and rapid click-to-connect drops an exit unless clicks are about 1 s apart.

### 🔵 General port for power outside the scores (deferred from tier-0-power-budget, 2026-12-22)

Ability power will be the first power that doesn't reach a character through `IStatSystem`. The [Tier 0 power budget](../implementation-plans/tier-0-power-budget.md) has `RelativePowerSystem.GetEffectivePower` call the Abilities module directly, because a contributor port (the INV-24 shape) with one implementer adds indirection for nothing. Build the port when a second such source appears, most likely an ascension unlock that isn't an ability. The change is then contained: `GetEffectivePower` is the only live read to repoint.

### 🔵 Tier and band targets for individual abilities (deferred from tier-0-power-budget, 2026-12-22)

The [Tier 0 power budget](../implementation-plans/tier-0-power-budget.md) compares a whole loadout with the skills share, which is a sum and a division. It gives a single ability no "build toward" range, as items have. The oracle is shaped for one: an `Ability` member of `ContributionKind` plus a ladder fraction. One design point is open: `MeasureContribution` takes a score snapshot, while an ability's price is already a power number. Build it when abilities are authored to a (Tier, Band), most likely with the [ability authoring pipeline](#-ability-authoring-pipeline-yaml--blazor-editor--prerequisite-for-content-volume-ability-work).

### 🔵 Slot-class gear budgets (deferred from power-contribution-budget, 2026-11-04)

Gap slice 5c gives gear **one** per-item power range per cell, keyed so a slot-class dimension (weapon / armor / accessory, or per `WornSlot`) can be added as data without reshaping the seam. Split when authored gear shows one range mis-sizing a slot class in practice (e.g. rings reading as over-budget weapons). See [`completed/power-contribution-budget.md`](completed/power-contribution-budget.md) and the [contribution ladder](../features/progression/power-budget-system.md#wholes-vs-parts--the-contribution-ladder-power-contribution-budget).

### 🔵 Live balance-standards reload (deferred from balance-standards-registry, sim-1)

The balance-standards registry's oracle-tunables composition happens once, at DI-construction time (`PowerBudgetSystem`'s ctor-injected `PowerBudgetTunables`, sourced from `IBalanceStandardsRegistry`) — the correct shape for a snapshot-only, no-service-dependency oracle (INV-2, [`../design/power-model.md`](../design/power-model.md)). A saved Standards-page edit therefore applies on the **next host start** (restart-to-apply), not immediately; the page states this. A live-reload path — either a `reload`-triggered re-composition of the registry/oracle singletons, or a provider indirection (`IPowerBudgetTunablesProvider` the oracle re-reads per call) — was evaluated at sim-1 planning and rejected for that slice: it works against the resolved ctor-injection shape and the editing cadence (occasional balance tuning, not live iteration) doesn't yet justify it. Revisit if/when balance tuning becomes frequent enough during a single session that a restart between edits is real friction — likely alongside or after the sim-2/sim-3 engine + editor integration, once designers are iterating against real sim output. See [`../features/progression/power-budget-system.md`](../features/progression/power-budget-system.md) and [`completed/balance-standards-registry.md`](completed/balance-standards-registry.md).

### 🔵 Player-owned instance reconform sweep (deferred from the balance-simulator program, prog-4)

INV-21's default is correct: admin template mutations never retroactively update player-owned instances. But the balance workbench vision (the now-shipped `prog-4` balance-simulator program — see [`conformance-tooling.md`](completed/conformance-tooling.md)) includes bringing already-owned items into conformance when their blueprints are rebalanced — otherwise a balance pass leaves legacy out-of-band gear in player hands forever. **Policy resolved at the prog-4 advisor intake (2026-07-13): this becomes a *named, admin-triggered, audited* exception to INV-21** — an explicit "reconform owned instances of blueprint X" sweep (opt-in per change, never automatic, paired with an audit event), in the same spirit as INV-22's named boundary saves. Deferred to its own slice because it mutates the persistent-entity domain (SQLite-backed player inventory) and needs its own careful spec: matching instances via `BlueprintComponent.BlueprintId`, deciding which fields conform vs. which player-specific state survives, and the INV-21/INV-22 checklist amendments. Nothing in the balance-simulator program builds on it; lands after the program's conformance slice (sim-5) proves the template-side fit math.

### 🔵 Mob projection-vs-spawn attribute defaulting divergence (surfaced at sim-5 planning)

`MobTemplate.Apply` defaults zero attributes to 10 at spawn, while `IMobPowerProjectionSystem` (and therefore the balance audit, the editor readout, and the sim-5 conformance fitter) reads **raw** template values — so a template authoring an attribute as 0 projects weaker than it spawns. Pre-existing since prog-3b; the sim-5 spec gate flagged that the conformance fitter becomes the divergence's first *writer*: a fitted mob with an authored-zero attribute spawns at 10, slightly stronger than the power it was conformed to. Internally consistent today (the fitter scales exactly what the flagging audit saw), but reconcile eventually: either project with the same spawn-defaulting rule, or validate/refuse authored-zero attributes at the catalog. Small, self-contained; natural to fold into any slice touching `MobPowerProjectionSystem` or mob template validation. See [`completed/conformance-tooling.md`](completed/conformance-tooling.md) Decisions and `MobTemplate.Apply`.

### 🔵 Progression-rate sweep — event-source generalization (forward notes from sim-4 planning)

Sim-4, as shipped ([`completed/progression-rate-scenarios.md`](completed/progression-rate-scenarios.md)), models exactly one XP event kind: combat kill → one call to the real `IProgressionSystem.AwardCombatExperience` per modeled event, victim = `Sides[1]`, cap = `maxKillsPerRun`. Captured at planning time (2026-07-16) so later progression work lands additively — no course correction is needed now; the kill-specific shape is the deliberate single-source special case (scenario YAML has one serializer, `SimScenarioStore`, and is transient designer data — cheap to evolve at the second source).

- **New XP sources (skill/ability use, crafting, books/trainers).** The executor's kill-event loop generalizes to a modeled-event-source list on `ProgressionSettings` (per-source rate + parameters; the victim side becomes the *combat source's* parameter, since only combat needs an opponent for the anti-grind ratio), each event dispatched to the same real seam the live handler calls. Because the sweep executes the real `IProgressionSystem` — never re-derived math — award-amount, anti-grind, and threshold changes inside Progression are swept correctly with **zero** sim changes. **Alignment trigger:** when the ≥3-source advancement-**rule table** lands in Progression (the three-layer advancement-triggers model — [`edit-progression-system`](../../.claude/skills/edit-progression-system/SKILL.md) layer 3), repoint the sweep's event model at the same `XpSource`/rule vocabulary **in the same slice** — bespoke per-source executor branches drifting from the rule table is the one real drift risk. At that point the `TargetTrack ∈ ProgressionConstants.CombatTracks` validation also becomes source-derived ("awardable by the scenario's modeled sources") — a one-line relaxation.
- **Time-to-tier targets.** Already pre-shaped in the plan: a second target discriminator on `ProgressionSettings`, activating when an XP/objective-based ascension gate exists (`IAscensionSystem.CanAscend` is the named seam — see the unlock-grant entry above). The sandbox graph already composes `AscensionSystem`; whatever gate lands is measured as implemented, not modeled.
- **Non-combat domains (crafting-rate, gathering, …).** A domain whose award path reads new systems needs those composed into `SandboxWorldFactory` (additive — it already hand-builds the graph). If a domain's rate question outgrows the `ProgressionRate` kind, the plan's recorded third-kind trigger (executor-strategy seam in the runner + per-kind report payload sections, `SchemaVersion` 2) is the landing zone.

### 🔵 Progression-rate expectation tolerances (deferred from sim-4)

`ISimOutcomeEvaluator.EvaluateProgressionRate` ships exactly one standards-free verdict (`targetReached` — did the sweep complete under `maxKillsPerRun`) and one **permanently-skipped** verdict (`progressionRateExpectation`), reason naming this gap. Sim-4's Design notes ("Verdicts: descriptive-first, with the gap named on every report") deliberately did not invent kills-to-improvement tolerance numbers — the sim-1 posture puts expected-outcome tolerances in the balance-standards document, but no designer has ever stated a progression-rate expectation, so authoring one now would ship speculative authored state (INV-18) nobody can ground. Promote when real observed rates exist (post-sim-4 usage against live content): add a tolerance family to `IBalanceStandardsRegistry`'s document (mirroring `OutcomeTolerances`'s equal-cell/higher-band shape, e.g. an expected kills-to-improvement range per (Tier, Band) cell or per track), extend the standards-editor page, and flip `EvaluateProgressionRate`'s second verdict from skipped to a real pass/fail against it — only the evaluator and the standards store/editor change (INV-19 by construction, same seam sim-2's combat verdicts already prove out). See [`completed/progression-rate-scenarios.md`](completed/progression-rate-scenarios.md) Decisions and [`../features/progression/power-budget-system.md`](../features/progression/power-budget-system.md) (the standards registry this would extend).

### 🟡 Migrate the single-recipient `SendToRoomAsync` call sites onto `SendToEntityAsync` (deferred from progression-use-based-xp)

`IBroadcastSystem.SendToEntityAsync(playerEntityId, message)` landed in slice prog-6 and is used by `ProgressionNarrationHandler`. **Nineteen existing call sites across ten files** still address a single recipient the old way — `SendToRoomAsync(room, msg, id => id == recipient)` — which is far past INV-19's third-repetition threshold and, worse, is subtly wrong: it silently drops the message when the recipient has no `LocationComponent`, and it re-scans every entity in the room to deliver to one of them.

Verified counts as of prog-6: `CombatHandler` ×5, `DeathNarrationHandler` ×3, `EquipmentInteractionHandler` ×2, `ItemInteractionHandler` ×2, `ShopInteractionHandler` ×2, `AbilityInvocationHandler` ×1, `AbilityStrikeHandler` ×1, `AscensionNarrationHandler` ×1, `CurrencyAwardNarrationHandler` ×1, `PlayerSessionHandler` ×1. (`PlayerSaidHandler` and `PlayerMovedHandler` also pass predicates but *exclude* one entity rather than target one — they are genuine room broadcasts and stay as they are.)

Each is a mechanical swap plus dropping the now-unneeded `LocationComponent` lookup; several handlers lose their `EntityService` dependency entirely. Not folded into prog-6 because it touches seven modules' handler tests for zero behavioural gain in that slice — but it is real debt with a real correctness edge, not a style preference.

### 🔵 Ability authoring pipeline (YAML + Blazor editor) — prerequisite for content-volume ability work

*Slice 7 of the [current focus](plan.md#current-focus), together with learning abilities in play.*

`AbilityRegistry` is a hardcoded `DefinitionRegistry` of **five** compiled rows. There is no ability YAML file, no ability deserializer, and no `Hedron.Web` ability editor (the editors are Area/AreaGrid/Room/Item/Mob). Slice prog-6 added two authored fields to `AbilityDefinition` (`XpScale`, `XpAttributeTrack`) and deliberately shipped them as compiled rows inspected via `defs ability <id>`, because standing up a content pipeline is a slice of its own, not a bullet inside a progression slice.

The work: an `abilities/*.yaml` schema + `AbilityDeserializer` (mirroring `MobTemplateDeserializer`), an `IAbilityContentWriter` (mirroring `MobContentWriter`), catalog integration in `ContentDefinitionCatalog`, and a Blazor `AbilityEditor` page. Trigger: the first slice that needs more than a handful of abilities, or the first designer request to tune an ability without a recompile.

### 🔵 Extend the `progressionRate` sim scenario to use-based accrual (deferred from progression-use-based-xp)

**A stated blind spot, not a nice-to-have.** Slice prog-6 added two continuous new sources of *attribute* power growth — ability use and damage taken, both of which feed `ScoreId` tracks that `ProgressionEffectContributor` folds into every `IStatSystem.Get`. The `progressionRate` scenario **cannot see either**: `ProgressionScenarioExecutor` exercises `AwardCombatExperience` exclusively. So "no golden re-pin was needed" is true only because the sim is blind to the new sources, not because they are power-neutral. The shipped defaults are deliberately conservative (low `BaseChance`, meaningful `ChanceDecayPerImprovement`) so the unvalidated rate is a slow drift rather than a step change.

**One asymmetry to close while doing it.** The per-mob `XpScale` is resolved *system*-side, inside `AwardCombatExperience`, precisely so a live kill and a sandbox kill cannot drift. The per-ability `XpScale`/`XpAttributeTrack` are resolved *handler*-side in `AdvancementHandler` from `IAbilityRegistry`. That is fine today (nothing else calls the ability path), but an executor that calls `AwardUseExperience(…, XpSource.AbilityUse, …)` directly would silently see `ContentScale = 1.0` and `SubjectAttributeTrack = null`. Fix it in the same slice by adding an `AwardAbilityUseExperience(entityId, abilityId)` wrapper that resolves the definition internally, mirroring the mob wrapper — then the handler passes only the ability id and both paths share one read site.

This is the concrete instance of the event-source generalization already described above ("Progression-rate sweep — event-source generalization"), whose stated **alignment trigger** — "when the ≥3-source advancement-rule table lands in Progression, repoint the sweep's event model at the same `XpSource`/rule vocabulary" — has now fired. The rule table exists (`ProgressionConstants.Rules` behind `IAdvancementRuleRegistry`), so the generalization has a vocabulary to point at: `ProgressionSettings` gains a modeled-event-source list keyed by `XpSource`, and the executor dispatches each through `IProgressionSystem.AwardUseExperience` rather than branching per source. Needs its own scenario-schema work; folding it into prog-6 would have repeated the sizing mistake that slice's spec gate caught.

**Live evidence (Phase 5 B1 walk, 2026-12-12).** A fresh character's first rat fight produced 5–9 DamageTaken/kill XP awards across Body and HpMax. `b1-progression` (kill XP only) predicts about 14 snake kills per Body improvement. Real B1 progression is faster than the sim reports, by an unmeasured amount.

**Anti-grind on the use rows (relative-power-consider).** The `AbilityUse`/`DamageTaken` rows now apply anti-grind when the trigger names an opponent, which the kill-only sweep likewise cannot validate. A future use-based executor must also gather `OpponentPowerRatio` caller-side, through `IRelativePowerSystem`, exactly as the kill executor does.

### 🔵 Balance-reviewer agent (stretch — from the progression-and-balance program)

A `.claude/agents/balance-reviewer.md` (analogous to `architecture-reviewer`) that, when a slice touches balance-affecting numbers (a new ability, item affix, mob scaling, progression curve), runs the relevant sim-2 simulation-engine sweep and flags outcome outliers against the tier power bands — the automated backstop that keeps balance a living featureset through content expansion. Floated in the Progression & Balance program (agentic layer — see [`completed/balance-doc-layer.md`](completed/balance-doc-layer.md)) as a **stretch candidate**, not committed: its prerequisites now exist (the sim engine and the [`../design/balance.md`](../design/balance.md) catalog); what's still missing is enough content to make the sweeps meaningful. Build when balance regressions from expansion become a real, recurring cost. Kin to the on-demand architectural-debt-sweep agent below (heavy-context, out of the per-slice loop). **Now an open question in the Phase 5 [playtest automation program](../implementation-plans/playtest-automation-program.md):** fold this into that program's `playtest-analyst` role or keep it separate.

### 🔵 `setprogress` admin mutation (deferred from progression-substrate, slice 1)

The [`progression-substrate`](completed/progression-substrate.md) slice ships the accrual path + the `progress` inspector, which fully exercise and observe per-track XP/improvement — but **no admin command to hand-set** a player's progression. A `setprogress`-style verb (set a track's XP / improvement count) is the admin **boundary save** pattern (mutate via `IProgressionSystem` → `SaveEntityAsync` → audit event, INV-22), mirroring `setplayer`/`setrespawn`. Deferred because nothing in slice 1 needs hand-set progression; lands when a designer needs to seed a fixture (e.g. a mid-progression test character) without grinding. See [`completed/progression-substrate.md`](completed/progression-substrate.md).

### 🔵 Ascension unlock-grant execution seam + Objective gate (deferred from ascension, slice prog-2)

The [`ascension`](completed/ascension.md) slice ships only the unlock-*record* seam: `AscensionComponent.GrantedUnlocks` + `IAscensionSystem.GetGrantedUnlocks` + `AscendedEvent`, with an **empty** `AscensionConstants.UnlocksForTier` table. Two things are deferred:

1. **Grant-execution seam.** `GrantFlag`/`GrantAbility` are unimplemented `EffectKind` enum values (`Core/Modules/Effects/Effect.cs`) — there is no callable "grant X to entity" path yet. When concrete unlock content is designed (aspects/abilities/flags), it wires into `TryAscend`/`AscendedEvent` without changing this slice's shape.
2. **Player-facing Ascension-Objective gate.** The only trigger today is the admin `ascend` command; `IAscensionSystem.CanAscend` is deliberately shaped as the seam a future objectives slice (`IObjectiveSystem`, currently unbuilt) will call.

Also deferred: the **selection UX** for specialization-on-ascend. (Item tier-bands, mobs-only in prog-2, shipped alongside the power-budget oracle in prog-3 — see [`../features/progression/power-budget-system.md`](../features/progression/power-budget-system.md).) See [`completed/balance-doc-layer.md`](completed/balance-doc-layer.md) for the program-level disposition.

### ✅ Player-facing `consider` danger-gauge — shipped (relative-power-consider, Phase 5 slice 5)

Resolved. `consider <mob>` (alias `con`) prints one descriptive line — *trivial*, *easy*, *even*, *dangerous* or *deadly* — and never a number, tier or band. The "comparison helper" this entry anticipated landed as the shared relative-power read `IRelativePowerSystem` (Progression module, on **effective** power through `IStatSystem` + the oracle), not on `IPowerBudgetSystem`, whose interface stayed unchanged. The same read now feeds anti-grind and the admin `power` relation line. See [`../features/progression/relative-power-system.md`](../features/progression/relative-power-system.md).

### 🔵 YAML-authored definition pipeline for the big registry families (deferred from aspect-foundation; instance #1 shipped sim-1)

Deferred from the aspect-foundation slice ([`../implementation-plans/aspect-foundation.md`](../features/aspects/aspects.md)), which lands the Spine F registry layer (`IRegistry<TKey, TDef>` + `DefinitionRegistry<TKey, TDef>` base) with **hardcoded** definitions only — correct and expected for the spine families per [`../design/gameplay-model.md`](../design/gameplay-model.md) Spine F ("hardcoded is fine and expected").

The deferred work is a **YAML authoring path** for the genuinely content-shaped, string-keyed families (Ability, Effect, and later Objective), analogous to the existing per-module `ITemplateDeserializer` pattern (which today produces `IEntityTemplate` spawn-templates, not trait definitions — so this is an *analogous* seam, not a literal reuse). It carries one real design decision the aspect-foundation slice deliberately did **not** make: **hardcoded-and-YAML coexistence + override/reload order** — when a definition exists in both a code registration and a YAML file, which wins, and how `@reload` re-derives the registry (cf. `ITemplateRegistry.Clear`).

The aspect-foundation generic is built to keep this additive: rows are **instance-held** (not baked into a `static readonly` field), so a future `Reload(rows)` slots in without reshaping the base. Enum-keyed families (Aspect/Score/Resource) are out of scope here — they are fixed code vocabularies and never YAML-authored. Lands when designer-authored content **without recompile** is an actual need (likely alongside a crafting/content-volume slice or the future content editor).

**Update (sim-1, 2026-07-13).** The balance-standards registry (`IBalanceStandardsStore`/`IBalanceStandardsRegistry`, [`../features/progression/power-budget-system.md`](../features/progression/power-budget-system.md)) is **instance #1** of this pattern: a focused, hand-rolled YAML load/validate/save path outside `IContentDefinitionCatalog` (a single-document criteria file, not a per-blueprint family) and outside the compiled-rows `DefinitionRegistry` construction. Its Load/Validate/Save shape was written to be extractable when instance #2/#3 (Ability/Effect definitions going YAML) prove the ≥3-instance trigger — still not yet crossed (one real instance).

**Update (sim-3, 2026-07-16).** `SimScenarioStore` gaining `SaveAsync`/`List` ([`../features/simulation/simulation-engine.md`](../features/simulation/simulation-engine.md)) is **instance #2**: a second hand-rolled per-family YAML save path, same posture as instance #1. Still two families — below the ≥3 trigger; this entry still stands.

**Update (Phase 5 planning, 2026-10-29) — trigger crossed, extraction scheduled.**
- **Instance #3 is the world manifest** (`world.yaml`, Phase 5 slice 1 [`dev-world-foundation`](completed/dev-world-foundation.md)). It ships hand-rolled as accepted bounded debt.
- **Instance #4 is help topics.** The extraction lands in Phase 5 slice 4 (`help-topics`, [program brief](completed/phase-5-content-baseline.md)), which migrates standards, scenarios and the manifest onto the shared store.
- **Shape obligation:** the extracted store must cover the **single-document** shape (standards, the world manifest) as well as the per-file family shape (scenarios, help topics).
- **Still open here:** Ability/Effect compiled-plus-YAML coexistence.

**Update (help-topics, 2026-10-31) — extraction landed.** Phase 5 slice 4 extracted the shared store into `Core/Systems/Definitions/` (`YamlDocumentFile`, `YamlDefinitionDirectory`, `YamlReadResult`, `YamlFileEntry`, `YamlCodecOptions`, `DefinitionValidation`) and migrated `BalanceStandardsStore`, `SimScenarioStore` and `WorldManifestStore` onto it with no visible change (characterization-tested), **closing slice 1's manifest debt**. Help topics are its fourth family; PT-2's playtest scenarios consume it. The same slice added the re-derivation precedent this entry asked about: the `IContentReloadParticipant` port (help topics rebuild on every load, warn-only). What remains open here is only **Ability/Effect compiled-plus-YAML coexistence** — which wins when a definition exists in code and in YAML; YAML-only layering (engine + world, later wins by id) is answered for help topics and kept help-local until a second family needs it ([help-topics](../features/help/help-topics.md)).

### 🔵 Web background-job service generalization (promotion trigger recorded, sim-3)

`SimulationRunService` (`Hedron.Web/Services/`, [`../architecture/08-blazor.md`](../architecture/08-blazor.md) "Background tooling jobs") is the web host's first background-job pattern: a singleton FIFO queue with per-run status, progress, and cooperative cancellation over a long-running engine call. It is deliberately sim-specific — a generic web-job framework now would be premature (INV-19's bar is ≥3 instances, or a new player-facing surface *framework* need; this is one designer-facing instance).

**Promotion trigger:** if sim-5's bulk conformance apply (or any second long-running editor job) wants the same queue/progress/cancel shape, generalize `SimulationRunService` into a shared web-job service rather than hand-rolling a second one. Until then, leave it as-is.

**Update (authoring-editor-repair).** The trigger was examined and **not** fired. That slice moved the Integrity page's cross-reference + balance sweeps off the circuit thread into `ContentIntegritySweepService` (`Hedron.Web/Services/`), but that job is **progress-only — no queue, no cancellation** — so it does not match the shape the trigger is about. The recorded candidate remains sim-5's bulk conformance apply (`PreviewAllFlagged`/`ApplyAllFlagged`), which **still runs blocking on the circuit thread in that same page** and was deliberately left there. That is the job that fires this trigger when it moves.

### 🔵 `EffectParams.Aspect` migration to `AspectComposition?` (deferred from aspect-foundation)

`EffectParams.Aspect` (in `Core/Modules/Effects/Effect.cs`) remains a `string? Aspect = null` stub. The aspect-foundation slice migrated `AbilityDefinition.Aspect` to `AspectComposition?` but deferred `EffectParams.Aspect` to avoid diff expansion; a `// TODO migrate` comment marks the site. Migrate when an effect-based aspect consumer is introduced — the field is currently unused for damage typing.

### 🔵 `ResourceType` data-authored expandability (deferred from aspect-foundation)

The gameplay-model intends resource pools to be "expandable — a new pool is a row, not code" ([`../design/gameplay-model.md`](../design/gameplay-model.md) Spine F / R3). Today `ResourceType` is a closed enum (`Hp`, `Mana`, `Stamina`, `Astra`), and the aspect-foundation slice keeps it that way — folded onto the registry generic as `IRegistry<ResourceType, …>`, enum-keyed, which is the right call while pools are a fixed developer vocabulary (compile-time safety, small/stable persistence surface).

The deferred work is migrating `ResourceType` from an enum to a **string-keyed** registry row **if and when** a new pool needs to be added as data rather than code — at which point it inherits the same string-key trade-offs as the Ability/Effect families (data-authorable, persisted-by-reference, validated at startup rather than compile time) and the YAML pipeline entry above. Premature until a concrete need for a non-developer-defined pool appears; revisit alongside that need.

### 🔵 Full-featured content editor (transition from command-driven authoring)

Content authoring today is command-driven (`mkmob`/`setmob`/`mkitem`/`setitem`/`dig`/`set`, …); a full-featured editor is a known future (Ticket B resolution in [`plan.md`](plan.md): in-game commands first, web/desktop editor deferred alongside the SignalR/dual-client transport). To keep that transition cheap, the established convention — reinforced by slice 9-d — is that **all authoring logic lives in builder/writer *systems*** (`IRoomBuilderSystem`, `IItemBuilderSystem`, `IMobBuilderSystem`, `*ContentWriter`), with the command as a thin caller. The editor becomes a second thin caller of the same systems; no authoring logic is trapped in command classes. New content-mutating features must add their logic to a system, not a command body. Revisit building the editor itself once the dual-client transport lands (it shares that deferral).

**Update (2026-06).** The **offline, file-authoring portion** of this editor is being activated via the [`../implementation-plans/content-tooling-platform.md`](../features/admin-authoring/admin-authoring.md) brief: an in-process **Blazor Server** editor that reads/edits/validates/writes the YAML content definitions, applied to the live world through the existing `reload` path. That brief factors a shared **content-definition layer** out of the builders/writers (so the editor isn't a re-implementation) and a callable `IContentValidator` out of `RegistryValidationBootstrap`. What remains deferred from *this* item is **live / instant-preview editing** — mutating the running world from the editor without a `reload` — which needs world-mutating work marshaled onto the single-threaded game loop (see "Thread-safety review" above). Revisit live-edit once instant preview is an actual need.

**Update (2026-08).** The Blazor editor shipped and is in use, and its *quality* is now the open question rather than its existence: see [`../design/client-tier.md`](../design/client-tier.md) for the Blazor-vs-React decision and its Phase 5 → 6 gate, and [`completed/authoring-editor-repair.md`](completed/authoring-editor-repair.md) for the repairs that landed inside Phase 5. The convention this item established — authoring logic in systems, the surface a thin caller — held on the engine side, which is what makes the front end cheap to change either way; the exceptions where logic did leak into components were enumerated and extracted in [`completed/authoring-api-surface.md`](completed/authoring-api-surface.md).

**Update (2026-12-22).** The [client-tier decision](../design/client-tier.md) kept the editor on Blazor. A more visually focused editor is the named candidate for a [React island](../design/client-tier.md#react-islands), and the editor's rewrite is revisited with the later client-side interfaces. The maintainer reads the remaining friction as design, not stack.

### 🔵 REST / public content API

Deferred from the [`../implementation-plans/content-tooling-platform.md`](../features/admin-authoring/admin-authoring.md) brief. That platform hosts **Blazor Server in-process** with the engine, so the authoring UI calls the content-definition systems **directly via DI** — no HTTP/REST layer is needed, and none is built. A REST (or SignalR) **public** content API — for external/programmatic third-party access, a separately-hosted front-end, or CI tooling that can't run in-process — becomes worthwhile only if one of those consumers is real. When it lands it is a thin transport adapter (a new Initiator kind) over the **same** content-definition systems the Blazor host and bulk generator already use; it must not re-implement authoring logic, and it carries its own auth + DTO surface. Distinct from the deferred "Web / SignalR dual client" item, which is the *player-facing* transport. Revisit when an out-of-process content consumer is concrete.

**Update (2026-08) — partially promoted and shipped, deliberately narrow.** The `authoring-api-surface` slice landed a scoped slice of this item. Corrections to the framing above, made in that PR:

- **The justifying consumer is one, not two.** "CI-testable authoring operations" is **withdrawn as a justification** — it is circular (endpoints existing so endpoints can be tested), and the coverage hole it pointed at is closed more cheaply at the system tier. It remains a real side benefit. The single justifying consumer is the bakeoff page the client-tier gate needs ([`../design/client-tier.md`](../design/client-tier.md)), which cannot fire without it.
- **"Auth stays deferred only because the bind stays loopback" was wrong.** Loopback is a *weaker* control for an unauthenticated minimal-API write endpoint than it is for the Blazor page: `UseAntiforgery()` does not cover it, any local process can reach it, and any page in the author's browser can reach it cross-origin (localhost CSRF, DNS rebinding). The deferral is still legitimate on different grounds — INV-19 enumerates *player-facing* surfaces and this is admin/authoring — and it shipped with a cheap in-slice mitigation (loopback `Host`, same-origin `Origin`, JSON `Content-Type`) plus a standing rule that **no CORS policy may be registered on this host**, guarded by tests. See [`../architecture/08-blazor.md`](../architecture/08-blazor.md#the-authoring-http-surface-api).
- **"It carries its own auth + DTO surface" — half done.** The DTO surface landed (`IContentDefinitionMapper<TDto>` in `Core/Modules/Authoring/Contracts/`, plus an OpenAPI drift gate in CI). Auth did not; that half of the stipulation is now the live remainder of this item.

**Update (2026-12-22).** The bakeoff will not run ([client-tier decision](../design/client-tier.md)), so the mob routes have no consumer today.

**Still deferred here:** the full ~30-endpoint surface across every authoring system, write endpoints for kinds other than mob, any endpoint on the telnet game host, an apply/reload endpoint on the authoring host (it would be an Initiator — a different posture), and **authentication**, which is the hard prerequisite before any non-loopback bind.

### 🔵 Blueprint-scan index (`BlueprintComponent` lookup by blueprint ID)

The pattern `foreach (var (id, bp) in entityService.GetAllComponents<BlueprintComponent>()) { if (bp.BlueprintId == target) ... }` has reached 11+ call sites after the area-model slice (added in `AreaCommand`, `SetAreaCommand`, `RoomBuilderSystem`, `WorldContentLoader`). Each scan is O(n) over all blueprint-bearing entities.

Promote when the per-command overhead is measurable or when a new feature adds a 12th site: add a `TryResolveEntity(string blueprintId, out uint entityId)` method on `EntityService` (or a thin `IBlueprintIndex` singleton maintained by `EntityService`). This is a pure optimization; correctness is unaffected today at MUD-scale entity counts.

### 🔵 Archetype catalogue refresh

The archetype list in [`../reference/archetypes.md`](../reference/archetypes.md) was written against the old component shapes. Re-audit once a few Phase 3 slices have landed real components.

### ✅ Use-case → feature/system-doc conversion (superseded by the docs-refinement program)

**Done.** This audit was the seed of the docs-refinement program above. Every implemented use-case's design was disintegrated into its [`../features/<feature>/`](../features/) feature + system docs (not the old `subsystems/`, which was absorbed into `features/`); the use-case folder became `implementation-plans/` with a disintegrate-on-ship lifecycle; `sync-roadmap` and the checklist (`INV-28`) were updated to make it binding. See [`../architecture/09-documentation.md`](../architecture/09-documentation.md).

### 🔵 Use-case catalogue audit

The 17 scenarios from before the strip were retired. Use cases are now authored one at a time as each slice begins. Periodically audit the catalogue for gaps or scenarios that have become obsolete.

### 🔵 On-demand "architectural-debt sweep" agent

A `.claude/agents/debt-sweep.md` (or similar name) that walks the codebase looking for repeated hand-rolled patterns that should be promoted to a framework. Heavy-context agent; **on-demand only** — not part of the per-slice loop. Periodic sanity check, not an integral development gate.

Detection heuristics it should run:

- ≥3 files with the same shape of inline argument parsing (`Trim()`/`Split()`/manual `Enum.TryParse`) → command-framework regression candidate.
- ≥3 files with the same shape of session output formatting (`session.SendLineAsync($"{prefix} {body}")`) → output-framework promotion candidate.
- ≥3 files iterating `[Persistent]`-tagged components with identical loops → core-helper candidate.
- New player-facing surface (verb, prompt, output type) introduced without an `ICommand` / `ICommandDispatcher` / `IOutputMessage` / equivalent registration → infrastructure-discipline-parity violation.
- A `.claude/skills/*.md` or `.claude/agents/*.md` that references a rule, path, or pattern no longer matching [`../architecture/checklist.md`](../architecture/checklist.md) or the code → stale-tooling candidate (`INV-20`). The spec for this lives in [`../architecture/09-documentation.md`](../architecture/09-documentation.md).

Output: a punch list of promotion candidates with evidence (file:line for each instance) and a recommended slice to absorb the work. Does **not** modify code or docs — surface only.

The slice-by-slice ground rule 9 check (implementation-planner + architecture-reviewer) is the integral development-cycle defence; this agent is the periodic backstop for whatever slips through. Build when there's been enough drift to make it useful — likely after several Phase 3 slices have shipped.

## Done — moved out of this file

The following items were on the backlog and have shipped or been superseded. Kept here as a brief note so old links resolve cleanly:

- **Persistence substrate** — shipped as Phase 3 slice 1. See [`completed/slice-1-persistence-substrate.md`](completed/slice-1-persistence-substrate.md).
- **`System.Text.Json` adoption** — shipped with the persistence substrate; `ComponentSerializer` already uses `System.Text.Json` end-to-end. No external JSON library is in use.
- **Post-Phase-1 docs drift sweep** — completed alongside Phase 1.5 (Ticket A) and folded into [`completed/phase-1-strip.md`](completed/phase-1-strip.md).
- **`.claude/README.md` index** — now exists at [`../../.claude/README.md`](../../.claude/README.md).
- **Admin UI scope (Ticket B)** — resolved. In-game admin commands (telnet) ship as part of slice 2; a web/desktop editor remains optional and is folded into the deferred SignalR/dual-client slice. See [`plan.md`](plan.md) "Resolved tickets".
- **`Hedron.Tests` harness + backfill** — shipped as Phase 4 testing slice. `Hedron.Tests` project + full shared harness, architecture-guard suite, `IClock` seam, Wave 1 + Wave 2 backfill (566 tests), CI workflow. See [`completed/testing-harness-and-backfill.md`](completed/testing-harness-and-backfill.md).
- **CI wiring** — shipped alongside the testing harness. `.github/workflows/ci.yml` runs build + test on every PR. See above.
- **Injected clock seam (`IClock`)** — shipped as WP-3 of the testing harness slice. `IClock`/`SystemClock` in `Core/Systems/`; `SpawnSystem` and `AccountSystem` refactored off `DateTime.UtcNow`. INV-26 time clause fully satisfied; wall-clock guard enabled in the architecture-guard suite.

### 🔵 Check that the lean delivery cut didn't go too far

After three slices, check markdown files per production PR (30 before, aiming for under 10), plan size, and bugs that reach play. If more bugs reach play, the cut went too far: restore the check that would have caught them. Record: [lean-delivery-controls](completed/lean-delivery-controls.md).

### 🟡 Abilities can hit a protected mob mid-fight

`AbilityInvocationPipeline` checks `CanBeAttacked` only when the actor is not already in combat, so an offensive ability aimed by name at a protected mob during a fight appears to go through. Found by reading the code, not reproduced. The fix needs a real-path test.
