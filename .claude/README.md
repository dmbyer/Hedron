# `.claude/` — Agent tooling for Hedron

Claude-Code-native helpers tuned for this repo. Everything here is optional — the `/docs` tree stands on its own. These exist to speed up common workflows.

For how the docs themselves are organized — what each surface owns and the discipline that keeps them current — see [`docs/architecture/09-documentation.md`](../docs/architecture/09-documentation.md); the canonical doc-map is the Related Documents table in [`docs/architecture/00-overview.md`](../docs/architecture/00-overview.md).

## Skills (`skills/`)

Invoke via model-selected skill triggers or directly in prompts. Each one documents a specific architectural pattern or planning exercise.

| Skill | Use when |
|---|---|
| [`requirements-detailing`](skills/requirements-detailing/SKILL.md) | Fleshing a high-level, low-detail outcome into concrete, doc-grounded requirements *before* any technical design; the interactive requirements-analyst intake |
| [`architecture-advisor`](skills/architecture-advisor/SKILL.md) | Framing a feature's architecture *before* planning — where the seams belong, what future work pulls on them; the interactive principal-architect intake |
| [`add-component`](skills/add-component/SKILL.md) | Adding a new ECS component |
| [`add-archetype`](skills/add-archetype/SKILL.md) | Introducing a new entity archetype |
| [`add-event`](skills/add-event/SKILL.md) | Adding a new event type |
| [`add-handler`](skills/add-handler/SKILL.md) | Adding or splitting a handler |
| [`add-domain-system`](skills/add-domain-system/SKILL.md) | Adding a feature (domain) system |
| [`add-core-system`](skills/add-core-system/SKILL.md) | Adding a cross-cutting core system |
| [`add-command`](skills/add-command/SKILL.md) | Adding a player or admin command |
| [`add-tests`](skills/add-tests/SKILL.md) | Writing tests for a slice — picking the tier, the shared harness, the test-vs-skip rubric (INV-25/26) |
| [`playtest-coverage`](skills/playtest-coverage/SKILL.md) | Deciding a slice's **Bot check** level (most need none), and authoring, running, reading and re-pinning committed playtest scenarios; the agent autonomy rule |
| [`edit-progression-system`](skills/edit-progression-system/SKILL.md) | Extending or tuning experience-driven progression — adding an XP source, adjusting curves/anti-grind, adding a track, or promoting triggers to a rule table |
| [`balance-tuning`](skills/balance-tuning/SKILL.md) | Changing any balance number or balance-affecting mechanic — knob homes, new power sources, landing content in a (Tier, Band) cell, sim-sweep validation |
| [`implement-plan`](skills/implement-plan/SKILL.md) | Implementing a full use case end-to-end |
| [`sync-roadmap`](skills/sync-roadmap/SKILL.md) | Updating plan.md, done.md, and completed/ after a slice merges; disintegrating the shipped plan into the living docs |
| [`manage-docs`](skills/manage-docs/SKILL.md) | Creating/updating/moving any docs — the taxonomy, the templates, the disintegrate-on-ship lifecycle, link discipline |
| [`write-world-prose`](skills/write-world-prose/SKILL.md) | Writing or re-theming world prose (room/area/mob/item names, descriptions, keywords) to the [world prose standard](../docs/design/world-prose-standards.md); the world-bible interview and area briefs; draft → per-item approval → apply via the builder verbs. Layers an optional user-level `personal-writing-style` skill (never committed) |

