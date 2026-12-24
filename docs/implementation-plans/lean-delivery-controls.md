# Lean delivery controls

**Status:** partial (policy shipped: WP1, WP2; cleanup open: WP3–WP5)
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

## Rule text replaced

Quotes are exact, for searching. Rows land in the policy PR unless they name WP3–WP5. Short names: *checklist*, *07* and *09* are in `docs/architecture/`; *loop* is `docs/roadmap/plan.md`; *plans README* is in this folder; *reviewer* and *planner* are in `.claude/agents/`; skills go by name; *templates* are manage-docs'.

| R | Where | Text now | Becomes |
|---|---|---|---|
| 1 | checklist INV-16 | "updates the matching `docs/reference/*.md` in the same PR" | The three catalogs need no hand-written entry. A fact the code can't show goes in the feature doc. `commands.md` and `archetypes.md` stay hand-written. WP3 adds: regenerate when the drift gate reports CATALOGS |
| 1 | checklist INV-29 | "a shipped system/handler/component missing from `reference/*.md`" | Dropped. A planned design still must not read as shipped |
| 1 | 09 `reference/` row; trigger row "the matching `reference/` catalog" | Hand-updated | Index of what exists; same rule as INV-16 |
| 1 | `systems.md`, `components.md` | "Update this file whenever", "Update this catalog (add a row" | D11 banner, then generated (WP3, WP4) |
| 1 | add-component description, steps 4–5; add-core-system step 3; add-domain-system step 4; add-handler step 4 and "Name the message in the handler's catalog row" | Add a row or signature | Dropped. Why a component isn't `[Persistent]` goes in its summary comment |
| 1 | add-domain-system | "Record the posture in the system's XML docs *and* its" | XML docs only |
| 1 | implement-plan, last section | "living docs updated, such as [docs/reference/systems.md]" | "such as the feature doc" |
| 1 | manage-docs "What exists" row and rules 2–3; templates `feature.md` Surfaces, `system.md` "Reference rows", `reference-entry.md` | Link or write catalog rows | Lines dropped; `reference-entry.md` deleted, with its manage-docs table row |
| 1–3 | checklist INV-28; 09 lifecycle, "four durable surfaces", `implementation-plans/` row and "ship a slice" trigger row; `completed-record.md` Behavior digest; plans README intro and lifecycle; sync-roadmap §4 steps 1–3, checklist, last bullet; manage-docs disintegrate steps 1–3; implement-plan close-out 6; planner "Doc template adherence"; reviewer code step 8; `gameplay-model.md` R7; template header comment | Distribute to `features/`, `flows/` and `reference/` | Behavior goes to the feature doc, a change to one of the six flows goes to that flow, decisions go to the completed record. No catalog diffs |
| 2 | checklist INV-17 | "Any change to a runtime flow", "A new recurring flow gets its own file", "Drift blocks the review" | Six engine-wide flows have a canonical trace. A slice that changes one updates its body and mermaid, plus its index row if the summary changed. Any other path is described in its feature doc. Add a flow only when it crosses many modules |
| 2 | `flows/README.md` | "Every slice's PR must add or update", "Flows that don't yet exist", "Adding a new flow", "is a merge gate" | One line pointing at INV-17 |
| 2 | 09 `flows/` row, "A runtime call chain" row, trigger row; `CLAUDE.md` rule 9; loop step 2; plans README Flows; planner steps 4, 8, 10; reviewer spec 5 and code 7; `feature.md` Flows; `system.md` "Flow:"; `flow.md` "One journey per feature"; `implementation-plan.md` Flows; manage-docs flow row | Every runtime flow | The six flows only |
| 2 | architecture-advisor and requirements-detailing, `flows/README.md` bullets | "the runtime traces this feature will plug into", "the existing player journeys" | The six engine-wide flows; a feature's own path is in its feature doc |
| 3 | checklist INV-30 "per-system design docs"; 09 `features/` row and "A system's living design"; `00-overview.md` features row; `features/README.md` lines 3–9; manage-docs system row; `CLAUDE.md` "the per-system design docs live beside each one"; `feature.md` Systems | A system doc per system | The feature doc holds the design. Split out `<system>.md` only when it gets too long. Existing split docs merge on touch |
| 4 | sync-roadmap §2 and its checklist line | "One-sentence outcome covering key surfaces shipped." | `slice \| at most 20 words \| record link` |
| 5 | plans README "about 400 lines", "Every in-flight plan contains"; template "Target about 400 lines"; planner step 5 "(every section in", "Aim for about 400 lines", "verbatim-structured", "Write it fully — do **not** pre-trim" | Length and sections | About 6,000 tokens. A small slice uses the short brief (D6). A section with nothing to say is one line |
| 5 | checklist INV-18, INV-19, SR-4; `CLAUDE.md` rule 8; reviewer spec 5; 09 lifecycle state 2; implement-plan brief list | Name full-plan sections | Add "or the short brief's Surfaces and tooling line"; implement-plan hands over a short brief whole |
| 6 | checklist §G "drift blocks the review"; 09 intro "Drift is caught at the per-slice gate" and last trigger row; reviewer light 2 and code 7 "Every finding", spec 6 and code 10 "blocking finding", code 9 "Stale run/config docs block"; implement-plan close-out 7 "blocking findings" | Any doc drift blocks | `doc_drift.py` exits clean before merge. The reviewer blocks on a doc, skill or README only when it says something false about behavior or a rule. INV-20, INV-27, INV-28 and INV-30 findings are otherwise non-blocking |
| 7–9 | None contradicts | — | New "Code comments" section in 09 (D7) |
| 10 | 07 "Why this exists" item 2; "invisible to **both**"; tier table "*(the core of the suite)*"; "The highest-value tier"; Tier 3 "fake transport" | Unit tests and invisible state first | Start with a Tier 3 test in the playtest world: real startup order, commands and ticks. Try both entry orders where order can matter. Tier 1 is for R11's cases |
| 10 | add-tests "verify the things a player can't see", "Most slice coverage is Tier 1 + one Tier 3 flow", "Prefer Tier 1–2 when one system or handler decides"; edit-progression-system step 8 | Tier 1 first | Same as 07 |
| 11 | checklist INV-25 and §H "a missing or dishonest Test plan" | "each new system public method, each Main-Flow postcondition" | INV-25 text below. §H: a missing or red *named* test blocks |
| 11 | 07 "Every system public method", "Each use-case Main Flow", Coverage posture, SDLC bullets; 09 INV-25 trigger row; `CLAUDE.md` rule 11 | One test per method, flow or postcondition | R10 and R11. Keep the round-trip per saved shape and the throws-test per validation |
| 11 | plans README and template "coverage contract", template Test plan; planner step 9; reviewer spec 5 and code 12; implement-plan "the coverage contract", package step 8 and Testability; add-domain-system "one test per mutator" | Same | Test plan names the real-composition test, then R11's cases. Cache: test a cascaded invalidation and the composed mutator path |
| 12 | 07 "It gets Tier-1-style decision tests" and the two bot-check rows with "Tier 1–3 tests"; add-tests "Test it Tier-1-style"; playtest-coverage "a harness change with Tier 1–3 tests" | Test each helper | Test the final report, file or page data, and that a repeat run matches |
| 13 | `balance.md` "re-pin (CI)", "**re-pins in the same commit**", "Pinned golden outcomes", rule 3; loop "re-validate and re-pin"; balance-tuning description, loop line, both "Re-pin" steps, calibrate bullet and Tier guardrail; edit-progression-system "must re-pin those tests" and "re-pin goldens"; `progression-system.md` "re-pin goldens"; `.claude/README.md` "re-pinning CI goldens"; backlog "re-pin the melee goldens" (WP5) | Re-pin exact values | Re-run the sweep. Replace a moved exact pin with a relationship, or delete it (D9) |
| 14 | None | — | INV-25, 07, add-tests and implement-plan package step 8 (D8) |
| 15 | checklist, 07, loop step 5, implement-plan, reviewer code 12 "ratchet"; `CLAUDE.md` "with remaining backfill draining"; add-tests description; sync-roadmap "note on-touch backfill"; 07 "stood up as a dedicated follow-up" | Backfill on touch | Dropped. Also delete a test that only repeats a number the slice meant to change |
| 16 | reviewer "Not a correctness reviewer"; 07 "not test *logic quality*" | Nobody looks for bugs | The bug-reviewer does (D5) |
| 16 | loop intro "**two**", step 7, Session 3 row; `CLAUDE.md` "**two**"; implement-plan close-out 8 and Model routing; `.claude/README.md` agents table and step 5; `check-layers.md`; checklist consumers line | Architecture gate only | Full path: both reviewers run before merge, in parallel |

