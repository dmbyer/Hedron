# Scripted bots — playtest PT-3

- **Status:** partial — WP1 and WP2 implemented (2026-12-18; report schema 2, `b1-grind` joined the per-PR golden at ~0.5 s measured, `die-and-recover` advisory in `CommittedScenarioTests`); WP3 (findings files, sweeps, `--bots`, `DistributionStats` move) pending
- **Actors:** System (headless harness, scripted bots); Administrator (designer authoring scenarios and reading reports); Player (simulated)
- **Module:** `Core/Modules/Playtest/` (plan model, walker and observed state in `Policies/`; stuck detector, findings builder, sweep aggregator in `Systems/`; runner and sweep runner as Initiators beside them), the `playtest` run mode in `Server/PlaytestRunMode.cs` (flags, file writes), and a two-command output conversion in `Core/Modules/Regeneration/Commands/` (`rest`/`stand` refusals). Feature: [playtest run](../features/playtest/playtest-run.md).
- **Program:** [playtest automation](playtest-automation-program.md), slice PT-3 (step 6). Absorbs program R7 (in part), R8, R9, R15 and R21.

**Description.** PT-3 gives the scripted bots endurance, a judge of "no progress" and a way to run at scale, so that the acceptance test and every later content drop can be checked without hand playtesting. The acceptance walker gains a `rest` phase, a `repeat` block and goal-ended phases. The run gains stuck detection, which grades A8, and writes a findings file beside each report. A sweep mode runs a scenario across many seeds or bot counts and writes one advisory summary. Every bot here is a **scripted, deterministic policy**: no LLM is involved (LLM personas are PT-4 and never gate).

## Requirements

*(In-flight requirements tier from the `requirements-detailing` intake, 2026-12-18. The advisor extends this file with the architecture brief; the planner absorbs the R-numbers. Cite items as R-numbers.)*

### User stories

- *As the maintainer*, I want a bot that hunts, rests when hurt and hunts again until it levels up, then buys and wears gear, so that the acceptance checks for levelling up (A3) and buying gear (A4) are proven by a bot instead of by me.
- *As the maintainer*, I want a run to flag a bot that stops making progress, with the tick and the commands that led there, so that dead ends and no-progress loops (A8) surface automatically.
- *As the maintainer*, I want to run one scenario across 20 seeds, or with several bots sharing a world, and read one summary of how often each check passed and how the numbers spread, so that a content drop is judged on a distribution, not one lucky seed.
- *As a designer*, I want to express "grind until an improvement" or "earn until I can afford the vest" in scenario YAML, so that grinder, shopper and die-and-recover runs are scenarios, not new code.
- *As PT-4's future analyst*, I want every run to leave a machine-readable findings file with stable ids and replay coordinates, so that findings can be deduplicated and diffed across runs later.
- *As CI*, I want the per-PR golden to also fail when the onboarding walk gets stuck, and to cover the Band 1 grind loop if it stays fast, without ever depending on an LLM.

### Scope

**In scope:**
- A `rest` phase, a `repeat` block and goal-ended phases for the acceptance walker (R1–R6).
- Stuck and no-progress detection, the `stuckEvents` metric and A8 grading (R7–R12).
- Per-run findings files (R13–R16).
- A multi-seed, multi-bot sweep mode with an aggregate summary (R17–R22).
- Committed example scenarios (grinder-style Band 1 loop, shopper, die-and-recover) and the golden changes (R23–R26).

**Out of scope (confirmed):**
- **The newcomer bot**: it overlaps PT-4's confused-newcomer persona, so it moves to PT-4.
- **The explorer bot**: room reachability (half of A8) is already guarded statically by `GameWorldFixtureTests`.
- **A self-navigating walker**: routes stay declared in YAML.
- LLM personas, the findings ledger and analyst (PT-4); the Blazor Playtest page (PT-5).
- B3 content, A6/A7 on the game world, and slice 9's acceptance thresholds.
- Any change to combat, regeneration or balance. The bots use the real `rest`/`stand` commands as they are.

### Behavioral requirements

**A. Walker endurance**
- **R1. `rest` phase.** The bot types `rest`, then waits while the HP in its prompt rises, until HP reaches the phase's threshold (default: full; optional `untilHp: <percent>`). Then it types `stand`, and the phase ends achieved. HP is read from the typed prompt observation, never from prose (program R4).
- **R2. Rest interrupted.** If combat breaks rest (a mob attacks), the bot fights back as in a hunt until the fight ends, then resumes resting. If the bot is downed or dies, the phase ends not achieved, and normal respawn applies.
- **R3. Rest budget.** A `rest` phase has its own `maxTicks` (default sized so a full HP refill fits). Exhausting it ends the phase not achieved, like other phases.
- **R4. `repeat` block.** `repeat` runs its child phases in order, then again, until its goal is met (checked after each child phase) or its `maxTicks` runs out. Child phases keep their own budgets. Nesting a `repeat` inside a `repeat` is refused at load *(Assumption: keeps v1 simple)*.
- **R5. Phase goals.** `repeat` (and `hunt`, as an alternative to `kills`) takes one goal:
  - `untilImprovement`: a track improvement narrated to the bot;
  - `untilCoin: N`: the bot's coin reaches N, as seen in its own currency and transaction narration;
  - `untilAffordable: <item id>`: the bot's coin reaches that item's listed price, learned from a `list` at the shop (a typed listing);
  - `kills: N`: existing.

  A goal is judged only from the bot's observations.
- **R6. Example behaviours are scenarios.** Grinder (repeat hunt → rest until an improvement), shopper (repeat until affordable, walk to the shop, buy and wear) and die-and-recover (seekDeath, then hunt again) ship as committed scenarios under `content/world/playtest/`, not as new policies.

**B. Stuck detection (A8)**
- **R7. Progress.** A bot makes progress when it reaches a room it has not been in this run, gains XP, its coin changes, it gets a kill or an improvement, or it gains an item.
- **R8. Stuck.** A bot that makes no progress for its scenario's `stuckWindow` (a game-time window with a compiled default; optional per scenario) is **stuck**, unless it is waiting (R9).
- **R9. Waiting is not stuck.** These are exempt while they last:
  - a `wait` phase;
  - a `rest` phase, for as long as it runs; its own budget (R3) ends a rest that isn't working, as a budget-exhausted finding (revised at `/advise`, decision A2);
  - a hunt whose target is absent from the room while that target's spawn slot is refilling (program edge case; the measuring side may read spawn-slot state, the bot may not).
- **R10. On stuck.** The run records one stuck event and ends the current phase, so the walker moves on. The event records: bot, seed, tick, phase, the tick of last progress, and the last commands with outcomes. A new stuck spell in a later phase records another event.
- **R11. Metric.** `stuckEvents` (count per bot) moves from unavailable to live.
- **R12. A8.** A8 is achieved for a bot iff the run has zero stuck events for it. A8 is graded only when listed in the scenario's `criteria:`. Room reachability stays with the static fixture test and is not re-checked by bots.

**C. Findings files**
- **R13. One file per run.** Beside each report, the run writes `<report>.findings.json`, deterministic like the report.
- **R14. What becomes a finding** (scripted categories): a stuck event; an unmet step expectation; a criterion in scope that was not achieved; a threshold verdict that failed; an exhausted phase or run budget; a tick fault; a band-mismatch warning.
- **R15. Finding shape.** Each finding has:
  - a stable id, the same for the same category, phase and location across seeds and runs;
  - category, severity, bot, seed, tick, phase, the command where it surfaced, and a one-line description;
  - a replay line: the exact `playtest` command and seed.
- **R16. No ledger here.** PT-3 writes files only. Deduplicating across runs, ranking and promotion are PT-4's analyst.

**D. Sweeps**
- **R17. Command.** `playtest --scenario <path> --seeds <a>-<b>` runs the scenario once per seed. `--bots N` runs N copies of each scenario bot, named with a numeric suffix, in the same world. Both flags combine.
- **R18. Outputs.** A sweep writes each run's normal report and findings file, plus one **sweep summary** (JSON and markdown):
  - per criterion: achieved rate across runs;
  - per metric: min, median and max;
  - per threshold verdict: pass rate;
  - every stuck event, deduplicated by finding id with occurrence counts.
- **R19. Deterministic.** The same scenario, seed range, bot count and content give a byte-identical summary.
- **R20. Advisory.** A sweep never fails on verdicts. It exits `2` when a run cannot start (missing content, invalid scenario or standards), consistent with `playtest`'s exit `2`, and `1` only when every run failed (an engine failure in each); some failed runs still exit `0` (aligned with P22 at spec review).
- **R21. Contention is real.** Bots sharing a world compete through the normal command path for spawns, kills and shop stock (program edge case). The summary reports it through the normal metrics; there is no special handling.
- **R22. Scale.** Sweep runs may execute in parallel worlds; each world stays confined to one writer (program INV-31 posture). The wall-clock cost of a sweep is not bounded by CI because sweeps never run per PR.

**E. Golden and scenarios**
- **R23. A8 on hub-smoke.** The per-PR golden (`hub-smoke`) adds A8 to its criteria and asserts it achieved.
- **R24. Band 1 grind scenario.** A committed scenario walks the onboarding path, then repeats hunt → rest in the East Fields until an improvement (A3). It then earns until it can afford a Band 1 shop upgrade, buys it and wears it (A4), grading A3, A4 and A8.
- **R25. Golden only if fast.** The R24 scenario joins the per-PR golden **only if it completes within the golden budget (≤ 10 s, shared with hub-smoke as the planner decides)**. Otherwise it stays an advisory scenario until slice 9 decides. Either way, the golden asserts verdicts only, never metric values (Tier 7).
- **R26. No LLM in any check.** Every PT-3 bot and every per-PR check is a scripted, deterministic policy. A future LLM-driven check never joins per-PR CI (program decision 2).

### Edge cases & failure behavior

