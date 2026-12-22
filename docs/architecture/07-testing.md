# Testing & Verification

> The **canonical** testing reference: *how* Hedron is tested and *what* is worth testing. The two enforceable rules — **INV-25** (verification discipline) and **INV-26** (determinism seam) — live in [checklist.md](checklist.md). This doc *explains* them; it does not restate them (INV-27). Workflow obligations (the per-slice test gate) live in [`../roadmap/plan.md`](../roadmap/plan.md) "The per-slice loop"; this doc does not duplicate the loop.

---

## Why this exists

Two problems compound as use-cases grow:

1. **Manual testing doesn't scale.** Every new or changed feature can regress a prior slice, and re-walking each flow by hand through a telnet client is infeasible.
2. **The decisive assertions are invisible.** Use-case postconditions routinely assert internal state that a player — *or even an admin* — cannot observe. Combat alone asserts "clears `BlueprintComponent` before `DestroyEntity`," "process a pair only when `entityId < OpponentEntityId`," "clamps HP to 1," "`ICombatSystem` never touches the event bus." Today these are checkable only by reading code or stepping a debugger.

Automated tests turn invisible internal state into executable assertions. That is the whole point of the strategy: **less manual checking, and verification of the things a human can't see by playing.**

## The architecture is already test-friendly

The layering does most of the work for us:

- **Systems are near-pure functions.** A domain/core system is forbidden from touching the event bus or doing I/O (INV-5) and returns a result record. Construct an `EntityService`, add components, call the method, assert on the returned record **and** the mutated component state. No sockets, no mocking frameworks.
- **Components are pure data** (INV-3) — trivial fixtures.
- **`EntityService` is a plain in-memory object** — `new EntityService()`, no DI, no database.
- **The clock is abstracted** — handlers receive `HeartbeatTickEvent { TickId, Timestamp, Elapsed }`; a test publishes a synthetic tick.
- **`IEventBus` is a 4-method interface** — a recording fake that captures published events is trivial.

The one gap is **randomness**: chance-based logic must resolve through an injected seam, never a global RNG, or its outcomes can't be asserted. That is INV-26.

## Guiding principle

**Test the decision and the invariant — not the data, the plumbing, or the prose.**

The one-line discriminator:

> If a bug would be invisible to **both** the player **and** a reviewer skimming the diff, it **must** be tested. If a bug would be obvious the first time you run the app (wording, layout) or is already guaranteed by the compiler, an `INV`, or startup validation, a test adds little.

This is "strong but not excessive": coverage concentrates on internal state transitions and computed results, and deliberately skips presentation and plumbing.

---

## Test taxonomy

Six tiers, mapped onto the four layers. Each tier has a default posture — the rubric below says when each is required.

| Tier | Targets | Asserts | Harness needs |
|---|---|---|---|
| **1 — System unit** *(the core of the suite)* | Domain systems (`Modules/<F>/Systems/`), core systems (`Core/Systems/`) | The returned **result record** + the **mutated component state**. Where invisible-state postconditions live: clamps, dedup, aggregation, lifetime filtering, cooldown math, threshold crossings. | real `EntityService`; seeded `IRandom`; explicit timestamps |
| **2 — Handler / orchestration** | Handlers, commands (Initiators) | Correct systems called + correct **events published** (captured) + **priority-dependent ordering** where it is load-bearing (e.g. death: output before destroy). *Not* a re-derivation of system math. | `RecordingEventBus`, output capture |
| **3 — Flow / scenario** | One per use-case **Main Flow** | command → event → handler → system → component state, across synthetic ticks. **The use-case Postconditions become the assertions.** | real systems+handlers+bus, fake transport, seeded `IRandom`, synthetic ticks |
| **4 — Persistence round-trip** | Any `[Persistent]` shape | save → load into a fresh world → component equality; transient components **absent**; two-domain rules (world content has no row); lifetime-filtered `EffectsComponent` writes only `UntilRemoved`. | in-memory SQLite |
| **5 — Architecture-guard** *(reflection; distinctive)* | The `Hedron.Core` assembly, plus source scans of `Core/` and `Hedron.Web/` | Mechanical invariants as automated gates — see below. | reflection over `Core`; `Server` for DI-smoke |
| **6 — HTTP integration** *(narrow; one surface)* | The authoring JSON API (`Hedron.Web/Api/`) | Request → status code + body, against the real host: a definition round-trips, a validation failure maps to the documented status carrying the catalog's errors, and each fail-fast mitigation branch rejects. | `WebApplicationFactory`, **a per-test temp content directory** |