**INV-25, new text.** "A gameplay slice proves its behavior first through the real composition. Unit tests cover tricky math, edge cases, saved data and validation. QA tooling and the editor are tested on their final result and repeatability. Balance tests check relationships. A bug that reached play gets a test through the real path that states the assumption that hid it. 'Ship green' includes `dotnet test` green."
- *Spec:* does the Test plan name the real-composition test (or say why none applies), a round-trip per new saved shape, a throws-test per new validation, and a Bot check line that fits the rubric? A method or postcondition without its own unit test is not a finding.
- *Code:* are the named tests present and green, and the Bot check line honored? If the diff has production C#, did the `bug-reviewer` run, and is every confirmed bug fixed?

## Work packages

Two PRs, each its own build session: **policy** (WP1 → WP2), then **cleanup** (WP3 → WP4 → WP5) once policy has merged. No packages are independent. Give each subagent the Decided policy, its table rows and the Resolved decisions.

**WP1 — Rules and process docs.** Apply the table's rows for: `checklist.md`, `07-testing.md`, `09-documentation.md`, `00-overview.md` (also "the 5 test tiers" → "the test tiers"), `flows/README.md`, `gameplay-model.md`, `balance.md`, `progression-system.md`, `features/README.md`, `CLAUDE.md`, `plan.md` and the plans README. Also:
- `tier-0-power-budget.md`: "re-pins `SimulationInvariantTests`" and the report pin follow R13 instead.
- `09`: add "Code comments" (R7–R9, never blocking), and one `CLAUDE.md` line linking to it.
- Plans README: add the short brief form (D6).
- `flows/README.md`, `systems.md`, `handlers.md`, `components.md`: add the banner: "Frozen until the cleanup PR. Add nothing; only fix a name or link `doc_drift.py` reports." The flows banner covers the 15 retiring flows.
- Bounds: in `plan.md`, leave the Current focus table alone. No `.claude/` files.
- *Exit:* the phrase check (Test plan) is clean outside `.claude/`, and `doc_drift.py` reports no new finding.

