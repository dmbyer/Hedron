# Documentation Architecture

> Governs how Hedron's docs and agent tooling are organized, what each surface owns, and how they stay current. **Docs are treated like code:** single responsibility, single source of truth, minimal traversal, no silent staleness. AI-first, human-second.
>
> This file is the *explanation*. The enforceable rules live in [`architecture/checklist.md`](checklist.md) (the documentation-discipline invariants, `INV-27`–`INV-30`) and are checked by the `architecture-reviewer` agent on every slice — the same mechanism that keeps engine architecture on-target. Drift is caught at the per-slice gate, not by periodic audit: `doc_drift.py` exits clean, and a doc blocks a merge only when it says something false about behavior or a rule.

## Why this exists

A growing codebase accretes overlapping docs: the same rule restated in three files, plans that freeze into stale half-truths, catalogs that mix what-exists with what-was-once-imagined. Left alone, that forces a wholesale audit every few months. This spec is the contract that prevents it: each fact has one home, each doc has one job, and the per-slice review enforces both so long stretches can pass without a comprehensive review.

## Principles

1. **Single source of truth.** Every fact has exactly one authoritative home. Other docs *link* to it; they never restate it as if authoritative.
2. **Separation of concerns.** Each surface has one responsibility (see taxonomy). Content that doesn't fit its bucket moves to the bucket that owns it.
3. **Minimal traversal, no duplication.** Prefer one hop to the authority over a local copy. A one-line summary *plus a link* is allowed; an authoritative-sounding restatement is not.
4. **AI-first, human-second.** Optimize for an agent loading the smallest correct context: terse, well-anchored sections; catalog-over-prose where a catalog suffices; stable headings to deep-link.
5. **Lifecycle honesty.** A doc is either current, or explicitly marked (trimmed / superseded / archived). No silent staleness.

## Taxonomy