### Tier 1 — system unit tests

The highest-value tier, because systems hold the decisions and the invisible state. A test is mechanically:

```
arrange:  var ecs = new EntityService();
          var attacker = new EntityBuilder(ecs).AsPlayer().WithBody(20).Build();
          var sys = new CombatSystem(ecs, statSystem, attrSystem, aspectSystem, new FakeRandom(rolls: [15, 8]));
act:      var result = sys.ExecuteRound(attacker, defender);
assert:   result.Outcome == Hit;  result.DamageDealt == <deterministic>;
          statSystem.GetCurrentHp(defender) == startHp - result.DamageDealt;
```

If a method can't be unit-tested with constructed entities, it is doing too much — split it until it can (this is the long-standing testability heuristic, now backed by a test).

### Tier 2 — handler / orchestration tests

Handlers don't compute; they decide *which events fire* and *in what order*. Test exactly that: feed the handler an input event, assert the `RecordingEventBus` captured the right events with the right payloads, and (where ordering is load-bearing) that they fired in priority order. Do **not** re-assert the system's internal math through the handler — that is Tier 1's job and duplicating it makes both tests brittle.

### Tier 3 — flow / scenario tests

The executable form of a use-case's Main Flow. Wire the real systems and handlers to a real (or recording) bus, a fake transport that captures output, and a seeded `IRandom`; drive the flow with command invocations and synthetic `HeartbeatTickEvent`s; assert the Postconditions. Combat C-2, for example: start combat, pump N ticks with seeded rolls, assert the mob dies on the expected tick, `CombatEndedEvent(MobDied)` is published, `BlueprintComponent` is cleared, the entity is destroyed, and the survivor exits `InCombat`.

### Tier 4 — persistence round-trip tests

Save an entity, load it into a fresh `EntityService`, assert `[Persistent]` components compare equal and transient ones are absent. Also assert the two-domain rules (INV-23): world content carries no SQLite row, and the lifetime-filtered `EffectsComponent` writes only `UntilRemoved` entries. Backend is in-memory SQLite (`Data Source=:memory:`).

### Tier 5 — architecture-guard tests

Reflection over the `Hedron.Core` assembly turns the reviewer's most mechanical checks into a continuous, automated regression gate — freeing the human/agent reviewer to spend attention on judgment. These are guard rails, not behavior tests:

| Guard | Enforces | Check |
|---|---|---|
| No-bus-in-systems | INV-5 | No type in a `*.Systems` namespace has a ctor parameter or field of type `IEventBus`. |
| Components-are-data | INV-3 | Every `IComponent` implementor exposes only data (no public methods beyond accessors; no system/bus fields). |
| Entity-refs-are-uint | INV-13 | Components reference other entities by `uint`, not `Entity` or object refs. |
| World-content-not-persistent | INV-23 | `RoomComponent` and `AreaComponent` are not `[Persistent]`. |
| No-ambient-nondeterminism | INV-26 | No `Random.Shared` / `new Random()` / `DateTime[Offset].Now` referenced under `Systems/`. |
| DI-smoke | composition integrity | The `Server` composition root builds and every registered handler/system resolves — one test covering all DI wiring and catching missing registrations. |
| No-leaked-component-logic | INV-8 | `Hedron.Web/` contains no `DirectionExtensions.FromOffset` and no `new PowerBudgetSystem(` — the two constructs authoring-api-surface WP1 extracted. Deliberately construct-specific, not a blanket ban on `Direction` or the oracle in a razor. |
| No-CORS-policy | authoring API mitigation | `Hedron.Web/` registers no CORS policy. The API's cross-origin protection depends on preflight failing, which holds only while no policy exists — so its absence is load-bearing, not incidental. |

### Tier 6 — HTTP integration tests

**Only the authoring JSON API is in this tier**, and only because it is a real out-of-process contract: status codes, header handling, and JSON shape are behavior no in-process test observes. It is *not* a general "test through HTTP" licence — everything the endpoints call is already covered at Tier 1, and re-asserting system math through a request is the same duplication Tier 2 forbids.

`WebApplicationFactory<Hedron.Web.Program>` boots the **real** host, which means `AddContentBootstrapHostedServices` runs and every write endpoint writes YAML to the configured `World:ContentDirectory`. **The factory must override that setting to a per-test temp directory** — without it a single `POST` test writes into the repository's own content tree. `Hedron.Tests/Web/Api/AuthoringApiFactory` does this and cleans up on dispose, and a test asserts the override is still in place so the requirement cannot rot silently.

