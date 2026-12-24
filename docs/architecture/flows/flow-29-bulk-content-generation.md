# Content-Tooling Journey (bulk generate · offline edit)

> [Back to flows index](README.md)

**Source:** [`../../features/admin-authoring/admin-authoring.md`](../../features/admin-authoring/admin-authoring.md)

**Summary.** Six offline authoring paths share the loopback `Hedron.Web` host (three share the same content-definition layer). (A) The **`generate` run-mode** is a headless CLI sweep: compose DI without gameplay hosted services, run `IContentGenerationSystem.GenerateAsync(profile)`, validate each emitted definition via `IContentValidator`, print counts, and exit. (B) The **offline editor** browses/loads/edits/saves/renames definitions via `IContentDefinitionCatalog` and applies them to the live world via `IWorldContentLoader.ReloadAsync`; blueprint-id-editing added a **rename leg** (`RenameAsync`, cascading `oldId → newId` through the content graph, structural sibling of the existing delete cascade) and a **choose-at-creation** path (`CreateAsync`, a deliberate id on the New form) to this leg, and authoring-api-surface added a **second caller** to it — a loopback JSON endpoint tier reaching the same catalog operations through a DTO mapping seam, with no apply/reload counterpart. (B1) The **World page** edits the `world.yaml` manifest through `IWorldManifestAuthoring` on the same catalog (shared write gate), applying on `reload`/restart. (B2) The **Standards page** (sim-1) edits the balance-standards document via `IBalanceStandardsStore` — a single criteria file deliberately outside the catalog (seed OQ1), with no `reload` leg (restart-to-apply instead). (B3) The **Integrity page's conformance fitter** (sim-5) closes the observation→correction loop: it scales a flagged template's stat vector into its target (Tier, Band) range and writes it through the same `SaveAsync` path as B. (B4) The **visual grid area editor** (world-editor-grid) is a click-driven extension of leg B: it renders one area's rooms on a 2-D grid, seeded by `IAreaLayoutSystem.Propose`, and every action (create/disconnect/edit/delete/rename) composes the same catalog verbs B already uses, plus one earned bidirectional-disconnect verb; **connect** goes through `IAreaLayoutSystem.ConnectAsync`, which owns the connect policy (authoring-api-surface WP1). (B5) The **Help topics page** (help-topics) lists, previews and authors **world** help topics through `IHelpTopicAuthoring` — outside the catalog, with its own write gate — leaving the engine help layer read-only, and applies on `reload`/Apply. No path mutates the live world directly (INV-12/23).

---

## A — `generate` run-mode (headless CLI)

**Trigger:** `dotnet run --project Server -- generate --profile <path> [--seed N]`

```mermaid
sequenceDiagram
    participant CLI as Program.Main
    participant RM as GenerationRunMode
    participant Gen as IContentGenerationSystem
    participant W as I*ContentWriter (×4)
    participant V as IContentValidator

    CLI->>RM: Matches(args) → RunAsync(args, config)
    RM->>RM: parse --profile/--seed; deserialize GenerationProfile
    RM->>RM: CompositionRoot.Register (no gameplay hosted services)
    RM->>Gen: GenerateAsync(profile)
    Gen->>Gen: seed SeededRandom(profile.Seed); compose areas→rooms→mobs/items
    Gen->>W: WriteAsync(template) per kind (atomic tmp→rename)
    Gen-->>RM: GenerationResult
    RM->>V: Validate(template) per emitted definition
    V-->>RM: ValidationReport
    RM->>CLI: print summary; return 0 / non-zero
```

**Steps.**
1. `Program.Main` detects the `generate` token and branches before building the listener host. `--profile` is required; missing → exit 2.
2. `GenerationRunMode` deserializes the profile YAML into `GenerationProfile`. Invalid file/values → exit 2.
3. DI is composed via `CompositionRoot.Register` without `AddGameplayHostedServices` — no telnet, no heartbeat, no world-content entity spawn (INV-12/23).
4. `IContentGenerationSystem.GenerateAsync(profile)` seeds `SeededRandom(profile.Seed)`, composes connected area/room/mob/item graphs (rooms wired east/west per area; areas joined up/down) and places each generated mob/item with a **count-1 spawn rule on its room** (no spawn-room key; the rule adds no randomness, so same-seed output stays byte-identical), calls each `I*ContentWriter.WriteAsync` atomically. Blueprint ids are `prefix + per-kind counter`, never `Guid` (INV-26). Returns `GenerationResult`; never publishes (INV-5).
5. The run-mode validates each emitted definition via `IContentValidator.Validate` (single-definition, in-memory — no live entities) and `ValidateEmitted` re-reads the output through the same fail-fast deserializers boot uses.
6. Prints counts + first 10 blueprint ids + validation result; returns `0` (clean) or non-zero (validation/write failure).

---

## B — Offline editor (`Hedron.Web`): Blazor component **or** JSON endpoint

**Trigger:** Designer opens the loopback Blazor app, or a client calls the loopback JSON API.

