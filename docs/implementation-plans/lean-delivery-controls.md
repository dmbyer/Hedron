# Lean delivery controls

**Status:** planned (policy decided 2026-12-23; awaiting `/new-plan`)
**Review path:** light
**Actors:** Maintainer, agents
**Module:** none. It changes `docs/`, `.claude/` and `CLAUDE.md` only.

**Description.** Cut the documentation and tests a slice must produce to what has proven useful, and add the one check that is missing: a review that looks for bugs.

## Why

Measured 2026-12-23 from the repo, PRs since 2026-10-28 and the local session logs that still exist:

- The median PR that changes production code also touches **30 markdown files**.
- Implementation plans are nearly half of all doc reading and about 70% of doc writing, and they are deleted on ship.
- About 1,770 of 2,467 test methods are unit tests. None of them caught that a player's melee counterattack couldn't kill a mob spawned at server start, from 2026-05-27 to 2026-12-12 ([#173](https://github.com/dmbyer/Hedron/pull/173)): every combat flow test created the player first.
- The code-review gate is told not to hunt for logic bugs, and no other step does.

## Decided policy

**Documentation**
- **R1.** The systems, handlers and components catalogs become a short index generated from the code. Hand-written entries go, after any fact found only there moves to its feature doc.
- **R2.** Keep about six flow docs, for flows that cross many modules (startup, persistence, command, heartbeat, combat, reload are the candidates). The rest go, on the same condition.
- **R3.** One doc per feature. Split out a system doc only when the feature doc gets too long.
- **R4.** `completed/<slice>.md` stays the record of decisions. `done.md` becomes one line per slice.
- **R5.** A small slice gets a short brief. A larger plan aims for about 6,000 tokens.
- **R6.** At review, only a false statement about behavior or a rule blocks a merge. The drift script covers links, names and paths.

**Comments**, applied only to code a slice already changes; no cleanup sweep
- **R7.** Comment on why, or on a constraint the code can't show.
- **R8.** A public interface member gets a one-line summary, and more only for a surprising contract.
- **R9.** No slice names or history. Cite an `INV` only where the code would otherwise look wrong.

**Tests**
- **R10.** A gameplay slice proves its behavior first through the real composition: real startup order, commands and heartbeat. The [playtest world](../features/playtest/playtest-world.md) already provides it.
- **R11.** Unit tests are for tricky math, edge cases, saved data and validation, not for every public method or postcondition.
- **R12.** QA tooling and the editor are tested on their final result and repeatability, not on each helper.
- **R13.** Balance tests check relationships, such as "a higher band wins more often", over exact values.
- **R14.** Every bug that reaches play gets a test through the real path, and a note on the assumption that hid it.
- **R15.** The on-touch backfill rule goes. Existing tests stay; delete one when it only repeats a number a slice meant to change.

**Review**
- **R16.** Every slice with production C# gets a bug-focused code review before merge, beside the architecture gate.

## What it touches

- **Rules:** `INV-16`, `INV-17`, `INV-25`, `INV-28` and `INV-29` in the [checklist](../architecture/checklist.md), plus what blocks a merge under `INV-20`, `INV-27` and `INV-30` (R6), with their explanations in [testing](../architecture/07-testing.md) and [documentation](../architecture/09-documentation.md). `CLAUDE.md` where it summarizes them.
- **Tooling:** the reviewer and planner agents; the `implement-plan`, `manage-docs`, `sync-roadmap` and `add-*` skills; the plan template; `doc_drift.py`.
- **Process:** the per-slice loop in [the roadmap](../roadmap/plan.md#the-per-slice-loop).

## Order

1. **Policy.** Change the rules, the tooling that teaches them and the loop, in one PR. New slices benefit at once.
2. **Cleanup.** Generate the catalogs, cut the flow docs and shorten `done.md`, in a second PR. Feature docs merge on touch.

## Out of scope

Deleting tests in bulk, a comment sweep, and changes to the architecture docs' content or the layer rules.

## How we'll know

Check after three slices: markdown files per production PR (30 now, aiming for under 10), plan size, and bugs that reach play. If more bugs reach play, the cut went too far: restore the check that would have caught them.