**Parallelism posture.** One factory per test fixture, each with its own temp directory and its own host, so fixtures are independent and xunit's default per-class parallelism is safe — no `[Collection]` needed. What is *not* safe is sharing one factory across classes: the catalog is a host singleton with an in-memory index, and two classes writing through one host would interleave.

### Tier 7 — playtest golden

**The per-PR goldens run committed playtest scenarios end to end:** `GameWorldHubSmokeGolden` and `GameWorldAcceptanceGolden` (`Hedron.Tests/Playtest/`) run `content/world/playtest/hub-smoke.yaml` and `acceptance.yaml` through `PlaytestRunner` over the committed game world and assert **criterion verdicts only** — the run `completed`, hub-smoke A1/A2/A5/A8 achieved and every other criterion `null` (out of scope), the acceptance session A1–A8 all passed (stated limits included). **Shared budget:** the playtest goldens share one 10 s allowance; each asserts its own boot-to-dispose bound (sized from its measured time with CI headroom) and the bounds sum to ≤ 10 s (3 s for hub-smoke, 7 s for acceptance). `CommittedScenarioTests` also loads every committed scenario, probes the union of their ids in one boot, and runs the advisory `die-and-recover` scenario; `b1-grind` is advisory and only loads and probes. It never asserts a metric value: metrics move with tuning, the new-player path should not. A failure means a world, engine or walker change broke that path; fix the cause, and re-pin the scenario (seed, route) only when a content drop moved what it walks, never by tuning content to make it pass. One other case: a maintainer-approved balance change that alters how a run unfolds may move the seed, with before-and-after sweep counts quoted in the PR.

Its companion is a **process-level** test, `PlaytestCliDeterminismTests`: it launches the built `Server.dll` twice with `ProcessStartInfo` and asserts byte-identical report bodies (plus exit `2` on missing content). Use a process test only when a claim must hold *across* processes (determinism, exit codes, the real composition); set overrides such as `HEDRON_Playtest__ReportDirectory` only on `ProcessStartInfo.Environment`, never `Environment.SetEnvironmentVariable` (it leaks into the parallel test process), and keep launches to the minimum.

---

## What to test vs. skip

**Always test (high signal; invisible-to-player; regression-prone):**

- Every system public method that encodes a decision or computation (T1).
- Load-bearing handler branch/ordering decisions and event fan-out (T2).
- Each use-case Main Flow (T3).
- Each `[Persistent]` shape (T4).
- Every fail-fast validation ("throws on a dangling reference").
- The architecture-guard suite (T5).

**Test selectively (only the non-trivial part):**

- **Commands** — test argument *resolution* only when it is non-trivial (a custom `IArgumentResolver`, prefix matching). The thin parse → system → publish body is covered by the flow test; don't unit-test a 10-line command in isolation.
- **Output** — assert the message **type / structure / audience** (e.g. "an incapacitation narrative was broadcast to the room"), never the exact prose. Exact-wording assertions are brittle and low-value.

**Skip (a bug there is caught free by the compiler, the reviewer, startup validation, or the first run):**

- Pure-data components — INV-3 guarantees no logic; testing getters/setters is noise.
- Per-module DI registration — the DI-smoke guard test covers it once.
- Thin event records (payload only).
- Telnet / socket I/O, the `Server` host lifetime, and third-party libraries (YamlDotNet, `System.Text.Json`, SQLite internals).
- Exact log / console strings.

## Bot checks — when a change gets a playtest