```mermaid
sequenceDiagram
    participant UI as Blazor component
    participant API as Api/ endpoint (HTTP JSON)
    participant Map as IContentDefinitionMapper&lt;TDto&gt;
    participant Cat as IContentDefinitionCatalog
    participant Idx as IContentReferenceIndex
    participant Val as IContentValidator
    participant W as I*ContentWriter
    participant WCL as IWorldContentLoader
    participant Store as IWorldManifestStore

    UI->>Cat: List(kind) / Load(kind, id) / CreateNew(kind, name)
    Note over Cat: served from the in-memory index; cold index sweeps once (see "Read semantics" below)
    Cat-->>UI: ContentSummary[] / ContentDefinition
    Note over UI: designer edits working copy (no catalog call)
    API->>Cat: List(kind) / Load(kind, id) / CreateNew(kind, name)
    Cat-->>API: ContentSummary[] / ContentDefinition
    API->>Map: ToDto(definition) / ToDefinition(dto, blueprintId)
    Note over API,Map: the endpoint's only own concern; kind dispatch lives in the mapper seam, not in Api/
    API->>Cat: SaveAsync / CreateAsync / DeleteAsync — the same verbs, same rules
    Note over API,Cat: result → status code (400 refused · 200/201 written · 404 absent); warnings never change it
    UI->>Cat: SaveAsync(definition)  [or SaveRoomAsync(room, bidirectional)]
    Cat->>Val: Validate(template)
    alt invalid
        Cat-->>UI: ContentWriteResult.Failed(errors)
    else valid (warn-but-allow)
        Cat->>Idx: BrokenFor(definition)
        Idx-->>Cat: BrokenReference[] (may be empty)
        Cat->>W: WriteAsync(template) (atomic tmp→rename)
        opt bidirectional room save
            Cat->>W: WriteAsync(targetRoom with inverse exit)
            Note over Cat,W: conflict → warn-and-skip (no overwrite)
        end
        Cat->>Cat: Invalidate() — drop the whole index
        Cat-->>UI: ContentWriteResult.Ok [+ Warnings if broken refs or bidir conflict]
    end
    UI->>Cat: DeleteAsync(kind, blueprintId)
    Cat->>Idx: Referrers(kind, blueprintId)
    Idx-->>Cat: ReferrerEdit[] (all referrers to cascade-clear)
    loop per referrer
        Cat->>W: WriteAsync(referrer with field cleared)
    end
    Cat->>Cat: File.Delete(target YAML)  [no EntityService / no SQLite]
    Cat->>Cat: Invalidate() — the cascade touched other definitions, so the whole index drops
    Cat-->>UI: ContentDeleteResult(DeletedPath, DeletedBlueprintId, CascadeEdits)
    UI->>Cat: RenameAsync(kind, oldId, newId)
    Cat->>Val: ValidateBlueprintId(kind, newId)
    opt kind == Room
        Cat->>Store: Read()  [before any write]
    end
    alt malformed or already-taken id, or (room) malformed world.yaml
        Cat-->>UI: ContentRenameResult.Failed(errors)  [oldId file intact, nothing written]
    else valid
        Cat->>Cat: build fresh template(newId), copy state, rewrite self-refs
        Cat->>W: WriteAsync(newTemplate)
        Cat->>Idx: Referrers(kind, oldId)  [self-reference excluded]
        Idx-->>Cat: ReferrerEdit[]
        loop per external referrer
            Cat->>W: WriteAsync(referrer with field rewritten oldId→newId)
        end
        opt room rename and world.yaml declares oldId
            Cat->>Store: UpdateAsync(startingRoomId = newId)
        end
        Cat->>Cat: File.Delete(oldId YAML)
        Cat->>Cat: Invalidate() — every rewritten referrer must be re-read
        Cat-->>UI: ContentRenameResult.Ok(CascadeEdits, Warnings)  [out-of-YAML advisories, no SQLite/config write]
    end
    UI->>Idx: SweepBroken()  [integrity page only]
    Idx-->>UI: BrokenReference[] (all broken edges across all kinds)
    UI->>WCL: ReloadAsync()  (see Flow 5)
    WCL-->>UI: ContentReloadResult
```

