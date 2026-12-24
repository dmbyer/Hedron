# Playtest run

> The `playtest` run mode: load a scenario, boot a [playtest world](playtest-world.md), let bots walk a declared plan through the real command pipeline, record what happened as event facts, and write a graded report. **Status:** live (PT-2; PT-3: the endurance walker, stuck detection, findings files and sweeps; the acceptance session and recovery from unplanned deaths). MCP is PT-4; the scenario editor is PT-5.

## Responsibilities

- **Run a scenario headlessly** from the CLI, deterministically: the same scenario, seed and content give a byte-identical report body, in one process or across two (F2, P1).
- **Measure from events, not prose.** A playtest-only recorder turns gameplay events about bots into `PlaytestFact`s stamped with the step tick; metrics and achievements are computed from those facts and the walker's declared phases.
- **Grade against stated expectations only.** Thresholds come from the run's one standards file; an unstated metric is reported, never graded.
- **Keep bots players (R4).** A policy sees only its bot's observations and the probed definitions its plan names; the runner alone reads the world's measurement surfaces.

## CLI

```
playtest --scenario <path> [--seed N] [--bots N] [--content <dir>] [--keep-scratch]
playtest --scenario <path> --seeds A-B [--bots N] [--parallel N] [--content <dir>] [--keep-scratch]
playtest --validate --scenario <path> [--content <dir>]
playtest --list [--dir <directory>]
```

| Exit | Meaning |
|---|---|
| `0` | The run completed or exhausted its budget, whatever the verdicts; `--validate` passed; `--list` printed; a sweep finished, even if some seeds threw |
| `1` | Engine failure (boot, run or report write); a sweep in which **every** run failed |
| `2` | Usage error (including `--seed` with `--seeds`, `--parallel` without `--seeds`, a malformed or reversed `--seeds`, `--bots` outside 1–26, an expanded bot name that breaks the name rule); invalid scenario; missing world directory or named standards file; invalid standards file; content the scenario names is missing or the wrong kind |

