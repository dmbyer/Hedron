---
name: add-tests
description: Use when writing or updating automated tests for a Hedron slice — covering a system's decision, a handler's orchestration, a use-case flow, a persistence round-trip, or an architecture invariant. Covers which tier to use, the shared test harness, the test-vs-skip rubric, and a worked example per tier. Invoke when implementing a plan's Test plan or writing a regression test for a bug.
---

# Add Tests

A gameplay slice proves its behavior first through the real composition; unit tests cover the cases that need them. The strategy, the tier taxonomy, and the full test-vs-skip rubric live in [docs/architecture/07-testing.md](../../../docs/architecture/07-testing.md); the rules are **INV-25** (verification discipline) and **INV-26** (determinism seam) in [docs/architecture/checklist.md](../../../docs/architecture/checklist.md). This skill is the *how-to* — it carries no copy of those rules; read them live and cite by ID.

> The `Hedron.Tests` project and harness are live in the repository. This is the operative guide for every slice.

## Pick the tier

Start with a Tier 3 test in the playtest world: real startup order, commands and ticks. Try both entry orders where order can matter. Tier 1 is for tricky math, edge cases, saved data and validation.

For the rest, work from the thing you're verifying, not from the file:

| You're verifying… | Tier | File suffix |
|---|---|---|
| A system method's decision / computed result / state mutation | **1 — system unit** | `<System>Tests.cs` |
| Which events a handler/command fires, and ordering | **2 — handler** | `<Handler>Tests.cs` |
| A gameplay slice's behavior (start here) | **3 — flow** | `<Slice>FlowTests.cs` |
| That a `[Persistent]` shape survives save→load | **4 — persistence round-trip** | `<Component>PersistenceTests.cs` |
| A mechanical invariant across the whole assembly | **5 — architecture-guard** | `ArchitectureGuardTests.cs` |
| An HTTP contract on the authoring JSON API (status code, header handling, JSON shape) | **6 — HTTP integration** | `Hedron.Tests/Web/Api/<Surface>Tests.cs` |

Reach for Tier 2 only where a handler embodies a *decision* (branch on outcome, priority-dependent ordering). **Tier 6 covers exactly one surface** — the authoring JSON API — and is not a licence to test through HTTP generally: what the endpoints call is tested where it lives, and re-asserting system math through a request is the duplication Tier 2 forbids.

## The harness (helpers in `Hedron.Tests`)