A bot check is separate from Tiers 1–6. It tests a **player's path through the real world**: whether a newcomer can still walk, fight, sell, buy and recover. It does not test a system's decision. Bots are slow and coarse, so **most slices need none**. Add a check only where it is *valuable* (it would catch what the tiers can't), *necessary* (the slice changes something a committed scenario walks) or *requested* (the maintainer asks). Every plan's Test plan states its level in one line (INV-25), and `none` is a fine answer with a reason.

| Level | What it means | Gate |
|---|---|---|
| **none** | The default: no scenario is touched or run. | — |
| **keep green** | The Tier 7 golden already runs in `dotnet test`. The slice changes something a committed scenario walks, so the same PR updates the scenario. Re-pin the route or seed only; never tune content to make it pass. | per-PR (the golden) |
| **run and read** | Run the relevant committed scenario (from PT-3, a sweep) and quote its verdicts in the PR. | advisory; never blocks a merge |
| **add or extend** | Add or extend a committed scenario in `content/world/playtest/`, with the `playtestExpectations` it grades against. It becomes a Tier 7 golden only when a loop criterion (A1–A8) must not regress, and then it asserts verdicts only, within the golden budget. | advisory, or per-PR if a golden |

**Triggers:**

| The slice… | Level |
|---|---|
| changes what a committed scenario walks: a room id or exit on its route, a target mob or item id **or its first keyword** (the walker targets by it), a shop's stock, the start room | **keep green** |
| converts or adds a typed message a bot branches on (INV-32), or changes the walker's phases | **keep green**, plus Tier 1–3 tests of the policy |
| is a content drop or opens a new band or area | **add or extend**: a scenario that reaches the new band, its band expectations, then a **run and read** sweep (PT-3 onward) |
| changes the new-player loop's mechanics: session entry, movement, combat, death and respawn, `consider`, shop buy/sell/wear, XP and improvement | **run and read** the scenario that walks it |
| tunes balance the new-player path feels, or edits `playtestExpectations` | **run and read** (the [`balance-tuning`](../../.claude/skills/balance-tuning/SKILL.md) recipe) |
| changes the harness itself (`Core/Modules/Playtest/`) | Tier 1–3 tests and the golden; determinism stays pinned |
| is requested by the maintainer | as requested |

**No bot check** for: admin and builder verbs, the editor and authoring API, persistence shapes, refactors with no player-visible change, prose edits that keep ids and keywords, and mechanics one system decides that Tiers 1–3 already pin.

Bot checks never replace the tiers above, and their metrics are never asserted. Only criterion verdicts are pinned, because metrics move with tuning (Tier 7). The how-to (authoring, running and reading scenarios) is the [`playtest-coverage`](../../.claude/skills/playtest-coverage/SKILL.md) skill.

## Coverage posture

**No global line-coverage percentage.** Percentage targets reward testing trivia and punish honest "skip" calls. Hedron measures **behavioral coverage** instead:

- every system public method has ≥1 test of its decision;
- every use-case Main Flow has a scenario test;
- every `[Persistent]` shape has a round-trip;
- every fail-fast validation has a "throws on bad input" test.

The use-case **Postconditions are the coverage contract** — each postcondition that asserts internal state should map to an assertion somewhere in the suite. This is what the **Test plan** section of a use-case doc records, and what the spec- and code-review gates check (INV-25).

---

## The test harness

A single `Hedron.Tests` project (xUnit) referencing `Core`, `Server` (for the DI-smoke guard), and — since sim-3 — `Hedron.Web` (so its non-presentation services are directly testable). Shared helpers keep fixtures terse:

| Helper | Purpose |
|---|---|
| `RecordingEventBus : IEventBus` | Captures published events in order; optionally dispatches to registered handlers for Tier 2/3. |
| `EntityBuilder` | Fluent fixture over a real `EntityService` — `.AsPlayer()`, `.AsMob()`, `.WithPools(hp:…)`, `.InRoom(id)`, `.Wielding(item)`; returns the `uint` id. |
| `FakeRandom : IRandom` | Seeded or scripted RNG for deterministic chance-based assertions. |
| output capture | A fake `IOutputWriter`/transport that records messages by type and audience. |
| in-memory SQLite helper | Spins up a `:memory:` database for round-trips. |
| synthetic tick factory | Builds `HeartbeatTickEvent`s with controlled `TickId`/`Elapsed`. |
| playtest world (Tier 3 over real content) | `PlaytestWorldFactory` + `PlaytestFixtureContent` (`Hedron.Tests/Playtest/`): boots the **whole** engine composition (`Register` + `SubscribeGameplayHandlers` + world bootstraps) over a scratch copy of a temp fixture world or `content/world/`, with a seeded `IRandom`, a `SteppedClock` and an in-memory DB, and drives it by bot command lines; assertions read JSON observations. Bots and policies see only observations (R4); the runner alone reads the world's measurement surfaces `Record`/`RecordSince`/`Probe`/`Info`/`SpawnStatus`/`RoomBlueprintId` (entity ids for harness correlation only) and alone appends the write-only `AppendHarnessFact` (`Stuck` only); tests inspect world state through `CapturingEngineComposer`, the test-only decorator that keeps the booted container, never a new accessor. Whole-scenario runs go through `PlaytestRunner` (`PlaytestRunnerTests`), and sweeps through `PlaytestSweepRunner` (`PlaytestSweepRunnerTests`: parallel-vs-serial byte identity and a throwing-seed seam); the committed-scenario golden is Tier 7. **Parallelism:** worlds share no mutable state (per-world container, DB name and scratch path; no mutable statics, guarded), so playtest tests run in xUnit's default parallel collections; one world is confined to one logical writer. See [Flow 34](flows/flow-34-playtest-world.md). |
| `GameWorldContentFixture` | xUnit class fixture over committed `content/world/`: copies it once per class to a temp dir, boots it through the real `WorldContentLoader`, exposes the registry, `WorldConfiguration`, a `RegistryPlacementSource`, the profile-pinned balance standards and the band-drift audit. A **content-fixture guard** (not Tier 3): read-only over the registry. Consumers: `GameWorldFixtureTests`, `GameWorldConformanceTests`. |

> The harness and the test project are stood up as a dedicated follow-up; this section is its spec. Until then, the strategy and invariants are in force for *new* work and the backfill is queued in [`../roadmap/backlog.md`](../roadmap/backlog.md).

**Web-host code (`Hedron.Web/`).** Two distinct things live here and they test differently.

- **`Services/*`** — a background-job registry or a scenario/prefill composer (e.g. `SimulationRunService`, `BaselineSweep`, `SimulationPrefill`, sim-3) is non-presentation logic that happens to live in the web host. It gets Tier-1-style decision tests, in `Hedron.Tests/Web/`, against interface fakes — no host, no render.
- **`Api/*`** — the authoring JSON surface is Tier 6 (above), in `Hedron.Tests/Web/Api/`, and **does** boot the real host through `WebApplicationFactory`. `Hedron.Tests` references `Microsoft.AspNetCore.Mvc.Testing` for it.

Razor markup/pages themselves stay presentation-skip-tier (no bUnit harness in the repo; see [08-blazor.md](08-blazor.md)) — the discriminator is *where the decision lives*, not *which project the file sits in*. That rule's justification ("the logic they call is already covered") is only as true as the extraction discipline behind it, which is why the no-leaked-component-logic guard exists.

## Determinism (INV-26)

Chance- and time-dependent decisions inside a system resolve through an injected seam — `IRandom` for randomness, the heartbeat-supplied `Elapsed`/`Timestamp` (or an injected clock) for time — never `Random.Shared`, `new Random()`, or a direct wall-clock read. This preserves the pure-system property (INV-3 / INV-5) and is what makes a chance-based outcome assertable: a test injects a `FakeRandom` with scripted rolls. `IRandom`/`SystemRandom` is the core-system seam (`Core/Systems/`, catalogued in [`../reference/systems.md`](../reference/systems.md)); see INV-26 for the rule.

**Current state.** Randomness is fully sealed — `CombatSystem` was the last `Random.Shared` consumer and now takes `IRandom`. Time is fully sealed: combat, effects, and regeneration advance off the heartbeat's `Elapsed`/`Timestamp`, and the systems that stamp or schedule wall-clock times (`AccountSystem`, `SpawnSystem`) read the injected `IClock`. Event records stamping `OccurredAt` are payloads, not systems, and are out of scope. See [`../roadmap/backlog.md`](../roadmap/backlog.md).

## How testing plugs into the SDLC

- **Plan** — the use-case doc gains a **Test plan / Verification** section (a first-class concern, parallel to Content tooling impact): which systems/flows/persistence shapes get tests, at which tier, what each asserts, and what is skipped with a rubric-backed reason; plus one **Bot check** line naming its [level](#bot-checks--when-a-change-gets-a-playtest).
- **Spec-review gate** — confirms the Test plan is honest and complete given the Postconditions.
- **Implement** — write the tests named in the Test plan; run `dotnet test`.
- **Code-review gate** — confirms the named tests are present and the suite is green (INV-25), and greps for ambient nondeterminism (INV-26). The reviewer checks test *presence and pass*, not test *logic quality*.
- **Ship green** — now means build green **and** `dotnet test` green.

The full loop, including the **on-touch ratchet** (a slice that modifies a previously-untested system backfills that system's tests before merge), is in [`../roadmap/plan.md`](../roadmap/plan.md). The backfill of existing systems is tracked in [`../roadmap/backlog.md`](../roadmap/backlog.md).

## Related

- [checklist.md](checklist.md) — **INV-25** (verification discipline) and **INV-26** (determinism seam), the authoritative rules.
- [01-layers.md](01-layers.md) · [02-ecs.md](02-ecs.md) · [03-events.md](03-events.md) — the layering that makes systems test-friendly.
- [`.claude/skills/add-tests/SKILL.md`](../../.claude/skills/add-tests/SKILL.md) — the how-to for writing a test at each tier.
- [`../roadmap/backlog.md`](../roadmap/backlog.md) — the test project, harness, and backfill waves.