| Surface | Owns (single responsibility) | Belongs here | Does **not** belong here | Primary consumer |
|---|---|---|---|---|
| [`CLAUDE.md`](../../CLAUDE.md) | Entry point + AI directives + a *day-to-day summary* of the rules | Pointers, ground-rule summaries (each linking to its INV), where-to-read order | An authoritative rule copy; per-feature detail; history | Every agent session (always loaded) |
| [`architecture/`](./) `00`–`08` | Foundational, cross-cutting, slice-independent design (layers, ECS, events, pitfalls, config, persistence, testing, the web/UI host tier) | The *explanation* of how the engine is shaped | Per-feature framework designs; runtime traces; invariant restatements | Anyone writing a system/handler/event |
| [`architecture/checklist.md`](checklist.md) | **The only** authoritative invariant list | Every `INV-n` (invariants) and `SR-n` (spec-review heuristics), terse and checkable | Long explanations (those link out to `00`–`08`) | `architecture-reviewer`, planner gates |
| [`features/`](../features/) | One **feature doc** per player-facing capability; a `<system>.md` is split out only when it gets too long | "What feature X is, how it composes its systems and how it works" (the living design) — one folder per capability, spanning modules as needed | Cross-cutting rules (→ `00`–`08`); the catalog of what exists (→ `reference/`); transient build plans (→ `implementation-plans/`) | Anyone learning or extending a feature; implementers around it |
| [`design/`](../design/) | Cross-cutting **forward design models** spanning many future slices (precede implementation plans) | A scenario-spanning "north-star" model; a clearly-labeled draft with a graduate/trim lifecycle | Authoritative rules (→ `checklist.md`); single-feature design (→ `features/`); single-scenario behavior (→ `implementation-plans/`) | Planner; designers scoping a multi-slice feature |
| `architecture/flows/` | Runtime call-chain *traces* of the six engine-wide flows (`INV-17`) | "If X happens, what executes and in what order," for a flow that crosses many modules | Static structure; design rationale; a single feature's path (→ `features/`) | Anyone tracing behavior; `implementation-planner` |
| [`reference/`](../reference/) | Terse index of **what exists** (entry rules: `INV-16`). `gen_catalogs.py` writes the systems, handlers and components catalogs from the code; regenerate when the drift gate reports CATALOGS | Implemented components/systems/handlers/archetypes/commands | Idealized API for unbuilt features (segregate into a clearly-labeled `*-planned.md` companion file) | Planner ("what can I reuse?"); reviewers |
| [`implementation-plans/`](../implementation-plans/) | Desired behavior + the build plan — a **transient** per-slice artifact | One scenario per file while in-flight; **deleted on ship** (content disintegrates to `features/`, `flows/`, `roadmap/completed/`) | A *permanent* home for behavior specs or flow diagrams | Designers; planner; spec-review gate |
| [`roadmap/`](../roadmap/) | Direction, status, ledger, deferred work, shipped history | `plan.md` (strategy/focus), `done.md` (ledger), `completed/` (per-slice history + decisions), `backlog.md` (deferred) | Rule definitions; in-flight behavior specs (→ `implementation-plans/`) | Anyone asking "what's next/done/deferred/why" |
| [`deployment/`](../deployment/) | Setup **around** the engine: hosting it, and optional contributor tools | Container and hosting plans; setup guides for optional local tooling | Engine settings (→ `05-configuration.md`); feature behavior (→ `features/`) | Contributors setting up a machine |
| [`archive/`](../archive/) | Retired approaches & point-in-time audits | Superseded designs, kept for history with a banner | Anything currently authoritative | Rarely; historical reference only |
| [`.claude/skills/`](../../.claude/skills/) | Recurring **patterns** (how to add a component/command/…) **and interactive exercises** (run in-thread, can probe the user) | A short how-to restatement of a rule, or the method + interactive workflow for an in-thread exercise | A *fork* of the rule (it links to and tracks the rule) | The main-thread agent (and the user it converses with) |
| [`.claude/agents/`](../../.claude/agents/) | Recurring **autonomous exercises** (review, plan) | Role, workflow, output format for a spawned exercise that returns one result | Inline rule copies (agents read `checklist.md` live); interactive back-and-forth (a spawned agent can't pause for user input) | Spawned via the `Agent` tool |
| [`.claude/commands/`](../../.claude/commands/) | Recurring **tasks** (one-shot invocations) | A thin wrapper that invokes an agent/skill | A private copy of the wrapped agent's workflow or output format | The user, via `/command` |

## Where each kind of fact lives (single source of truth)

| Fact | Authoritative home | Everyone else |
|---|---|---|
| An architectural rule / invariant | `architecture/checklist.md` | links by `INV-id` |
| Explanation of a layer / ECS / event / config / web-host concept | `architecture/00`–`08` | links to the section |
| The testing strategy / test-vs-skip rubric | `architecture/07-testing.md` | links to it |
| A feature's holistic capability doc | `features/<feature>/<feature>.md` | links to it |
| A system's living design | the feature doc (`features/<feature>/<system>.md` only when split out) | links to it |
| A runtime call chain | one of the six flows in `architecture/flows/`; any other path, its feature doc | references "Flow N"; never reproduces the diagram |
| What components/systems/handlers/etc. *exist* | `reference/` (implemented) | links to the row |
| An idealized/planned API not yet built | `reference/<catalog>-planned.md`, clearly labeled | links, never implies it exists |
| A cross-cutting forward design model (spans many future slices) | `design/<model>.md`, a clearly-labeled draft | links; graduates to `features/` / `architecture/` as spines land |
| How world prose is written (voicing, brevity, accessibility rules H1–H8) | `design/world-prose-standards.md` | cites H-ids; the `write-world-prose` skill links, never restates |
| One world's prose choices (setting, lexicon, area briefs) | `content/world/style/` | the skill reads it; no engine code does |
| Desired behavior (in-flight) | `implementation-plans/<slug>.md` (transient; deleted on ship) | links while in-flight |
| A shipped slice's history & design decisions | `roadmap/completed/<slice>.md` | links if rationale is relevant |
| Direction / status / ledger | `roadmap/` | links to it |
| A retired approach | `archive/` | links if history is relevant |

## Duplication policy

- **Allowed:** a one-line summary that links to the authority. CLAUDE.md's ground-rule summaries are the canonical example — they exist because CLAUDE.md is always loaded, but each points to its `INV`.
- **Forbidden:** restating an invariant in your own words anywhere but `checklist.md`; reproducing a flow diagram outside `architecture/flows/`; maintaining a second copy of the navigation doc-map.
- **Summary vs. enforcement split:** CLAUDE.md *summarizes*; `checklist.md` *defines*. If they disagree, the checklist wins and the summary is fixed in the same change.

## Implementation-plan lifecycle (disintegrate-on-ship)

An implementation plan ([`implementation-plans/`](../implementation-plans/)) is a **transient build artifact**, not a durable home. It moves through three states:

1. **`planned`** — behavior spec + build plan drafted; no code.
2. **In-flight** (`planned`/`partial`) — the *single per-slice work artifact*: behavior spec **plus** implementation plan, "Test plan / Verification," "Cross-cutting surfaces stressed" and "Flows introduced or modified" (or the short brief's "Surfaces and tooling" line). This fused form is intentional — it is what the planner, the spec-review gate, and `implement-plan` operate on. Flow content **references `architecture/flows/<flow>`; it never reproduces the diagram.**
3. **`implemented` → disintegrated** — at slice close-out, `sync-roadmap` **distributes** the plan's durable content into the living docs and then **deletes the plan**:
   - behavior / orchestration → the [`features/`](../features/) feature doc;
   - a change to one of the six flows → that [`architecture/flows/`](flows/) file;
   - **decisions, rationale, as-built record → [`roadmap/completed/<slice>.md`](../roadmap/completed/)** — the single historical artifact, *verified to capture the slice's design decisions before the plan is deleted*.

   No trimmed spec is retained. Present truth lives in the living docs; history lives in `roadmap/completed/`. A shipped feature later superseded by a redesign has its living docs updated to the new truth and its prior decisions kept (or banner-linked) in `roadmap/completed/` — never left silently stale.

**The durable surfaces divide cleanly.** **Feature docs** answer *what a capability is and how it works* (holistic, player-facing); **flows** answer *where to look* to follow a cross-module path; **`roadmap/completed/`** records *what was built and why* (history). The implementation plan is the scaffolding that produces them, then is removed.

## Maintenance triggers (what to update, when, enforced by what)

| When you… | Update (only) | Enforced by |
|---|---|---|
| add or change an architectural rule | `checklist.md` (+ link from its explanation doc) | `INV-15`, reviewer |
| add/rename/remove a system, handler, component, or event | the feature doc, for a fact the code can't show | `INV-16` |
| change one of the six canonical flows | that `architecture/flows/` file (body **and** mermaid) | `INV-17` |
| ship a slice | distribute the plan's design into its `features/<feature>/` feature doc and any canonical flow it changed; record decisions/as-built in `roadmap/completed/<slice>.md`; **delete the plan**; update `done.md`; advance `plan.md` | `sync-roadmap` skill, `INV-28` |
| add or change gameplay behavior, a saved shape, a validation, or QA tooling | ship the tests the rubric calls for (the plan's **Test plan** section); `dotnet test` green | `INV-25`, reviewer |
| add chance- or time-dependent logic to a system | route it through an injected seam (`IRandom`, heartbeat timestamp), never `Random.Shared`/`DateTime.Now` | `INV-26` |
| repeat a hand-rolled pattern ≥3× | promote it to a framework + skill | `INV-19` |
| change an architectural pattern a skill/agent teaches | that `.claude/` file, same PR | `INV-20` |
| establish a new recurring pattern / exercise / task | a new skill / agent / command | tooling lifecycle (below) |
| restate a rule, reproduce a flow, or fork the doc-map | don't — link instead | `INV-27` |
| finish any doc pass, and before the code-review gate | fix every finding of the doc-drift gate: dangling links, removed names still mentioned, moved paths, planned flows left untouched, stale generated catalogs (regenerate them) | [`doc_drift.py`](../../.claude/skills/manage-docs/doc_drift.py) exits clean; the reviewer blocks only on a false statement about behavior or a rule |

> The documentation-discipline invariants (`INV-27`–`INV-30`, section G of `checklist.md`) extend the existing `INV-16/17/19/20` doc rules. A rule this spec implies that should block a merge belongs in the checklist as a numbered `INV-n`, not only here.

## Agent tooling lifecycle (`.claude/`)

**Create** when something recurs:
- a recurring **pattern** → a **skill** (the ≥3× bar from `INV-19` is the trigger);
- a recurring **exercise** → an **agent** when it runs **autonomously** to a single result, or a **skill** when it must **converse with the user**. The discriminator is interactivity, not complexity: a skill runs in the main conversation and can probe the user mid-flight (`AskUserQuestion`, iterative dialogue); a spawned agent cannot pause for input — it assumes-and-proceeds and returns one message. Precedent: `implementation-planner` and `architecture-reviewer` are autonomous → agents; `architecture-advisor` is an interactive principal-architect intake → a skill;
- a recurring **task** → a **command** (usually a thin wrapper over an agent/skill).

**Maintain:** a pattern-skill is a short restatement of an architecture rule *as a how-to*, not a fork; an exercise-skill carries the method + interactive workflow. Either way it carries **no inline copy** of the invariant list — it reads `checklist.md` (and the design docs) live and cites by ID, exactly as agents do — and when a rule it relies on changes, the skill changes in the same PR (`INV-20`). Agents likewise carry **no** inline rule copy; they read `checklist.md` live. Slash commands **wrap** an agent or skill; they must not carry a private copy of the wrapped workflow or output format — they say "invoke it; follow its definition."

**Retire:** when a pattern is removed or a skill's guidance is superseded, delete or update it in the same change. Stale tooling produces the next slice's violations. The optional `debt-sweep` agent (see [`roadmap/backlog.md`](../roadmap/backlog.md)) is the periodic backstop that also scans `.claude/` for stale guidance; the per-slice `INV-20` check is the integral defense.

## Code comments

Applied to code a slice already changes; there is no cleanup sweep. Review never blocks on a comment.

- Comment on why, or on a constraint the code can't show.
- A public interface member gets a one-line summary, and more only for a surprising contract.
- No slice names or history. Cite an `INV` only where the code would otherwise look wrong.

## Navigation

The **canonical doc-map** is the "Related Documents" table in [`architecture/00-overview.md`](00-overview.md). CLAUDE.md's "Where to read next," `roadmap/plan.md`'s "Where to look," and [`.claude/README.md`](../../.claude/README.md) link to it — they do not maintain parallel maps.

## Maintaining this file

This spec changes when the *taxonomy* changes — a new bucket, a moved responsibility, a new lifecycle state. Everyday rule changes go to `checklist.md`, not here. If this file and the checklist ever disagree, the checklist wins for *enforcement*; this file is corrected to match.
