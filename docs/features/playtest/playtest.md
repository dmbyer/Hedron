# Playtest

> Automated playtesting: many isolated, headless, seeded engine worlds in one process, played by bots through the real player command path and observed as structured JSON. **Status:** partial — the substrate (PT-1) and the `playtest` run mode with its recorder, acceptance walker, metrics and grader (PT-2) are live; the PT-3 scripted bots (endurance walker, stuck detection, findings files, multi-seed and multi-bot sweeps) are live, as is the per-PR acceptance session with recovery from unplanned deaths; LLM personas (PT-4) are planned in the [playtest automation program](../../implementation-plans/playtest-automation-program.md).

## What it is

A maintainer (and, later, the `playtest` CLI and agents) can spin up a **playtest world**: the real engine booted from a scratch copy of a content directory, with no telnet listener and no wall clock. Bots join it exactly as a player would — a fresh account and character, entering through the same session-entry path as telnet — and act only by sending command lines. Each bot sees what a telnet player sees, but as one JSON object per output message, so a scripted walker can branch on facts ("slain", "declined", the price) rather than scrape prose.

The world advances in discrete **steps**: each step delivers each bot's next command, advances game time by one heartbeat interval and fires the tick. The same seed, content and script always produce the same observations, so a run is a reproducible experiment, not a flaky session.

Agents may launch playtest runs and the sweeps they need, and report; every tuning, content or code change a finding implies is decided by a human ([Agent autonomy](../../design/balance.md#agent-autonomy)).

## How it works

- **Composition.** `PlaytestWorldFactory` copies the content, opens a per-world in-memory SQLite database and asks `IPlaytestEngineComposer` (implemented in `Server/Playtest/`) to build a full DI container through the **same** `CompositionRoot.Register` + `SubscribeGameplayHandlers` + world bootstraps as the live host — with a seeded `IRandom` and a `SteppedClock` swapped in. There is no second, drifting copy of the composition (INV-19).
- **Entry.** Bots and the privileged setup actor enter through `SessionEntry` (shared with telnet) on a `BotSession` (transport `playtest`); name rules come from `IAccountSystem`.
- **Stepping.** `PlaytestTickDriver` is the world's single writer and the second `HeartbeatTickEvent` publisher; the world API rejects concurrent entry (INV-31).
- **Perception.** `AgentOutputFormatter` renders messages for the `playtest` transport. Bot-critical lines are typed `NarrationMessage` subclasses whose telnet rendering is byte-identical to the prose they replaced ([output](../output/output.md#surfaces)).
- **Identifiability (R28).** Every world log line carries a `PlaytestWorld={Label} Seed={Seed}` scope; harness sessions are transport-tagged and live in their own session manager.

- **Scripted bots (PT-3).** The walker rests and repeats toward goals, a runner-side detector judges stalled bots (A8), every run writes a findings file beside its report, and `--seeds`/`--bots`/`--parallel` run a scenario across seeds and bot copies into one sweep summary ([`playtest-run.md`](playtest-run.md#findings)).
- **Acceptance session.** One bot plays the whole new-player loop as a fresh character, recovers from deaths it did not plan, and proves A1–A8 on every PR ([record](../../roadmap/completed/acceptance-golden.md)).
- **Runs (PT-2).** The `playtest` CLI loads a scenario YAML, boots a world, lets the `acceptanceWalker` policy walk the declared plan, records event facts about bots (`PlaytestRecorder`, playtest worlds only), computes player-experience metrics and the A1–A8 acceptance criteria, grades them against the world's `playtestExpectations`, and writes a JSON + markdown report ([`playtest-run.md`](playtest-run.md)).

Design detail and rationale: [`playtest-world.md`](playtest-world.md) · [`playtest-run.md`](playtest-run.md).

## Systems

| System | Role |
|---|---|
| [`playtest-world.md`](playtest-world.md) | The world, its factory and composition seam, the tick driver, `BotSession`, determinism and isolation rules |
| [`playtest-run.md`](playtest-run.md) | The `playtest` CLI, scenario schema, acceptance walker, recorder facts, metrics, A-criteria, grading and the report |
| [`../output/output.md`](../output/output.md) | The agent formatter and the typed-narration ratchet the bots perceive through |
| [`../accounts/account-system.md`](../accounts/account-system.md) | `SessionEntry` and the name/password rules bots share with telnet |

## Surfaces

- World API and catalog row: [`PlaytestWorld / PlaytestWorldFactory / PlaytestTickDriver`](../../reference/systems.md#playtestworld--playtestworldfactory--playtesttickdriver-playtest-module); clock: [`SteppedClock`](../../reference/systems.md) (under `IClock`).
- Run mode: `dotnet run --project Server -- playtest --scenario <path>` (`--validate`, `--list`); runner, store, metrics, grader, report and policy rows in [systems](../../reference/systems.md#playtestrunner-playtest-module).
- Commands: none of its own — bots use every player command; setup uses admin verbs (`setwallet`, `teleport`, `dig`, …) through a privileged setup session.
- Events: publishes `HeartbeatTickEvent` (driver); entry publishes the ordinary `AccountCreatedEvent`, `CharacterCreatedEvent`, `PlayerConnectedEvent`, `PlayerDisconnectedEvent`. Observes 16 gameplay events through [`PlaytestRecorder`](../../../Core/Modules/Playtest/Handlers/PlaytestRecorder.cs) (playtest worlds only).
- Data: scenarios (`content/world/playtest/`, operator `data/playtest/scenarios/`), reports (`data/playtest/reports/`), and the standards document's `playtestExpectations` section.
- Components: none new.

## Flows

- [Flow 34 — Playtest run journey](../../architecture/flows/flow-34-playtest-world.md) — compose · boot · probe · setup · loop · record · grade · report.
- [Flow 16 — Heartbeat tick](../../architecture/flows/flow-16-heartbeat-tick.md) (the driver as second publisher) · [Flow 6 — Output](../../architecture/flows/flow-06-output-rendering.md) (the `playtest` leg) · [Flow 7 / Flow 2](../../architecture/flows/README.md) (session entry).

## Related

- [`../simulation/simulation.md`](../simulation/simulation.md) — the sibling harness: isolated fights in a hand-built sandbox, versus whole sessions in a fully composed world.
- [`../../architecture/07-testing.md`](../../architecture/07-testing.md) — the playtest-world test tier.
- [`../../roadmap/completed/playtest-world-substrate.md`](../../roadmap/completed/playtest-world-substrate.md) — PT-1 history and decisions.
