# Roadmap

> **Purpose.** Holds the end-goal, the strategic posture, and a pointer to whatever slice is currently in flight. Detail about *completed* work lives in [`done.md`](done.md) and [`completed/`](completed/); detail about *deferred* work lives in [`backlog.md`](backlog.md). Detail about each *upcoming* slice lives in its use-case doc under [`../implementation-plans/`](../implementation-plans/).

## End goal

A production-grade C# MUD engine on .NET 8 with:

- A single live-world ECS, per-component persistence, and an event-driven 4-layer architecture (handlers → domain systems → core systems → components).
- Telnet (and eventually web) clients with the same `ISession` contract.
- Authored content driven by data files plus in-game admin commands; designers iterate without redeploys.
- A vertical-slice delivery cadence where each gameplay scenario ships behind a use-case spec, an architecture review, and content tooling sufficient to author and exercise the feature.

## Posture

The salvage rebuild is **done** — the engine, tooling, and balance substrate now match the [`../architecture/`](../architecture/) target, and every merged branch leaves the build **and** `dotnet test` green (INV-25, CI-enforced). The strategic pivot: **from building systems to filling them.** The engine has more mechanical depth than it has content; the next phases scale content out to a playable game, then deepen the mechanics that content proves out.

The target remains defined by:

- [`../architecture/00-overview.md`](../architecture/00-overview.md) through [`../architecture/09-documentation.md`](../architecture/09-documentation.md) — 4-layer model, ECS, events, pitfalls, configuration, persistence, testing, web host, docs discipline
- [`../reference/`](../reference/) — catalogs of components, systems, handlers, archetypes
- [`../design/`](../design/) — gameplay model (spines), [feature horizon](../design/feature-horizon.md) (the long-range menu), [power model](../design/power-model.md), [balance catalog](../design/balance.md), [client tier](../design/client-tier.md) (the Blazor-vs-React decision + its gate)

## Phase summary

