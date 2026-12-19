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

Your job is to turn those sections into real code without slipping gameplay logic into handlers or orchestration into systems.

## Order of implementation

1. **Read the implementation plan carefully.** Note every component, system, handler, and event it names.
2. **Components first.** Anything the flow mentions that isn't yet in [docs/reference/components.md](../../../docs/reference/components.md) → add via the **add-component** skill.
3. **Archetypes.** If the use case introduces a new entity type, use **add-archetype**.
4. **Domain systems next.** Pure resolvers first; state-mutating methods second. See **add-domain-system**.
5. **Events.** Define payloads for every event the use case fires. See **add-event**.
6. **Handlers.** One handler per step that orchestrates; subscribe with priorities. See **add-handler**.
7. **Command (if player-initiated).** Thin; delegates to the first handler. See **add-command**.
8. **Write the tests named in the plan's Test plan (INV-25).** Use the **add-tests** skill. Before asserting on output, run the flow once and capture the real observation. Then compare it with the plan's **Player-facing output** sample: a mismatch in a `Binding:` part is a bug or a plan deviation, never a test to bend. Cover each new/changed system method (system-unit tier), each Main-Flow postcondition that asserts player-invisible state (the matching tier), each `[Persistent]` shape (round-trip), and each fail-fast validation (throws-test). **On-touch ratchet:** if you modified a previously-untested system, add its tests now too. Then do the plan's **Bot check** line with the **playtest-coverage** skill: update or add the scenario, or run it and quote the verdicts, or nothing when it says `none`. Then run the **full** `dotnet test Hedron.sln`. It takes about 30 s including the build, so never stop at a `--filter` run: a filtered run once hid a cross-project break for 157 turns. It must be green before every commit and before the code-review gate. If a system needs an un-injected seam to be testable (randomness, wall-clock, I/O), add the seam (INV-26) — don't skip the test. *(Until the `Hedron.Tests` harness lands — see [backlog](../../../docs/roadmap/backlog.md) — author the Test plan and flag this as the gating prerequisite.)*
9. **Set the plan's Status once**, at the end: `implemented` if fully done, `partial` if only some paths are live. Don't edit it per work package. The plan is deleted at sync, so per-package status edits are churn.
10. **Update the in-flight index** — open [docs/implementation-plans/README.md](../../../docs/implementation-plans/README.md): a `partial` plan stays in the index with its status updated; a fully `implemented` plan is removed from the index by step 11 when it is disintegrated.
11. **Sync roadmap + disintegrate the plan.** Run the **sync-roadmap** skill. It updates `plan.md` (phase summary / current focus, if advanced), adds a row to `done.md`, creates `completed/<slug>.md`, then **distributes the plan's content into the living docs** (`features/`, `flows/`, `reference/`) and **deletes the plan** (disintegrate-on-ship, `INV-28`; the **manage-docs** skill has the placement rules). This is per-slice-loop step 7 ([`plan.md`](../../../docs/roadmap/plan.md)).
12. **Doc-drift gate.** Run [`doc_drift.py`](../manage-docs/doc_drift.py) (see `manage-docs`) and fix every finding until it reports `clean`. It catches the stale links, removed names, moved paths and untouched planned flows that would otherwise be the code reviewer's blocking findings.
13. **Code-review gate (mandatory).** Run the `architecture-reviewer` agent in **code mode**, or in **light mode** when the plan's Review path is `light`, against the diff before this branch merges. Tell it the doc-drift gate is clean, so it spends its doc pass on judgment. If the tree is clean and committed, also give it the commit SHA of your last green full `dotnet test Hedron.sln` run, so it can skip repeating it. This is Phase 3 ground rule 6; the gate also confirms the Test-plan tests are present and `dotnet test` is green (INV-25). Do not skip it even for "infrastructure-only" slices — the code gate catches drift between the as-built code and the spec that the spec gate cannot see.

## Guard the layer discipline

- A handler is translating step N of the flow → it calls a system method → the system returns a result → the handler publishes the next event.
- If a step's description reads like gameplay rules ("damage is reduced by armor rating", "skill improves based on difficulty"), those belong **inside** a system method, not inside the handler.
- If a step reads like orchestration ("notify witnesses; save state; update UI"), those belong **in separate subscribers**, not inlined in one handler.

## Testability

For each domain system method you add, ask: can I unit-test this with constructed entities (no mocks beyond the injected seams)? If not, the method is doing too much — split until yes. This is no longer just a heuristic: step 8 **ships** the tests (INV-25), and the **add-tests** skill is the how-to. A method that needs an un-injected seam (randomness, wall-clock, external I/O) to be testable gets the seam first (INV-26) — never reach for `Random.Shared` or `DateTime.UtcNow` inside a system. See [docs/architecture/07-testing.md](../../../docs/architecture/07-testing.md) for the full strategy and the test-vs-skip rubric.

## Cross-reference checks

After wiring, verify:
- Every event listed in the implementation plan's "Events fired" has a real handler subscribed.
- Every system listed in "Systems / handlers" has the method signatures the flow calls.
- The handler priorities cohere: state mutations before notifications before persistence.
- If the slice changed how the app is **run or configured** — a new project or run-mode, a new/changed CLI argument, a new/renamed config section or key, or a changed default port/bind or build/run path — update [`README.md`](../../../README.md) to match. Keep it high-level; specific config values live in `appsettings.json`, not the README.

## If the implementation plan is wrong

An implementation plan is the in-flight working document. If reality differs from it in a non-trivial way, don't silently drift, and don't rewrite plan sections "as built" either. The plan is deleted at sync, so as-built rewrites are written twice and read by no one. Instead:
- Add **one line** to a `## Deviations` list at the end of the plan: what changed, why, and the work package. `sync-roadmap` carries the list into the completed record's **Deviations / Follow-ups**.
- If a change alters a decision the user made, ask before building on it. A deviation line records a decision; it does not take one.
- Renamed or removed events, types and signatures need their living docs updated, such as [docs/reference/systems.md](../../../docs/reference/systems.md). The doc-drift gate (step 12) finds every stale mention, so fix what it reports rather than sweeping by hand.

For environment traps (shell, encoding, test harness, smoke runs, `gh`), see [recipes.md](recipes.md).

See the worked player-death example in [docs/architecture/03-events.md](../../../docs/architecture/03-events.md) — the handler-ordering table there is the gold-standard trace from event → priorities → systems touched.
