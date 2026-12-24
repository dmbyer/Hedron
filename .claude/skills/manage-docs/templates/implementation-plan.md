<!--
TEMPLATE: Implementation plan — docs/implementation-plans/<slug>.md
A TRANSIENT per-slice build artifact: behavior spec + build plan fused. It is the single
work artifact while in flight and is DELETED on ship (content disintegrates into the feature doc,
a changed canonical flow and roadmap/completed/ — see the disintegrate-on-ship lifecycle).
Reference flows; never reproduce a diagram. About 6,000 tokens: absorb seed sections, don't
keep parallel copies (README "Keep it lean"). A section with nothing to say is one line. A small
slice uses the README's "Short brief" instead of this template. Delete these comments on copy.
-->
# Implementation Plan: <Title>

**Status:** planned | partial | implemented
**Review path:** full | light  <!-- light = no production C# under Core/, Server/, Hedron.Web/ -->
**Actors:** Player / Mob / System / Administrator
**Module:** `Core/Modules/<Feature>/` · Feature: [`<feature>`](../features/<feature>/<feature>.md)

## Description
One paragraph — the desired behavior.

## Preconditions
What must already exist.

## Postconditions
What must be true when done.

## Main Flow
1. Numbered steps. No layer is directed to violate an INV (the spec-review gate checks SR-1…SR-5).

## Player-facing output
The expected transcript per [output standards](../design/output-standards.md#writing-expected-output-in-a-plan), each sample ending with a `Binding:` line, or the single line *None — no player-visible change*.

## Events Fired
| Event | Publisher | Payload | Purpose |
|---|---|---|---|

## Systems / handlers involved
Traceable to the [reference catalogs](../reference/).

## Implementation plan — work packages
1–3 independently-executable packages, each dispatched to its own subagent with a trimmed brief ([`implement-plan`](../../.claude/skills/implement-plan/SKILL.md#dispatch-the-work-packages) owns what it holds), so each must make sense without the rationale or the other packages. Per package: scope, files (repo-relative; the implementer makes them worktree-absolute), dependencies, out-of-scope bounds and a testable exit criterion.

**Build order:** WP1 → WP2 → … Mark packages **independent** (parallel-safe) only when they share no files and need none of each other's output. Mark a package **primary-only** when it needs the browser pane, a maintainer checkpoint or an approval.

The primary agent integrates the packages, runs the full `dotnet test Hedron.sln`, then the doc-drift gate and `architecture-reviewer` (code mode beside `bug-reviewer`, or light mode on the light path) across the combined diff.

## Content tooling impact  (INV-18)
Every data-file shape, admin command, `TemplateRegistry` entry. If the slice adds gameplay state, how a designer authors + inspects it in the same PR. ("none" + one sentence if pure-infra.)

## Cross-cutting surfaces stressed  (INV-19)
Each surface classified **Adequate** / **Gap exposed** (resolve before merge) / **Acknowledged debt** (backlog entry).

## Flows introduced or modified
Which of the six [canonical flows](../architecture/flows/) are changed, each marked **(new)** / **(modified)** / **(unchanged)**, or one line saying none (INV-17). Reference it; never reproduce the diagram. The doc-drift gate fails a flow not marked *unchanged* that the diff never touches.

## Test plan / Verification  (INV-25)
Per the rubric in [`07-testing.md`](../architecture/07-testing.md): name the real-composition test (or why none applies), then the tests for tricky math, edge cases, saved data and validation, with tier. State what is NOT tested and why. End with the **Bot check** line. "Ship green" includes `dotnet test`.

## Design notes
Seam rationale folded in from the advisor's brief (omit if the slice skipped `/advise` and has nothing to record).

### Resolved decisions
One line each: what was chosen and what was rejected. Later stages and implementation subagents don't reopen these.

## Deviations
<!-- Added during implementation only: one line per departure from the plan (what, why, which work package). Never rewrite the sections above as built. -->

<!-- On ship: `sync-roadmap` distributes the above into the living docs, records decisions in roadmap/completed/<slice>.md, and DELETES this file. -->
