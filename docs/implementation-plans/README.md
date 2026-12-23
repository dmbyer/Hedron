# Implementation Plans

**Transient per-slice build artifacts.** An implementation plan captures *what is being built right now* — the behavior spec **plus** the implementation plan, cross-cutting audit, flows and test plan that the planner, the spec-review gate, and `implement-plan` all operate on. It is the single source of truth for a slice **while in flight**, and it is **deleted on ship** — its durable content moves into the living docs.

> **The durable home is no longer here.** A shipped feature's behavior lives in its feature doc in [`../features/`](../features/); a change to one of the six engine-wide flows in [`../architecture/flows/`](../architecture/flows/); its history and design rationale in [`../roadmap/completed/`](../roadmap/completed/). An implementation plan is the scaffolding, not the building. See [`../architecture/09-documentation.md`](../architecture/09-documentation.md) and `INV-28`.

Plans are authored on demand, one per slice, against the current architecture. See [`../roadmap/plan.md`](../roadmap/plan.md) for the current focus.

## Template (in-flight)

**Keep it lean: about 6,000 tokens for a larger plan.** Each fact is stated once, and a section with nothing to say is one line. The implementer reads the plan whole, and every reread after a context compaction pays for its length again. A plan that needs more should be split into slices. A small slice uses the [short brief](#short-brief).

- **Seed sections are absorbed, not kept.** The planner turns the `## Requirements` seed into the Postconditions (each keeps its R-id as a label, for example `P3 (R5)`), moves its Sample output into **Player-facing output** and its Resolved decisions into **Design notes**, then deletes the Requirements section. It folds the advisor's `## Architecture brief` into **Design notes** the same way, keeping one **Resolved decisions** list there that later stages don't re-ask.
- **No production C# means one-line sections.** A slice that changes nothing under `Core/`, `Server/` or `Hedron.Web/` (content, skills, docs, tooling or tests only) writes `None — no production C#` for Events fired, Systems / handlers involved, Cross-cutting surfaces stressed and Flows introduced or modified, and takes the light review path ([per-slice loop](../roadmap/plan.md#the-per-slice-loop)).

Every full plan contains:

- **Status** — `planned` (design complete, no code) | `partial` (some supporting code exists) | `implemented` (end-to-end in code — slated for disintegration)
- **Review path** — `full` (spec and code gates) or `light` (no production C#; one light-mode review). See the [per-slice loop](../roadmap/plan.md#the-per-slice-loop).
- **Actors** — Player / Mob / System / Administrator
- **Module** — which `Core/Modules/<Feature>/` and [`feature`](../features/) own the scenario
- **Description** — one paragraph
- **Preconditions** / **Postconditions**
- **Main flow** — numbered steps
- **Player-facing output** — required when the slice adds or changes anything a player sees; otherwise the single line *None — no player-visible change*. The expected transcript, written before any code in the notation of [`../design/output-standards.md`](../design/output-standards.md#writing-expected-output-in-a-plan): happy path, every refusal, every viewpoint (`[you]` / `[target]` / `[room]`), empty states and the longest consequence chain, each line tagged with its archetype. List any **new** archetype or lexicon row it proposes, and any deliberate deviation from the standard with its reason. Where existing output changes, the as-built capture sits beside the proposed lines. The section also covers non-telnet surfaces the slice changes (CLI and simulator reports, findings files, saved YAML, editor controls, help or prose), and each sample ends with a `Binding:` line. The Test plan derives audience, type and order assertions, plus one assertion per `Binding:` line, from it (never exact prose).
- **Events fired** — so an agent can find publishers/subscribers
- **Systems / handlers involved** — traceable to the [reference catalogs](../reference/)
- **Implementation plan — work packages** — 1–3 independently-executable packages. Each is sized for a limited-context subagent: scope, files (repo-relative; the implementer makes them worktree-absolute), dependencies, out-of-scope bounds and a testable exit criterion. [`implement-plan`](../../.claude/skills/implement-plan/SKILL.md#dispatch-the-work-packages) dispatches each package to its own subagent with a trimmed brief, so a package must make sense from the sections that brief holds, not from the plan's rationale or the other packages. Give the **build order**, and mark packages **independent** only when they share no files and need none of each other's output; only those may run in parallel. Say when a package needs the primary agent's tools (the browser pane, a maintainer checkpoint, an approval), so it isn't dispatched. The **primary agent** integrates the packages, runs the full `dotnet test Hedron.sln`, then the doc-drift gate and the review gates across the combined diff.
- **Content tooling impact** — required (INV-18): every data-file shape, admin command, and `TemplateRegistry` entry the slice introduces. If the slice adds gameplay state, describe how a designer authors and inspects it in the same PR.
- **Cross-cutting surfaces stressed** — required (INV-19): enumerate cross-cutting infrastructure exercised; classify each **Adequate** / **Gap exposed** / **Acknowledged debt**.
- **Flows introduced or modified** — required (INV-17): list each of the six canonical [`../architecture/flows/`](../architecture/flows/) journeys the slice creates/extends, each marked **(new)**, **(modified)** or **(unchanged)**, or one line saying none. Reference the flow; never reproduce its diagram. The doc-drift gate ([`doc_drift.py`](../../.claude/skills/manage-docs/doc_drift.py)) fails the branch if a flow not marked *unchanged* was never touched.
- **Deviations** — added during implementation, never at planning: one line per departure from the plan (what, why, which work package). The plan's sections are not rewritten as built. `sync-roadmap` carries this list into the completed record.
- **Test plan / Verification** — required (INV-25): name the real-composition test (or why none applies), then the tests for tricky math, edge cases, saved data and validation, per the rubric in [`../architecture/07-testing.md`](../architecture/07-testing.md); state what is not tested and why. End with one **Bot check** line: `none`, `keep green`, `run and read` or `add or extend`, with the scenario and a reason, per the [bot-check rubric](../architecture/07-testing.md#bot-checks--when-a-change-gets-a-playtest). `none — <reason>` is the common answer.

### Short brief

For a slice with one work package and no new seam, event, saved shape or content schema. It keeps the gates of its review path. Its sections are **Status**, **Review path**, **Description**, **Behavior**, **Files**, **Tests** (with the **Bot check** line), **Surfaces and tooling** (one line for INV-18 and INV-19) and **Decisions**. When player-visible output changes, **Behavior** holds the sample and its `Binding:` line. **Surfaces and tooling** also names any canonical flow the slice changes (INV-17).

## Lifecycle (disintegrate-on-ship)

A plan moves through three states:

1. **`planned`** — behavior spec + plan drafted; no code.
2. **In-flight** (`planned`/`partial`) — the single per-slice work artifact.
3. **`implemented` → disintegrated** — at slice close-out, `sync-roadmap` **distributes** the plan's durable content and then **deletes the file**:
   - behavior / orchestration → the [`../features/`](../features/) feature doc;
   - a change to one of the six flows → that [`../architecture/flows/`](../architecture/flows/) file;
   - **decisions, rationale, as-built record → [`../roadmap/completed/<slice>.md`](../roadmap/completed/)** — the single historical artifact. The completed-record is *verified to capture the design decisions before the plan is deleted* (enriched if anything is missing).

   There is no retained trimmed spec. History is `roadmap/completed/`; present truth is the living docs. See [`../architecture/09-documentation.md`](../architecture/09-documentation.md) (`INV-28`) and the `sync-roadmap` skill.

A small quick-fix or minor enhancement that warrants no slice-sized record updates the living docs directly and needs no plan at all.

## Index (in-flight only)

> This index tracks only genuinely **in-flight** work — plans whose `Status` is `planned` / `partial` / `deferred`. Shipped history lives in [`../roadmap/done.md`](../roadmap/done.md) and [`../roadmap/completed/`](../roadmap/completed/).

| Status | Plan | Slice |
|---|---|---|
| `partial` | [`lean-delivery-controls.md`](lean-delivery-controls.md) | **Next** — the new rules are in; the cleanup PR (generated catalogs, six flows, one-line `done.md`) is open |
| `deferred` | [`playtest-automation-program.md`](playtest-automation-program.md) | Agentic playtest harness — scripted bots shipped; the persona layer (PT-4) and editor page (PT-5) are paused |
| `planned` | [`tiered-overworld-program.md`](tiered-overworld-program.md) | Phase 6 world program (requirements seed — awaiting `/advise`) |
| `planned` | [`tier-0-progression.md`](tier-0-progression.md) | Phase 6, slice 5 — Tier 0 progression (seed — awaiting `/refine` after the maintainer playtest) |
| `deferred` | [`tier-0-power-budget.md`](tier-0-power-budget.md) | Phase 6, slice 9 — the balance pass (requirements + architecture brief — awaiting content) |
| `deferred` | [`admin-privilege-elevation.md`](admin-privilege-elevation.md) | Future (TBD) — placeholder |

> The legacy `implemented` plans that predated disintegrate-on-ship have all been disintegrated into the living docs ([`../features/`](../features/), [`../architecture/flows/`](../architecture/flows/), [`../reference/`](../reference/)) and removed — see the completed docs-refinement program in [`../roadmap/backlog.md`](../roadmap/backlog.md). This folder now holds only the in-flight plans listed above.

> See [`../roadmap/plan.md`](../roadmap/plan.md) for the current focus; the completed-slice ledger is [`../roadmap/done.md`](../roadmap/done.md).

## Adding a new plan

If the idea is still a high-level outcome with unresolved requirements, **detail it first with the [`requirements-detailing`](../../.claude/skills/requirements-detailing/SKILL.md) skill (`/refine`)** — the interactive requirements intake grounds it in the docs and seeds the plan with Description and an in-flight `## Requirements` outline. For a net-new feature or non-trivial change, **then frame it with the [`architecture-advisor`](../../.claude/skills/architecture-advisor/SKILL.md) skill (`/advise`)** — the interactive principal-architect intake seeds (or extends) the plan with Module, seam rationale, and an in-flight `## Architecture brief`. The planner then extends that seed into the full template above. For a small, well-understood slice, skip straight to planning.

Use the `implement-plan` skill or the `/new-plan` command (see [`.claude/README.md`](../../.claude/README.md) for current tooling names). Every plan committed here must be authoritative — resolve open design questions (or park them on an explicit roadmap ticket) before merging. No `TODO` / "to be decided" language in merged plans.