- **Goal never reachable** (an item priced above anything a hunt can earn in budget): the `repeat` exhausts its `maxTicks`, ends not achieved, and records a budget-exhausted finding. It is not a stuck event, because the bot was still progressing.
- **Bot dies during a `repeat`:** respawn applies. A `repeat` whose route assumes the hunting room ends its current child phase not achieved (the walker has no route back, matching PT-2's hunt behaviour). The die-and-recover scenario declares its own walk back.
- **Target slot empty for longer than the window:** this counts as waiting while the slot is refilling (R9). A slot that will never refill (no spawn rule for that target in the room) is stuck.
- **`rest` refused** (for example the bot is in combat or already resting): the refusal is recorded as a failed command. The bot follows R2 if it's in combat, or treats "already resting" as resting.
- **Several bots, one shop item:** first come, first served through the normal path. A refusal is a failed command, and the shopper's goal waits or exhausts its budget.
- **Sweep with a run that faults:** that run's report shows the fault. The summary includes the run and counts its fault, and the other runs proceed.
- **`--bots N` above the scenario's name rules** (2–16 letters): suffixed names that break the rule are refused at load with a clear error *(Assumption: the planner may choose a different naming scheme)*.

### Sample output

The bot's view, in a Band 1 grind loop. This is illustrative: the exact prompt layout and `rest`/`stand` lines are whatever the live output prints today, unchanged by this slice. The bot reads them as typed observations; telnet renders the same text.

```
[you]   You have slain a field rat!
[you]   You receive 4 copper.
[you]   <42/120hp 50/50ma 50/50st 10/10as>      # prompt: HP low → rest phase
> rest
[you]   You sit down and rest.
...                                            # HP rises each tick (waiting, not stuck)
[you]   <120/120hp ...>
> stand
[you]   You stand up.
```

A sweep summary (markdown; illustrative):

```
Sweep: b1-grind  seeds 1-20  bots 1  runs 20 (20 completed)
Criteria   A1 20/20  A3 18/20  A4 15/20  A8 19/20
Metrics    killsToFirstImprovement  min 6  median 9  max 14
           coinToFirstUpgrade       min 118  median 131  max 160
Stuck      1 event   [stuck:Bota:p7:mob.b1.rat]  seed 7  tick 412  "hunt phase: no progress for 90 steps"
Findings   7 unique (3 budgetExhausted, 2 criterionNotAchieved, 1 stuck, 1 bandMismatch)
```

### Content & authoring needs

- Scenario YAML gains `rest`, `repeat`, goal fields and `stuckWindow`, all authored by hand in `content/world/playtest/` and documented in [playtest-run.md](../features/playtest/playtest-run.md#scenario-schema) (INV-18). The Blazor page stays PT-5.
- Committed scenarios: the Band 1 grind (R24), a shopper and a die-and-recover example (R6). hub-smoke gains A8 (R23).
- Sweep and findings outputs are inspectable as files beside the reports. No new standards family: the stuck window is a scenario setting, not a threshold.
- The [`playtest-coverage`](../../.claude/skills/playtest-coverage/SKILL.md) skill is extended with rest, repeat, goals, stuck, sweeps and findings in the same PR (INV-20).

### Grounding notes

- **The A1–A8 contract:** Phase 5 R26–R29 ([content-baseline program](phase-5-content-baseline-program.md)). A8 means "no unreachable rooms (R6) and no no-progress loop". Reachability is already guarded by `GameWorldFixtureTests` ([content/world/README.md](../../content/world/README.md)).
- **PT-2 as built:** phases, `expect` forms, metrics, grading, the report, and "no rest rule, so A3/A4 need PT-3" ([playtest-run.md](../features/playtest/playtest-run.md)).
- **Health is observable:** the typed `PromptMessage(StateLabel, Pools)` ([prompt.md](../features/output/prompt.md)).
- **Resting:** `rest`/`stand` (alias `wake`); resting regenerates about 3× faster than idling; combat entry and movement break rest ([regeneration-system.md](../features/character-stats/regeneration-system.md)).
- **Program decisions that still hold:** agents report, humans decide (R27); persona findings are advisory and never gate (decision 2); the measuring side may read spawn-slot state to tell waiting from stuck (brief, "Observers, ordering, events").
- **Combat audiences:** reliable since step 5c ([record](../roadmap/completed/combat-round-audiences.md)), so multi-bot sweeps observe honest `self`/`target`/`others` lines.
- **Bot-check rubric:** this slice changes the harness itself, so Tier 1–3 tests plus the golden apply ([07-testing.md](../architecture/07-testing.md#bot-checks--when-a-change-gets-a-playtest)).

### Resolved decisions

*(Confirmed by the user on 2026-12-18. Do not relitigate.)*

1. **"Goal-driven walker" = phase goals** on the existing acceptance walker. Grinder, shopper and die-and-recover are scenarios. Rejected: a self-navigating walker; deferring goal-driven behaviour entirely.
2. **On stuck:** record one event and end the phase; A8 requires zero events. Rejected: record and continue; end the bot.
3. **Per-PR checks:** A8 joins hub-smoke. The Band 1 grind (A3/A4/A8) joins the golden only if it fits the ≤ 10 s budget, else stays advisory until slice 9. This is conditional on every check being scripted: no LLM ever gates a PR. Rejected: advisory only; all three blocking regardless of budget.
4. **Defaults approved as proposed:** the rest phase (until full), the repeat block, the progress definition with waiting exemptions and a per-scenario window, advisory sweeps with one summary, per-run findings files for PT-4, newcomer to PT-4, explorer dropped.
5. **Derived from 4 (recorded during the intake):** intentional waits (`wait`, `rest` while HP rises, waiting on a refilling spawn slot) are exempt from stuck detection, since resting otherwise makes no approved kind of progress.

## Preconditions

- PT-2 is live: `playtest` run mode, `PlaytestRunner`, recorder, acceptance walker, metrics, grader, report writer, `GameWorldHubSmokeGolden` ([playtest-run.md](../features/playtest/playtest-run.md)).
- Step 5c is shipped: combat round lines carry honest `self`/`target`/`others` audiences, so several bots in one world read only their own fights.
- The game world has Band 1 content the grind walks: `mob.b1.rat` with spawn rules in the East Fields, the shopkeeper at `room.hub.general_store` stocking `item.b1.leather_vest` (quantity 2).
- `PromptMessage(StateLabel, Pools)` trails every flush, and a blank input line flushes a prompt without publishing `CommandExecutedEvent` (`CommandDispatcher`, "finally flushes → prompt shown").
- `ScoreDisplayMessage`, `CurrencyAwardedMessage`, `ShopTransactionMessage` (self line carries `price`), `ShopListingMessage` and `ProgressionNarrationMessage(kind: improved)` are typed agent observations.
- `ISpawnSystem.DescribeRoom(roomEntityId)` reports per-rule `Live`/`Count`/`NextRespawnAt`.

## Postconditions

*(The coverage contract. Each maps to a named test in the Test plan.)*

**Walker endurance**
- **P1.** A `rest` phase types `rest`, then a blank line each step (the player's "press Enter" prompt read) until the prompt's `HP` pool reaches `untilHp` percent of max (default 100), then types `stand`; the phase ends `achieved`. Already at threshold → ends `achieved` without resting.
- **P2.** During `rest`, an `engaged` combat line naming the bot makes the walker wait out the fight, then type `rest` again; an `incapacitated`/`died` line ends the phase `downed`; a `rest` refusal while not engaged is treated as already resting.
- **P3.** A `rest` phase that exhausts its `maxTicks` (default 150) ends `budgetExhausted`.
- **P4.** `repeat` runs its children in order and loops; its goal is checked after each child ends; goal met → `achieved`; its own `maxTicks` (required) exhausted → `budgetExhausted`. Children keep their own budgets.
  - **Where the outcome is recorded (spec review).** A `repeat` node gets one **container span** per visit, `kind: repeat`, running from its first decision to its last. It carries the repeat's own outcome, and the goal-check `score` steps are attributed to it.
  - **Containment.** Container spans may enclose leaf spans. Metrics `PhaseAt`, band attribution and A1/A2/A6 lookups read leaf spans only. Findings read the container's outcome (an unreachable goal → `budgetExhausted` at the repeat's index).
- **P5.** Goals are judged from observations only: `kills: N` (slain lines with the bot as actor and the phase mob as target), `untilImprovement` (a `progressionNarration` of kind `improved`, never `xpAwarded`), `untilCoin: N` and `untilAffordable: <item>` (the observed `Coin` balance). An unknown balance makes the walker type `score` once before judging. An `untilAffordable` whose item has never appeared in an observed `shopListing` ends the phase `goalUnobservable`.
- **P6.** Every phase node carries a stable pre-order index assigned at load; each entry into a node increments its visit; the runner closes a phase span when `(index, visit)` changes, so a `repeat` of one child yields one span per visit.
- **P7.** Load refuses (aggregated, exit `2`): a nested `repeat`; an `onboard` inside a `repeat`; a `repeat` with no goal or no `maxTicks`; a `hunt` with both `kills` and a goal; `untilHp` outside 1–100; `untilCoin` ≤ 0; `stuckWindow` ≤ 0; and every PT-2 error. `ReferencedBlueprintIds` includes goal items and ids inside `repeat` children. `PlaytestRunner.ProbeContent` walks `repeat` children and type-checks goal items: a missing id, or an `untilAffordable` naming a mob, fails `ValidateAsync`/`RunAsync` with the PT-2 miss/wrong-kind error (exit `2`).
- **P7a. Policies see names only (S2).** `BotPolicyContext.Resolved` carries `PolicyDefinition(Kind, Name, Keyword, Tier, Band)` per blueprint id, with no entity id. The runner keeps the full `DefinitionProbe` (with `RoomEntityId`) for expectation matching. The `DefinitionProbe` doc comment is corrected to say it is runner-only.
- **P8.** `rest` while resting, `rest` refused by state (in combat), and `stand` while standing each write a `CommandRefusalMessage(verb, StateBlocked)` and publish outcome `Rejected`; the telnet text is unchanged.

**Stuck detection (A8)**
- **P9.** Progress for a bot is a fact of kind `Moved` into a room not yet in its visited set (seeded with the starting room), `XpAwarded`, `CoinAwarded`, `Sold`, `Bought`, `Killed`, `Improved` or `PickedUp`. `Command`, `Engaged`, `FightEnded`, `Considered`, `Incapacitated`, `Died`, `Respawned` and `Stuck` are not progress.
- **P10.** After each step, for each bot not done, the runner folds that step's facts and judges stuck: `tick − quietSince ≥ stuckWindow`, where `quietSince` is the latest of last progress, last exempt step, last stuck event and bot entry. Exempt steps: the current phase is `wait` or `rest`; or it is `hunt`/`seekDeath` and the bot's room has a spawn rule for the phase target with a pending respawn. A room with no rule for the target is never exempt.
- **P11.** On a stuck verdict the runner appends one `FactKind.Stuck` fact (bot, tick, phase index, last-progress tick, room blueprint id) through the world's runner-only surface, then calls `EndCurrentPhase` before any bot's next decision; that phase's span closes with outcome `stuck`, and the next phase starts on the next decision. The verdict for tick *t* sees every fact stamped *t*.
  - **Inside a `repeat` (re-review nit 2).** `EndCurrentPhase(stuck)` ends the **innermost leaf**. The repeat carries on with its next child, its goal check and its own budget.
  - **When the container itself is `stuck`:** only if the verdict lands on the container's own goal-check steps (its `score` read).
- **P12.** `stuckEvents` is the bot's count of `Stuck` facts (0, not `null`); A8 is achieved iff it is 0, reason names the first event's tick and phase otherwise; A8 is graded only when in `criteria:`.
- **P13.** The report is `schemaVersion: 2`: the scenario echo gains `stuckWindow`; each phase entry gains `visit` and `outcome`; each bot gains `stuckEvents[]` (tick, phase index and kind, last-progress tick, room **blueprint** id, the last 5 commands with outcomes). No entity id, display name or wall-clock value enters the body.
  - **Why bump (spec review).** The `phases` entries change meaning: several spans now share an index (visits), and container spans enclose leaves. A PT-2 reader keyed on one span per index would mis-attribute. That differs from Simulation's "additive fields never bump" rule, which covers fields that only appear.
  - **When:** one bump to 2, in the PR that lands WP1 + WP2 together (the golden-enabling group ships as one PR).

**Findings**
- **P14.** Every run writes `<report>.findings.json` beside the report (`schemaVersion: 1`, `automated: true`), deterministic like the report.
- **P15.** Scripted categories, each from its source: `stuck` (Stuck facts), `expectationUnmet` (unmet step expectations), `criterionNotAchieved` (in-scope criterion not achieved), `thresholdFailed` (failed threshold verdict), `budgetExhausted` (a phase span with that outcome, or the run status), `tickFault` (the report's tick-fault count > 0), `bandMismatch` (a kill whose band differs from its phase's), `goalUnobservable` (a phase span with that outcome).
- **P16.** A finding id is `<category>:<botBase>:<phase>:<location>` (rule in Planner resolutions). Same plan location → same id across seeds, ticks and `--bots` copies; a different phase index or location → a different id. Within one run, findings with one id merge into one entry with `occurrences` and the first occurrence's coordinates. Order: first tick, then id.
- **P17.** Each finding carries `source: scripted`, category, severity, bot (full name), bot base name, seed, tick, phase (index and kind, or none), the command at or before its tick, location, one-line description, occurrences and a replay line (`dotnet run --project Server -- playtest --scenario <path> --seed <seed>[ --bots N]`).

**Sweeps**
- **P18.** `--bots N` (1–26) expands each scenario bot into N copies named `<name><A…>` (one uppercase letter, `A` for the first copy) carrying `BaseName = <name>`; N = 1 leaves names unchanged. An expanded name over 16 letters, or a case-insensitive duplicate after expansion, is a load error (exit `2`).
- **P19.** `--seeds A-B` runs the scenario once per seed after one up-front validation (load, standards, a boot-and-probe); a validation failure exits `2`, and no run starts.
  - **Parallelism:** bounded. `PlaytestRunMode` computes the default `min(Environment.ProcessorCount, 4)`, and `--parallel N` overrides it. Either way it reaches `PlaytestSweepRunner` as an argument.
  - **Failure isolation:** each seed's task catches its own exception into its seed slot (`failed` + error), so one throwing run neither cancels nor hides the others.
- **P20.** A sweep writes a directory holding each run's report, summary and findings plus `sweep.json` and `sweep.summary.md`: per criterion the achieved count over graded bot-runs; per metric (global and per band) min, median and max over non-null values with `n`; per threshold verdict the pass count; every finding deduplicated by id with occurrences and the seeds it occurred in; failed runs with seed and error.
- **P21.** The summary is a pure fold ordered by seed: the same scenario, seed range, bot count and content give byte-identical `sweep.json`, whatever `--parallel`; each run's report equals the single-run report for that seed.
  - `sweep.json` carries no file path, timestamp or `--parallel` value.
  - Per-run files in the sweep directory are named by seed (`<name>-<seed>.json`, `.summary.md`, `.findings.json`). Only the directory name carries the run mode's timestamp.
  - Min/median/max come from the shared `DistributionStats`, not a second median implementation (spec review, INV-19).
- **P22.** A sweep exits `0` whatever the verdicts and even when some runs throw (recorded as `failed`); `1` only if every run failed; `2` on usage or validation errors.

**Golden and scenarios**
- **P23.** `hub-smoke.yaml` lists A8; `GameWorldHubSmokeGolden` asserts A8 achieved beside A1/A2/A5.
- **P24.** `b1-grind.yaml` (A3/A4/A8) and `die-and-recover.yaml` (A8) are committed, load and probe green against the game world (`CommittedScenarioTests`), and run to `completed` at their committed seed.
- **P25.** `b1-grind` joins the per-PR golden only under the budget rule in Planner resolutions; otherwise it stays advisory, and the PR records the measured times.

## Main flow

1. **Invoke.** The operator runs `playtest --scenario content/world/playtest/b1-grind.yaml [--seed N | --seeds A-B] [--bots N] [--parallel N]`. `PlaytestRunMode` parses flags through `RunModeArguments` (Initiator).
2. **Load and expand.** `IPlaytestScenarioStore.Load` parses the phase tree (assigning pre-order indices), goals and `stuckWindow`, then `ExpandBots(scenario, n)` copies bots with letter suffixes; every structural error is aggregated (exit `2`). The run mode validates the world directory and standards file as today.
3. **Fan out (sweep only).** `PlaytestSweepRunner.RunAsync` validates once (`PlaytestRunner.ValidateAsync`), then calls `PlaytestRunner.RunAsync` per seed under bounded parallelism; each call owns its world.
4. **Boot, probe, enter.** `PlaytestRunner` boots the world, probes every id (goal items included), runs setup and adds bots; each walker run starts with its spec and probes.
5. **Decide.** Per step, per bot: `Drain` → `IBotPolicyRun.Next`. The walker folds observations into its `BotObservedState` (prompt `HP`, wallet, listing prices, improvements, engaged/down), advances its `WalkerPlanCursor` over the phase tree, and emits a command, a blank prompt read, a wait or done. Phase ends (with outcomes) are taken by the runner and attached to spans.
6. **Step and record.** `PlaytestWorld.StepAsync` → dispatch → events → `PlaytestRecorder` facts → heartbeat (regeneration, combat, spawns) → output flush.
7. **Judge stuck.** For each bot not done, the runner reads `RecordSince(cursor)`, calls `IPlaytestStuckDetector.Fold`, reads `SpawnStatus(room)` only for a `hunt`/`seekDeath` with a target, then `Judge`. On a verdict: `AppendHarnessFact(Stuck)` and `EndCurrentPhase(stuck)`.
8. **Grade and report.** Run end → `IPlaytestMetricsSystem.Compute` (`stuckEvents`, A8) → `IPlaytestGrader.Grade` → `PlaytestReportBuilder.Build` (schema 2) → `IPlaytestFindingsBuilder.Build(report, trace, context)`. The world is disposed.
9. **Write.** Single run: `IPlaytestReportWriter` writes the report, summary and findings atomically. Sweep: the run mode writes every run's files into the sweep directory, then `IPlaytestSweepAggregator.Aggregate(runs ordered by seed)` → `PlaytestSweepWriter` writes `sweep.json` and `sweep.summary.md`; the console prints the sweep summary.
10. **Gate (per PR).** `dotnet test` runs `GameWorldHubSmokeGolden` (A1/A2/A5/A8 achieved), plus `GameWorldB1GrindGolden` only if P25's rule admits it.

## Player-facing output

No telnet-visible change. Three `rest`/`stand` refusals change type only (PlainMessage → `CommandRefusalMessage`), keeping their text and severity, so a bot can branch on them (INV-32) and they count as `Rejected`.

```
> rest                       (already resting)
You are already resting.                         # A1 refusal — now CommandRefusalMessage(rest, StateBlocked)
> rest                       (in combat)
<the state service's refusal reason>             # A1 refusal — now CommandRefusalMessage(rest, StateBlocked)
> stand                      (not resting)
You are already standing.                        # A1 refusal — now CommandRefusalMessage(stand, StateBlocked)
> rest
You sit down and begin to rest.                  # A4 action — unchanged (PlainMessage; no bot branches on it)
>                            (blank line)
HP: 1840/2000 Mana: 50/50 Stamina: 50/50         # prompt — unchanged; the rest phase's HP read
> stand
You stand up.                                    # A4 action — unchanged
```

- **Viewpoints:** actor only on every line; no room lines exist or are added.
- **No new archetype or lexicon row.** The `StateBlocked` kind is reused (the `kill` precedent for a `TryEnterState` refusal), so `RefusalKind` does not grow.
  - **The trigger (decision S1).** The namespacing trigger fires only when a command **needs a new kind**, so reusing `StateBlocked` does not fire it and the namespaced-code migration stays parked.
  - **Doc fixes in WP1.** `docs/features/output/output.md:36` and the `RefusalKind` doc comment are reworded to "needs a new kind", list `rest`/`stand` among the converted commands, and fix the count: the comment says seven while the doc lists eight, and both become ten.
- **Deliberate deviation, inherited:** A1 says refusals carry no color, yet these keep `OutputSeverity.System`, as every converted refusal does today, so the telnet bytes stay identical. Out of scope here.
- Harness artifacts (report, findings, sweep summary) are operator files, not player output; their illustrative shape is under Sample output above.

## Events fired

- **No new domain events** (brief: stuck is a harness fact).
- **Changed payload value:** `CommandExecutedEvent` for the three `rest`/`stand` refusals now carries `Outcome = Rejected` (was `Success`). Subscribers: audit/logging, `PlaytestRecorder` (`Command` fact → `failedCommandRate`). No committed scenario issues a redundant `rest`/`stand`.
- **Consumed, unchanged:** the recorder's 16 subscriptions. `EntityStateChangedEvent` on successful `rest`/`stand` is unchanged.
- **Harness fact (not an event):** `FactKind.Stuck`, appended by `PlaytestRunner` through `PlaytestWorld.AppendHarnessFact` between steps.

## Systems / handlers involved

| Piece | Status | Layer / role | Notes |
|---|---|---|---|
| `AcceptanceWalkerPolicy` | extend | Driver (Policies) | `rest`, `repeat`, goals, `EndCurrentPhase`, phase outcomes; flat index → `WalkerPlanCursor` |
| `WalkerPlanCursor` | **new** | Driver helper (Policies) | Pre-order phase-tree cursor; visits per node; repeat bookkeeping |
| `BotObservedState` | **new** | Driver model (Policies) | Folds typed observations; no world access |
| `IBotPolicyRun` / `PolicyPhase` | extend | Harness contract | `EndCurrentPhase(PhaseOutcome)`, `TakeEndedPhases()`; `PolicyPhase` gains `Visit` |
| `PolicyDefinition` | **new** | Harness contract (Policies) | Names-only record for policies: `Kind`, `Name`, `Keyword`, `Tier`, `Band`, no entity id (S2). `BotPolicyContext.Resolved` switches to it. |
| `DefinitionProbe` | extend (doc + scope) | Runner-only measurement record | Keeps `RoomEntityId` for the runner. Its doc comment is corrected: it never reaches a policy. |
| `DistributionStats` | reuse, **move** and extend | Pure helper | Moves from `Core/Modules/Simulation/` to `Core/Systems/Statistics/` and gains a double-valued sibling (or generic `From<T>`) for the sweep's min/median/max. The `int` shape Simulation serializes is unchanged (INV-19). |
| `IPlaytestStuckDetector` / `PlaytestStuckDetector` | **new** | Pure domain system (Systems) | `Fold(state, facts)`, `Judge(state, context)` |
| `IPlaytestFindingsBuilder` / `PlaytestFindingsBuilder` | **new** | Pure domain system | report + trace + context → `PlaytestFindingsFile` |
| `IPlaytestSweepAggregator` / `PlaytestSweepAggregator` | **new** | Pure domain system | seed-ordered run results → `PlaytestSweepSummary` |
| `PlaytestSweepRunner` | **new** | Initiator (beside `PlaytestRunner`, not in `*.Systems`) | Bounded-parallel loop over seeds. `maxDegreeOfParallelism` arrives as an argument; it reads no clock and does no I/O; each task captures its own exception into its seed slot. |
| `PlaytestRunner` | extend | Initiator | Stuck evaluation after each step; phase outcomes; findings build |
| `PlaytestWorld` | extend | Harness substrate | Runner-only `RecordSince`, `AppendHarnessFact`, `SpawnStatus`, `RoomBlueprintId` |
| `PlaytestFact` / `FactKind` | extend | Harness record | `FactKind.Stuck`; `PhaseIndex` field |
| `PlaytestScenarioStore` | extend | Domain system | Phase tree, goals, `stuckWindow`, validation, `ExpandBots` |
| `PlaytestMetricsSystem` | extend | Pure domain system | `stuckEvents`, A8 live |
| `PlaytestReportBuilder` / report records | extend | Pure | Schema 2: `visit`, `outcome`, `stuckEvents[]`, `stuckWindow` |
| `IPlaytestReportWriter` | extend | Writer | Also writes findings; optional target directory for sweeps |
| `PlaytestSweepWriter` | **new** | Writer (beside the report writer) | `AtomicFileWrite` |
| `PlaytestGrader` | reuse | Pure | A8 already a criterion; scope logic unchanged |
| `PlaytestRecorder` | reuse | Handler (`Ai`) | Unchanged |
| `ISpawnSystem.DescribeRoom` | reuse | Domain system | Read by `PlaytestWorld.SpawnStatus` only |
| `RestCommand` / `StandCommand` | extend | Commands (Initiators) | Refusals → `context.RefuseAsync(StateBlocked)` |
| `RunModeArguments` | extend | Server helper | `TryGetIntRange("--seeds")` |
| `PlaytestRunMode` | extend | Initiator (Server) | `--seeds`, `--bots`, `--parallel`. Computes the default parallelism `min(ProcessorCount, 4)`, reads the clock for the directory name, and does every sweep file write. |

Catalog diffs at ship: [systems.md](../reference/systems.md) gains rows for the detector, findings builder, sweep aggregator and sweep runner, re-homes `DistributionStats` to `Core/Systems/Statistics/` (with its double sibling), and updates the runner, world, store, metrics and walker rows. [commands.md](../reference/commands.md) gains "Typed output" lines for `rest`/`stand`: `CommandRefusalMessage(StateBlocked)`, outcome `Rejected` (WP1, INV-16). [handlers.md](../reference/handlers.md) is unchanged. [components.md](../reference/components.md) and [archetypes.md](../reference/archetypes.md) are unchanged (no components).

## Implementation plan — work packages

Three packages in dependency order. **WP1 + WP2 are the golden-enabling group** (rest, repeat, goals, observed state, stuck detector, A8 on the golden). They ship first, **together in one PR** (so the report schema bumps to 2 exactly once, P13), and unblock Phase 5 slice 9 even if **WP3 (the advisory group: findings, sweeps)** splits into its own PR. The primary agent runs `architecture-reviewer` (code mode) across the combined diff once the packages for a PR land.

### WP1: Walker endurance (rest, repeat, goals, observed state)

- **Scope:**
  - **Plan model.** `WalkerPhaseKind` gains `Rest` and `Repeat`. `WalkerPhase` gains `Index` (pre-order, set at load), `Children`, `Goal` (`PhaseGoal(Kind: Kills|UntilImprovement|UntilCoin|UntilAffordable, Amount, Item)`) and `UntilHpPercent`. Defaults: rest `maxTicks` 150; repeat `maxTicks` required. `PlaytestScenario` gains `StuckWindow` (compiled default 90; parsed in WP1, used in WP2). `BotSpec` gains `BaseName` (= `Name` unless expanded).
  - **Store and probe.** Parse the tree, goals, `untilHp` and `stuckWindow`, plus the P7 validations. `ReferencedBlueprintIds` walks children and goal items. `PlaytestRunner.ProbeContent` walks `repeat` children and wants a goal item to be an item.
  - **Names-only policy context (S2, P7a).** `PolicyDefinition` is the names-only record. `BotPolicyContext.Resolved` becomes `IReadOnlyDictionary<string, PolicyDefinition>`, projected from the runner's `DefinitionProbe` map, and the walker's `IsTarget`/`Keyword`/listing-price matching reads it. The runner keeps `DefinitionProbe` for `RoomFor`, and its doc comment is corrected.
  - **Walker.** `BotObservedState` and `WalkerPlanCursor`. The rest phase per P1–P3 (blank-line prompt reads); `repeat` and goals per P4–P5; `PolicyPhase.Visit`; `PhaseOutcome` (`Achieved`, `BudgetExhausted`, `Stuck`, `Refused`, `Respawned`, `Downed`, `GoalUnobservable`) exposed via `TakeEndedPhases()`; and `EndCurrentPhase(outcome)`, which WP2 drives but WP1 tests directly. `EndCurrentPhase` ends the innermost leaf; the enclosing `repeat` continues, and it ends `stuck` itself only when the control lands on its own goal-check step (P11).
  - **Runner and report.** Span tracking keyed on `(Index, Visit)` with outcomes, plus the `repeat` container spans (P4). The report gets `visit`/`outcome` per phase and the `stuckWindow` echo. The schema-2 bump lands in this WP1+WP2 PR, with WP2 adding `stuckEvents[]` (P13).
  - **Metrics.** `PhaseAt` and band attribution skip container spans.
  - **Commands.** The `rest`/`stand` refusal conversion (P8).
  - **Docs (S1, INV-16).**
    - `docs/features/output/output.md:36` and the `RefusalKind` doc comment in `Core/Output/CommandRefusalMessage.cs`: the trigger becomes "needs a new **kind**"; list `rest`/`stand`; correct the count (comment seven vs doc eight → ten).
    - `docs/reference/commands.md`: "Typed output" lines for `rest`/`stand`.
    - `docs/roadmap/backlog.md`: the "Output structuring ratchet" count ("24 command refusals") updated by the three conversions.
    - `docs/features/playtest/playtest-world.md`: the `DefinitionProbe` vs `PolicyDefinition` split.
- **Files:** `Core/Modules/Playtest/PlaytestScenario.cs`, `Systems/PlaytestScenarioStore.cs`, `Policies/AcceptanceWalkerPolicy.cs`, `Policies/IBotPolicy.cs`, new `Policies/BotObservedState.cs`, `Policies/WalkerPlanCursor.cs`, `Policies/PhaseOutcome.cs`, `PlaytestRunner.cs`, `Systems/PlaytestMeasurements.cs` (`PhaseSpan` + `Visit`, `Outcome`), `Systems/PlaytestReport.cs`, `Systems/PlaytestReportBuilder.cs`, `Systems/PlaytestMetricsSystem.cs` (leaf-span lookups), `DefinitionProbe.cs`, new `Policies/PolicyDefinition.cs`, `Core/Modules/Regeneration/Commands/RestCommand.cs`, `StandCommand.cs`, `Core/Output/CommandRefusalMessage.cs` (doc comment only); tests listed under WP1 in the Test plan; docs above.
- **Depends on:** nothing.
- **Out of scope:** the stuck detector, A8, findings, sweeps, new committed scenarios. No change to regeneration, combat or `PromptMessage`.
- **Exit:** build and `dotnet test` green; walker, store, probe, policy-context and refusal tests pass; hub-smoke golden unchanged and green. WP1 is not merged alone: it lands with WP2.

### WP2: Stuck detection, A8, scenarios and the golden

- **Scope:**
  - **Detector.** `PlaytestStuckDetector` (pure): an immutable `StuckState(LastProgressTick, QuietSince, CurrentRoom, Visited)`; `Fold` per P9; `Judge(state, StuckContext(Tick, PhaseKind, TargetRefilling, Window))` per P10, returning the new state and an optional `StuckVerdict`.
  - **World surface.** `FactKind.Stuck` and `PlaytestFact.PhaseIndex`. Runner-only `PlaytestWorld.RecordSince(int seq)`, which avoids a full snapshot per step; `AppendHarnessFact(fact)`, which accepts `Stuck` only; `SpawnStatus(roomEntityId)` → `PlaytestSpawnSlot(BlueprintId, Count, Live, Refilling)`; and `RoomBlueprintId(roomEntityId)`.
  - **Runner.** The P10–P11 step order and the phase-index → node map for targets.
  - **Metrics and report.** `stuckEvents` and A8 (P12); `stuckEvents[]` per bot (P13).
  - **Scenarios.** hub-smoke gains A8 (P23). Author `b1-grind.yaml` (R24): onboard; a `walk` that includes `list` at the store, so the vest price is observed; a walk to the East Fields; a `repeat { hunt mob.b1.rat kills 1 · rest }` until improvement; a `repeat { hunt · rest }` until affordable `item.b1.leather_vest`; a walk back; `buy` with `wear`. Author `die-and-recover.yaml`: `seekDeath` on a Band 2 mob, a walk back to the Field, then a `hunt`.
  - **Golden.** `CommittedScenarioTests`; measure and apply the golden budget rule (P25).
  - **Docs and skill.**
    - [playtest-run.md](../features/playtest/playtest-run.md): scenario schema, walker table (rest, repeat, goals, container spans), metrics, A8 row, and the **Report** section at line 155, which documents schema 2 (`visit`, `outcome`, `stuckEvents[]`, `stuckWindow`) and why it bumped (INV-18).
    - [Flow 34](../architecture/flows/flow-34-playtest-world.md): the step-loop change (INV-17).
    - **Runner-only surfaces (INV-20/SR-3).** Rewrite [`add-tests`](../../.claude/skills/add-tests/SKILL.md) line 40, [07-testing.md](../architecture/07-testing.md) line 187 and [playtest-world.md](../features/playtest/playtest-world.md) lines 10 and 22 so they list the runner-only measurement surfaces `Record`/`RecordSince`/`Probe`/`Info`/`SpawnStatus`/`RoomBlueprintId` plus the write-only `AppendHarnessFact`. Tests still read world state via `CapturingEngineComposer`, and goldens are plural under a shared budget.
    - [07-testing.md Tier 7](../architecture/07-testing.md#tier-7--playtest-golden): A8; the grind if admitted; and the **shared-budget rule** (each golden asserts its own boot-to-dispose bound of ⌈1.5 × measured CI time⌉ s, and the bounds sum to ≤ 10 s).
    - [`playtest-coverage`](../../.claude/skills/playtest-coverage/SKILL.md): §2 rest/repeat/goals/`stuckWindow` and the shared golden budget rule; §3 reading phase outcomes and stuck events; the "Not yet" PT-3 bullet narrowed to findings/sweeps until WP3 lands (INV-20).
- **Files:** `Core/Modules/Playtest/Systems/PlaytestStuckDetector.cs` (new), `PlaytestFact.cs`, `PlaytestWorld.cs`, new `PlaytestSpawnSlot.cs`, `PlaytestRunner.cs`, `Systems/PlaytestMetricsSystem.cs`, `Systems/PlaytestReport*.cs`, `PlaytestModule.cs` (register the detector), `content/world/playtest/hub-smoke.yaml`, `b1-grind.yaml`, `die-and-recover.yaml`, `Hedron.Tests/Playtest/*` per the Test plan, plus the docs and skill above.
- **Depends on:** WP1 (rest kind for the exemption, visits, outcomes, schema 2).
- **Out of scope:** findings, sweeps, `--bots`. Room reachability is not re-checked (R12).
- **Exit:** green; hub-smoke golden asserts A8 achieved within its bound; the grind's measured time and admit-or-advisory call are recorded in the PR.

### WP3: Findings files and sweeps (advisory)

- **Scope:**
  - **Findings.** `PlaytestFinding` / `PlaytestFindingsFile` (the shared shape with `source`, per decision A3); `PlaytestFindingsBuilder` per P14–P17; the report writer also writes `<report>.findings.json`; `PlaytestRunOptions` gains `ScenarioDisplayPath` and `BotCopies` for the replay line.
  - **Bot expansion.** `IPlaytestScenarioStore.ExpandBots` (P18).
  - **Sweeps.** `PlaytestSweepRunner` (P19, P22), `PlaytestSweepAggregator` (P20–P21) and `PlaytestSweepWriter`.
  - **Failure seam (re-review nit 3).** `PlaytestSweepRunner` takes a per-seed run delegate, `Func<PlaytestScenario, int seed, CancellationToken, Task<PlaytestRunResult>>`, which defaults to `PlaytestRunner.RunAsync` (plus findings). `PlaytestSweepRunnerTests` replaces it with one that throws for a chosen seed.
  - **Run-mode "every run fails → exit 1" test:** no fake needed. It names a bot that is on the configured `Admin:PrivilegedNames`, which `PlaytestWorld.AddBotAsync` already refuses with an `InvalidOperationException` at run time. `ValidateAsync` (boot and probe only) still passes, so every seed's run throws.
  - **CLI.** `--seeds`, `--bots` and `--parallel` in `PlaytestRunMode` (`--seed` with `--seeds` is a usage error; `--parallel` without `--seeds` is a usage error), and `RunModeArguments.TryGetIntRange`.
  - **Statistics (re-review nit 4).** Move the pure `DistributionStats` helper from `Core/Modules/Simulation/` to `Core/Systems/Statistics/` (namespace `Hedron.Core.Systems.Statistics`).
    - Add a double-valued sibling, `DoubleDistributionStats.From(IReadOnlyList<double>)` or a generic `From<T>`, used for the sweep's min/median/max.
    - Do **not** retype the existing `int` `Min`/`Max`, so `SimulationReport`'s serialized shape is byte-unchanged.
    - There is no second median implementation (INV-19).
  - **Docs and skill.**
    - playtest-run.md: CLI, findings and sweeps sections (INV-18).
    - Flow 34 (INV-17): the sweep path and a `PlaytestSweepRunner` mermaid participant; the **Trigger** header gains `--seeds`/`--bots`; "Where to look" lists the sweep runner, findings builder, aggregator and detector.
    - [`add-tests`](../../.claude/skills/add-tests/SKILL.md): the sweep-runner Tier 3 pattern (in-process parallel-vs-serial byte identity; a throwing-seed seam).
    - `playtest-coverage` (INV-20): **remove** the "Not yet / PT-3" bullet; §3 gains the sweep CLI (`--seeds`, `--bots`, `--parallel`), the findings file and the sweep summary; "run and read" with a sweep.
- **Files:** `Core/Modules/Playtest/Systems/PlaytestFinding.cs`, `PlaytestFindingsBuilder.cs`, `PlaytestSweepAggregator.cs`, `PlaytestSweepSummary.cs`, `PlaytestSweepWriter.cs` (all new); `Core/Modules/Playtest/PlaytestSweepRunner.cs` (new); `Systems/PlaytestReportWriter.cs`, `Systems/IPlaytestScenarioStore.cs`, `Systems/PlaytestScenarioStore.cs`, `PlaytestRunOptions.cs`, `PlaytestRunner.cs`, `PlaytestModule.cs`, `Core/Modules/Simulation/DistributionStats.cs` → moved to `Core/Systems/Statistics/DistributionStats.cs` (+ the double sibling; Simulation `using`s updated), `docs/reference/systems.md` (the `DistributionStats` mention re-homed); `Server/PlaytestRunMode.cs`, `Server/RunModeArguments.cs`; tests per the Test plan; docs and skill above.
- **Depends on:** WP2 (Stuck facts and stuck reports) and WP1 (phase outcomes).
- **Out of scope:** a findings ledger, dedupe across runs, ranking, the analyst (PT-4); a sweep file format listing scenarios × seeds × bot counts (one scenario per invocation is enough for B3; revisit at PT-5).
- **Exit:** green; a `--seeds 1-3 --parallel 3` sweep and a `--parallel 1` sweep give byte-identical `sweep.json`; a seed whose run throws is recorded `failed` while the others complete; the findings file appears beside every report.

## Content tooling impact

- **Scenario YAML** (hand-authored under `content/world/playtest/`, operator copies anywhere): new phase kinds `rest` (`untilHp`, `maxTicks`) and `repeat` (`phases:` children, one goal, required `maxTicks`); goal fields `untilImprovement: true`, `untilCoin: N`, `untilAffordable: <item id>` on `repeat`/`hunt`; top-level `stuckWindow` (steps). `schemaVersion` stays 1: every PT-2 file stays valid. Documented in [playtest-run.md](../features/playtest/playtest-run.md#scenario-schema) in the same PR (INV-18).
- **Inspection:** `playtest --validate` checks the new fields and probes goal items; reports show phase `visit`/`outcome` and stuck events; the findings file and sweep summary sit beside the reports as JSON + markdown.
- **No admin command, `TemplateRegistry` entry, content-kind file or standards field** is added. The stuck window and rest budget are scenario settings with compiled defaults, not `playtestExpectations` thresholds.
- **Editor:** none (the Blazor Playtest page is PT-5).
- **Committed content:** `hub-smoke.yaml` gains A8; new `b1-grind.yaml` and `die-and-recover.yaml`. No world content changes.

## Cross-cutting surfaces stressed

| Surface | Classification | Why |
|---|---|---|
| Commands | **Adequate** | `rest`/`stand` refusals use the existing `CommandContext.RefuseAsync` + `CommandRefusalMessage` and reuse `StateBlocked`. Per decision S1 the namespacing trigger means "needs a new **kind**", so it does not fire, and the migration to namespaced codes stays parked. WP1 rewords the trigger in `output.md` and the enum doc comment, lists `rest`/`stand`, and fixes the command count. |
| Output (agent JSON) | **Adequate** | `AgentOutputFormatter` serializes `ScoreDisplayMessage.WalletBalances` (`Dictionary<CurrencyId,long>`) as an object keyed by currency name with base-unit amounts. A telnet player reads the same quantity as a denomination ladder, so it is player-visible (INV-32). The fold matches the key case-insensitively, and a test pins the shape. No conversion needed. `PromptMessage` pools are typed. |
| Output (bot-critical facts) | **Adequate after P8** | The walker branches only on typed fields: refusal `kind`, combat/death/progression/shop/currency messages, prompt `pools`. It never reads `stateLabel` (a display string) or prose (guard G5). |
| Persistence | **Adequate** | No new entity construction path, no component, no `[Persistent]` change; bots' account/character rows stay in the per-world in-memory DB (PT-1). Level 1: no new domain transitions. Level 2: none touched. Level 3: no `SaveEntityAsync` call added. |
| Event bus | **Adequate** | No new events; the stuck fact bypasses the bus by design (runner-appended harness fact). |
| ECS queries | **Adequate** | Spawn status via the existing `ISpawnSystem.DescribeRoom`; room blueprint lookup reuses the `BlueprintComponent` scan `Probe` already does (called only when a stuck event is recorded). |
| Broadcast | **Adequate** | Multi-bot contention flows through the normal command path; 5c made audiences honest. |
| Time | **Adequate** | Window and budgets in steps (one heartbeat each); no wall clock in any body; the sweep's directory name uses the run mode's injected clock, as report file names do (INV-26). |
| Content templates | **Adequate after S2** | Goal items and `repeat` children join the existing runner probe (`DefinitionProbe`). A pre-existing leak, the probe's `RoomEntityId` reaching policies, is fixed here: policies get the names-only `PolicyDefinition` (decision S2). |
| Configuration | **Adequate** | Defaults are compiled constants on the scenario model (`WalkerPhase.DefaultRestMaxTicks = 150`, `PlaytestScenario.DefaultStuckWindow = 90`), overridable per scenario; `--parallel` default is code. No appsettings key. |
| Sessions | **Adequate** | `BotSession` unchanged; the blank-line prompt read is existing dispatcher behaviour. |
| CLI arguments | **Adequate** | `RunModeArguments` (shared by `generate`/`simulate`/`playtest`) gains one range parser instead of a hand-rolled parse in the run mode. |
| File writes | **Adequate** | Findings and sweep files reuse `AtomicFileWrite.ReplaceAsync`. |
| Concurrency (INV-31) | **Adequate, posture declared** | See Concurrency posture under Planner resolutions. |
| Modules | **Adequate** | New systems register in `AddPlaytestModule`; DI-smoke covers them. |

No gaps exposed; no backlog entries needed (brief: every deferral is in-program or a load-time refusal).

## Flows introduced or modified

- **[Flow 34 — Playtest run journey](../architecture/flows/flow-34-playtest-world.md)** (modified; body **and** mermaid; index row summary gains "stuck · findings · sweep"):
  - **Step 11 (loop):** after `StepAsync`, the runner folds each bot's new facts, reads spawn status for a hunting bot, judges stuck, and on a verdict appends the Stuck fact and sends `EndCurrentPhase`. The walker's rest phase reads the prompt by blank line. Mermaid gains a `Det as IPlaytestStuckDetector` participant and the "end phase" arrow inside the loop.
  - **Step 12 (grade and report):** metrics include `stuckEvents`/A8; the findings builder runs after the report; the writer writes report, summary and findings.
  - **New step 13 (sweep):** `PlaytestSweepRunner` validates once and runs seeds under bounded parallelism (one world per task; each task captures its own exception into its seed slot). The run mode writes per-run files, named by seed, into the sweep directory, and the aggregator folds them by seed → `sweep.json`/`sweep.summary.md`.
  - **Mermaid:** gains its own `SR as PlaytestSweepRunner` participant wrapping the runner.
  - **Confinement paragraph:** gains the sweep posture.
  - **Header and index:** the **Trigger** header gains `--seeds A-B`/`--bots N`/`--parallel N`; **Where to look** adds the sweep runner, detector, findings builder and aggregator.
- No other flow changes: [Flow 16](../architecture/flows/flow-16-heartbeat-tick.md) (heartbeat) and the command lifecycle are untouched. The `rest`/`stand` change is a refusal type within the existing lifecycle.

## Test plan / Verification

Per [07-testing.md](../architecture/07-testing.md). Tests live in `Hedron.Tests/Playtest/` unless noted.

**Tier 1 — system unit (pure systems and the policy model)**
- `PlaytestStuckDetectorTests` (P9–P10):
  - each progress kind resets `quietSince`;
  - `Moved` into a visited room does not;
  - each non-progress kind does not;
  - window boundary: `Window − 1` is not stuck and `Window` is;
  - `wait` and `rest` phases exempt and reset;
  - a hunt with `TargetRefilling` is exempt, without it not;
  - after a verdict the clock restarts, and a second event needs a full new window;
  - no phase (done) is never stuck.
- `AcceptanceWalkerPolicyTests` (extend; observation fixtures):
  - rest (P1–P3): types `rest`, reads blank lines, `stand` at threshold, `untilHp`, already-full, engaged → wait → re-`rest`, downed, budget, a refusal while not engaged;
  - repeat (P4): order, loop, goal after each child, own budget, child budgets;
  - goals (P5): `kills`; `improved` counts while `xpAwarded` does not; `untilCoin` types `score` when the balance is unknown and folds `currencyAwarded` plus own `shopTransaction` deltas; `untilAffordable` reads the listing price, and an unknown price → `goalUnobservable`;
  - `EndCurrentPhase(stuck)` → outcome `stuck`, the next phase starts;
  - **stuck inside a `repeat` child:** only that leaf ends `stuck`; the repeat runs its next child and checks its goal, and its own outcome is decided by its goal or budget. A control that lands on the repeat's `score` goal-check step ends the container `stuck` (P11);
  - visits increment on re-entry (P6); a `repeat` reports a container phase end with its own outcome (P4);
  - the walker matches targets, keywords and listing prices from `PolicyDefinition` alone (P7a).
- `BotObservedStateTests`:
  - folds prompt `HP` and `scoreDisplay.walletBalances` (key case-insensitive, `null` → 0);
  - only self `shopTransaction` lines move the wallet (bystander lines have null price);
  - listing prices by item name, improvement count, engaged/down.
- `PlaytestScenarioStoreTests` (extend): tree parse with pre-order indices; every P7 refusal (aggregated); `ReferencedBlueprintIds` walks children and goal items; `ExpandBots` (P18): N = 1 unchanged, N = 3 → `BotaA..BotaC` with `BaseName`, N = 27 → error, a 16-letter base → error, a duplicate after expansion → error.
- `PlaytestMetricsSystemTests` (extend): `stuckEvents` counts Stuck facts and is 0, not null, when there are none; A8 yes/no with reason (P12); a container span enclosing a band-1 hunt span does not change band attribution or A2 (P4).
- `PlaytestFindingsBuilderTests` (P15–P17):
  - each category from its source;
  - the same plan location at different seed and tick → the same id;
  - a different phase index, target or room → a different id;
  - copies `BotaA`/`BotaB` → the same id;
  - **a `repeat` container** exhausted (or `goalUnobservable`) at different seeds and in different rooms → the same id, with the goal as location (re-review nit 1);
  - within-run merge with `occurrences` and the first tick;
  - order;
  - the replay line carries `--seed`, and `--bots` when expanded.
- `PlaytestSweepAggregatorTests` (P20–P21): achieved counts over graded bot-runs; median for odd and even `n`, nulls excluded; threshold pass counts; findings deduped with occurrences and seeds; failed runs counted; **a permuted input order gives an identical summary**; no path, timestamp or parallelism value in `sweep.json`.
- `DistributionStatsTests` (move with the helper to `Hedron.Tests/Systems/Statistics/`, extend):
  - the double-valued sibling's min/median (odd and even `n`)/max;
  - the existing `int` cases unchanged;
  - a `SimulationReport` serialization assertion that its distribution fields are byte-identical before and after the move, so Simulation output is unchanged.
- `RunModeArgumentsTests` (extend, `Hedron.Tests/Composition/`): `--seeds 3-7` parses; `7-3`, `a-b` and a missing bound are errors.

**Tier 2 — command / orchestration**
- `CommandRefusalCharacterizationTests` (extend, P8): `rest` while resting, `rest` in combat and `stand` while standing each write `CommandRefusalMessage` with verb and `StateBlocked`, publish outcome `Rejected`, and render on telnet as the former PlainMessage text (the existing characterization pattern).
- `PlaytestNarrationObservationTests` (extend): the agent JSON of `ScoreDisplayMessage` carries `walletBalances` as `{ <currency>: <long> }`, and `BotObservedState` reads it (pins the INV-32 shape answer).

**Tier 3 — flow (playtest world over `PlaytestFixtureContent`)**
- `PlaytestRunnerTests` (extend):
  - **step-order pin** (P11): progress stamped exactly at tick *t* = `quietSince + Window` prevents the verdict at *t*;
  - a stalled walk → one Stuck fact, the span outcome `stuck`, the next phase starts on the next decision;
  - a rest phase in a world where setup damages the bot → HP rises and the phase ends `achieved`;
  - a hunt whose only target slot is refilling (long respawn delay > window) → no stuck event; a room without a rule for the target → stuck;
  - `repeat` of one child → one span per visit;
  - **an unreachable `repeat` goal** (`untilCoin` far above what the budget can earn) → a container span with outcome `budgetExhausted` → a `budgetExhausted` finding at the repeat's index (WP3 extends this to the finding);
  - the report is schema 2 with `stuckEvents[]`, and `stuckEvents[].room` is a room **blueprint** id; a scan of the report JSON finds no entity id value (P13);
  - **`ValidateAsync` probe (P7):** a missing id inside a `repeat` child, and an `untilAffordable` naming a mob, each fail with the miss/wrong-kind error;
  - **policy context (P7a):** the context a policy receives carries `PolicyDefinition`s with no entity id, while the runner still matches `movedTo` expectations through `DefinitionProbe.RoomEntityId`.
- `PlaytestMultiBotTests` (new, WP3): `--bots 2` expansion in one world; both copies act; kills are attributed per bot.
- `PlaytestSweepRunnerTests` (new, WP3, P19–P21): fixture scenario, seeds 1–3, `parallel 1` vs `parallel 3` → byte-identical `sweep.json`; each run's report equals its single-run report; a validation failure stops before any run; **the per-seed run delegate replaced to throw for one seed** → that seed is `failed` with its error, the other seeds complete, and the summary counts the failure (P19, P22).
- `PlaytestRunModeTests` (extend, in-process):
  - usage errors: `--seed` with `--seeds` → 2; `--bots 27` → 2; `--parallel` without `--seeds` → 2;
  - **sweep exits:** every run failing → 1, using a bot whose name is on the configured `Admin:PrivilegedNames`, so `AddBotAsync` throws at run time while `ValidateAsync` passes; some runs failing → 0 (P22);
  - the findings file is written beside the report;
  - the sweep directory layout, with per-run files named by seed.

**Tier 5 — architecture guard**
- `Policies_never_reference_world_or_measurement_surfaces` (new). It checks every member signature of every type under `Core/Modules/Playtest/Policies/`: fields, properties, constructor and method parameters, return types, and generic type arguments, recursively (so `IReadOnlyDictionary<string, DefinitionProbe>` is caught).
  - **Banned:** `PlaytestWorld`, `PlaytestWorldInfo`, `PlaytestRecord`, `PlaytestFact`, `PlaytestRecordBuffer`, `PlaytestRunTrace`, `PlaytestSpawnSlot`, `IPlaytestStuckDetector`, `StuckState`, `DefinitionProbe` (after S2), `ISpawnSystem`, `EntityService` and `IServiceProvider`.
  - This pins program R4 now that a control channel and a spawn read exist. The no-bus and no-ambient-nondeterminism guards cover the new systems automatically.

**Tier 7 — golden and process**
- `GameWorldHubSmokeGolden` (extend, P23): A8 achieved beside A1/A2/A5; others `null`; within its bound.
- `GameWorldB1GrindGolden` (conditional, P25): `completed`, A3/A4/A8 achieved, verdicts only. It is created only if the budget rule admits it; otherwise the scenario is covered by `CommittedScenarioTests` and runs advisory.
- `CommittedScenarioTests` (new, P24): every `content/world/playtest/*.yaml` loads, and one boot probes the union of their ids, so advisory scenarios cannot rot when content ids move.
- `PlaytestCliDeterminismTests` (extend, P14/P21): two process launches of a `--seeds 1-2 --parallel 2` sweep → byte-identical `sweep.json` and findings files. One extra launch pair only, to keep the process tier minimal.

**Coverage map:** P1–P6 → walker and observed-state tests (+ rest flow, container-span metrics); P7 → store + `ValidateAsync` probe test; P7a → walker + runner policy-context test + Tier 5 guard; P18 → store; P8 → refusal characterization; P9–P10 → detector; P11 → step-order pin; P12 → metrics; P13 → runner flow; P14–P17 → findings builder + CLI determinism; P19–P22 → sweep runner, aggregator, run mode; P23–P25 → goldens and committed-scenario test.

**Skipped, with reason:** exact prose of summaries and refusals (presentation tier); report and sweep markdown layout beyond its presence; `PlaytestSweepWriter` and the findings write path beyond the run-mode presence check (thin atomic I/O over a tested helper); pure-data records (`PlaytestFinding`, `PhaseGoal`, `PlaytestSpawnSlot`); metric values in any golden (Tier 7 rule).

**Testability:** no un-injected seam. The detector and walker are step-indexed and pure; randomness stays inside each world's `SeededRandom`; the only wall-clock read (the sweep directory name) is the run mode's injected `clock`.

- **Bot check:** add or extend: hub-smoke gains A8 (per-PR golden); new `b1-grind` (A3/A4/A8; joins the golden only under P25's budget rule, else advisory) and `die-and-recover` (advisory). This slice changes the harness itself, so Tier 1–3 tests plus the golden apply and determinism stays pinned.

## Planner resolutions (seed open questions)

*(Resolved at `/new-plan` with code access, 2026-12-18. Durable rationale for the completed record.)*

1. **Stuck window: compiled default 90 steps (180 s of game time at the 2 s heartbeat), overridable by `stuckWindow:` per scenario.**
   - A Field fight runs 75–100 s, about 38–50 steps ([B1 pacing backlog](../roadmap/backlog.md)), and the wolf fight in B2 about 40 rounds. 90 steps clears the longest typical fight with about 1.8× headroom, even if no XP lands mid-fight.
   - It stays under the hunt phase's 200-step default, so a stalled hunt is flagged before it silently burns its budget.
   - Rest and spawn refills are exempt, so neither needs to fit inside the window. Bleed-out (−200 floor at 20 HP per tick, about 10 steps) fits easily.
2. **Rest budget: compiled default `maxTicks: 150` for a `rest` phase.** Resting regenerates 20 HP per tick and characters start at 2000 HP, so empty to full is 100 steps ([regeneration-system.md](../features/character-stats/regeneration-system.md)). Add about 50 steps for one interrupting fight (R2). A larger `HpMax` from progression or gear needs a per-scenario override.
3. **`ScoreDisplayMessage.WalletBalances` serializes usefully**, so no conversion is needed. It is a `Dictionary<CurrencyId,long>`, and the agent formatter writes an object keyed by currency name, holding the base-unit amount. Telnet renders the same quantity as a ladder, so it is player-visible. The fold matches the key case-insensitively, and a Tier 2 test pins it.
   - **Balance tracking:** the walker sets the balance absolutely from `score`, then applies deltas: `currencyAwarded` (+), its own `shopTransaction` `sold` (+price) and `bought` (−price).
4. **`rest`/`stand` refusals are untyped today.** They are `PlainMessage`s with outcome `Success`, and `PromptMessage.StateLabel` is a display string ("(Resting)").
   - **Conversion:** the three refusals become `CommandRefusalMessage(StateBlocked)` with outcome `Rejected` (P8), reusing the kind.
   - **Trigger (decision S1):** the `RefusalKind` namespacing trigger means "needs a new **kind**". Reuse does not fire it, so the migration stays parked. WP1 rewords `output.md:36` and the enum doc comment to say so, adds `rest`/`stand` to the converted list, and fixes the count (seven vs eight → ten).
   - **What the walker reads:** whether the bot is resting comes from its own actions plus typed combat/death lines, never from `stateLabel`.
   - **Prompt reads:** a resting bot reads the prompt by sending a blank line, which flushes a prompt with no `CommandExecutedEvent`. That is what a telnet player does, and it keeps the action log and `failedCommandRate` clean.
5. **Finding id: confirmed and refined to `<category>:<botBase>:<phase>:<location>`.**
   - `phase` is `p<pre-order index>`, or `-` for run-level findings.
   - `location`, by category:
     - `stuck`, `budgetExhausted`, `goalUnobservable` on a **leaf** phase: the phase's subject (hunt/seekDeath target, collect/sell/buy item, goal item), else the room blueprint id at the tick, else `-`.
     - `budgetExhausted`, `goalUnobservable` (and `stuck`, per P11) on a **`repeat` container** (re-review nit 1): always the goal, never the room. That is `untilCoin`, `untilImprovement`, `kills`, or the item id for `untilAffordable`. Example: `budgetExhausted:Bota:p5:item.b1.leather_vest`.
     - `expectationUnmet`: the expected room id for `movedTo`, else the issued command line.
     - `criterionNotAchieved`: the criterion (`A3`).
     - `thresholdFailed`: the metric key (`lossRate[T0B1]`).
     - `bandMismatch`: the killed mob id.
     - `tickFault`: `-`, with bot `*`.
   - Seed, tick and copy suffix never enter the id. Example: `stuck:Bota:p7:mob.b1.rat`.
6. **`--bots N` naming: a letter suffix, because bot names are letters only** (`AccountSystem.ValidateCharacterName`), so a numeric suffix is impossible.
   - N runs 1–26, and copy *k* is `<name>` + the *k*th uppercase letter (`BotaA`, `BotaB`, …). N = 1 changes nothing, so existing reports stay byte-identical.
   - The base name must be ≤ 15 letters. Violations and post-expansion duplicates are aggregated load errors.
   - Expansion lives in the scenario store (`ExpandBots`), a pure transform before the run.
7. **Golden budget: one shared ≤ 10 s budget for the per-PR goldens, measured in WP2.**
   - Each golden asserts its own boot-to-dispose bound, and the bounds sum to ≤ 10 s.
   - hub-smoke's bound becomes ⌈1.5 × its measured CI time⌉ s. `b1-grind` joins only if ⌈1.5 × its measured CI time⌉ fits the remainder.
   - Otherwise hub-smoke keeps ≤ 10 s and `b1-grind` stays advisory (resolved decision 3), with the measured times in the PR and the completed record.
   - **Expectation:** the grind is likely to stay advisory. It needs roughly 8 rat kills for a ~50-copper vest plus rests, on the order of 1000+ steps. The user confirmed there is **no trimmed substitute**: if it doesn't fit, it stays advisory.
   - **Committed to the living docs:** this rule is written into 07-testing.md Tier 7 and `playtest-coverage` §2 in WP2.
8. **Committed scenarios: two files cover R6's three behaviours.** `b1-grind` is the grinder and the shopper (R24 combines them), and `die-and-recover` is the third. A separate shopper file would duplicate the grind's second loop.
9. **New scripted category `goalUnobservable`.** An `untilAffordable` goal whose price was never observed ends at once instead of grinding to its budget. The category list is open (decision A3).
10. **Placement refinement: the sweep loop lives in Core.** It is `PlaytestSweepRunner`, an Initiator beside `PlaytestRunner` and outside `*.Systems`, rather than inline in `Server/PlaytestRunMode`. That makes the parallel-determinism claim testable in-process (Tier 3), and PT-5's Blazor page can launch sweeps through the same type.
   - The flags and every file write stay in the run mode.
   - **Accepted at spec review, with conditions:**
     - `maxDegreeOfParallelism` is an argument; the default `min(ProcessorCount, 4)` is computed in `PlaytestRunMode`.
     - The sweep runner reads no clock and does no I/O.
     - Each task captures its own exception.
     - It has its own Flow 34 mermaid participant.
     - The brief's Placement row is updated.
11. **Concurrency posture (INV-31).**
    - **Single world:** unchanged. Runner-appended Stuck facts and the spawn/room reads go through `PlaytestWorld`'s re-entrancy guard between steps, on the world's one logical writer.
    - **Sweep:** `Parallel.ForEachAsync` with `MaxDegreeOfParallelism` passed in by the run mode (`--parallel`, default `min(Environment.ProcessorCount, 4)`). Each task owns one `PlaytestRunner.RunAsync` call and so one world end to end (container, in-memory DB, scratch). Results land in a seed-indexed array, one slot per task, written once.
    - **Failure capture:** each task body wraps its run in its own `try/catch` and writes either the result or `failed` + the exception's type and message into its slot. No exception escapes to `Parallel.ForEachAsync`, whose default would cancel the remaining seeds on the first throw. Cancellation comes only from the caller's token.
    - **After the join:** aggregation and every file write happen on the calling thread.
    - **Shared state:** the runner's injected systems are stateless and thread-safe, and the logger factory is thread-safe.
    - No new thread mutates live world components outside the established driver path.
12. **Spec re-review nits (approved with nits, 2026-12-18; all applied).**
    - **Container finding ids:** a `repeat`'s `budgetExhausted`/`goalUnobservable` id uses the goal as location, never the room. Same repeat → same id across seeds and rooms (resolution 5; findings-builder test).
    - **Stuck inside a repeat:** `EndCurrentPhase(stuck)` ends the innermost leaf, and the repeat continues. The container is `stuck` only when the verdict lands on its own `score` goal-check step (P11, WP1; walker test).
    - **Sweep failure seam:** `PlaytestSweepRunner` takes a per-seed run delegate, defaulting to `PlaytestRunner.RunAsync`. The run-mode exit-1 test uses a bot named on `Admin:PrivilegedNames`; `PlaytestWorld.AddBotAsync` already refuses such names, so runs throw while `ValidateAsync` passes (WP3, tests).
    - **Shared statistics:** `DistributionStats` moves to `Core/Systems/Statistics/` with a double-valued sibling. Simulation's `int` shape and serialized output are unchanged (WP3, systems table, `DistributionStatsTests`, systems.md).

## Design notes

*(Durable seam rationale; survives disintegration into the feature doc and the completed record.)*

- **Measurement judges, policies act, and a control channel joins them.** Stuck detection is a judgement about *progress*, and progress is measured from the run's recorded facts. The recorder already turns domain events into facts, and only the runner may read facts and world state (program R4). So the detector sits on the measurement side: one pure judgement, called by the runner each step. Its verdict reaches the walker as a **harness control** ("end your current phase"), not as an observation. The bot still perceives only what a player would; it is simply told to move on. A policy-side detector was rejected because it can't see spawn slots and would force a second, drifting definition of stuck in the report.
- **One source of truth for stuck.** A stuck verdict is appended to the run's record as a fact, beside the domain-event facts. `stuckEvents`, A8 and the findings file all derive from the record, as every other metric does. No consumer re-runs the detector.
- **Waiting is decided by phase kind, plus one world read.** `wait` and `rest` phases are exempt for as long as they run, and their own budgets bound them. The one exemption that needs the world is the hunt whose target is absent while its spawn slot refills. The runner reads that through a runner-only measurement surface over the existing spawn status (`ISpawnSystem.DescribeRoom`). It is never handed to a policy.
- **What the bot knows lasts across phases; what a phase is doing doesn't.** Goals ("until N coin", "until an improvement") and resting (HP) need knowledge that outlives one phase, while today the walker's phase state resets per phase. A per-bot **observed state**, folded from observations only (prompt pools and state, `score`'s wallet, progression narration), sits beside the per-phase state. Phase goals and the rest phase read it. It is the reusable piece for any later scripted policy.
- **`repeat` makes the plan a tree.** The walker's flat phase index becomes a cursor over a phase tree. Each phase node gets a stable pre-order index, so phase spans, the stuck "end phase" control and finding ids stay addressable when a child phase runs many times.
- **Findings are one record family across scripted bots and personas.** A finding has a source (`scripted`/`persona`), an open category, severity, a stable id and replay coordinates. PT-3 emits scripted categories only; PT-4's `report_finding` tool and analyst reuse the shape unchanged. The id is keyed on *where* (category, the bot's base name, the phase's pre-order index, and the room or target id), never on *when* (seed, tick), so the same problem dedupes across seeds.
- **A sweep is many independent runs plus one pure fold.** Each run already owns its world (`PlaytestRunner` is safe for concurrent calls on separate worlds), so a sweep is a loop over seeds, optionally parallel. The summary is a pure aggregation over the run reports, ordered by seed, which keeps it deterministic whatever the parallelism.
- *(Planner, `/new-plan`.)* **A resting bot reads its health the way a player does: by pressing Enter.** Regeneration is silent, and a prompt is only flushed when output is pending, so a resting bot sees no HP change unless it acts. A blank input line flushes a prompt and publishes no `CommandExecutedEvent`. The prompt read therefore leaves the action log and `failedCommandRate` untouched, and needs no harness-side HP read (decision A2 rejected one).
- *(Planner.)* **Branch on typed kinds, not display labels.** `PromptMessage.StateLabel` is a rendered string, so the walker never branches on it. "Am I resting?" is known from the walker's own `rest`/`stand`, typed combat and death lines, and the `StateBlocked` refusal. Reusing `StateBlocked` rather than adding refusal kinds leaves `RefusalKind`'s namespacing trigger unfired, since it fires only on a new **kind** (decision S1).
- *(Spec review.)* **Policies get names, the runner gets ids.** A content probe is two records: the runner's `DefinitionProbe` (with the room entity id, for expectation matching) and the policy's `PolicyDefinition` (names, keyword, kind, tier/band only). The Tier 5 guard bans the former from every policy signature, which closes a PT-2 leak (decision S2).
- *(Spec review.)* **A container span records a loop's verdict.** A `repeat` gets its own span per visit carrying its outcome, while leaf spans keep their per-phase meaning. Metrics read leaves only, and findings read both.
- *(Planner.)* **Phase outcomes are recorded, not inferred.** A phase that ends `budgetExhausted`, `stuck`, `downed` or `goalUnobservable` says so on its span. Findings and the report read the outcome instead of reconstructing it from tick counts, keeping one source of truth beside the Stuck fact.

## Architecture brief

*(In-flight. Trimmed on ship.)*

### Placement

| Piece | Home | Layer / role |
|---|---|---|
| `rest` phase, `repeat` node, phase goals, phase-tree cursor | `Core/Modules/Playtest/Policies/` (the acceptance walker and its plan types) | Driver: emits command lines only |
| Per-bot observed state (pools, state label, wallet, improvements) | `Core/Modules/Playtest/Policies/` | Driver-side model, folded from observations; no world access |
| Stuck detector | `Core/Modules/Playtest/Systems/` | Pure domain system (INV-5): facts window + phase kind + spawn status in, verdict out |
| "End phase" control on `IBotPolicyRun` | `Core/Modules/Playtest/Policies/IBotPolicy.cs` | Harness contract (runner → policy); carries no world state |
| Stuck fact (`FactKind.Stuck`) | `PlaytestFact` / `PlaytestRecordBuffer` | Appended by the runner between steps (same single writer, INV-31) |
| Spawn-status read for the exemption | `PlaytestWorld`, a runner-only measurement surface beside `Record`/`Probe`/`Info` | Harness read; never reaches a policy (program R4) |
| Findings builder | `Core/Modules/Playtest/Systems/` | Pure: report + record → findings |
| Findings and sweep-summary writers | beside `PlaytestReportWriter` | Atomic file writes, like the report |
| Sweep aggregator | `Core/Modules/Playtest/Systems/` | Pure fold over run reports |
| Sweep loop | `Core/Modules/Playtest/PlaytestSweepRunner.cs` (moved from `Server/` at `/new-plan`, accepted at spec review) | Initiator (INV-10): parallelism as an argument, no clock, no I/O, per-task exception capture |
| `--seeds`/`--bots`/`--parallel` flags, default parallelism, sweep file writes | `Server/` `playtest` run mode | Initiator (INV-10) |
| `--bots N` scenario expansion | scenario store (`ExpandBots`, planner pick) | Pure transform before the run |
| Policy-facing content nouns | `Core/Modules/Playtest/Policies/PolicyDefinition.cs` (decision S2) | Names-only harness contract; `DefinitionProbe` stays runner-only |

### Seams and dispositions

| Seam | Disposition |
|---|---|
| Runner-side stuck detector + Stuck fact + "end phase" control | **Build now** (decision A1) |
| Rest exempt by phase kind; spawn-status read for the hunt exemption | **Build now** (decision A2) |
| Per-bot observed state, shared by goals and rest | **Build now**: the second consumer arrives in this slice (goals and rest) |
| Phase tree with stable pre-order indices | **Build now**: `repeat` requires it |
| Finding record with `source` + open category | **Build now, shaped for PT-4** (decision A3) |
| Nested `repeat` | **Defer**: refused at load (R4). Lift it when a scenario needs it; the tree cursor already allows it |
| Self-navigating walker | Rejected at `/refine`; not deferred |
| Findings ledger, dedupe across runs, analyst | PT-4 (program) |

### Observers, ordering, events

- **No new domain events.** Stuck is a harness fact, not a gameplay event. The recorder keeps consuming the existing events.
- **Step order:** policies decide → `StepAsync` (dispatch → events → recorder facts → heartbeat → output flush) → the runner evaluates stuck for each bot against the facts up to this tick → on stuck, the runner appends the Stuck fact and sends "end phase" before the next decision. The verdict for tick *t* therefore sees every fact stamped *t*. Pin this with a test.
- **Determinism (INV-26):** the window is measured in steps of game time, never wall clock. Sweep parallelism must not change the summary's bytes, because ordering is by seed.

### Invariants in tension

- **Program R4 / INV-32 (agent perception):** the "end phase" control and the spawn-status read are harness-only. Neither may surface in an observation or a policy input other than the control call itself. Goals read coin from `score`'s typed message, not from state.
- **INV-5 / INV-10:** detector, findings builder and aggregator are pure systems. The runner and run mode are the Initiators that call them and write files.
- **INV-31:** a parallel sweep runs many worlds, each confined to one writer. No thread touches another's world. The plan declares the posture and the parallelism option.
- **INV-25:** Tier 1 tests for the detector (each progress kind, each exemption, a window boundary), the aggregator and the findings ids (stable across seeds, distinct across locations); walker tests for rest, repeat and goals; runner tests for the step-order pin; a process test for sweep determinism; the golden gains A8 (R23), plus the Band 1 grind if it fits (R25). **Bot check:** this slice changes the harness, so Tier 1–3 tests plus the golden apply.
- **INV-17:** [Flow 34](../architecture/flows/flow-34-playtest-world.md) gains the stuck evaluation in the step loop and the sweep path.
- **INV-18 / INV-20:** scenario schema docs ([playtest-run.md](../features/playtest/playtest-run.md)) and the [`playtest-coverage`](../../.claude/skills/playtest-coverage/SKILL.md) skill ship with the slice.

### Resolved decisions (advisor intake)

*(Confirmed by the user on 2026-12-18. Do not relitigate.)*

- **A1. Stuck detection is runner-side:** one pure detector over recorded facts plus spawn status, a Stuck fact in the record, and a harness "end phase" control to the walker. Rejected: policy-side detection; after-the-fact only.
- **A2. Rest is exempt by phase kind**, bounded by its own budget. R9 is revised accordingly. Rejected: an HP-rising check with a new pool read.
- **A3. Findings use one shared record shape** (source + open category), ready for PT-4. Rejected: a scripted-only shape.

### Resolved decisions (spec review)

*(Confirmed by the user on 2026-12-18 after the spec-mode review. Do not relitigate.)*

- **S1. The `RefusalKind` trigger means "needs a new kind".** Reusing `StateBlocked` for `rest`/`stand` does not fire it.
  - WP1 rewords `docs/features/output/output.md:36` and the `CommandRefusalMessage.cs` enum doc comment to "needs a new kind", adds `rest`/`stand` to the converted list, and fixes the count (the comment says seven, the doc lists eight; both become ten).
  - The namespaced-code migration stays parked. Rejected: treating any new refusal as the trigger.
- **S2. Fix the `DefinitionProbe` leak in PT-3.**
  - Policies get their own names-only record, `PolicyDefinition` (kind, name, keyword, tier/band; no entity id), and `BotPolicyContext.Resolved` switches to it.
  - The runner keeps the full `DefinitionProbe`, and its doc comment is corrected.
  - Tests: the walker test, the runner policy-context test and the Tier 5 guard (P7a). Rejected: deferring to a later slice.

**Advisor calls** *(cheap to veto at planning)*:
- the per-bot observed state as a separate model;
- pre-order phase indices;
- the runner-only spawn-status surface over `ISpawnSystem.DescribeRoom`;
- parallel sweeps by default with deterministic seed-ordered output;
- nested `repeat` deferred;
- no backlog entries needed: every deferral is in-program or a load-time refusal.

## Open questions

*(Seed questions, all resolved at `/new-plan`; the answers are under Planner resolutions.)*

- ~~**Stuck-window default and rest-budget default.**~~ 90 steps and 150 steps (resolutions 1–2). Accepted by the user on 2026-12-18.
- ~~**How a bot reads its coin.**~~ Resolved at `/advise` (`score`); the agent JSON shape is confirmed usable (resolution 3).
- ~~**Typed `rest`/`stand` lines.**~~ They were untyped; the three refusals convert to `StateBlocked` (resolution 4, P8).
- ~~**Finding-id stability rule.**~~ `<category>:<botBase>:<phase>:<location>` (resolution 5).
- ~~**Golden budget split.**~~ One shared ≤ 10 s budget with per-test bounds at 1.5× measured; the grind is advisory unless it fits (resolution 7).
- ~~**`--bots N` naming.**~~ Letter suffix `A`–`Z`, N ≤ 26 (resolution 6).

- ~~**A trimmed golden if the full grind doesn't fit.**~~ **No** (user, 2026-12-18): no trimmed `b1-improve` golden. If `b1-grind` misses the budget, it stays advisory until slice 9, per resolved decision 3.

None remain open.

## Related

- [playtest-automation-program.md](playtest-automation-program.md): the program (step 6 plans this slice; step 7 implements it).
- [phase-5-content-baseline-program.md](phase-5-content-baseline-program.md): the A1–A8 contract (R26–R29); slice 9 consumes A8.
- [phase-5-content-drops.md](phase-5-content-drops.md): B3 is the first drop checked with sweeps.
- [playtest-run.md](../features/playtest/playtest-run.md) · [playtest-world.md](../features/playtest/playtest-world.md) · [playtest.md](../features/playtest/playtest.md): the as-built PT-1/PT-2 feature docs this slice extends.
- [Flow 34](../architecture/flows/flow-34-playtest-world.md): the run journey.
- [regeneration-system.md](../features/character-stats/regeneration-system.md) · [death-system.md](../features/combat/death-system.md) · [prompt.md](../features/output/prompt.md): the rest rates, bleed-out and prompt the walker relies on.
- [07-testing.md — bot checks](../architecture/07-testing.md#bot-checks--when-a-change-gets-a-playtest) · [`playtest-coverage`](../../.claude/skills/playtest-coverage/SKILL.md).
- Completed records: [playtest-world-substrate](../roadmap/completed/playtest-world-substrate.md), [playtest-run-mode](../roadmap/completed/playtest-run-mode.md), [combat-round-audiences](../roadmap/completed/combat-round-audiences.md).