- `new EntityService()` — the world, in-memory. No DI, no database.
- `EntityBuilder` — fluent fixtures: `new EntityBuilder(ecs).AsPlayer().WithPools(hp:100).InRoom(roomId).Build()` returns the `uint` id.
- **The harness is split by scale (gap slice 5e).** `EntityBuilder` defaults (attributes 10, HP 100, Mana/Stamina 50, Astra 10) and `TestTunables.Frozen` (`BandStep` 40, `TierBaselineStep` 10, the old reference) stay at the **pre-5e** scale on purpose: mechanism tests assert a formula, not the shipped numbers, so they don't move when the scale does. The shipped combat code runs at ×20 (d400 hit die, damage floor 20), so write inputs for the formula you're testing. A test that means "a fresh character" or "the shipped balance" (game-world tiers, shipped-number goldens) builds from `new CharacterDefaultsOptions()` / `PowerBudgetTunables.Default` instead of hard-coding numbers. The one list default lives in configuration, not the initializer: `CharacterDefaultsOptions.StartingAbilities` compiles empty (the binder appends onto a non-empty initializer), and `TestComposition.BaseSettings` supplies `[kick, empower]`.
- `RecordingEventBus : IEventBus` — captures published events in order; for Tier 2/3 it can also dispatch to subscribed handlers.
- `FakeRandom : IRandom` — scripted rolls for deterministic chance assertions (`FakeRandom(params int[])` scripts `Next`; `EnqueueDouble` scripts `NextDouble`; `FakeRandom(seed)` falls back to a seeded `Random`).
- `CountingRandom : IRandom` — records the exact **sequence** of draws (`Draws`: method + bounds per call). Use it when *how many* draws a system makes is itself part of the contract — see Determinism below.
- `FakeClock : IClock` — settable `UtcNow` + `Advance(TimeSpan)` for deterministic time assertions.
- output capture — a fake `IOutputWriter`/transport recording messages by type + audience (`RecordingOutput`).
- `RecordingBroadcastSystem : IBroadcastSystem` — captures `SendToEntityAsync` / `SendToRoomAsync` / `SendToAllAsync` traffic without a session or output stack, so a notification handler can be asserted on *whether* a line was written and *to whom* without pinning its prose.
- `GameWorldContentFixture` (`Hedron.Tests/World/`) — `IClassFixture` for any test over the committed game-world content: one temp copy + real-loader boot per class; registry, placement source, pinned standards, drift audit.
- in-memory SQLite helper (`PersistenceTestHarness`) + synthetic `HeartbeatTickEvent` factory (`Ticks.At(id)`).
- **playtest world** (`Hedron.Tests/Playtest/`) — the Tier-3 harness over real content when a behavior spans many systems end to end (a bot enters, acts by command lines, observes JSON): `await using var world = await PlaytestHarness.CreateAsync(PlaytestHarness.Options(fixture.Directory, seed))`, then `AddBotAsync` / `Enqueue` / `StepAsync` / `Drain`. `PlaytestFixtureContent` writes a minimal generic world to a temp dir — a start room (shopkeeper stocking a wearable `item.fx.stick`, a valued found `item.fx.pebble`), a yard (band-1 `mob.fx.rat` and the stronger band-1 `mob.fx.wolf`, which awards kill XP) and a pit (band-3 `mob.fx.brute`, which wins); `content/world/` works too (`TestComposition.FindRepositoryRoot()`). Assert **observations**, not world state — when you must read state (a component, a spawn slot, an option), build the factory over `CapturingEngineComposer` and `Get<T>()` from the booted container; never add a state accessor to `PlaytestWorld` (R4: bots and policies see only observations; the runner alone reads `Record`/`RecordSince`/`Probe`/`Info`/`SpawnStatus`/`RoomBlueprintId` and writes `AppendHarnessFact`, entity ids for harness correlation only). For a whole scenario use `PlaytestRunner` (see `PlaytestRunnerTests.FullPlan`): a **flow test** over the fixture pins a behavior; **playtest goldens** (Tier 7, `GameWorldHubSmokeGolden` and `GameWorldAcceptanceGolden`) are reserved for committed game-world scenarios and assert criterion verdicts only, never metric values; each asserts its own bound and the bounds sum to ≤ 10 s. A sweep is tested in-process (`PlaytestSweepRunnerTests`): run a few seeds at `maxParallel` 1 and 3 and assert the aggregated `sweep.json` is byte-identical, and replace the per-seed `runSeed` delegate with one that throws for a chosen seed to prove failure isolation (the seam is the point: no fake world is needed). When a claim must hold across processes (determinism, exit codes), add a **process-level** test like `PlaytestCliDeterminismTests`: launch the built `Server.dll` with `ProcessStartInfo`, set overrides (e.g. `HEDRON_Playtest__ReportDirectory`) only on `ProcessStartInfo.Environment` — never `Environment.SetEnvironmentVariable`, which leaks into the parallel test process — redirect output to a per-test temp directory, and keep launches to the minimum. Setup that needs admin verbs goes through `RunSetupAsync`. A playtest world costs ~100 ms to boot.
- **counting filesystem reader** (`CountingFileReader`, local to `ContentDefinitionCatalogCacheTests`) — a pass-through `IContentFileReader` that counts directory sweeps and file reads, plus an `AfterGetFiles` hook for interleaving a write into the middle of a sweep. It is how the authoring catalog's cache behavior is asserted (*"a second `List` performs no filesystem read"*) without mutating a temp directory behind the catalog's back — the latter would assert *stale* behavior and freeze a design decision into a test. Still test-local; promote it into the shared harness at a second consumer.

## Worked examples

**Tier 1 — system unit.** Construct entities, inject seams, call the method, assert the result record **and** the mutated state:

```csharp
var ecs = new EntityService();
var attacker = new EntityBuilder(ecs).AsPlayer().WithBody(20).Build();
var defender = new EntityBuilder(ecs).AsMob().WithPools(hp: 30).Build();
// d400 hit die (face 400 always hits); Body 20 → AttackPower 10, so damage draws from [20, 30].
var sys = new CombatSystem(ecs, statSystem, attrSystem, aspectSystem, new EntityStateService(ecs), new FakeRandom(rolls: [400, 30]));

var result = sys.ResolveMeleeStrike(attacker, defender);

Assert.Equal(CombatRoundOutcome.MobDied, result.Outcome);          // the decision
Assert.True(statSystem.GetCurrentHp(defender) <= 0);               // the invisible state
```

**Tier 2 — handler.** Feed the input event; assert what was published, in order:

```csharp
var bus = new RecordingEventBus();
handler.Handle(new HeartbeatTickEvent(tickId: 1, ...));
Assert.Contains(bus.Published, e => e is CombatEndedEvent { Outcome: MobDied });
// ordering: CombatHandler (output) ran before CombatMobDeathHandler (destroy)
```

**Tier 3 — flow.** Boot the playtest world (above), drive it with command lines and stepped ticks under a seeded `IRandom`, and assert the slice's behavior (e.g. `kill` a mob, step until it dies, and see that the survivor has left combat).

**Tier 4 — persistence round-trip.** Save, load into a fresh `EntityService`, assert `[Persistent]` components equal and transient ones absent; assert world content has no row (INV-23).

