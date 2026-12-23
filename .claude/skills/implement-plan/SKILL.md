---
name: implement-plan
description: Use when implementing a full gameplay use case end-to-end (shop purchase, combat pulse, crafting, etc.). Translates an implementation plan into the concrete set of components/systems/handlers/events needed, and sequences the work so each piece is independently testable. Invoke when the user picks a use case to build, or says "let's implement X" where X matches a docs/implementation-plans/ file.
---

# Implement a Plan

Every implementation plan in [docs/implementation-plans/](../../../docs/implementation-plans/README.md) follows a fixed template:
- **Preconditions** → guard checks
- **Postconditions** → what must be true when done
- **Main flow** → the sequence that takes preconditions to postconditions
- **Events fired** → what other features learn about
- **Systems / handlers** → who owns each step
- **Work packages** → the units you dispatch

Your job is to turn those sections into real code without slipping gameplay logic into handlers or orchestration into systems, and to do it in bounded contexts rather than one long session.

## Start fresh, from the plan file

Implementation, sync and the code-review gate run in a **fresh session** that starts from the plan file. It is never the session that refined, advised or planned the slice ([session boundaries](../../../docs/roadmap/plan.md#session-boundaries)). The plan is the complete handoff. If a fresh session needs something the plan doesn't say, that is a gap in the plan. Record it as a Deviation and don't reconstruct it from chat history.

You are the **primary agent**. You read the plan once, dispatch each work package to a subagent, integrate, then run the close-out steps yourself. Keep your own context for integration and review. Don't use it to write the package code.

When you resume after a compaction or in a new session, read the plan and the checkpoint file (below) before anything else, and don't re-derive what they record.

## Dispatch the work packages

**One subagent per package.** Use the `Agent` tool with `subagent_type: "general-purpose"`. Run packages in the plan's build order, one at a time, unless the plan marks two **independent** (see Parallel packages below).

**The brief is trimmed, not the whole plan.** This list is the one home for what a brief holds; the plan template and README only require that a package make sense from it. A [short brief](../../../docs/implementation-plans/README.md#short-brief) is handed over whole, with the worktree rule, the checkpoint and the instructions below. A full plan's brief contains:
- the **worktree root as an absolute path**. Give every file path in the brief as an absolute path under that root. Add the instruction "Read and write only under `<root>`. Never resolve a path against any other checkout." Subagent writes from a nested worktree have landed in the main checkout before, because root discovery walks up to the main repo's `.git/`. For a parallel package, see [Parallel packages](#dispatch-the-work-packages) below.
- **the spec sections, each copied whole:**
  - **Preconditions**, the guards the code checks;
  - **Postconditions**, what must be true when done;
  - **Main Flow**, the step sequence;
  - **Events Fired**, the payloads;
  - **Systems / handlers involved**, which sets the subscription priorities;
  - **Player-facing output**, which holds the samples and `Binding:` lines the tests assert.
- **this work package**, copied whole (scope, files, dependencies, out-of-scope bounds, exit criterion);
- the plan's **Test plan / Verification**, copied whole;
- the **Resolved decisions** list from Design notes, copied whole, when the plan has one (a slice that skipped `/advise` may not). The subagent must not reopen these;
- any other section the package's own text names, for example **Content tooling impact** when the package builds the admin verb;
- the current **checkpoint file**, if earlier packages ran;
- the instructions in [Inside a package](#inside-a-package-the-subagents-order) below, by reference to this file, plus the `add-*` skills the package needs.

Leave out the design rationale, the cross-cutting, flows and content-tooling audits (unless named above), Deviations, Related, the other packages, the chat history and earlier packages' diffs. A subagent that needs a section it didn't get should report this, not guess. That gap goes to the plan's Deviations.

**What the subagent returns**, in about 20 lines: the files it changed, the tests it added, the test commands it ran and their results, the API shapes it verified against real code (signatures and names), and any deviation from the package, with the reason. It does **not** commit (except a parallel package in its own worktree, below), edit the plan, run `sync-roadmap`, or run either review gate. Those stay with the primary.

**Packages that need the primary's tools stay with the primary.** Examples are authoring through the editor in the browser pane, a maintainer checkpoint, per-item prose approval (`write-world-prose`), and anything that waits on the user. A plan with one small package may also be implemented directly by the primary. Write the checkpoint either way.

**Parallel packages.** Only packages the plan marks independent run at the same time: no shared files, and neither needs the other's output. Two concurrent `dotnet build` runs in one tree fight over `obj/`. Each parallel subagent therefore runs with `isolation: "worktree"`, which gives it its own worktree cut from your last commit, so commit first. An isolated subagent's root isn't known before dispatch, so its brief gives repo-relative paths. The brief tells it to resolve them against its own worktree root (`git rev-parse --show-toplevel`), never against the slice worktree or the main checkout. It commits to its own branch. Before merging each branch into the slice branch, check that worktree's `git status` as well as the two trees in step 1 below. Sequential subagents share the slice worktree and don't commit: the primary commits after each package.

**Model routing.** Dispatch implementation subagents on Sonnet (`model: "sonnet"`). The PT-3 implementation ran on Sonnet, stayed faithful to its plan and cost the least per changed line. The primary runs on Sonnet too ([session models](../../../docs/roadmap/plan.md#session-boundaries)); the `architecture-reviewer` and `bug-reviewer` agents are pinned to Opus, so don't pass them a `model`. When a package turns out to need design judgment (an unresolved decision, or a seam the plan didn't place), stop it and take the question to the user; a design change goes back to the plan on Opus.

## After each package (primary)

1. **Check both trees.** Run `git -C <worktree> status` and `git -C <main checkout> status`. Anything the package wrote into the main checkout moves into the worktree, and the main checkout is restored with `git checkout`/`rm` limited to exactly those paths.
2. **Read the diff, not just the report.** Use `git diff --stat`, then the files that carry the package's decisions. Compare them with the package's exit criterion and out-of-scope bounds.
3. **Run the full `dotnet test Hedron.sln`.** It takes about 30 s including the build ([recipes](recipes.md#tests)). It must be green before you commit.
4. **Record deviations.** Add each one the subagent reported as one line in the plan's `## Deviations` ([below](#if-the-implementation-plan-is-wrong)).
5. **Commit the package**, one commit per package. This gives the next package, or a parallel worktree, a clean base.
6. **Write the checkpoint.**

## The checkpoint file

**Where it lives.** It goes at `<worktree>/.claude/slice-checkpoints/<plan-slug>.md`. The root `.gitignore` ignores `.claude/slice-checkpoints/`, so it is **never committed**, and it stays with the worktree across sessions and compactions. Don't use `.claude/checkpoints/`, which Claude Code's own runtime uses.

**What it says.** Overwrite it after every package, in about 15 lines. A compaction summary loses exactly these facts, and rereading code to recover them cost 8–14 turns per compaction in past slices:
- **Packages:** which are done, with their commit SHAs, and which is next.
- **Decisions:** choices made during implementation that the plan didn't fix, each in one line.
- **File map:** the files each package created or changed, each in a few words.
- **Test commands:** the filters that exercise this slice, and the last full-suite result with its SHA.
- **API shapes verified:** real signatures, names and namespaces the next package will call.
- **Deviations:** pointers to the plan's Deviations lines that are still open.

Delete it once the slice has merged. It is ignored, so a forgotten file costs nothing but clutter.

## Inside a package (the subagent's order)

These are the subagent's steps. The primary follows them too when it implements a package itself.

1. **Read the brief carefully.** Note every component, system, handler and event the package names. Comment per [Code comments](../../../docs/architecture/09-documentation.md#code-comments).
2. **Components first.** Anything the flow mentions that doesn't exist yet → add via the **add-component** skill.
3. **Archetypes.** If the use case introduces a new entity type, use **add-archetype**.
4. **Domain systems next.** Pure resolvers first; state-mutating methods second. See **add-domain-system**.
5. **Events.** Define payloads for every event the use case fires. See **add-event**.
6. **Handlers.** One handler per step that orchestrates; subscribe with priorities. See **add-handler**.
7. **Command (if player-initiated).** Thin; delegates to the first handler. See **add-command**.
8. **Write the tests the Test plan names for this package (INV-25).** Use the **add-tests** skill.
   - Before asserting on output, run the flow once and capture the real observation. Then compare it with the plan's **Player-facing output** sample: a mismatch in a `Binding:` part is a bug or a plan deviation, never a test to bend.
   - Start with the real-composition test, then the plan's unit cases ([rubric](../../../docs/architecture/07-testing.md#what-to-test-vs-skip)).
   - A bug that reached play gets a test through the real path, with a comment stating the assumption that hid it as a present-tense constraint.
   - Delete a test that only repeats a number the slice meant to change.
   - If a system needs an un-injected seam to be testable (randomness, wall-clock, I/O), add the seam (INV-26). Don't skip the test.
   - End with the **full** `dotnet test Hedron.sln`, never only a `--filter` run. A filtered run once hid a cross-project break for 157 turns.
   - Leave the Test plan's **Bot check** line alone. The primary does it at close-out.

## Close-out (primary)

Once every package is committed:

1. **Integrate.** Run the [cross-reference checks](#cross-reference-checks) across the combined diff. Packages each look right on their own and still miss each other's seams.
2. **Bot check.** Do the plan's **Bot check** line with the **playtest-coverage** skill: update or add the scenario, or run it and quote the verdicts, or do nothing when it says `none`.
3. **Run the full `dotnet test Hedron.sln`** on the integrated tree. It must be green before every commit and before the code-review gate.
4. **Set the plan's Status once**: `implemented` if fully done, `partial` if only some paths are live. Don't edit it per package. The plan is deleted at sync, so per-package status edits are churn.
5. **Update the in-flight index** — open [docs/implementation-plans/README.md](../../../docs/implementation-plans/README.md): a `partial` plan stays in the index with its status updated; a fully `implemented` plan is removed from the index in the next step when it is disintegrated.
6. **Sync roadmap + disintegrate the plan.** Run the **sync-roadmap** skill. It updates `plan.md` (phase summary / current focus, if advanced), adds a row to `done.md`, creates `completed/<slug>.md`, then **distributes the plan's content into the living docs** (the feature doc, and a canonical flow the slice changed) and **deletes the plan** (disintegrate-on-ship, `INV-28`; the **manage-docs** skill has the placement rules). This is step 6 of the [per-slice loop](../../../docs/roadmap/plan.md#the-per-slice-loop).
7. **Doc-drift gate.** Run [`doc_drift.py`](../manage-docs/doc_drift.py) (see `manage-docs`) and fix every finding until it reports `clean`; it must exit clean before merge. It catches stale links, removed names, moved paths and untouched planned flows.
8. **Code-review gate (mandatory).** Run the `architecture-reviewer` agent in **code mode**, or in **light mode** when the plan's Review path is `light`, against the diff before this branch merges. On the full path, run the `bug-reviewer` agent beside it, in parallel, and fix every confirmed bug (INV-25).
   - Tell it the doc-drift gate is clean, so it spends its doc pass on judgment.
   - If the tree is clean and committed, also give it the commit SHA of your last green full `dotnet test Hedron.sln` run, so it can skip repeating it.
   - This is step 7 of the [per-slice loop](../../../docs/roadmap/plan.md#the-per-slice-loop). The gate also confirms the Test-plan tests are present and `dotnet test` is green (INV-25). Don't skip it, even for "infrastructure-only" slices: the code gate catches drift between the as-built code and the spec that the spec gate cannot see.

## Guard the layer discipline

- A handler is translating step N of the flow → it calls a system method → the system returns a result → the handler publishes the next event.
- If a step's description reads like gameplay rules ("damage is reduced by armor rating", "skill improves based on difficulty"), those belong **inside** a system method, not inside the handler.
- If a step reads like orchestration ("notify witnesses; save state; update UI"), those belong **in separate subscribers**, not inlined in one handler.

## Testability

For each domain system method you add, ask: could I unit-test this with constructed entities (no mocks beyond the injected seams)? If not, the method is doing too much — split until yes. Which tests ship is the Test plan's call (INV-25), and the **add-tests** skill is the how-to. A method that needs an un-injected seam (randomness, wall-clock, external I/O) to be testable gets the seam first (INV-26) — never reach for `Random.Shared` or `DateTime.UtcNow` inside a system. See [docs/architecture/07-testing.md](../../../docs/architecture/07-testing.md) for the full strategy and the test-vs-skip rubric.

## Cross-reference checks

After wiring, verify:
- Every event listed in the implementation plan's "Events fired" has a real handler subscribed.
- Every system listed in "Systems / handlers" has the method signatures the flow calls.
- The handler priorities cohere: state mutations before notifications before persistence.
- If the slice changed how the app is **run or configured** — a new project or run-mode, a new/changed CLI argument, a new/renamed config section or key, or a changed default port/bind or build/run path — update [`README.md`](../../../README.md) to match. Keep it high-level; specific config values live in `appsettings.json`, not the README.

## If the implementation plan is wrong

An implementation plan is the in-flight working document. If reality differs from it in a non-trivial way, don't silently drift, and don't rewrite plan sections "as built" either. The plan is deleted at sync, so as-built rewrites are written twice and read by no one. Instead:
- Add **one line** to a `## Deviations` list at the end of the plan: what changed, why, and the work package. `sync-roadmap` carries the list into the completed record's **Deviations / Follow-ups**. Only the primary writes this list. Subagents report their deviations to it.
- If a change alters a decision the user made, ask before building on it. A deviation line records a decision; it does not take one.
- Renamed or removed events, types and signatures need their living docs updated, such as the feature doc. The doc-drift gate (close-out step 7) finds every stale mention, so fix what it reports rather than sweeping by hand.

For environment traps (shell, encoding, test harness, smoke runs, `gh`), see [recipes.md](recipes.md).

See the worked player-death example in [docs/architecture/03-events.md](../../../docs/architecture/03-events.md) — the handler-ordering table there is the gold-standard trace from event → priorities → systems touched.