- CLI paths (`--scenario`, `--content`, `--dir`) are cwd-relative. Paths **inside** a scenario resolve against the scenario file's directory, so `content/world/playtest/hub-smoke.yaml` (with `world: ..`) runs from any cwd.
- World source: `--content` > the scenario's `world:` > `Playtest:DefaultWorld` (`content/world`, install-relative).
- `--validate` loads, checks the standards file, boots and probes, without running or writing a report.
- `--bots N` (1–26) runs N copies of each scenario bot in the same world, named `<name>A`, `<name>B`, … (letters only, because character names are; so a base name is at most 15 letters). N = 1 changes nothing. The copies compete for spawns, kills and shop stock through the normal command path; nothing special-cases them.
- `--seeds A-B` runs the scenario once per seed (a [sweep](#sweeps)); `--parallel N` bounds how many worlds run at once (default `min(processors, 4)`).
- The run mode composes `Register` with **no hosted service** (`PlaytestRunMode.ConfigureServices`, guard G8); each world boots its own engine. Arguments go through the shared `RunModeArguments` parser (also used by `generate` and `simulate`).
- Reports go to `Playtest:ReportDirectory` (`data/playtest/reports/`): `yyyyMMddTHHmmssZ-<name>-<seed>.json` plus `.summary.md` and `.findings.json`, written atomically; the console prints the summary. A sweep writes its own directory (see [Sweeps](#sweeps)). A sweep is capped at 1000 seeds.

```bash
dotnet run --project Server -- playtest --scenario content/world/playtest/hub-smoke.yaml
```

## Scenario schema

```yaml
schemaVersion: 1
name: hub-smoke
world: ..                     # optional; relative to this file; default Playtest:DefaultWorld
standards: ../balance/standards.yaml   # optional; relative to this file — see Standards source
seed: 1
maxTicks: 200                 # run budget in steps; hitting it marks the run budgetExhausted
stuckWindow: 90               # optional; steps without progress before a bot is stuck (A8); default 90
criteria: [A1, A2, A5]        # graded criteria; the rest report "not in scenario scope"
setup: []                     # admin verb lines a privileged setup actor runs before bots enter
bots:
  - name: Bota                # 2–16 letters, unique (case-insensitive)
    policy: acceptanceWalker
    recoverFromDeath: false   # optional, default false; see Recovery from a death
    plan:
      - phase: onboard
        steps:
          - { do: look }
          - { do: north, expect: { movedTo: room.hub.north } }
      - phase: hunt
        tier: 0
        band: 1
        target: mob.east_fields.rat
        kills: 1              # default 1
        maxTicks: 120         # phase budget; default 200 for hunt/seekDeath, 20 otherwise
```

| Phase | Fields |
|---|---|
| `onboard` | `steps` (A1's phase) |
| `walk` | `steps` (travel; not A1-graded) |
| `hunt` | `target` (mob id), `kills`, `tier`/`band` (the band this phase measures) |
| `seekDeath` | `target`, `tier`/`band`; fights until death and respawn |
| `collect` | `item` — pick up a found item here |
| `sell` | `item` — at a shop in this room |
| `buy` | `item`, `wear` — `list` → `buy` → `wear` |
| `wait` | `ticks` |
| `rest` | `untilHp` (percent of max HP, 1–100, default 100); `maxTicks` default 150 |
| `repeat` | `phases:` (child phases, run in order each iteration; no nested `repeat`, no `onboard`), one goal, and an explicit `maxTicks` |

A `repeat` loops its children until its **goal** is met. Goals are judged only from what the bot observed: `untilImprovement: true` (a track improved since the loop began), `untilCoin: N` (the bot's wallet reached N), `untilAffordable: <item id>` (the wallet covers the item's price from its last `list`; an item never listed ends `GoalUnobservable`). A `hunt` takes either `kills` or a goal, never both. An unknown wallet makes the walker type `score` once; after that it counts as 0.

A step is `{ do: <command line>, expect: <form> }`. `expect` forms: omitted (`succeeded`: outcome `Success`), `moved` (any move by the bot that step), `{ movedTo: <room id> }` (the move landed there). The walker's own `consider` probes and `collect` `get`s carry a third form, `poll`, which a plan cannot write. A `recover` phase kind is walker-generated too and is also refused.

`recoverFromDeath: true` on a bot makes every movement step of its plan (including those inside a `repeat`) declare `movedTo`, because the walker retraces its route from those rooms.

Loading is fail-fast and aggregated: one `InvalidOperationException` lists every structural error (schema version, name, budgets, bot names, unknown policy/criterion/phase/expect form, missing `do`, `target` or `item`, a nested `repeat`, a `repeat` without goal, children or `maxTicks`, an out-of-range `untilHp`/`untilCoin`/`stuckWindow`, a goal on the wrong phase kind, a `recover` phase, a `poll` expectation, a movement step without `movedTo` on a recovering bot). Before any bot enters, the runner probes **every** id the plan names; a missing id or one of the wrong kind (a mob named as an item) fails the run with all misses listed (exit `2`).

### Where scenarios live

- **Committed world scenarios** live beside their world: `content/world/playtest/*.yaml`. The content loader reads only the kind subdirectories, so `playtest/` never loads as templates. `acceptance.yaml` (one fresh bot, A1–A8) and `hub-smoke.yaml` are the per-PR goldens; `b1-grind.yaml` and `die-and-recover.yaml` are advisory.
- **Operator scenarios** live under `Playtest:ScenarioDirectory` (`data/playtest/scenarios/`, gitignored) or anywhere else; `--scenario` takes any path.

## Standards source

**One standards file plays and grades a run:** the scenario's `standards:` when it names one, otherwise the world's own `<world>/balance/standards.yaml` (absent → compiled defaults, which state no expectations). The world boots on that file (the factory copies it into the scratch tree) and the grader reads the booted world's `IBalanceStandardsRegistry.PlaytestExpectations`. The configured `Balance:StandardsPath` is **never** consulted for a playtest run.

So a scenario run grades against `<world>/balance/standards.yaml`, not the host's configured standards path. When the world keeps its standards elsewhere, name it: `standards: ../balance/standards.yaml` (relative to the scenario file). The run mode validates the file before boot; an invalid one exits `2` naming the file and every error.

The expectations live in the document's `playtestExpectations` section — thresholds only, never defaults:

```yaml
playtestExpectations:
  global:
    gameTimeToFirstKill: { max: 600 }   # seconds of game time
    failedCommandRate:   { max: 0.05 }   # the game world's own limits are in content/world/balance/standards.yaml
  bands:
    - tier: 0
      band: 3
      lossRate: { min: 0.3 }
```

Authored on the Standards page (its playtest-expectations section) or by hand; see [power budget system](../progression/power-budget-system.md) for validation.

## Run loop

`PlaytestRunner` ([Flow 34](../../architecture/flows/flow-34-playtest-world.md)): boot → probe → `setup` → add bots in file order → loop, one command per bot per step (`CommandsPerBotPerStep = 1`, so `(bot, tick)` identifies a command):

1. for each bot in creation order: drain observations → `IBotPolicyRun.Next` → enqueue a command (recording its `expect`), wait, or finish;
2. `StepAsync()`: dispatch → effect events and `CommandExecutedEvent` → recorder facts → heartbeat tick → tick-driven events → recorder → output flush.

3. **Stuck judging** (PT-3): after each step, `IPlaytestStuckDetector` folds the facts stamped that tick into each running bot's state and judges it. A bot with no progress (a move into a new room, XP or coin awarded, a kill, a sale or purchase, a pickup, an improvement) for `stuckWindow` steps is stuck: the runner appends a `Stuck` fact, tells the policy to end its current phase with outcome `Stuck`, and the walker moves on. Judging runs after the whole tick is folded, so same-tick progress prevents a verdict. A respawn moves the detector's current room to where the bot woke and is not progress. `wait`, `rest` and `recover` phases are exempt, and so is a hunt or seekDeath whose target is absent while its room's spawn slot is refilling (the runner reads this through the world; policies never see it).

The run ends `completed` when every bot is done, or `budgetExhausted` after `maxTicks` steps. Then metrics → grade → report; the world is disposed.

## Acceptance walker

`acceptanceWalker` executes the declared plan: the content knowledge lives in YAML beside the world, the C# owns only generic reactions to typed observations. It keys combat on `actorName`/`targetName`: never the rendered `text` (guard G5), and by convention not `perspective` either, though since the combat-audience fix (step 5c) `perspective` is reliable (`self`/`target`/`others`); "keyword" is the probed template's first keyword (else the id's last segment), and "the mob" is matched by its probed name. A phase that exhausts its `maxTicks` ends not achieved and the walker moves on; the next phase starts in the same step. Every phase visit ends with a typed **outcome** (`Achieved`, `BudgetExhausted`, `Stuck`, `Refused`, `Respawned`, `Downed`, `GoalUnobservable`, `Unfinished`, `Interrupted`) that the report carries. The walker's plan is a tree: `repeat` visits its children many times, so a phase span is identified by `(index, visit)`, and the repeat itself is a container span that metrics skip.

| Phase | Emits | Ends when |
|---|---|---|
| `onboard`, `walk` | each step's `do` with its `expect` | the last step is emitted (unmet expectations are graded from facts) |
| `hunt` | consider-probes ordinals — `consider kw`, then `consider 2.kw`, `3.kw`… past a `targetProtected` refusal or a `considerNarration` naming another mob — until a `considerNarration` names the target, then `kill` that ordinal (`kill kw` / `kill N.kw`); waits while engaged or down; after `targetNotFound` waits one step and probes again from 1; a counted kill also restarts the probe | `kills` slain lines with the bot as actor and the mob as target; or a respawn, unless the bot recovers from death |
| `seekDeath` | as `hunt` | a `deathNarration respawned` |
| `collect` | `get <kw>`, retrying | `itemNarration pickedUp` |
| `sell` | `sell <kw>` once | `shopTransaction sold`, or a refusal |
| `buy` | `list` → `buy <kw>` → (`wear`) `wear <kw>` | bought (and worn when `wear`), or a refusal |
| `wait` | nothing | `ticks` steps have passed |
| `rest` | a blank line each step, so the typed `prompt` pools stay fresh; `rest` once the bot is on its feet and below `untilHp`, `stand` when it reaches the target | HP at or above `untilHp` percent, read from the `prompt` pools (never the display `stateLabel`) |
| `repeat` | nothing of its own; runs its children, then re-checks its goal | the goal is met; or its `maxTicks` is spent (the active child ends `Unfinished`, the repeat `BudgetExhausted`) |
| `recover` (generated) | rest to full, `stand`, then the bot's own route in order | the route is replayed, or the recovery budget (200 decisions) is spent |

A `hunt` ends on its own goal (`kills`, or a goal such as `untilImprovement`), not the enclosing repeat's.

### Recovery from a death

With `recoverFromDeath` on, a respawn that is not a `seekDeath`'s own is unplanned:

- **The interrupted phase** is reported `Interrupted` once and kept. After a `recover` phase it resumes with its kills, goal baselines, script position and spent budget; only its fight state is reset. It then appears as two spans with one `(index, visit)`, unless it ends on resuming without typing anything, in which case its interrupted span takes its real outcome.
- **The route** is the trail of `movedTo` steps the bot typed. Returning to a room already on the trail cuts the loop. A `seekDeath` respawn clears the trail.
- **While down** the bot types nothing, in any phase, and spends no budget, so the death is recorded in the phase where it fell.
- **Budgets.** Recovery decisions count against the recovery budget and the enclosing `repeat`, never the interrupted phase, and the `repeat` does not cut a recovery short. A second death during recovery restarts it inside the same budget. A spent budget ends the recovery `BudgetExhausted` and the interrupted phase `Respawned`.
- The `recover` phase has no tier or band and its index is one past the plan's highest. The death still counts in `deaths`, `deathsPerHour` and the hunted band's `lossRate`.

## Metrics

Per bot, from facts and phase spans. Times are game seconds (steps × heartbeat interval); "per hour" divides by game hours. A metric with no data is `null`, never 0.

- **Global:** `gameTimeToFirstKill`, `gameTimeToFirstImprovement`, `killsToFirstImprovement`, `killsPerImprovement`, `xpPerHour`, `deathsPerHour`, `recoveryTime` (respawn → next engagement), `coinEarned` (awards + sales), `coinSpent`, `coinToFirstUpgrade`, `roomsReached`, `failedCommandRate` (non-`Success` outcomes — including `Rejected` refusals — plus unmet step expectations, over commands issued; a `poll` answered `Rejected` is waiting and is left out of both numbers, though the action log still shows it), `stuckEvents` (the count of stuck verdicts; 0 when none).
- **Per (tier, band)**, attributed from the walker's phase spans: `fights`, `kills`, `losses`, `lossRate`, `deaths`, `deathsPerHour`; plus `considerLabels` (descriptive, never graded). A kill whose template band differs from the phase's band is a warning.

## Acceptance criteria

| Criterion | Achieved iff | Linked metrics |
|---|---|---|
| A1 | the bot started in the starting room; every onboard step met its `expect`; no onboard command failed | `failedCommandRate` |
| A2 | a band-1 kill in a band-1 hunt phase, with combat-kill XP and coin in the same step | `gameTimeToFirstKill` |
| A3 | ≥ 1 improvement | `gameTimeToFirstImprovement`, `killsToFirstImprovement`, `killsPerImprovement` |
| A4 | a purchase paid from earned coin, then that item equipped | `coinToFirstUpgrade` |
| A5 | a found item picked up and later sold | `coinEarned` |
| A6 | a death in a band-3 seekDeath phase, a respawn in the starting room, then a new engagement | `recoveryTime` |
| A7 | bands 1–3 of tier 0 each have a fight and a consider label; B3's loss rate is above B1's (B2's is not compared); the highest labels never drop from B1 to B3, with B3's above B1's | per-band `lossRate`, `deathsPerHour` |
| A8 | no `Stuck` fact for the bot (no phase stalled for `stuckWindow` steps) | `stuckEvents` |

Same-step facts are compared by tick, not append order: XP, coin and a death's respawn are published by handlers that run before the recorder (`HandlerPriority.Ai`) on the same event, so they are recorded first.

**Grading.** Every criterion gets a verdict per bot: out of scope or unavailable → `null`; in scope → achieved **and** every stated threshold on its linked metrics. A stated limit is graded only when the scenario has in scope a criterion that links that metric **at that scope** (global or per band: only A7 links per-band values); a limit on a metric no criterion links is always graded. Each graded limit gets its own verdict (band metrics are named like `lossRate[T0B1]`), the reason quoting the value and bound; a `null` value against a threshold fails. No threshold → no verdict.

## Findings

Every run writes `<report>.findings.json` beside its report (`schemaVersion: 1`, `automated: true`; byte-deterministic for one invocation like the report, with no wall-clock or entity id; each replay line carries the scenario path as typed, and does not repeat `--content` or `--keep-scratch`). A finding is one thing the run surfaced, in a shape PT-4's persona agents reuse (`source: scripted`, an open `category` string):

| Category | From | Severity |
|---|---|---|
| `stuck` | a `Stuck` fact | high |
| `criterionNotAchieved` | an in-scope criterion that was not achieved | high |
| `tickFault` | the report's tick-fault count > 0 | high |
| `expectationUnmet` | a declared step `expect` the facts do not bear out (`poll`s are never unmet); the phase kind comes from the span at that tick | medium |
| `thresholdFailed` | a failed threshold verdict | medium |
| `budgetExhausted` | a phase or `repeat` span that ended that way, or the run's own `maxTicks` | medium |
| `goalUnobservable` | a phase span whose goal could not be observed | medium |
| `bandMismatch` | a kill whose template band differs from its phase's | low |

An **id** is `<category>:<botBase>:<phase>:<location>`: the phase is `p<pre-order index>` (or `-` for run-level findings, whose bot is `*`), and the location is the phase's subject (hunt target, item, goal item), the expected room (`movedTo`) or issued command (`expectationUnmet`), the criterion, the metric key, the killed mob, or, for a `repeat`, its goal (`untilImprovement`, `untilCoin`, or the item id of `untilAffordable`). A stuck phase with no subject falls back to the room's blueprint id. Seed, tick and a `--bots` copy suffix never enter the id, so the same problem has the same id across seeds and copies. Within a run, findings with one id merge: the entry keeps the first occurrence's coordinates and counts the rest in `occurrences`. Each finding also carries its bot (full and base name), seed, tick, phase (index and kind), the command at or before its tick, a one-line description and a **replay line** (`dotnet run --project Server -- playtest --scenario <path> --seed <seed>[ --bots N]`). Findings are ordered by first tick, then id. There is no ledger here: ranking and cross-run dedupe are PT-4's analyst.

## Sweeps

`--seeds A-B` validates once (load, standards, a boot-and-probe; a miss exits `2` before any run), then runs one world per seed under bounded parallelism (`PlaytestSweepRunner`). Each seed's task owns its world end to end and captures its own exception, so a throwing seed is recorded `failed` with its error while the rest complete. A sweep writes a directory `<ReportDirectory>/<UTC>-<name>-sweep-<A>-<B>/` holding each run's `<name>-<seed>.json`, `.summary.md` and `.findings.json`, plus:

- `sweep.json` / `sweep.summary.md`: per criterion the achieved count over graded bot-runs; per metric (global, and per band as `T0B1.lossRate`) the count `n`, min, median and max over non-null values; per threshold verdict the pass count; every finding deduplicated by id with its summed occurrences and the seeds it occurred in; and the failed runs with their errors.

The summary is a pure fold ordered by seed, so the same scenario, seed range, bot count and content give a byte-identical `sweep.json` whatever `--parallel` was; it carries no path, timestamp or parallelism value (only the directory name has the clock). Min/median/max come from the shared `DoubleDistributionStats`. A sweep is advisory: it never fails on verdicts.

## Report

`PlaytestReport` (`schemaVersion: 2`, `automated: true`): scenario echo (now with `stuckWindow`), status, ticks run, game time, tick faults, and per bot its metrics, band metrics, achievements, phase spans (each with its `visit` and `outcome`), `stuckEvents[]` (tick, phase, last-progress tick, room and the last five commands), action log `(tick, verb, args, outcome)` and warnings; then the verdicts. Schema 2 added `visit`, `outcome`, `stuckEvents[]` and `stuckWindow`; a reader of schema 1 reports must not assume them. The body has no wall-clock field, no entity id and no display name, so byte-identity never rests on entity-id stability.

## Known limits

- One built-in policy (`acceptanceWalker`); its rest, repeat and goal phases make long grinds (A3/A4) scriptable, but it never decides anything the plan did not declare.
- A respawn point other than the starting room fails A6 (the dev world respawns at the hub start). Recovery also assumes the bot wakes where its route began.
- The recovery trail records a move when it is typed, so a refused move would leave the trail out of step. The replay does not wait out a fight.
- Scenarios are hand-edited YAML; the editor is PT-5.

## Related

- [`playtest.md`](playtest.md) — the feature overview · [`playtest-world.md`](playtest-world.md) — the world substrate.
- [Flow 34](../../architecture/flows/flow-34-playtest-world.md) — the playtest run journey.
- [`PlaytestRunner.cs`](../../../Core/Modules/Playtest/PlaytestRunner.cs) · [`PlaytestScenarioStore.cs`](../../../Core/Modules/Playtest/Systems/PlaytestScenarioStore.cs) · [`PlaytestMetricsSystem.cs`](../../../Core/Modules/Playtest/Systems/PlaytestMetricsSystem.cs) · [`PlaytestGrader.cs`](../../../Core/Modules/Playtest/Systems/PlaytestGrader.cs) · [`PlaytestReportBuilder.cs`](../../../Core/Modules/Playtest/Systems/PlaytestReportBuilder.cs) · [`AcceptanceWalkerPolicy.cs`](../../../Core/Modules/Playtest/Policies/AcceptanceWalkerPolicy.cs) — runner, store, metrics, grader, report and policy · [`PlaytestRecorder.cs`](../../../Core/Modules/Playtest/Handlers/PlaytestRecorder.cs) — the recorder.
- [`../../architecture/07-testing.md`](../../architecture/07-testing.md) — Tier 7, the playtest golden.
- [`../../design/balance.md`](../../design/balance.md) — the playtest expectations knob and agent autonomy.
