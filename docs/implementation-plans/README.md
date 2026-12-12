# Implementation Plans

**Transient per-slice build artifacts.** An implementation plan captures *what is being built right now* — the behavior spec **plus** the implementation plan, cross-cutting audit, flows, test plan, and reference diffs that the planner, the spec-review gate, and `implement-plan` all operate on. It is the single source of truth for a slice **while in flight**, and it is **deleted on ship** — its durable content moves into the living docs.

> **The durable home is no longer here.** A shipped feature's behavior lives in [`../features/`](../features/) (holistic) and its `<system>.md` design docs; its runtime path in [`../architecture/flows/`](../architecture/flows/); its catalog rows in [`../reference/`](../reference/); its history and design rationale in [`../roadmap/completed/`](../roadmap/completed/). An implementation plan is the scaffolding, not the building. See [`../architecture/09-documentation.md`](../architecture/09-documentation.md) and `INV-28`.

Plans are authored on demand, one per slice, against the current architecture. See [`../roadmap/plan.md`](../roadmap/plan.md) for the current focus.

## Template (in-flight)

Every in-flight plan contains:

- **Status** — `planned` (design complete, no code) | `partial` (some supporting code exists) | `implemented` (end-to-end in code — slated for disintegration)
- **Actors** — Player / Mob / System / Administrator
- **Module** — which `Core/Modules/<Feature>/` and [`feature`](../features/) own the scenario
- **Description** — one paragraph
- **Preconditions** / **Postconditions** — the Postconditions are the coverage contract
- **Main flow** — numbered steps
- **Player-facing output** — required when the slice adds or changes anything a player sees; otherwise the single line *None — no player-visible change*. The expected transcript, written before any code in the notation of [`../design/output-standards.md`](../design/output-standards.md#writing-expected-output-in-a-plan): happy path, every refusal, every viewpoint (`[you]` / `[target]` / `[room]`), empty states and the longest consequence chain, each line tagged with its archetype. List any **new** archetype or lexicon row it proposes, and any deliberate deviation from the standard with its reason. The Test plan derives audience/type/order assertions from it (never exact prose).
- **Events fired** — so an agent can find publishers/subscribers
- **Systems / handlers involved** — traceable to the [reference catalogs](../reference/)
- **Implementation plan — work packages** — 1–3 independently-executable packages, each sized for a limited-context sub-agent: scope, files, dependencies, out-of-scope bounds, testable exit criterion. The **primary agent runs `architecture-reviewer` (code mode)** across the combined diff once all packages land.
- **Content tooling impact** — required (INV-18): every data-file shape, admin command, and `TemplateRegistry` entry the slice introduces. If the slice adds gameplay state, describe how a designer authors and inspects it in the same PR.
- **Cross-cutting surfaces stressed** — required (INV-19): enumerate cross-cutting infrastructure exercised; classify each **Adequate** / **Gap exposed** / **Acknowledged debt**.
- **Flows introduced or modified** — required (INV-17): list every [`../architecture/flows/`](../architecture/flows/) journey the slice creates/extends. Reference the flow; never reproduce its diagram.
- **Test plan / Verification** — required (INV-25): name the tests per the rubric in [`../architecture/07-testing.md`](../architecture/07-testing.md); state what is not tested and why.

## Lifecycle (disintegrate-on-ship)

A plan moves through three states:

1. **`planned`** — behavior spec + plan drafted; no code.
2. **In-flight** (`planned`/`partial`) — the single per-slice work artifact.
3. **`implemented` → disintegrated** — at slice close-out, `sync-roadmap` **distributes** the plan's durable content and then **deletes the file**:
   - behavior / orchestration → the [`../features/`](../features/) feature doc and its `<system>.md` design docs;
   - runtime path → the feature's [`../architecture/flows/`](../architecture/flows/) journey;
   - catalog diffs → the [`../reference/`](../reference/) catalogs;
   - **decisions, rationale, as-built record → [`../roadmap/completed/<slice>.md`](../roadmap/completed/)** — the single historical artifact. The completed-record is *verified to capture the design decisions before the plan is deleted* (enriched if anything is missing).

   There is no retained trimmed spec. History is `roadmap/completed/`; present truth is the living docs. See [`../architecture/09-documentation.md`](../architecture/09-documentation.md) (`INV-28`) and the `sync-roadmap` skill.

A small quick-fix or minor enhancement that warrants no slice-sized record updates the living docs directly and needs no plan at all.

## Index (in-flight only)

> This index tracks only genuinely **in-flight** work — plans whose `Status` is `planned` / `partial` / `deferred`. Shipped history lives in [`../roadmap/done.md`](../roadmap/done.md) and [`../roadmap/completed/`](../roadmap/completed/).

| Status | Plan | Slice |
|---|---|---|
| `planned` | [`phase-5-content-baseline-program.md`](phase-5-content-baseline-program.md) | Phase 5 umbrella — content baseline → functional MVP on dev-world (requirements + architecture brief — awaiting `/new-plan` per slice) |
| `partial` | [`phase-5-content-drops.md`](phase-5-content-drops.md) | Phase 5 slices 6–8 — content drops B1 → B2 → B3 on dev-world: hub, chained hunting areas, mobs, found items, shop rows, CI conformance guard (B1 WP1 shipped on its branch; checkpoint 1 done; **B1 parked on gap slice 5c**, resumes in a local desktop session with the browser pane; B2/B3 run off the checklist) |
| `planned` | [`power-contribution-budget.md`](power-contribution-budget.md) | Phase 5 gap slice 5c (R30, **blocking the drops**) — measure items (and later skills/spells) as contributions in band steps on a per-kind contribution ladder (one provisional tunable), switching all five item consumers; framing seed, ready for `/new-plan` |
| `planned` | [`balance-calibration.md`](balance-calibration.md) | Phase 5 gap slice 5d (R30) — outcome-defined band targets (a within-tier reference ladder replacing the 50% ± 10% equal-cell target) + a seeded weight-calibration report; re-sets 5c's ladder fraction; framing seed, `/refine` on the outcome ladder next |
| `planned` | [`playtest-automation-program.md`](playtest-automation-program.md) | Phase 5 agentic playtest harness — scripted bots + LLM persona agents (requirements + architecture brief — awaiting `/new-plan` per slice) |
| `planned` | [`playtest-world-substrate.md`](playtest-world-substrate.md) | Playtest PT-1 — subscription + session-entry extractions, per-world composition, tick driver, `BotSession` + agent formatter, bot-critical typed messages, R27 policy (R2–R6, R27–R28) |
| `planned` | [`playtest-run-mode.md`](playtest-run-mode.md) | Playtest PT-2 — `playtest` CLI, scenario YAML on the shared YAML store, recorder, metrics + grader, `playtestExpectations` standards family, report writer, acceptance walker, ≤10 s dev-world hub smoke golden (R1, R7 walker, R10–R14, R25) |
| `planned` | [`tiered-overworld-program.md`](tiered-overworld-program.md) | Phase 6 world program (requirements seed — awaiting `/advise`) |
| `deferred` | [`admin-privilege-elevation.md`](admin-privilege-elevation.md) | Future (TBD) — placeholder |

> The legacy `implemented` plans that predated disintegrate-on-ship have all been disintegrated into the living docs ([`../features/`](../features/), [`../architecture/flows/`](../architecture/flows/), [`../reference/`](../reference/)) and removed — see the completed docs-refinement program in [`../roadmap/backlog.md`](../roadmap/backlog.md). This folder now holds only the in-flight plans listed above.

> See [`../roadmap/plan.md`](../roadmap/plan.md) for the current focus; the completed-slice ledger is [`../roadmap/done.md`](../roadmap/done.md).

## Adding a new plan

If the idea is still a high-level outcome with unresolved requirements, **detail it first with the [`requirements-detailing`](../../.claude/skills/requirements-detailing/SKILL.md) skill (`/refine`)** — the interactive requirements intake grounds it in the docs and seeds the plan with Description and an in-flight `## Requirements` outline. For a net-new feature or non-trivial change, **then frame it with the [`architecture-advisor`](../../.claude/skills/architecture-advisor/SKILL.md) skill (`/advise`)** — the interactive principal-architect intake seeds (or extends) the plan with Module, seam rationale, and an in-flight `## Architecture brief`. The planner then extends that seed into the full template above. For a small, well-understood slice, skip straight to planning.

Use the `implement-plan` skill or the `/new-plan` command (see [`.claude/README.md`](../../.claude/README.md) for current tooling names). Every plan committed here must be authoritative — resolve open design questions (or park them on an explicit roadmap ticket) before merging. No `TODO` / "to be decided" language in merged plans.