**WP2 — Agents, skills and templates** (after WP1). Apply the table's rows for: both agents, implement-plan, manage-docs and its templates, sync-roadmap, add-tests, add-component, add-core-system, add-domain-system, add-handler, edit-progression-system, balance-tuning, playtest-coverage, architecture-advisor, requirements-detailing, `.claude/README.md` and `commands/check-layers.md`. Also:
- Create `.claude/agents/bug-reviewer.md` (D5).
- Every `add-*` skill and implement-plan link to "Code comments".
- Planner: name the short brief and when it applies. Keep steps 7 and 11.
- Drop "(INV-17)" from the template's Flows heading: `doc_drift.py` skips a heading with a suffix.
- *Exit:* the phrase check is clean everywhere, and no agent or skill contradicts the checklist.

**WP3 — Generator, handlers and components** (cleanup PR).
- Write `.claude/skills/manage-docs/gen_catalogs.py` (D3). It takes catalog names and `--check`. Output is sorted, uses LF, turns `<see cref>` into plain text, and starts with "Generated; do not edit".
  - Systems: every public interface under `Core/`, grouped by folder, because registries such as `IAbilityRegistry` sit outside `Systems/`. Match declarations, not file names: several share a file with their class.
  - Handlers: read priority per event, because `SpawnSystem` declares four. `PlaytestRecorder` is marked playtest-only.