**Tier 5 — architecture-guard.** Reflection over `Hedron.Core` asserting INV-3/5/13/23/26 mechanically + a DI-smoke test, plus source scans of `Core/` and `Hedron.Web/` for constructs reflection cannot see (a leaked helper call, a CORS registration). Extend the existing guard tests rather than writing per-slice ones; a feature-family guard gets its own file only when it guards one rule across the assembly (`ContentAgnosticEngineGuardTests`, `ProgressionGuardTests`, `TargetingGuardTests` — entity targets are `TargetSpec` arguments resolved through `TryFind*` finders, never raw strings or entity resolvers). When you add a source-scan guard, add a pre-check that fails loudly if it scanned nothing — a guard that silently matches zero files is worse than none.

**Tier 6 — HTTP integration.** `WebApplicationFactory<Hedron.Web.Program>` boots the **real** host, so `AddContentBootstrapHostedServices` runs and every write endpoint writes YAML to the configured `World:ContentDirectory`. **The factory must override that setting to a per-test temp directory** — without it a single `POST` test writes into the repository's own content tree. Use `Hedron.Tests/Web/Api/AuthoringApiFactory`, which does this and cleans up on dispose. One factory per fixture (each with its own directory and host), so xunit's default per-class parallelism is safe and no `[Collection]` is needed; never share a factory across classes, since the catalog is a host singleton with an in-memory index.

## Bugs and old tests

A bug that reached play gets a test through the real path. Its comment states the assumption that hid it, as a present-tense constraint, and the PR description names it.

Existing tests stay; delete one when it only repeats a number the slice meant to change.

## What to skip (don't pad the suite)

Per the rubric: pure-data components, per-module DI registration (the DI-smoke test covers it), thin event records, telnet/socket I/O, third-party libs, and **exact output prose** — assert message *type/audience*, never the wording. The discriminator: if a bug would be obvious the first run, or is guaranteed by the compiler / an INV / startup validation, don't test it.

## Determinism (INV-26)

A test must be able to control every source of variation. If the system reaches for `Random.Shared` or `DateTime.UtcNow` directly, **fix the system first** — inject `IRandom` (precedent: `CombatSystem`) or pass the heartbeat timestamp — then inject a fake in the test. Never test by re-seeding a global or sleeping on the real clock.

**When the draw *count* is the contract, assert the sequence.** A system that shares one seeded `IRandom` with others — every system in the balance sandbox does — has an unwritten contract about how many draws it consumes: adding one extra `NextDouble()` shifts the whole stream and silently moves every pinned simulation golden. Where that matters, assert the draw sequence directly with `CountingRandom` (precedent: `ProgressionSystemTests.A_kill_consumes_exactly_one_int_draw_per_track_and_no_double_draw`, and its zero-draw siblings for the ineligible paths). "The goldens did not move" is a *consequence* worth checking, not the proof — it asserts invisible state, fails far from the cause, and passes by luck if two changes cancel.

The same rule covers I/O and background work. To assert *how much* a cached system touched the disk, inject a counting seam (`IContentFileReader`) rather than inferring it from timings. To assert a background job's in-progress state, gate the fake it calls on a signal the test controls and assert while the gate is provably held — never `Thread.Sleep` and hope (precedent: `ContentIntegritySweepServiceTests`, `SimulationRunServiceTests`).

## Where tests live & how to run

- `Hedron.Tests/<MirroredNamespace>/...` — mirror the `Core` namespace of the thing under test.
- `Hedron.Tests/Web/<Type>Tests.cs` — non-presentation `Hedron.Web/Services/*` logic (a background-job registry, an off-thread sweep service, a scenario/prefill composer — e.g. `SimulationRunService`, `ContentIntegritySweepService`, `BaselineSweep`, `SimulationPrefill`). Test the final report, file or page data, and that a repeat run matches, against interface fakes — no host, no render.
- `Hedron.Tests/Web/Api/<Surface>Tests.cs` — the authoring JSON API (Tier 6). This tier **does** boot the real host; `Hedron.Tests` references `Microsoft.AspNetCore.Mvc.Testing` for it. Still never a Blazor *render* — Razor markup/pages stay presentation-skip-tier (no bUnit harness in the repo; a bug there is obvious on first page load).
- `dotnet test Hedron.sln` — must be green before the code-review gate (INV-25). "Ship green" = build green **and** tests green.

## Cross-references

- [Code comments](../../../docs/architecture/09-documentation.md#code-comments) — applies to test code too.
- [implement-plan/recipes.md](../implement-plan/recipes.md#tests) — test traps: always run the full suite before a commit, `spawn` places only mobs, capture an observation before asserting on it.
- [docs/architecture/07-testing.md](../../../docs/architecture/07-testing.md) — strategy, taxonomy, rubric, harness spec.
- [docs/architecture/checklist.md](../../../docs/architecture/checklist.md) — INV-25, INV-26 (authoritative).
- **add-domain-system** / **add-core-system** — the systems you'll unit-test; both stress the "can I unit-test this?" split.
- **playtest-coverage** — whether the slice needs a bot check at all (the Test plan's **Bot check** line), and how to author, run, read and re-pin committed scenarios. This skill covers the C# side: the playtest-world harness and the Tier 7 golden's mechanics.