**Shared scripts and notes.**
- [`skills/manage-docs/doc_drift.py`](skills/manage-docs/doc_drift.py) is the **doc-drift gate**. It checks dangling links, removed C# names still mentioned, moved paths, planned flows left untouched, and stale generated catalogs ([`gen_catalogs.py`](skills/manage-docs/gen_catalogs.py)). Run it before every code-review gate (`python .claude/skills/manage-docs/doc_drift.py`).
- [`skills/implement-plan/recipes.md`](skills/implement-plan/recipes.md) collects the environment traps (tests, `HEDRON_` config, shell, line endings, `gh`) and their fixes.
- [`skills/requirements-detailing/SKILL.md#how-to-probe--defaults-first-forks-only`](skills/requirements-detailing/SKILL.md#how-to-probe--defaults-first-forks-only) is the **question protocol** every interactive stage follows.

[`skills/write-world-prose/apply/HedronTelnet.psm1`](skills/write-world-prose/apply/HedronTelnet.psm1) is the telnet session module for any scripted agent walk against a local Server (login, send/expect, room-view parse, redacted transcript); use it rather than writing a throwaway client. Its [README](skills/write-world-prose/apply/README.md) covers the local-dev admin account and the apply procedure.

## Subagents (`agents/`)

Launched via the `Agent` tool with `subagent_type` set to the agent's name. The pinned model applies whatever the session runs on; which model to start each session on is in [session boundaries](../docs/roadmap/plan.md#session-boundaries).

| Agent | Model | Use for |
|---|---|---|
| [`architecture-reviewer`](agents/architecture-reviewer.md) | Opus | Reviewing a diff for 4-layer / ECS / event-bus discipline |
| [`bug-reviewer`](agents/bug-reviewer.md) | Opus | Reading a diff with production C# for correctness bugs, beside the code-mode review |
| [`implementation-planner`](agents/implementation-planner.md) | Opus | Turning a gameplay idea into an implementation plan + build plan |

To run Claude Code on a local model instead of a subscription (optional), see [Using a local LLM](../docs/deployment/local-llm.md). That setup remaps the pinned models too, so its reviews do not count as the pre-merge gates.

## Slash commands (`commands/`)

| Command | Effect |
|---|---|
| `/refine <outcome>` | Requirements intake: flesh a high-level outcome into a grounded requirements outline, seeding the implementation plan for `/advise` |
| `/advise <description>` | Principal-architect intake: frame a feature's seams + future-proofing, seed its implementation plan |
| `/new-plan <description>` | Spawn the implementation-planner on your idea |
| `/check-layers [scope]` | Run the pre-merge reviews on the current branch |
| `/write-prose <mode> [args]` | World prose agent: `interview`, `brief <areaId>`, `re-theme <areaId> [override]` or `write <areaId> …` |

## Hooks (`hooks/`, registered in `settings.json`)

| Hook | Effect |
|---|---|
| [`session-start.sh`](hooks/session-start.sh) | Claude Code cloud sessions only (no-op locally): installs the .NET 8 SDK from Ubuntu's apt archive if missing and restores NuGet packages, so `dotnet build`/`dotnet test` work from the first turn. Runs synchronously. |

## How these fit together

For a new feature end-to-end:

1. `/refine <high-level outcome>` → interactive requirements intake; grounds the idea in the docs (never code), converges suppositions with the user, and seeds `docs/implementation-plans/<x>.md` with a requirements outline (skip when the requirements are already concrete)
2. `/advise <describe the feature>` → interactive principal-architect intake; frames the seams, weighs existing + planned work, and extends the seed (or creates it) with an architectural brief (skip for a small, obvious slice)
3. `/new-plan` → implementation-planner extends the seed into the plan; then the spec-review gate (`architecture-reviewer` in spec mode)
4. In a **fresh session**, use the `implement-plan` skill → it dispatches each work package to a subagent that builds its layers with the other skills as sub-patterns (incl. `add-tests`), then integrates the packages and runs `sync-roadmap`
5. `doc_drift.py` clean, then `/check-layers` → architecture-reviewer flags any violations before merge (incl. INV-25 test presence + `dotnet test` green), and `bug-reviewer` runs in parallel on the full path

Steps 1–2 share one interactive session and step 3 a second. Steps 4–5 run in a third, which starts from the plan file and not from chat history ([session boundaries](../docs/roadmap/plan.md#session-boundaries)).

A slice that changes no production C# (content, skills, docs, tooling, tests) takes the **light path**. Skip step 3's spec gate, and run the architecture reviewer once, in light mode, at step 5 ([per-slice loop](../docs/roadmap/plan.md#the-per-slice-loop)).

For a bug fix or small change:

- Just work normally; the skills and docs are on hand if you need them.

## Keep it current

When the rules in `docs/architecture/` evolve, update the skills to match — the skills are a short, opinionated restatement of those rules, not a fork of them. Drift here is worse than no skill at all.
