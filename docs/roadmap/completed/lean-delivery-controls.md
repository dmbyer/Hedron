# Lean delivery controls (completed)

> Implemented on branches `claude/lean-delivery-controls-planning-815b7b` (plan, [#207](https://github.com/dmbyer/Hedron/pull/207)), [#208](https://github.com/dmbyer/Hedron/pull/208) (policy) and `claude/lean-delivery-controls-b7ebd7` (cleanup), 2026-12-23. Living docs: [documentation map](../../architecture/09-documentation.md), [testing strategy](../../architecture/07-testing.md), [checklist](../../architecture/checklist.md).

## Outcome

Slices now produce less documentation and fewer tests, and production C# gets a bug-focused review before merge. The systems, handlers and components catalogs are generated from the code, six engine-wide flows remain, and `done.md` is one line per slice.

## Behavior digest

Measured 2026-12-23: the median PR that changed production code also touched 30 markdown files, plans were about 70% of doc writing, and none of about 1,770 unit tests caught that a melee counterattack couldn't kill a mob spawned at server start ([#173](https://github.com/dmbyer/Hedron/pull/173)).

- **Documentation.** Catalogs are a generated index (R1). About six flow docs (R2). One doc per feature (R3). `completed/` records decisions and `done.md` is one line (R4). Small slices take a short brief and larger plans aim for about 6,000 tokens (R5). Only a false statement about behavior or a rule blocks a merge (R6).
- **Comments**, on code a slice already changes (R7–R9): say why, one line per public interface member, no slice history.
- **Tests.** Behavior is proven first through the real composition (R10); unit tests cover math, edge cases, saved data and validation (R11); tooling is tested on its result (R12); balance tests check relationships (R13); a bug that reached play gets a real-path test (R14); no on-touch backfill (R15).
- **Review.** Production C# gets a `bug-reviewer` run beside the architecture gate (R16).

## Shipped pieces

| Surface | Location |
|---|---|
| Rules, process docs, agents, skills, templates | `docs/`, `.claude/`, `CLAUDE.md` |
| Bug-focused review agent | `.claude/agents/bug-reviewer.md` |
| Catalog generator | `.claude/skills/manage-docs/gen_catalogs.py` |
| CATALOGS drift check | `.claude/skills/manage-docs/doc_drift.py` |
| Six kept flows and the retired-flows table | [`flows/README.md`](../../architecture/flows/README.md) |

## Tests shipped

None: no production C#. The generator was checked by repeat runs and by `--check` failing on a hand edit; `dotnet test` was green (2901). Bot check: `none`, no engine or content change.

## Decisions

- **Kept flows** are startup, command, persistence flush, reload, heartbeat and combat, with their old numbers, so "Flow N" mentions in code and history still resolve through the retired table. Renumbering was rejected.
- **Generator** is a Python script that writes three catalogs whole, with no CI step. A C# tool was rejected (production path, second build). `commands.md`, `archetypes.md` and `*-planned.md` stay hand-written.
- **Bug review** is a read-only agent pinned to Opus, on the full path only. The built-in `/code-review` was rejected: it uses the session's model and isn't versioned here.
- **Short brief** is for one work package with no new seam, event, saved shape or content schema.
- **Comment policy** never blocks; a new invariant was rejected. A bug's hiding assumption is written as a present-tense constraint, not history.
- **Exact simulation pins** stay until a change would move one.
- **Drift script** stays a merge gate; advisory was rejected.
- **Two PRs** with the catalogs and retiring flows frozen between them; one large PR was rejected.
- **Harvesting** moved a fact only if it described behavior or a constraint, wasn't visible in the interface or its XML docs, and wasn't already in the feature doc.

## Deviations / Follow-ups

- SR-4 dropped "catalog entry", since generated catalogs have no entry to promise.
- The architecture reviewer can't see whether `bug-reviewer` ran, so it blocks on a confirmed, unfixed bug it is told of.
- Fixed the reviewer's INV-20 glob and a false "already covered at Tier 1" claim.
- The short brief also holds the player-facing sample and names a changed flow; `doc_drift.py` does not check flows named there. Reviewers diff against `origin/master`.
- Harvesting fixed false statements in feature docs: a component migration that doesn't exist, the fitter's seam count, pickup clearing `BlueprintComponent`, `drop` saving, and ability target protection.
- The `done.md` fact check was scripted, with manual review of what it flagged.
- Follow-ups in [`backlog.md`](../backlog.md): whether the cut went too far, and a protected-mob targeting gap.
- Stale code comments left, since this slice changed no C#: `HandlerPriority`, `ArchetypeRegistry` ("startup migration"), `IAttributeSystem` (HP floor -10, really -200), `IAccountSystem.CreateCharacterAsync` ("marks both dirty"), `ShopInteractionHandler` (`ShopStockComponent`). Fix on touch.