| Phase | Status | Pointer |
|---|---|---|
| **1 — Strip** | ✅ complete | [`completed/phase-1-strip.md`](completed/phase-1-strip.md) |
| **2 — Foundation / walking-skeleton MVP** | ✅ complete | [`completed/phase-2-mvp.md`](completed/phase-2-mvp.md) |
| **3 — Vertical slices (engine + tooling + progression/balance)** | ✅ complete — ~45 slices from persistence through the Progression & Balance program (`prog-5` closed it 2026-07-17) | ledger: [`done.md`](done.md); per-slice records: [`completed/`](completed/) |
| **4 — Hardening** | ✅ resolved as standing discipline — testing + CI live and enforced per-slice; thread-safety converted to invariant INV-31; perf remains a profiling-triggered backlog item | [`../architecture/07-testing.md`](../architecture/07-testing.md) · [`../architecture/checklist.md`](../architecture/checklist.md) · [`backlog.md`](backlog.md) |
| **5 — Content baseline → functional MVP** | ✅ complete — the acceptance golden proves A1–A8 per PR | [`completed/phase-5-content-baseline.md`](completed/phase-5-content-baseline.md) |
| **6 — Full MVP: mechanics + generated content expansion** | 🔵 next | [Phase 6](#phase-6--full-mvp-mechanics--generated-content-expansion) below |
| **7 — Scale out** | 🔵 after full MVP | [`../design/feature-horizon.md`](../design/feature-horizon.md) |

Phase 3's slice queue (the full historical table of every slice and sub-slice) has retired to [`done.md`](done.md) — one row per slice, each linking to its `completed/` record. This file no longer carries it.

## Current focus — the client-tier decision (Phase 5 → 6 boundary)

Phase 5 is complete: the committed game world has a hub and three Tier-0 hunting areas, and one bot session proves the functional MVP on every PR ([program record](completed/phase-5-content-baseline.md)). **Next is the client-tier decision gate below.** It starts as its own session on Opus.

Carried forward:
- **Pacing is provisional** ([target](../design/balance.md#pacing-target-provisional)). Before much more content: how a tier's power splits between improvements, gear and skills, and whether new XP sources share one budget.
- **Playtest program:** persona players (PT-4) and the editor page (PT-5) remain, unscheduled ([program](../implementation-plans/playtest-automation-program.md)).

### Client-tier decision gate (Phase 5 → 6 boundary)

The authoring editor is clunky enough to raise a larger question — whether the web tier should move
from Blazor Server to a React SPA over SignalR, for the editor and for the eventual browser client.
That was analyzed adversarially and **decided as a direction with a deferred fork**, recorded in
[`../design/client-tier.md`](../design/client-tier.md): React is the likely long-run answer for the
*player client*, with the editor following it — but the migration does not start during Phase 5, and
the fork is settled at a gate rather than on priors. The reasoning in one line each: most of the
clunkiness is repairable in place; the player client that would force the fork is blocked for **both**
routes on the world-state threading decision ([`backlog.md`](backlog.md)); and, at the time, no world content had
been authored yet, so no authoring-friction evidence existed.

**Two no-regret slices ran inside Phase 5**, both valuable whichever way the gate falls, neither
prejudging it. **Both have now shipped.**

- **`authoring-editor-repair`** ([`completed/authoring-editor-repair.md`](completed/authoring-editor-repair.md)):
  the catalog index cache plus the editor UX ratchet, including the blueprint-id edit that silently
  discarded an in-progress form. Note the cache benefits the *editor* only — the `generate` CLI and
  the telnet `mk*`/`set*` verbs write through `I*ContentWriter` directly and neither benefit from nor
  invalidate it, which is the cross-process staleness now parked in [`backlog.md`](backlog.md).
- **`authoring-api-surface`** ([`completed/authoring-api-surface.md`](completed/authoring-api-surface.md)):
  `INV-8` conformance for the logic that had leaked into components (including the `Standards.razor`
  extraction the first slice deliberately left alone), then the narrow JSON surface. **This removes
  the gate's last precondition** — the bakeoff's measurement is "port `MobEditor` to React *over the
  JSON surface*", which now exists.

The baseline is now authored against the repaired editor, so the gate can fire. One item is open
first: the maintainer's own authoring-friction note on a content drop was not written; write it or
waive it. The drops' friction logs are in their [records](completed/phase-5-content-drops.md).

**The gate fires at the Phase 5 → 6 boundary**, once the content baseline is authored against the
repaired editor — a one-page bakeoff measured on authoring throughput, diff size, and agent-iteration
count. A tie is a no-go; the burden of proof sits with the migration. Criteria and method are in the
decision doc; the two outcomes at a high level:

- **Go** → the migration becomes its own `/advise`-framed program in Phase 6: React coexisting with
  Blazor on the same host, the editor ported page-by-page (each PR deleting its `.razor` counterpart,
  so there is never a half-finished rewrite), SignalR push rehearsed on job progress before the player
  client, and a front-end skill + test tier landing in the first slice (`INV-20`, `INV-25`).
  [`../architecture/08-blazor.md`](../architecture/08-blazor.md) is rewritten as the host/transport tier.
- **No-go** → Blazor is confirmed as the editor's durable home and this decision closes. The remaining
  React-side wins fold back into the Blazor tier (`EditForm`/validation adoption, `@key`/`Virtualize`
  where the audit says they belong, optionally a scoped JS-interop island for the grid editor). The
  *player client* re-opens separately at Phase 7 — a no-go decides the editor, not the client.

## Phase 6 — Full MVP: mechanics + generated content expansion

Once the curated baseline proves the loop, deepen the mechanics the content leans on — each family as its own advisor-framed program, drawing from the seams already shaped for it:

- **Equipment & itemization** — gear variety across all worn slots and cells; item rarity/affixes (Spine D — affixes *are* effects); item flags; loot-worthy drops.
- **Abilities, skills & spells** — expand the unified kit across aspects and tiers (aspect-gated kits, activation modes already in the substrate); starting-kit diversity; trainers/learning as the first non-combat XP sources.
- **Combat depth** — the backlogged action-economy/command-queue and resolution/reactions work (hit/miss, defensive triggers); status/control effects; threat where grouping lands.
- **Progression expansion** — ✅ *partly landed early*: ability use and damage taken shipped as XP sources during Phase 5, which fired the ≥3-source threshold and promoted the trigger wiring to the advancement-rule table (see [`completed/progression-use-based-xp.md`](completed/progression-use-based-xp.md)). Still open here: exploration and objective sources (rows on the existing table), the ascension Objective gate + unlock grants, ability rank granting power, and extending the `progressionRate` sweep onto use-based accrual so the balance workbench can see it.
- **Generated content alongside curated** — weighted loot tables (the general `ILootSystem` over the currency-loot seam), randomly generated items via rarity/affix rolls, and instance-based content (generated dungeons/instanced areas — the INV-12 scoped-sub-world design decision) — near-infinite content from finite authoring, all landing in the same Tier×Band cells the oracle already prices.

That constitutes the **full MVP**: a complete, replayable game loop with both curated and generated content. After it, **Phase 7 — scale out**: the [feature horizon](../design/feature-horizon.md) menu (social systems, guilds, housing, PvP, web client, …) prioritized by what the live game shows players want.

## The per-slice loop

Every slice — content-program slices included when they touch systems — runs this loop. The **full path** has **two** `architecture-reviewer` gates: one before code exists, one before merge. The spec gate exists because spec-level violations are invisible to a code-only reviewer until implementation is already built on the flaw. The **light path** (below the steps) has one.

1. Pick or author the use-case file in [`../implementation-plans/`](../implementation-plans/).
   - For a net-new feature or a non-trivial change, **frame it first with the `architecture-advisor` skill (`/advise`)** — the interactive principal-architect intake that locates seams, weighs the feature against existing and planned work ([gameplay-model spines](../design/gameplay-model.md), [feature-horizon](../design/feature-horizon.md), [backlog](backlog.md)), and seeds the doc with an architectural brief. Skip only for a small, well-understood slice.
2. Plan via the `implementation-planner` agent — extends the seed into the component/system/handler/event list and file plan, and fills the doc's **Cross-cutting surfaces stressed**, **Test plan / Verification** (INV-25), and **Flows introduced or modified** sections.
3. Resolve open questions with the user.
4. **Spec-review gate** — `architecture-reviewer` in **spec mode**. Blocking findings are fixed *in the doc* before any code.
   - **Re-run only after a design-level blocking finding**: one whose fix changed a seam, a layer placement, a data shape or a flow.
   - Wording, catalog and doc-site findings are applied without a second round. The doc-drift and code gates catch what is left. Past re-runs found only restatements, or a gap the first round's own fix created.
5. Implement (`implement-plan`) against the corrected spec, in a fresh session (below). Each work package runs as its own subagent; the primary agent integrates them. This includes the Test plan's tests, with `dotnet test` green (INV-25). The on-touch ratchet covers previously-untested systems.
6. **Sync roadmap** (`sync-roadmap` skill) — update [`done.md`](done.md), add `completed/<slice>.md`, disintegrate the plan (INV-28), advance this file. Run before the code-review gate, so the gate sees the finished docs.
7. **Code-review gate** — `architecture-reviewer` in **code mode** against the diff, before merge, once the doc-drift gate ([`doc_drift.py`](../../.claude/skills/manage-docs/doc_drift.py)) reports clean.
8. Ship green — build **and** `dotnet test` green.

**Light path.** It applies to a slice that changes **no production C#**: nothing under `Core/`, `Server/` or `Hedron.Web/`. Content drops, skills, docs, tooling and test-only slices qualify, and the plan says so in its **Review path** line.
- **Steps run:** steps 1–3 as needed, then implement, sync, the doc-drift gate, and **one** `architecture-reviewer` run in **light mode** before merge.
- **Skipped:** the spec gate. With no engine change, most invariants are "not engaged", and the review's value is doc consistency, tooling currency and the output/prose standards.
- **Switching back:** if production C# turns out to be needed mid-slice, switch to the full path. Spec-review the delta before writing it.

Both gates run against [`../architecture/checklist.md`](../architecture/checklist.md) — the single authoritative invariant list.

### Session boundaries

A slice runs in **three sessions**, not one. Each later session starts from the committed plan file, which is the full handoff, and never from the earlier session's chat. One long session used to run the whole slice at 220–390K context tokens per turn, and each compaction then cost 8–14 turns of rereading.

| Session | Stages | Model | Interactive? |
|---|---|---|---|
| **1 — Requirements** | `/refine` and `/advise`, as the slice needs them | Opus | Yes: the user converges the requirements and the architecture brief |
| **2 — Plan** | Steps 2–4: `/new-plan`, open questions, the spec-review gate (none on the light path) | Opus | Yes, for open questions |
| **3 — Build** | Steps 5–8: implement, sync, the doc-drift gate, the code-review gate (light mode on the light path), ship green | Sonnet | Rarely: only for a decision the plan didn't settle, or a maintainer checkpoint |

- A small, well-understood slice that skips refine and advise starts at session 2.
- A light-path slice whose plan has one small package may run sessions 2 and 3 together, on Sonnet. There is little context to save. Every other slice keeps them apart.
- Session 3 starts from a clean context and reads the plan once. It dispatches each work package to a subagent and integrates the results. After each package it writes a gitignored checkpoint that later compactions resume from. [`implement-plan`](../../.claude/skills/implement-plan/SKILL.md) owns the dispatch, worktree-safety and checkpoint rules.
- **Pick the model when you start the session, not partway through.** Switching mid-session rereads the whole conversation uncached.
  - The planner and reviewer agents are pinned to Opus and build subagents to Sonnet, so a Sonnet session still gets Opus planning and review.
  - An agent can't switch its own session. Once it knows which stage it is running, it says in one line if the session's model isn't the one in the table, then carries on.
  - The **Next** pointer under [Current focus](#current-focus-phase-5--content-baseline--functional-mvp) and each session's closing message name the next stage and its model.

## Slice-delivery obligations

Architectural invariants live in [`../architecture/checklist.md`](../architecture/checklist.md); CLAUDE.md carries their day-to-day summary. This roadmap does not restate them — one rule, one home ([`../architecture/09-documentation.md`](../architecture/09-documentation.md)). What this file *owns* are the process rules the checklist enforces but explains here:

- **Content-tooling discipline (INV-18).** Every slice that adds gameplay state ships the tooling to author and exercise it in the same PR; if prerequisite tooling is missing, it splits out as its own earlier slice.
- **Infrastructure-discipline parity (INV-19).** A new player-facing surface, or a hand-rolled pattern repeated ≥3×, lands its framework in the same or an adjacent slice.
- **Balance parity (the [balance catalog](../design/balance.md) maintenance contract).** A slice adding a power source, a tunable knob, or banded content follows the catalog's five rules — new power sources fold in per the [power model](../design/power-model.md); tuning changes re-validate and re-pin.

## Resolved tickets

- **Ticket A — ECS redesign.** Resolved in Phase 1.5 (see [`completed/phase-1-strip.md`](completed/phase-1-strip.md)).
- **Ticket B — admin tooling scope.** Resolved 2026-05: in-game admin commands first; the offline Blazor authoring editor landed later via the content-tooling platform; a live web/desktop editor remains folded into the deferred SignalR/dual-client work.
- **Thread-safety review (Phase 4).** Resolved 2026-07-17: converted from a deferred one-time review into standing invariant **INV-31** (declared concurrency posture at every cross-thread surface, reviewer-enforced) — see [`../architecture/checklist.md`](../architecture/checklist.md) and the threading-model section of [`../architecture/04-pitfalls.md`](../architecture/04-pitfalls.md). One bounded engineering decision remains open in [`backlog.md`](backlog.md): the world-state threading model (guard vs. marshal for ECS component storage).

## Where to look

- **What's done?** → [`done.md`](done.md), then [`completed/`](completed/) for detail
- **What's next?** → [Current focus](#current-focus-phase-5--content-baseline--functional-mvp) above, then the linked use-case doc once framed
- **What's deferred?** → [`backlog.md`](backlog.md)
- **What's the target architecture?** → [`../architecture/`](../architecture/)
- **How do I plan/implement/review a slice?** → `architecture-advisor`, `new-plan`, `implementation-planner`, `implement-plan`, `architecture-reviewer` under [`../../.claude/`](../../.claude/)