- `doc_drift.py`: add the CATALOGS group, ignoring CRLF, and accept a suffix on the Flows heading. Document both in manage-docs.
- Move facts out of `handlers.md` and `components.md` (D12), then generate those two.
- Add the "regenerate" wording to INV-16, INV-29 and 09.
- *Exit:* `--check handlers components` passes; 33 handlers and 30 components are listed.

**WP4 — Systems facts** (after WP3). Two subagents in sequence: `systems.md` lines 1–663, then from "Background Services / Initiators" to the end. Each moves facts module by module (D12). The second then generates the file.
- Repoint every link that promised catalog detail: `08-blazor.md` "see [`../reference/systems.md`]", and the five anchored links in `playtest.md` and `playtest-run.md`. The drift gate doesn't check anchors.
- *Exit:* `gen_catalogs.py --check` passes for all three.

**WP5 — Flows and `done.md`** (after WP4).
- Move facts (D12), then delete the 15 retiring flows (D1).
- Add the "Retired flows" table (D2). Homes: 2 and 7 accounts; 6 output; 8 admin-authoring; 9 and 13 items; 20 combat; 21 effects; 24 abilities; 29 content-tooling (leg A is `generate`, which a code comment cites); 30 shop-system; 31 and 32 progression; 33 simulation; 34 playtest.
- Repoint links: living docs to the feature doc; the 13 `completed/` records that link a retiring flow to the retired table (others only name one, which is fine). Living docs outside `features/` are `00-overview.md`, `07`, `08-blazor.md` (also its plain "Flow 29" and "Flow 33"), `balance.md`, `backlog.md` and the kept flows.
- `done.md`: one row per slice (R4). First add any fact missing from its record. The `IOptions<T>` row has no record, so it keeps its one line without a link.
- `backlog.md`: change "re-pin the melee goldens" per R13.
- *Exit:* `flows/` holds the README and six flows, and `doc_drift.py` is clean.

**Close-out.** The policy PR sets this plan to `partial` and leaves it here. The cleanup PR ships it through sync-roadmap and adds "How we'll know" to the backlog. Each PR runs the drift gate, `dotnet test`, and one light-mode review.

## Other template sections

- **Preconditions / Postconditions / Main flow:** R1–R16 are the postconditions; nothing runs.
- **Player-facing output:** None, no player-visible change.
- **Events, systems and handlers:** None, no production C#.
- **Content tooling impact:** None, no gameplay state.
- **Cross-cutting surfaces stressed:** None at runtime. Agent tooling (INV-20) changes with the rules in the policy PR.

## Flows introduced or modified

None change at runtime. WP5 retires 15 docs and repoints links in the kept six.

## Test plan / Verification

- **Premise:** `git diff master...HEAD --stat -- Core Server Hedron.Web` is empty for both PRs.
- **Phrase check** after WP2, over `CLAUDE.md`, `.claude/` and `docs/` without history and in-flight plans. None may remain, in any case: `on-touch ratchet`, `backfill draining`, `every system public method`, `core of the suite`, `highest-value tier`, `400 lines`, `drift blocks the review`, `pre-trim`, `Not a correctness reviewer`, `Tier-1-style`, `one test per mutator`, `re-pins in the same commit`. Allowed: `on-touch ratchet` in `output-standards.md` and the backlog's pool-switch entry, which are about code, not tests.
- **Table check:** the light review confirms every row landed.
- **Generator:** two runs give no diff; `--check` fails after a hand edit and passes after regenerating.
- **Moved facts:** the cleanup PR lists each by destination; the reviewer samples ten deleted entries.
- **Suite:** `dotnet test Hedron.sln` is green.
- **Skipped:** unit tests for the Python scripts, because the checks above test their result (R12).
- **Bot check:** none — no engine or content change.