**Two callers, one set of operations.** The Blazor component and the JSON endpoint are peers on this
leg: both resolve the *same* `IContentDefinitionCatalog` and reach the same validation, id-minting,
cascade, and invalidation behavior. The endpoint adds exactly one thing of its own — DTO mapping,
which is unavoidable because `ContentDefinition` has no parameterless constructor, a derived get-only
id, and a polymorphic template — and delegates even that to `IContentDefinitionMapper<TDto>` so kind
dispatch stays out of the entry-point surface. **Neither caller publishes**: the endpoint is a
transport adapter, not an Initiator. The apply-to-live step at the bottom of this diagram is
therefore Blazor-only — an HTTP apply/reload endpoint *would* be an Initiator and is deliberately not
part of this surface. The JSON surface is scoped to the mob kind for writes plus read-only area/room
lookups and a power-readout projection; see [08-blazor.md](../08-blazor.md#the-authoring-http-surface-api). The mob DTO is a **strict full shape**: it has no `spawnRoomBlueprintId` (mob placement is a room spawn rule), and a body carrying it — or any unmapped member — is a `400` with nothing written.

**Concurrency on this leg (INV-31).** With a second caller, request threads join the Blazor circuits
as concurrent writers. Every catalog mutator runs under one `SemaphoreSlim(1,1)` spanning the write
cascade and the index invalidation that ends it; readers stay lock-free. See
the [`ContentDefinitionCatalog`](../../../Core/Modules/Authoring/Systems/ContentDefinitionCatalog.cs) doc comment for the full posture, including the
re-entrancy shape `CreateAsync` requires and the three out-of-catalog properties (atomic publish,
share-delete reads, thread-local deserializers) the lock-free read side depends on.

**Read semantics — coherent for catalog-mediated writes, not disk truth.**
`List`/`RoomsInArea`/`Load` are served from an in-memory index inside `ContentDefinitionCatalog`
(per-kind summary lists and a derived room→area map are corpus sweeps; the per-id definition map
fills one id at a time, on demand). **Every catalog mutator invalidates the whole index** — writes
cascade across files (delete clears fields on referrers, rename rewrites them, a bidirectional room
save writes an inverse exit on a *different* room), so entry-scoped invalidation cannot express
them. A read after any catalog write therefore observes both the write and everything its cascade
touched.

What this does **not** cover: writes that bypass the catalog. The `generate` CLI (leg A) runs in a
separate process, and the game host's `mk*`/`set*`/`dig` verbs write through the `I*ContentWriter`
family directly. Neither invalidates a running editor's index, so a long-running editor host can
serve a stale listing after an out-of-process write. The mitigation is the browser's explicit
**Refresh from disk** action (`IContentDefinitionCatalog.Invalidate`); the residual staleness is
[acknowledged debt](../../roadmap/backlog.md). The index guards its own consistency only — it does
not make the multi-file write cascade atomic.

**Steps.**
1. Page calls `IContentDefinitionCatalog.List(kind)` and renders the definition table. Counts for
   every kind are read **once per reload into page state**, never per rendered tab. The page also
   exposes **Refresh from disk** → `Invalidate()` + reload, for the out-of-process case above.
2. Page calls `Load(kind, blueprintId)` or `CreateNew(kind, name)`. No live entity created. On the
   New form, the author may instead type a deliberate id into the shared `BlueprintIdField`
   component (`CreateNew(kind, name, blueprintId)`); a blank id still falls back to the adhoc
   generator. A create-mode save routes through `CreateAsync` (step 4a) rather than the unguarded
   `SaveAsync` edits use.
3. Designer edits form fields; form holds a working copy (no catalog call yet).
4. On save: `SaveAsync(definition)` (or `SaveRoomAsync(room, bidirectional)` for rooms) validates,
   then writes YAML via `I*ContentWriter`. The live world is untouched. Invalid definitions block
   the write and return structured errors. Cross-reference misses are non-blocking: the file is still
   written, and `ContentWriteResult.Warnings` lists the dangling refs (warn-but-allow; INV-19).
   For a room, the catalog first captures the prior on-disk rules (inside the write gate). After the
   write, it judges each **new or changed** spawn rule against its area's designation
   (`AreaPlacementCheck.Judge` over a `CatalogPlacementSource`) and adds each finding to
   `Warnings`. Unchanged rules warn nothing, even after an area move.
   With `bidirectional: true`, the catalog also writes the inverse exit on each target room; if a
   target already has a *different* exit in the inverse direction, that paired write is skipped and
   a warning is added (warn-and-skip; no silent overwrite).
4a. On a create-mode save (step 2's deliberate-id path): `CreateAsync(definition)` runs
   `IContentValidator.ValidateBlueprintId` + a `IContentReferenceIndex.Resolves` uniqueness check
   before delegating to `SaveAsync` — refuses (no write) a malformed or already-taken id.
5. On delete: `DeleteAsync(kind, blueprintId)` queries `IContentReferenceIndex.Referrers` for every
   definition pointing at the target, rewrites each via the matching writer (clearing the dangling
   field), then calls `File.Delete` on the target YAML. **YAML-file-only — no `EntityService`,
   no SQLite delete, no live-world mutation (INV-22/23).** Returns `ContentDeleteResult` with the
   deleted path and each cascade edit; the UI renders a summary.
6. On rename: the editor's blueprint-id display offers a **Rename** action; confirming calls
   `RenameAsync(kind, oldId, newId)` — `IContentValidator.ValidateBlueprintId(kind, newId)` refuses
   a malformed id (no write); `IContentReferenceIndex.Resolves(kind, newId)` refuses a collision (no
   merge). On pass, a fresh `newId` file is written (state copied, self-referential fields rewritten
   `oldId → newId`), every external referrer found via `Referrers(kind, oldId)` is cascade-*rewritten*
   through the same writer path delete uses (best-effort, matching delete's posture), and the `oldId`
   file is deleted. **YAML-file-only** (INV-22/23) — out-of-YAML advisories (persistent player/item
   locations re-keying on `reload`; a specific note when the room matches
   `World:StartingRoomBlueprintId`) surface as `Warnings`, never a SQLite or config write. The world
   manifest is the exception that **is** rewritten: a room rename whose `oldId` is the `world.yaml`
   `startingRoomId` rewrites the manifest in the same gated operation (with an advisory), and a
   malformed `world.yaml` refuses a room rename before any write. Returns
   `ContentRenameResult`; the page navigates to the new id's edit route on success.
7. Integrity page: delegates to `ContentIntegritySweepService` (`Hedron.Web/Services/`), which runs
   `IContentReferenceIndex.SweepBroken()`, `IBalanceAuditSystem.Audit()` and
   `IAreaDesignationAudit.Findings()` on a background task and exposes a status snapshot the page
   polls — the sweeps are corpus scans and do not block the circuit. The first two do not read
   through the catalog; the designation audit reads disk through it. The page adds an
   "Out-of-designation placements" table with room and area edit links. Returns every
   broken edge across all kinds; UI tabulates them with edit links back to each offending
   definition's editor. The bulk conformance apply on the same page still runs on the circuit
   thread (recorded in [backlog.md](../../roadmap/backlog.md)).
9. **Spawn rules.** The room editor and the grid editor's room panel bind `RoomSpawnRulesEditor` to
   `RoomTemplate.SpawnRules` (rows: id, mob/item picker, count, delay; "Add rule" mints the id via
   `SpawnRuleIds.Mint`); the rule set is validated by `ContentValidator` (`SpawnRuleValidation`) on
   `SaveAsync`/`SaveRoomAsync`. The mob/item editors' **Spawns in** panel (`SpawnSitesPanel`) lists
   `ISpawnRuleAuthoring.SpawnSitesFor(kind, id)` and writes the room directly through
   `UpsertSpawnRuleAsync` (area→room "Add to room", blank id minted) / `RemoveSpawnRuleAsync` —
   both under the catalog write gate, refused with nothing written when invalid. An out-of-designation
   placement saves and shows as a warning (step 4). The **area editor** binds the area's designation
   and lists that area's findings (`IAreaDesignationAudit.Findings(areaBp)`) on load and after save.
8. "Apply": page calls `IWorldContentLoader.ReloadAsync()` on the **web host's own preview world** —
   [Flow 5](flow-05-content-reload.md); whole-or-nothing (a shape error is shown, nothing changes).
   The Server's live game world applies these edits on the Server's `reload` or a restart.

The `Hedron.Web` host runs `AddContentBootstrapHostedServices` only (content load + registry validation; no telnet/heartbeat/persistence). Loopback-only for v1.

---

## B1 — World page (`/world`, dev-world-foundation)

**Trigger:** Designer opens `/world` in `Hedron.Web`.

```mermaid
sequenceDiagram
    participant UI as World.razor
    participant Auth as IWorldManifestAuthoring (catalog)
    participant Val as IContentValidator
    participant Idx as IContentReferenceIndex
    participant Store as IWorldManifestStore

    UI->>Auth: Load()
    Auth->>Store: Read()
    Auth-->>UI: WorldManifestView (+ StartingRoomResolver preview over authored rooms)
    UI->>Auth: Preview(draft)  [no write]
    Auth-->>UI: WorldManifestView
    UI->>Auth: SaveAsync(manifest)
    Note over Auth: under the catalog write gate
    Auth->>Val: ValidateBlueprintId(Room, id)
    alt malformed id
        Auth-->>UI: ContentWriteResult.Failed  [nothing written]
    else valid id
        Auth->>Store: UpdateAsync(manifest)
        alt existing world.yaml malformed
            Store-->>Auth: refused  [file untouched]
            Auth-->>UI: ContentWriteResult.Failed
        else written (atomic)
            Auth->>Idx: Resolves(Room, id)  [unknown room → warning]
            Auth-->>UI: ContentWriteResult.Ok [+ Warnings]
        end
    end
    Note over UI: applies on reload / restart (Flow 5)
```

1. The page calls `IWorldManifestAuthoring.Load()` (the catalog) for the on-disk `world.yaml`, its path, any parse error, the `World:StartingRoomBlueprintId` fallback, and a `StartingRoomResolver` preview over the catalog's authored room ids; it lists rooms via `IContentDefinitionCatalog.List(Room)`.
2. Choosing a room (or "not declared") calls `Preview(draft)` — no write.
3. Save calls `SaveAsync(manifest)` under the catalog write gate: a malformed id refuses; the write goes through `IWorldManifestStore.UpdateAsync`, which refuses (file untouched) while the existing file is malformed; an unknown room saves with a warning; null writes no declaration.
4. The change applies on `reload` (Apply page) or restart — `ReloadAsync` re-reads `world.yaml` ([Flow 5](flow-05-content-reload.md)). No live entity or snapshot is touched by the page.

---

## B2 — Standards page (`/standards`, sim-1)

**Trigger:** Designer opens `/standards` in `Hedron.Web`.

Distinct from the catalog-backed editors above: the balance-standards document is a single
criteria file outside `IContentDefinitionCatalog` (seed OQ1 — no blueprint id, no delete-cascade)
and outside the compiled-rows `DefinitionRegistry` construction. No `reload` leg — edits apply on
the next host start (restart-to-apply), stated on the page.

```mermaid
sequenceDiagram
    participant UI as Standards.razor
    participant Store as IBalanceStandardsStore

    UI->>Store: Load()
    Store-->>UI: (BalanceStandardsDocument, Warnings)
    Note over UI: designer edits tunables / cells / tolerances (in-memory form)
    UI->>UI: PowerBudgetMath.TargetRange(candidateTunables, t, b, Character) / ContributionRange(...) — live preview, no DI mutation
    UI->>Store: SaveAsync(document)
    alt structural failure
        Store-->>UI: BalanceStandardsSaveResult(Success: false, Errors)
    else structural pass (mirror drift / unknown ability ids warn but allow)
        Store->>Store: atomic write (tmp → rename)
        Store-->>UI: BalanceStandardsSaveResult(Success: true, Warnings)
    end
    Note over UI: page states restart-to-apply — the composed oracle/registry singleton is unchanged until next boot
```

**Steps.**
1. Page calls `IBalanceStandardsStore.Load()` on init — the same store the boot-time DI factory
   uses (Flow 1, step 2), so the page always reflects on-disk truth, not the frozen boot-time
   singleton.
2. Designer edits tunables (weights, band span, reference base scores, tracked scores, the
   contribution ladder's per-kind fraction — today the item fraction — and the gear slot units), per-cell
   reference builds (gear bonuses, ability kit) and their "authored" flag, global/per-cell outcome
   tolerances, the band-drift tolerance, and the **playtest expectations** (global and per-(tier,
   band) metric thresholds, PT-2) — all in an in-memory form. The page maps the document to and
   from that form through `Hedron.Web/Services/StandardsForm` (`LoadForm`/`BuildDocument`), so a
   save carries every section, the expectations included.
3. The page previews each cell's derived whole-block `TargetRange` (character scale) and its full
   item-set contribution range (`ContributionRange(Item, …, share: 1)`), plus the derived "one full
   item set step" rung and a main-hand line at the candidate slot units (`GearBudget.Share`), live through the
   pure `PowerBudgetMath` statics over the candidate tunables (hoisted once per render) — never
   touching the DI-composed oracle. An invalid in-progress fraction or an out-of-table cell
   renders "—". The document's hunting ladder and `scaleOffsets` are carried through a save
   unedited, and a cell's gear bonuses stay **derived** unless the designer edits them (an edit
   makes them an override) — balance-calibration WP1; the page's ladder, offset and reference
   editors land in WP3.
4. On save: `SaveAsync(document)` re-validates. Structural failure (unknown score id,
   out-of-range/duplicate cell, `BandSpan` calibration violation, a band step ≤ 0, a non-positive or
   non-finite contribution-ladder fraction, an unknown contribution kind, negative tolerance) refuses the
   write and returns errors — no partial file. A structural pass always writes atomically
   (tmp → rename), even when mirror-drift or unknown-ability-kit warnings are present
   (warn-but-allow).
5. The page renders errors distinctly from warnings and shows the restart-to-apply notice.

---

## B3 — Conformance fitter (Integrity page, sim-5)

**Trigger:** Designer clicks **Preview fit** / **Apply** (or the bulk **Preview all flagged** / **Apply all flagged**) on a drifted row of the Integrity page's power-balance table.

```mermaid
sequenceDiagram
    participant UI as Integrity.razor
    participant Fit as ITemplateConformanceSystem
    participant PB as IPowerBudgetSystem
    participant Proj as I{Item,Mob}PowerProjectionSystem
    participant Cat as IContentDefinitionCatalog

    UI->>Fit: Preview(kind, blueprintId)
    Fit->>Cat: Load(kind, blueprintId)  [catalog index — coherent with catalog writes, not the boot-time registry]
    Cat-->>Fit: ContentDefinition
    Fit->>Proj: Project(template)
    Fit->>PB: Estimate / Classify(·, Mob) / TargetRange(·, Mob) (mob) · MeasureContribution / ContributionRange (item)
    alt already on target
        Fit-->>UI: ConformancePreview(AlreadyInRange)
    else scales toward the cell midpoint, verifies + bounded ±1 correction via Proj/PB
        Fit-->>UI: ConformancePreview(Fitted | NotFittable[reason])
    end
    UI->>Fit: ApplyAsync(kind, blueprintId)  [re-derives the fit via the catalog — never trusts the preview]
    Fit->>Cat: Load(kind, blueprintId)
    Fit->>Cat: SaveAsync(fittedDefinition)  [only when Fitted]
    Cat-->>Fit: ContentWriteResult
    Fit-->>UI: ConformanceApplyResult
    Note over UI: row marked "applied — pending reload"
    UI->>UI: designer runs Apply-to-live (Flow 5) separately
```

**Steps.**
1. Designer clicks **Preview fit** on a row the audit sweep flagged (or **Preview all flagged**, which loops this same call over every flagged entry). The page calls `ITemplateConformanceSystem.Preview(kind, blueprintId)` (or `PreviewFlagged()`).
2. The fitter loads the template through `IContentDefinitionCatalog.Load` — never the audit's boot-time registry; the catalog's index is invalidated by every catalog write, so this reflects the latest catalog-mediated state (see leg B's *Read semantics*) — projects it, and classifies its current power — a mob as a whole stat block on the **mob scale** (`Estimate` at its tier + `Classify(…, PowerScale.Mob)`, which reads the hunting offset through the oracle — balance-calibration), an item as a **contribution** on the item ladder (`MeasureContribution(Item, …)`, no tier baseline). Already on target → `AlreadyInRange`, no further work.
3. Otherwise it computes a closed-form uniform scale factor toward the target cell's midpoint (the oracle is the only source of target math: `Estimate`/`Classify`/`TargetRange` on the mob scale, with the tier term, for a mob — so a fitted mob lands at its authored cell's mob-scale midpoint; `MeasureContribution`/`ContributionRange(Item, …)` with tier term 0 for an item), rounds per field, and verifies/corrects via the real projection seam — `Fitted` with a field-by-field diff, or `NotFittable` with a reason.
4. The page renders the preview inline under the row: status, power/cell before→after (labelled "Contribution" for an item), per-field diff.
5. Designer clicks **Apply** (or **Apply all flagged**). The page calls `ApplyAsync`/`ApplyFlaggedAsync`, which **re-derives the fit through the catalog** (idempotent — a stale preview is never trusted) and, for a `Fitted` outcome, calls `IContentDefinitionCatalog.SaveAsync` — the identical validate-then-write, warn-but-allow path Flow B's editor save uses. `AlreadyInRange`/`NotFittable` write nothing.
6. The row is marked **applied — pending reload**; the audit table itself does not refresh (it still reflects the boot-time registry) until the designer runs the existing **Apply to live** page ([Flow 5](flow-05-content-reload.md)) — the same restart/reload-to-apply model as B2.

No event is published anywhere in this leg (INV-5) — the fitter and the catalog are domain systems that return results; the Blazor page is the initiating surface and consumes them directly.

---

## B4 — Visual grid area editor (`/area/{id}/grid`, world-editor-grid)

**Trigger:** Designer opens `/area/{blueprintId}/grid` (linked from `AreaEditor` and the browser's area rows).

```mermaid
sequenceDiagram
    participant UI as AreaGridEditor.razor
    participant Cat as IContentDefinitionCatalog
    participant Layout as IAreaLayoutSystem

    UI->>Cat: RoomsInArea(areaId) + Load(Room, id) per room
    Cat-->>UI: RoomTemplate[]
    UI->>Layout: Propose(areaId)
    Layout->>Cat: RoomsInArea(areaId) + Load(Room, id) per room
    Layout-->>UI: AreaLayoutProposal(Anchored, Proposed, Collisions)
    Note over UI: renders one Z-layer — solid (anchored) / dashed (ghost) cells,<br/>adjacent exits as edge tabs, vertical/non-adjacent exits as badges

    alt create (click empty cell)
        UI->>Cat: CreateNew(Room, name); set AreaId + cell coords
        UI->>Cat: SaveRoomAsync(room, bidirectional: false)
    else connect (select room, click an adjacent occupied cell)
        UI->>Layout: ConnectAsync(selectedId, clickedId)
        Layout->>Cat: SaveRoomAsync(fromRoom, bidirectional: true)
        Layout-->>UI: AreaConnectResult(Outcome, Direction, Errors, Warnings)
        Note over UI,Layout: the policy lives in ConnectAsync;<br/>NotAdjacent / RoomNotFound → the page moves the selection instead
    else disconnect (click an edge tab or exit badge)
        UI->>Cat: RemoveRoomExitAsync(roomId, direction, bidirectional: true)
    else edit (detail panel: BlueprintIdField + RoomBasicsFields + RoomExitsEditor)
        UI->>Cat: SaveAsync(definition) or SaveRoomAsync(room, bidirectional)
    else rename (Rename action in detail panel)
        UI->>Cat: RenameAsync(Room, oldId, newId)
    else delete
        UI->>Cat: DeleteAsync(Room, id)
    else apply layout (shown while ghosts exist)
        UI->>Layout: ApplyProposalAsync(areaId)
        Layout->>Cat: SaveRoomAsync(room, bidirectional: false) per coordless room
        Layout-->>UI: AreaLayoutApplyResult(Written, Warnings)
    end
    UI->>UI: reload (re-derive rooms + proposal via the catalog; each write invalidated its index)
```

**Steps.**
1. The page loads the area's rooms (`RoomsInArea` + `Load` per room) and calls `IAreaLayoutSystem.Propose(areaId)` — a pure, deterministic BFS proposal over the exit graph (never writes).
2. The grid renders the selected Z-layer: anchored rooms as solid cells, proposal-only rooms as dashed ghost cells, adjacent-cell exits as clickable edge tabs, Up/Down and non-adjacent/cross-area exits as clickable badge chips, coordinate collisions (from `proposal.Collisions`) as a flagged red cell. A Z-layer switcher steps through the layers present plus one above/below.
3. **Create:** click an empty cell → inline name panel → `CreateNew(Room, name)`, set `AreaId` + the clicked cell's coordinates, `SaveRoomAsync(bidirectional: false)`.
4. **Connect:** select a room, click an adjacent occupied cell → `IAreaLayoutSystem.ConnectAsync(selectedId, clickedId)`. The whole connect *policy* lives in the system (authoring-api-surface WP1): it derives the direction from the two rooms' laid-out positions — authored coordinates, or a coordless room's cell in this area's `Propose` proposal, so the gesture agrees with the ghost the author sees — sets the exit, and writes via `SaveRoomAsync(bidirectional: true)`, inheriting its conflict policy. Refusals are results, not exceptions: `NotAdjacent` (including a target laid out in a different area) and `RoomNotFound` mean "not a connect gesture", and the page answers by moving the selection; only `WriteFailed` surfaces errors. **The page must not derive the direction itself** — an architecture guard fails the build on `DirectionExtensions.FromOffset` anywhere under `Hedron.Web/`.

   Adjacency is judged in all three axes. That is a **behavior change** from the pre-WP1 grid, which passed `dz = 0` unconditionally: selecting a room, switching Z layer, and clicking a cell used to write a *horizontal* exit between rooms on different planes (a latent bug, reachable because the selection survives the layer switcher). The same change grants a vertical connect gesture the grid never had — select at Z=0, switch to Z=1, click the same cell, and `Up` is written.
5. **Disconnect:** click an edge tab or exit badge → `RemoveRoomExitAsync(roomId, direction, bidirectional: true)` — the mirror of step 4's bidirectional add.
6. **Detail panel:** selecting a cell shows the shared `BlueprintIdField` + `RoomBasicsFields` + `RoomExitsEditor` components (the same ones `RoomEditor` uses) — full-fidelity, including non-adjacent/vertical/cross-area exits; Save uses `SaveAsync`/`SaveRoomAsync` exactly like `RoomEditor`.
7. **Delete:** confirm in the detail panel → `DeleteAsync(Room, id)` — the existing cascade clears referrers.
7a. **Rename:** the detail panel's `BlueprintIdField` offers the same Rename action `RoomEditor` does → `RenameAsync(Room, oldId, newId)`; on success the selected room id updates to `newId` and the grid reloads (blueprint-id-editing).
8. **Apply layout:** shown while any ghost cells exist → `ApplyProposalAsync(areaId)`, which re-derives the proposal through the catalog and writes coordinates for every still-coordless room, best-effort per room. Its per-room `Load`→write loop stays O(N) despite whole-index invalidation because the catalog's per-id map fills on demand — a `Load` after an invalidation is one file read, not a corpus sweep.
9. Every action ends with a full reload (rooms + a fresh `Propose` call) so the grid always reflects the latest catalog-mediated state — each action's write invalidated the index (see leg B's *Read semantics*; content written out of process needs the browser's explicit refresh). Apply-to-live remains the existing, unchanged reload leg ([Flow 5](flow-05-content-reload.md)).

No event is published anywhere in this leg (INV-5) — `IAreaLayoutSystem` and the catalog are domain systems that return results; the Blazor page is the initiating surface. The registry-validation sweep's coordinate-collision **warning** (warn-but-allow, `ValidationReport.Warnings`) is a separate boot-time check backed by the same `RoomCoordinateCollisions` helper the proposal's `Collisions` field uses — see [`docs/architecture/checklist.md`](../checklist.md) INV-19 and [Flow 1](flow-01-server-startup.md).

---

## B5 — Help topics page (`/help-topics`, help-topics)

**Trigger:** Designer opens `/help-topics` in `Hedron.Web`.

```mermaid
sequenceDiagram
    participant UI as HelpTopics / HelpTopicEditor.razor
    participant Auth as IHelpTopicAuthoring
    participant Reader as IHelpTopicLayerReader
    participant Builder as HelpTopicSetBuilder
    participant World as world help/ (YamlDefinitionDirectory)

    UI->>Auth: List() / Load(id)
    Auth->>Reader: ReadLayers()  [engine root, then world root — disk, every call]
    Auth->>Builder: Build(layers, verb tokens)
    Auth-->>UI: topics (origin, file) + diagnostics
    UI->>Auth: Preview(draft)  [no write; rendered via the telnet formatter, colour off]
    alt engine topic
        UI->>Auth: OverrideAsync(id)
        Note over Auth: under the Help write gate
        Auth->>World: WriteAsync(<id>.yaml) — copy of the engine topic
    else world topic
        UI->>Auth: SaveAsync(draft, previousId?) / DeleteAsync(id)
        Note over Auth: under the Help write gate
        Auth->>World: WriteAsync(<id>.yaml), then Delete(old/misnamed file) — or Delete
    end
    Auth-->>UI: ContentWriteResult (+ R10 warnings for the topic)
    Note over UI: applies on reload / Apply (Flow 5: content reload participants)
```

1. The list page calls `IHelpTopicAuthoring.List()`: the reader reads both layers from disk on every call (disk is the editor's truth; the game's registry reflects only the last load), and the same pure `HelpTopicSetBuilder` the reload participant uses merges them and reports diagnostics — so the page shows exactly what the next load will produce.
2. The editor page loads one topic (`Load(id)`). An **engine** topic is read-only with **Override**, which copies it into the world layer (refused when a world copy exists). A **world** topic is editable; one that overrides an engine topic says so, and **Delete** restores the engine version.
3. Every field change re-renders `Preview(draft)` through the engine's own telnet formatter (colour off), the same `HelpTopicRendering` mapping `help` uses — no write.
4. **Save** validates (id, title and body required; id token rules), then writes `<world>/<id>.yaml` under the Help module's `SemaphoreSlim(1,1)` gate; a rename, or a topic that lived in a differently named file, deletes the old file after the new write succeeds. The result carries the topic's R10 warnings (verb collisions, unresolved `seeAlso`, …). The engine layer is never written.
5. The change applies on `reload` (Apply page) or restart, where the help-topic reload participant rebuilds the game's snapshot ([Flow 5](flow-05-content-reload.md)). The Apply page lists any participant diagnostics.

No event is published (INV-5); no entity is touched (INV-12/23) — help topics are YAML definitions.

---

## Invariants

- INV-5: `IContentGenerationSystem`, `IContentDefinitionCatalog`, `IAreaLayoutSystem`, and `IContentReferenceIndex` return results; they never touch the event bus.
- INV-8: no authoring logic in the run-mode CLI or Blazor components — everything lives in the Core systems.
- INV-10: the `generate` run-mode is a no-chain Initiator: composes, runs one operation, writes files, exits; publishes nothing.
- INV-12 / INV-23: YAML only — no `EntityService.CreateEntity`, no `PersistentEntity`, no SQLite in either path. **`DeleteAsync`/`RenameAsync` are YAML-file-only**: they call `File.Delete`/`File.Move` + `I*ContentWriter` rewrites and never invoke `EntityService.DestroyEntity`, no SQLite write, and no live-world mutation. `RenameAsync`'s out-of-YAML advisories (persistent player/item locations, `World:StartingRoomBlueprintId`) surface as warnings, never a write; its one non-template referrer write is the `world.yaml` manifest (content YAML, not config), rewritten under the same gate.
- INV-19: the four cross-definition reference edges (room→area, exit→room, area→room, room.spawnRules[<rule id>]→{mob,item}) are declared once in `IContentReferenceIndex`'s edge set and drive all consumers (delete-cascade, rename-cascade, save-warn, integrity sweep, filter-association) without per-edge code paths. The spawn-rule edge is two-kind — `Referrers` matches either target kind; `SweepBroken`/`BrokenFor` flag broken only when neither resolves (blueprint-id-editing).
- INV-26: all randomness in `ContentGenerationSystem` flows through `SeededRandom`; blueprint ids are counter-derived; no wall clock read. Fixed-seed run is byte-reproducible.
- **Warn-but-allow:** a `SaveAsync`/`SaveRoomAsync` result with `Success = true` may carry a non-empty `Warnings` list — these are cross-reference notices, not errors; the file was still written. Structural failures are still `Success = false` / no write.
- **Bidirectional warn-and-skip:** when `SaveRoomAsync(bidirectional: true)` encounters a target room that already has a *different* exit in the inverse direction, that paired write is skipped and a warning is added. The source room's own file is always written. No silent overwrite.
- **Rename refuse-on-collision (blueprint-id-editing):** `RenameAsync`/`CreateAsync` never merge — a malformed or already-taken `newId` refuses with no write at all (the `oldId` file, if any, is left untouched). The cascade itself stays best-effort/non-transactional, matching `DeleteAsync`'s existing posture (a per-referrer failure is logged and skipped, not fatal).
- **B2 refuse-vs-warn (sim-1):** `IBalanceStandardsStore.SaveAsync` mirrors the same posture at the document level — structural failure refuses the write entirely (`Success = false`, no file), never a partial file; mirror-drift and unknown-ability-kit notices warn but allow the write.

## Cross-references

- Systems: [`content-tooling.md`](../../features/admin-authoring/content-tooling.md) (catalog, validator, layout, content writers), [`power-budget-system.md`](../../features/progression/power-budget-system.md) (`IBalanceStandardsStore`/`IBalanceStandardsRegistry`), [`help-topics.md`](../../features/help/help-topics.md) (`IHelpTopicAuthoring`, B5).
- Roadmap: [`../../roadmap/completed/blueprint-id-editing.md`](../../roadmap/completed/blueprint-id-editing.md) — as-built record for the rename leg, choose-at-creation, and the two-kind spawn-rule edge.
- Feature: [`../../features/admin-authoring/content-tooling.md`](../../features/admin-authoring/content-tooling.md) · [`../../features/admin-authoring/content-authoring.md`](../../features/admin-authoring/content-authoring.md) · [`../../features/progression/power-budget-system.md`](../../features/progression/power-budget-system.md) (the standards registry the B2 leg edits).
- Related flow: [Flow 5 — content reload](flow-05-content-reload.md) (the apply leg the Blazor editor reuses) · [Flow 1 — server startup](flow-01-server-startup.md) (where a B2 save takes effect on next boot) · [Flow 33 — simulation run journey](flow-33-simulation-run.md) editor leg (sim-3) — a second content-tooling journey carrying an editor-surface trigger alongside its headless run-mode, mirroring this flow's own CLI/editor duality.
