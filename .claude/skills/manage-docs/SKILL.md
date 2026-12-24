---
name: manage-docs
description: Use when creating, updating, moving, or trimming any Hedron documentation — feature docs, split-out system docs, canonical runtime flows, reference catalogs, implementation plans, or roadmap/completed records. Covers the doc taxonomy (where each fact lives), which template to use, the disintegrate-on-ship plan lifecycle, and the link-don't-duplicate discipline. Invoke whenever a change touches docs/, including as the doc step of a slice.
---

# Manage Docs

The single entry point for documentation work in Hedron. The docs are treated like code: **one fact, one home; one doc, one job; link, don't duplicate; no silent staleness.** This skill carries the *method*; it carries **no copy** of the invariant list — it reads [`docs/architecture/checklist.md`](../../../docs/architecture/checklist.md) (the `INV-27`–`INV-30` series) live and cites by id, and defers the full rationale to [`docs/architecture/09-documentation.md`](../../../docs/architecture/09-documentation.md).

## Where each kind of fact lives (pick the bucket first)

| You are documenting… | Home | Template |
|---|---|---|
| A player-facing **capability** (holistic, orchestration-level) | `docs/features/<feature>/<feature>.md` | `templates/feature.md` |
| **How a system works** (the living design) | the feature doc; `docs/features/<feature>/<system>.md` only when the feature doc gets too long | `templates/system.md` |
| One of the **six engine-wide flows** (a feature's own path stays in its feature doc) | `docs/architecture/flows/<name>.md` | `templates/flow.md` |
| The **build plan** for a slice (transient) | `docs/implementation-plans/<slug>.md` | `templates/implementation-plan.md` |
| A shipped slice's **history + decisions** | `docs/roadmap/completed/<slice>.md` | `templates/completed-record.md` |
| A **foundational/cross-cutting rule or concept** | `docs/architecture/00`–`08` + the rule in `checklist.md` | — (edit in place) |
| A **forward design model** spanning many slices | `docs/design/<model>.md` | — |

If a fact doesn't fit its bucket, it moves to the bucket that owns it (`INV-30`). The canonical taxonomy and the feature list are [`docs/features/README.md`](../../../docs/features/README.md); the navigation doc-map is the Related Documents table in [`docs/architecture/00-overview.md`](../../../docs/architecture/00-overview.md). Don't fork either.

## The four discipline rules (every doc)

1. **Link, don't duplicate.** A one-line summary + link is allowed; an authoritative-sounding restatement is not (`INV-27`). Never restate an invariant outside `checklist.md` — cite `INV-n`. Never reproduce a flow's mermaid outside `flows/`.
2. **Link interfaces; don't dump them.** An implementer will open the `.cs` anyway, and it self-documents. Reference `I<X>.cs` and describe *behavior and invariants* in words — do not paste method signatures into a doc.
3. **Planned is not shipped** (`INV-29`). Idealized/not-yet-built designs go in the matching `*-planned.md` companion, clearly labeled — never in the implemented catalog.
4. **No silent staleness.** A doc is current, or explicitly marked (trimmed/superseded/archived). When code moves, its docs move in the same change.

## Disintegrate-on-ship (when a slice lands)

An implementation plan is a **transient build artifact**, deleted on ship (`INV-28`). At close-out (driven by the `sync-roadmap` skill), distribute its content and delete it:

1. **Behavior and design →** the [`features/`](../../../docs/features/) feature doc (create or update).
2. **A change to one of the six flows →** that `flows/` file.
3. **Decisions, rationale, as-built →** `roadmap/completed/<slice>.md` — the **single historical artifact**. *Verify it captures the slice's design decisions (enrich if missing) BEFORE deleting the plan.*
4. **Delete** the plan from `implementation-plans/`.

There is no retained trimmed spec. Present truth lives in the living docs; history lives in `roadmap/completed/`.

## Moving or renaming docs — link integrity

A restructure's top failure mode is dangling links. Whenever you move/rename/delete a doc:
- repoint every inbound link (search the path segment across `docs/` and `.claude/`);
- after the change, run the doc-drift gate and resolve every finding before you're done.

## The doc-drift gate

[`doc_drift.py`](doc_drift.py) is the mechanical half of doc upkeep. Run it from the repo root (`python3` on Linux):

```bash
python .claude/skills/manage-docs/doc_drift.py        # vs the merge-base with master; --base REF to override
```

It diffs the working tree against the base and reports, exiting non-zero on any finding:

- **LINKS** — dangling local Markdown links in `docs/`, `.claude/`, `content/`, `CLAUDE.md`, `README.md`.
- **SYMBOLS** — C# types and members the diff removed that no longer exist in code but are still named in living docs, tooling or code comments.
- **PATHS** — deleted or renamed files whose old name is still mentioned.
- **FLOWS** — flows the slice's plan lists under **Flows introduced or modified** (and does not mark *unchanged*) that the diff never touched. This works even after `sync-roadmap` deleted the plan. The heading may carry a suffix.
- **CATALOGS** — a generated reference catalog that differs from the code. Regenerate it; never edit it by hand.

History is exempt from SYMBOLS and PATHS: `roadmap/completed/`, `done.md`, `archive/` and in-flight plans may name what no longer exists.

Run it after every doc pass and **before the code-review gate**. Treat a clean run as a floor, not a review. It cannot tell whether a flow's prose still describes the behaviour, only that it was touched and names nothing that's gone. One run at the end replaces hand-enumerated sweep lists. Don't keep a per-file checklist of doc sites; fix what the gate reports, then do the judgment pass.

## Generated catalogs

[`gen_catalogs.py`](gen_catalogs.py) writes `systems.md`, `handlers.md` and `components.md` in `docs/reference/` from the code. A row's summary is the first sentence of the type's XML `<summary>`; a dash means it has none.

```bash
python .claude/skills/manage-docs/gen_catalogs.py [systems] [handlers] [components]   # no names = all three
python .claude/skills/manage-docs/gen_catalogs.py --check                             # exit 1 if stale, writes nothing
```

The drift gate only checks a catalog that carries the generated header.

## Templates

Copy from [`templates/`](templates/) and delete the guidance comments. Keep docs terse and well-anchored (stable headings to deep-link). The templates encode the discipline rules above — follow their structure so docs stay uniform.

## Keep tooling current (`INV-20`)

If a change alters a pattern a skill or agent teaches, update that `.claude/` file in the same PR. If it alters the doc taxonomy or lifecycle, update [`09-documentation.md`](../../../docs/architecture/09-documentation.md) and this skill — they move together.