## Resolved decisions

- **D1.** Keep flows 01 startup, 03 command, 04 persistence flush, 05 reload, 16 heartbeat and 17 combat, with their names and numbers. Retire 02, 06, 07, 08, 09, 13, 20, 21, 24, 29, 30, 31, 32, 33 and 34. Rejected: renumbering.
- **D2.** `flows/README.md` gets a "Retired flows" table: number, title, feature doc. It keeps old "Flow N" mentions in code and history resolving. Never write an old filename there, because the PATHS check flags it.
- **D3.** A Python script writes `systems.md`, `handlers.md` and `components.md` whole, at their current paths. A row is name, first summary sentence and source link; handlers add events and priority, components add persisted yes/no. `handlers.md` also prints the tiers from `HandlerPriority.cs`, which cites it. `IContentFileReader` is excluded, as its comment says. A missing summary prints a dash, which R8 fills on touch. No CI step. Rejected: a C# tool (production path, second build).
- **D4.** `commands.md`, `archetypes.md` and the `*-planned.md` files stay hand-written. Rejected: generating them; R1 names three.
- **D5.** `bug-reviewer` is a read-only agent pinned to Opus. It reads the diff and the whole path around it: startup order, handler order, both entry orders, concurrency and reload from saved data. A bug with a concrete failure scenario blocks; anything else doesn't. It runs on the full path only, and INV-25 requires it. Rejected: the built-in `/code-review`, which uses the session's model and isn't versioned here.
- **D6.** The short brief is for one work package with no new seam, event, saved shape or content schema. Sections: Status, Review path, Description, Behavior, Files, Tests (with Bot check), Surfaces and tooling (one line for INV-18 and INV-19), Decisions. It keeps the gates of its review path. Rejected: the full template with empty sections.
- **D7.** The comment policy lives in 09 and never blocks. Rejected: a new `INV`.
- **D8.** R14's assumption is a present-tense constraint in the test's comment, and is named in the PR description. Rejected: bug history in the comment (R9).
- **D9.** Existing exact simulation pins stay until a change would move one. Draw-sequence tests are contracts, not balance numbers, and stay. Rejected: converting them all now.
- **D10.** `doc_drift.py` exits clean before merge, and its FLOWS check stays for the six flows. Rejected: making the script advisory.
- **D11.** The catalogs and retiring flows are frozen between the PRs. Rejected: one large PR.
- **D12.** Move a fact only if it describes behavior or a constraint, isn't visible in the interface or its XML docs, and isn't already in the feature doc. The default is delete. Rejected: moving entries wholesale.

## Out of scope

Deleting tests in bulk, a comment sweep, and changes to the architecture docs' content or the layer rules.

## How we'll know

Check after three slices: markdown files per production PR (30 now, aiming for under 10), plan size, and bugs that reach play. If more bugs reach play, the cut went too far: restore the check that would have caught them.

## Deviations

- WP1: SR-4 also drops "catalog entry" (now "flow or surface"), since generated catalogs have no entry to promise.
- WP2: the reviewer cannot see whether `bug-reviewer` ran beside it, so it blocks on a confirmed, unfixed bug it is told of.
- WP2: fixed the reviewer's INV-20 glob (`skills/*.md` matched no skill) and the "already covered at Tier 1" claim in 07 and add-tests.
- Review: the short brief also holds the player-facing sample in Behavior and names a changed canonical flow in Surfaces and tooling (fills a gap in D6). `doc_drift.py` does not check flows named there.
- Review: the reviewers' and `check-layers` diffs use `origin/master`, since a worktree's local `master` can be stale.
- WP4, WP5: harvesting also fixed false statements in feature docs (component migration, five fitter seams, pickup clearing `BlueprintComponent`, `drop` saving, ability target protection).
- WP5: the `done.md` fact check was scripted, with manual review of what it flagged, not a full read of every record.
