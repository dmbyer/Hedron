# Acceptance golden (Phase 5 slice 9)

- **Status:** planned (design complete, spec-reviewed 2026-12-21 with its findings resolved here; no code)
- **Review path:** full (the walker, metric and grading changes are production C#)
- **Actors:** System (acceptance bot, CI), Administrator (the maintainer stating limits and reading reports), Player (simulated)
- **Module:** `Core/Modules/Playtest/` · feature: [`features/playtest/`](../features/playtest/playtest.md)

**Description.** One scripted bot plays one continuous session on the game world as a brand-new character and proves all eight functional-MVP criteria (A1–A8). The run is graded on every PR against limits the maintainer has signed off. So that the proof doesn't rest on one lucky seed, the bot recovers from deaths it did not plan, as a player would. Passing it closes Phase 5 and the MVP half of the [playtest program](playtest-automation-program.md).

**Out of scope:** content or balance changes made to get a pass; persona players (PT-4) and the playtest editor page (PT-5); XP-curve changes (this slice supplies pace evidence only); the client-tier decision.

R-ids below label the maintainer's signed-off requirements.

## Preconditions

- Content drops B1–B3 are in `content/world/`; PT-2 and PT-3 have shipped (walker, stuck detector, grader, sweeps).
- `content/world/balance/` does not exist, so the game world runs on the compiled balance defaults.
- `PlaytestScenarioStore`, `PlaytestMetricsSystem`, `PlaytestGrader` and `PlaytestStuckDetector` are pure and already unit-tested.

## Postconditions

**The session**
- **P1 (R1, R2).** `content/world/playtest/acceptance.yaml` plays A1–A8 with one bot, one fresh character and `setup: []`, in the order of the [scenario table](#the-scenario). It uses only the field rat, old bone, leather vest, a Greywood lynx and the Pale Ridge hill bear.
- **P2 (R3).** Its `onboard` phase issues `look`, `score`, `progress`, `inventory`, `help`, `help getting-started` and `list`, and walks to the Gate Pasture. Any failed command there fails A1.
- **P3 (R4).** It rests after fights and before Greywood and Pale Ridge.

**Unplanned death**
- **P4 (R5).** With `recoverFromDeath: true` on a bot, a respawn that is not a `seekDeath`'s own starts a generated `Recover` phase: rest to full, stand, then replay the bot's own trail. The interrupted phase then resumes with its kills, goal baselines and spent budget kept. Only player commands are issued.
- **P5 (R5).** With the switch absent or false, a `hunt` still ends `Respawned` on respawn, and every committed scenario that leaves it off issues the same commands as before.
- **P6 (R5, INV-33).** With the switch on, a movement step without `movedTo` is a load error. `recover` as a phase kind and `poll` as an `expect` form are refused in YAML.
- **P7 (R6).** The death counts in deaths, deaths per hour and the hunted band's loss rate. The `Recover` span has no tier or band, and no `stuck` verdict can come from it.
- **P8 (R7).** Recovery has its own budget. When it runs out, the recovery ends `BudgetExhausted` and the interrupted phase ends `Respawned`. A second death during recovery restarts it inside the same budget. The report and findings show how a phase really ended, even when it ends straight after a recovery without issuing another command.
- **P9.** With the switch on, a bot that is down issues nothing, in any phase, and its current phase does not change. The death is therefore recorded in the phase where the bot fell. Held steps spend no phase budget.
- **P10 (R8).** A bot making no progress for `stuckWindow` steps outside recovery, resting or waiting is still stuck. After a respawn the detector judges the room the bot woke in, not the room it died in.

**Measuring and grading**
- **P11 (R9).** The walker's `consider` probes and `collect` `get`s are marked as polls. A poll whose outcome is `Rejected` is waiting: `failedCommandRate` leaves it out of both the failed count and the total. Any other failure of a poll, and every other rejected command, still counts. The action log still shows the refusal.
- **P12 (R10).** A stated limit is graded only when the scenario has in scope a criterion linked to that metric **at that scope** (global or per band). Otherwise there is no verdict and no `thresholdFailed` finding. A limit on a metric no criterion links is always graded. In scope, a missing value still fails.
- **P13 (R11).** A7 passes when Bands 1–3 each have a fight and a `consider` label, Band 3's loss rate is above Band 1's, and the highest labels never drop from Band 1 to Band 3 with Band 3's above Band 1's. Band 2's loss rate is not compared.
- **P14 (R12).** `content/world/balance/standards.yaml` holds the nine [signed-off limits](#signed-off-limits) under `playtestExpectations` and nothing else. Every other standards value equals the compiled default.

**Golden and sign-off**
- **P15 (R13, R14).** `GameWorldAcceptanceGolden` runs the scenario per PR and asserts `Completed` and A1–A8 passed, never a metric value, inside 7 s. It replaces `GameWorldB1GrindGolden`. `hub-smoke` stays per-PR at 3 s. `b1-grind` (now with recovery on) and `die-and-recover` stay committed and advisory.
- **P16 (R15).** At the pinned seed all eight pass, and a one-time `--seeds 1-20` sweep has at least 18 seeds passing all eight. Every miss is explained in the completed record.
- **P17 (R16).** The roadmap marks Phase 5 complete and names the client-tier decision as next. The world README points at the standards file for each number that file now owns.

### Signed-off limits

Times are game time. "Seen" is as-built, from the maintainer's 20-seed sweeps of 2026-12-21.

| Metric | Criterion | Seen | Limit |
|---|---|---|---|
| `gameTimeToFirstKill` | A2 | 84–116 s when the rat is hunted first | max 300 s |
| `gameTimeToFirstImprovement` | A3 | 888–1324 s | max 1800 s |
| `killsToFirstImprovement` | A3 | 4–5 | max 10 |
| `killsPerImprovement` | A3 | 2.75–3.33 | max 8 |
| `coinToFirstUpgrade` | A4 | 50–54 | max 120 (the Band 1 price target) |
| `recoveryTime` | A6 | 174 s | max 300 s |
| `failedCommandRate` | A1 | 0–0.015 in the clean runs sampled | max 0.05, after P11 |
| Band (0,1) `lossRate` | A7 | median 0 | max 0.25 |
| Band (0,3) `lossRate` | A7 | 0.5–1 | min 0.3 |

Reported, not graded: Band 2 loss rate, deaths per hour, XP per hour. One session has too few fights to judge them.

## Main flow

1. The runner loads `acceptance.yaml`, boots the game world on its committed standards file, probes every named id and enters one fresh bot ([Flow 34](../architecture/flows/flow-34-playtest-world.md)).
2. Each step, `AcceptanceWalkerPolicy` folds the bot's observations into `BotObservedState`, then checks for a respawn, then dispatches the open phase. Scripted steps with `movedTo` extend the `BotTrail`.
3. The bot onboards, grinds rats until a track improves, picks up the bone, earns the vest's price, walks back, sells the bone and buys and wears the vest.
4. It walks to Greywood, rests on the way, kills a lynx, rests, climbs to the Goat Track and fights the hill bear until it dies (`seekDeath`). That planned respawn clears the trail.
5. It rests in the square, walks back to the Fallen Fence and kills another rat.
6. *If it loses any other fight:* it waits while down, respawns, and the walker opens a `Recover` phase (rest, stand, replay the trail). The interrupted phase then resumes.
7. After the last phase, `PlaytestMetricsSystem` computes metrics and achievements, and `PlaytestGrader` grades the limits in scope and A1–A8.
8. The golden asserts the run completed and the eight verdicts passed.

**Edge cases**
- **Dies to the lynx:** recovers and returns to Greywood. The death counts toward Band 2's loss rate.
- **Beats the bear:** `seekDeath` keeps fighting until it dies, as today. Two wins before the death give 0.33, still above 0.3.
- **Target not yet respawned:** the bot polls. Neither stuck nor a failed command.
- **Old bone not on the ground:** `collect` polls within its budget. A5 fails if the budget runs out.
- **Goes down in a `seekDeath` with little budget left:** held steps spend none of it, so the phase still ends `Achieved` on the respawn and the trail clears.
- **Goes down during recovery:** the bot waits, respawns and recovers again from the start, inside the same recovery budget.

## Player-facing output

**Telnet output:** none, no player-visible change. The changed surfaces are CLI reports and one YAML file.

**1. A sweep over ordinary deaths** (`playtest --scenario content/world/playtest/b1-grind.yaml --seeds 1-20`). *As-built, 2026-12-21:*

```
| A3 | 17/20 |
| A4 | 17/20 |
| A8 | 17/20 |

- `criterionNotAchieved:Bota:-:A8` ×3 (seeds 5, 11, 13): A8 not achieved: stuck at tick 238 in phase 3 (Hunt); 54 stuck event(s)
```

*Proposed, the acceptance sweep (counts illustrative):*

```
| A1 | 20/20 |
| A2 | 20/20 |
| A3 | 20/20 |
| A4 | 20/20 |
| A5 | 20/20 |
| A6 | 20/20 |
| A7 | 19/20 |
| A8 | 20/20 |
```

Binding: all eight criteria are graded; an unplanned death produces no `stuck` finding; at least 18 seeds pass all eight.

**2. A single run's verdicts.** Metric rows come before criterion rows, as today. *As-built, `hub-smoke` seed 1:*

```
| Bota | A2 | pass | tick 55: killed mob.east_fields.rat with kill XP and coin |
| Bota | A3 | — | not in scenario scope |
```

*Proposed, the acceptance run (values illustrative):*

```
| Bota | gameTimeToFirstImprovement | pass | 888 within ≤ 1800 |
| Bota | A3 | pass | first improvement at tick 444 |
| Bota | A7 | pass | band 3 loss rate above band 1; consider labels rise B1→B3 |
```

Binding: no criterion reads "not in scenario scope"; each of the nine limits has a verdict quoting its value and bound.

**3. A run with an unplanned death, phase spans in the JSON report** (proposed; indexes and ticks illustrative):

```
hunt    3 visit 1  T0B1  ticks 180–236  interrupted
recover 17 visit 0  —    ticks 237–322  achieved
hunt    3 visit 1  T0B1  ticks 323–371  achieved
```

Binding: the `recover` span has null tier and band; the interrupted phase appears as two spans with one `(index, visit)`, the earlier one `interrupted`.

**4. `hub-smoke` once limits exist.** Without P12, `coinToFirstUpgrade` would fail with "no data" in a scenario that buys nothing. *Proposed:* no verdict row and no finding for it.

Binding: `hub-smoke` has no `thresholdFailed` finding from a metric whose criterion it does not list.

**5. Load errors** (new, in the store's existing aggregated list; wording not binding):

```
bots[0].plan[1].steps[0]: 'north' needs expect: { movedTo: <room id> } because this bot has recoverFromDeath.
bots[0].plan[2]: a recover phase is generated by the walker and cannot be written in a plan.
```

Binding: each error names its plan location; all are reported together.

**6. Saved YAML** (`content/world/balance/standards.yaml`, whole file bar comments):

```yaml
playtestExpectations:
  global:
    gameTimeToFirstKill:        { max: 300 }
    gameTimeToFirstImprovement: { max: 1800 }
    killsToFirstImprovement:    { max: 10 }
    killsPerImprovement:        { max: 8 }
    coinToFirstUpgrade:         { max: 120 }
    recoveryTime:               { max: 300 }
    failedCommandRate:          { max: 0.05 }
  bands:
    - { tier: 0, band: 1, lossRate: { max: 0.25 } }
    - { tier: 0, band: 3, lossRate: { min: 0.3 } }
```

Binding: metrics and bounds.

## The scenario

`acceptance.yaml`: `criteria: [A1, A2, A3, A4, A5, A6, A7, A8]`, `stuckWindow: 90`, `maxTicks: 6000`, one bot `Bota` with `recoverFromDeath: true`. Every movement step declares `movedTo`. **Budgets are starting estimates; WP3 measures and pins them.**

| # | Phase | What | Budget (estimate) |
|---|---|---|---|
| 1 | `onboard` | `look`, `score`, `progress`, `inventory`, `help`, `help getting-started`; north, north, east, east to Brannock's Store; `list`; south, south, east to the Gate Pasture (14 steps) | 20 (default) |
| 2 | `walk` | north to `room.east_fields.northwest` | default |
| 3 | `repeat untilImprovement` | `hunt` rat ×1 (T0B1, 200) + `rest` (200) | 2500, as `b1-grind` |
| 4 | `collect` | `item.east_fields.old_bone` | 20 (default) |
| 5 | `repeat untilAffordable` leather vest | as 3 | 2500, as `b1-grind` |
| 6 | `walk` | south, west, north, north to the store | default |
| 7 | `sell`, `buy` | the bone; the vest with `wear: true` | default |
| 8 | `walk` | south, south, east ×4 to `room.east_fields.far_edge` | default |
| 9 | `rest` | Turf Ridge, the last Field room | 200 |
| 10 | `walk` | east, east to `room.greywood.west` | default |
| 11 | `hunt` | lynx ×1 (T0B2) | 400: about 7 fights, since a lost fight costs about 55 |
| 12 | `rest` | in `room.greywood.west`, after the fight | 200 |
| 13 | `walk` | east ×6 to `room.pale_ridge.goat_track` | default |
| 14 | `seekDeath` | hill bear (T0B3) | 1200, as `die-and-recover` |
| 15 | `rest` | in the square | 200 |
| 16 | `walk` | the `die-and-recover` way back to `room.east_fields.northwest` (8 steps) | default |
| 17 | `hunt` | rat ×1 (T0B1) | 200 |

- **Recovery budget (C# default): 200 steps, estimated.** Respawn restores 25% of each pool (`DeathOptions`), so 500 of 2000 HP. Resting restores about 20 HP a step ([world README](../../content/world/README.md)), which takes about 75 steps. `rest`, `stand` and the longest trail (18 rooms) bring it to about 95, and the budget doubles that.
- **Session size (estimate):** about 1,500 steps, or 50 minutes of game time. Each unplanned death adds about 100.
- **Seed:** start at 1. If seed 1 misses a criterion, pin the lowest seed in 1–20 that passes, and explain seed 1's miss.

## Events fired

None. No gameplay or harness event is added. Recovery and polls are recorded through the existing phase spans, step expectations and `PlaytestFact`s.

## Systems / handlers involved

| Piece | Change |
|---|---|
| `BotSpec` | **new field** `bool RecoverFromDeath { get; init; }`, YAML `recoverFromDeath`, default false. `--bots` copies keep it (`with`) |
| `WalkerPhaseKind.Recover`, `PhaseOutcome.Interrupted`, `StepExpectationKind.Poll` | **new members**, all harness-generated. `StepExpectation.ToString` prints `poll` (today any unknown kind prints `succeeded`) |
| `BotTrail` (`Policies/`, `internal`, pure) | **new.** `Record(WalkerStep)`: appends a step whose `movedTo` room is new, or truncates to just after the entry already holding that room. `TruncateTo(int count)`, `Clear()`, `IReadOnlyList<WalkerStep> Steps`. The starting room is never an entry, so a loop back through it isn't cut: the replay is longer but still correct |
| `BotObservedState` | **extended.** `int Respawns`; a respawn naming the bot wins over a `died` line in the same batch |
| `AcceptanceWalkerPolicy` run | **extended.** Down-hold, respawn interrupt, recovery, resume, poll marks; `rest` reads engaged/down from `BotObservedState` |
| `PlaytestScenarioStore` | **extended.** Parses the switch; the P6 refusals, in both `Load` and `Validate` |
| `PlaytestRunner.BotRun.Advance` | **fix**, two parts. (1) It takes an outcome out of `_outcomes` when it closes a span, so a resumed phase is not reported with its earlier `Interrupted`. (2) In `Track` and `Close`, after `Collect` and before `Advance`: an outcome whose `(index, visit)` has no open span, and whose latest closed span is `Interrupted`, replaces that span's outcome. Without (2), a phase that ends on resuming without a command would stay `interrupted` and lose its `budgetExhausted` finding |
| `PlaytestStuckDetector` | **extended.** `Recover` exempt by kind; `Respawned` updates `CurrentRoom` and is not progress |
| `PlaytestTraceRules`, `PlaytestMetricsSystem` | **extended.** `Poll` is always met; one rule for "a refused poll"; `failedCommandRate`; A7 |
| `PlaytestGrader` | **extended.** Limit scoping |
| `PlaytestFindingsBuilder` | **extended.** Skips `Poll` expectations before scanning facts, because polls can number in the thousands. An `expectationUnmet` takes its phase kind from the bot's non-container span at that tick, since `Recover`'s index is not in the plan |

Reused unchanged: `WalkerPlanCursor`, `PlaytestReportBuilder`, `PlaytestSweepRunner`, `PlaytestSweepAggregator`, `BalanceStandardsStore`, `PlaytestRecorder`. No new component, handler, command or archetype.

### Walker algorithm (binding on WP2)

In `Next`, with recovery on, in this order:

1. **Fold** observations into `BotObservedState`.
2. **New respawn** (`Respawns` rose)? `CurrentPhase` is still the phase the bot fell in, because step 3 never changes it.
   - *Planned*, when `CurrentPhase.Kind` is `SeekDeath`: clear the trail and carry on to step 5 with this step's views, so `Fight` ends `Achieved` as today.
   - *Unplanned, not already recovering*: if a leaf is open, report `PhaseEnd(leaf, visit, Interrupted)` once and keep the leaf. Discard the views and start recovery.
   - *During recovery* (always unplanned): discard the views and restart it. Reset its `PhaseState` and trail position; keep its spent budget and visit number; do not report the leaf again.
3. **Down?** Return a wait at once, leaving `CurrentPhase`, the open leaf and every budget untouched. This comes before any dispatch, goal check or new phase, so nothing can be typed while down. The views are dropped. It always ends, because bleeding runs every tick until the bot dies and respawns.
4. **Recovering?** Run the existing rest logic to 100% with recovery's own `PhaseState`, then issue the trail's steps in order, each with its `movedTo` expectation. Replayed steps are never passed to `BotTrail.Record`. The `Recover` phase uses one past the plan's highest pre-order index, counts visits from 0 and names the enclosing `repeat` as its container.
   - *Trail done:* end the recovery `Achieved` and fall through to step 5 in the same call.
   - *Budget spent:* end the recovery `BudgetExhausted`, end the open leaf (if any) `Respawned`, truncate the trail to the steps already replayed so it still matches where the bot stands, and fall through to step 5.
5. **Dispatch as today.** On resuming an interrupted leaf, first reset its fight-local state (engaged, down, wait, probe ordinals, resting, stood). Its kills, baselines, script position and spent decisions are kept. If no leaf is open, the cursor just continues.

**Budgets.** Each recovery decision counts against the recovery budget and the enclosing `repeat`, never the interrupted leaf. The `repeat` does not cut a recovery short: its budget is checked at the next ordinary decision, so it never leaves the bot halfway home. Repeated deaths stay bounded, because every new fight spends the leaf's remaining budget and the run has `maxTicks`.

**Stuck control.** If the runner ends the open leaf `Stuck` while the bot is down, the hold continues with no leaf open, and recovery then runs and hands over to the cursor. `Recover` is exempt, so the control never arrives during recovery; if `EndCurrentPhase` is called then, it does nothing.

**Accepted loss.** Facts in a batch that also reports the bot down reach `BotObservedState` but not the leaf. A one-on-one fight ends with one side falling, so a target kill cannot normally share that batch; at worst the bot kills one more.

With recovery off, steps 2–4 are skipped.

## Implementation plan — work packages

**Build order: WP1 → WP2 → WP3.** None are independent. WP1 and WP2 both edit `AcceptanceWalkerPolicy.cs`, `PlaytestScenario.cs` and `PlaytestScenarioStore.cs`. WP3 needs both.

### WP1 — Measuring and grading corrections (P11–P13)

- **Files:** `Core/Modules/Playtest/PlaytestScenario.cs` (`Poll`, and its `ToString` case), `Policies/AcceptanceWalkerPolicy.cs` (mark the probe `consider` in `Fight` and the `get` in `Collect`), `Systems/PlaytestTraceRules.cs`, `Systems/PlaytestMetricsSystem.cs`, `Systems/PlaytestGrader.cs`, `Systems/PlaytestFindingsBuilder.cs`, `Systems/PlaytestScenarioStore.cs` (refuse `poll` in `Validate`; `ToExpectation` already refuses it at parse); tests under `Hedron.Tests/Playtest/`.
- **Grader detail:** link a metric to a criterion at the right scope with the existing `LinksBandScope`. `deathsPerHour` is linked to A7 per band only, so a *global* `deathsPerHour` limit has no linked criterion and is always graded.
- **Existing tests that must change:** `PlaytestGraderTests` grades `failedCommandRate`, `coinEarned` and `lossRate[T0B2]` with an empty scope in three places. Pass the linked criterion instead.
- **Out of scope:** recovery, content, the standards file.
- **Exit:** the WP1 tests below pass, and `dotnet test Hedron.sln` is green, including both current goldens.

### WP2 — Recovery from unplanned deaths (P4–P10)

- **Depends on:** WP1.
- **Files:** `PlaytestScenario.cs`, `Policies/BotTrail.cs` (new), `Policies/BotObservedState.cs`, `Policies/AcceptanceWalkerPolicy.cs`, `Policies/PhaseOutcome.cs`, `PlaytestRunner.cs`, `Systems/PlaytestStuckDetector.cs`, `Systems/PlaytestFindingsBuilder.cs` (phase kind from the span), `Systems/PlaytestScenarioStore.cs`; tests under `Hedron.Tests/Playtest/`.
- **Recovery budget:** one C# constant in `AcceptanceWalkerPolicy.cs`, **200 steps**. It is an estimate that WP3 measures.
- **Movement step rule (P6):** a `do` whose first word is a non-empty prefix of a `Direction` name, ignoring case, is a movement step. That covers the full names and the one-letter aliases, and names no world content.
- **Out of scope:** committed scenarios, content, the general interruption framework, the other two walker-debt items (the `coin` currency id; `kills: N` counting every kill).
- **Command check (P5):** before editing, run `hub-smoke`, `b1-grind` and `die-and-recover` at seed 1 and keep their action logs outside the repo. After the change, the issued commands must be identical.
- **Exit:** the WP2 tests below pass, the command check shows no difference, and `dotnet test Hedron.sln` is green with no committed scenario edited.

### WP3 — Scenario, limits, golden, sign-off, docs (P1–P3, P14–P17)

- **Brief also needs:** the plan's **The scenario**, **Content tooling impact** and **Flows introduced or modified** sections, copied whole.
- **Depends on:** WP1 and WP2. The standards file must not land before WP1, or `hub-smoke` gains false `thresholdFailed` findings.
- **Files:** `content/world/playtest/acceptance.yaml` (new); `content/world/playtest/b1-grind.yaml` (`recoverFromDeath: true`, header comment); `content/world/balance/standards.yaml` (new, hand-written, never saved from the Standards page); `Hedron.Tests/Playtest/GameWorldAcceptanceGolden.cs` (new); `GameWorldB1GrindGolden.cs` (deleted); `GameWorldHubSmokeGolden.cs` and `CommittedScenarioTests.cs` (doc comments); a committed-standards test in `Hedron.Tests/World/`; `Core/Modules/Playtest/Policies/AcceptanceWalkerPolicy.cs` (the recovery budget constant only, if step 2 calls for it); the docs listed below.
- **Measure and pin, in this order:**
  1. Run the scenario at seed 1. Record steps, game time and each phase's steps used. Set every explicit budget to at least twice the measured use and replace the estimates.
  2. Run `--seeds 1-20`. Record the per-criterion counts and how many seeds pass all eight. Record the largest `Recover` span; if it is over 100 steps, raise the 200-step constant to twice it and repeat this sweep. Record `recoveryTime` for seeds with and without an unplanned death.
  3. Pin the seed by the rule in **The scenario**.
  4. Time the golden, cold and warm. The bound stays 7 s.
  5. Run the `b1-grind` sweep over seeds 1–20 and quote A8. Run `hub-smoke` and `die-and-recover` once each and confirm no `thresholdFailed` finding.
- **Stop condition:** fewer than 18 of 20 seeds passing all eight. The package reports the misses, and the **primary agent** takes them to the maintainer. Nobody loosens a limit, tunes content or drops a criterion.
- **Docs in this package:** [playtest run](../features/playtest/playtest-run.md) (schema field, phase table, outcomes, spans, `failedCommandRate`, A7, grading scope, the removed known limit), [Flow 34](../architecture/flows/flow-34-playtest-world.md), [testing Tier 7](../architecture/07-testing.md), [systems catalog](../reference/systems.md) (store, metrics, grader, detector, policy rows), [world README](../../content/world/README.md), [world content](../features/world/world-content.md) and [balance catalog](../design/balance.md) (the standards file now exists), and the `playtest-coverage`, `balance-tuning` and `add-tests` skills where they name the goldens. `playtest-coverage` also gains `recoverFromDeath` and the `interrupted` outcome.
- **Exit:** P14–P16 hold with the measurements recorded under **Deviations** or for the completed record, and `dotnet test Hedron.sln` is green.

**Primary agent, after WP3:** the full test run, then `sync-roadmap`. Beyond the usual close-out it marks Phase 5 complete, names the client-tier decision as next, ticks step 9 in the playtest program, closes B3-OQ3, removes the `rest` half of the walker-debt backlog item, and disintegrates the two finished Phase 5 plans ([program](phase-5-content-baseline-program.md), [content drops](phase-5-content-drops.md)) under INV-28. The [playtest program](playtest-automation-program.md) stays for PT-4 and PT-5.

## Content tooling impact

- **Scenario YAML:** one optional bot field, `recoverFromDeath`. Scenarios are hand-written until PT-5, the documented exception. `playtest --validate` checks the field's rules and probes every named id before a bot enters.
- **Standards file:** `content/world/balance/standards.yaml` appears for the first time. Its limits are visible and editable on the existing Standards page, but that page saves **every** standards value, so edit this file by hand until the [sparse-save backlog item](../roadmap/backlog.md#-sparse-save-for-the-balance-standards-file-surfaced-by-the-acceptance-golden) lands. The file's header comment and the world README both say so.
- **Inspecting recovery:** `recover` spans, `interrupted` outcomes and the replayed commands show in the JSON report and action log.
- No admin command, `TemplateRegistry` entry or world-format change.

## Cross-cutting surfaces stressed

| Surface | Class | Why |
|---|---|---|
| Playtest walker phases | Adequate | One generated phase kind and one interrupt; the cursor and spans already carry visits and containers |
| "Down" and "respawned" definitions (INV-19) | Adequate after this slice | `rest`'s duplicate copy folds into `BotObservedState` |
| Decision → expectation → trace path | Adequate | Carries the poll mark without a new channel |
| Standards store | Acknowledged debt | A page save pins every compiled default. Tracked in the [backlog](../roadmap/backlog.md#-sparse-save-for-the-balance-standards-file-surfaced-by-the-acceptance-golden). Safe here because the file is hand-written |
| General interruption framework (ambush, forced teleport) | Acknowledged debt | No mob starts a fight today, so nothing would use it. The interrupt covers every phase kind, and `BotTrail` is its own type, so a later framework can reuse both. `sync-roadmap` adds this line to the walker-debt backlog item |
| Persistence | Not engaged | No entity path, component or `SaveEntityAsync` call. Standards and scenarios are files |
| Bot perception (R4, INV-32) | Adequate | No output message changes. The walker reads the existing `respawned` line, and the Tier 5 policy guards cover the new `Policies/` type |
| Content-agnostic engine (INV-33) | Adequate | Routes stay in YAML; C# replays what the plan declared |
| Concurrency (INV-31) | Not engaged | A run stays confined to one writer; no shared state |
| Commands, output, event bus, broadcast, time, sessions, configuration, modules | Not engaged | No change |

## Flows introduced or modified

- [Flow 34 — Playtest run journey](../architecture/flows/flow-34-playtest-world.md) **(modified)**: step 11 gains the respawn check, the generated `Recover` phase and its stuck exemption; step 12 gains limit scoping and the poll rule; the mermaid loop gains the recovery branch.
- Flow 17 (kill and combat) and Flow 16 (heartbeat) **(unchanged)**: exercised only.

## Test plan / Verification

| Tier | Target | Asserts | Covers | WP |
|---|---|---|---|---|
| 1 | `PlaytestMetricsSystem` failed-command rate | a `Rejected` poll leaves numerator and denominator; a `ParseFailed` or `Refused` poll counts; an unmarked `Rejected` `consider` counts; only refused polls gives null | P11 | 1 |
| 1 | `AcceptanceWalkerPolicy` | hunt and seekDeath probes and `collect`'s `get` carry the mark; `kill`, `sell`, `buy` and scripted steps do not | P11 | 1 |
| 1 | `PlaytestFindingsBuilder` | a refused poll yields no `expectationUnmet` | P11 | 1 |
| 1 | `PlaytestGrader` | out of scope: no verdict; in scope with no value: fails; global `deathsPerHour` graded with A7 out of scope; band `lossRate` graded only with A7 in scope | P12 | 1 |
| 1 | `PlaytestMetricsSystem` A7 | passes with Band 2's rate below Band 1's; fails on equal Band 1 and 3 rates, a label drop at Band 2, a missing fight and a missing label | P13 | 1 |
| 1 | `PlaytestScenarioStore` | the switch parses, defaults to false and survives `ExpandBots`; a movement step without `movedTo` (`north`, `n`, `expect: moved`, inside a `repeat`) fails with the switch on and loads with it off; `recover` and `poll` refused in `Load` and `Validate`; errors aggregate | P4, P6 | 1, 2 |
| 1 | `BotTrail` | order kept; returning to a room cuts the loop; a loop through the starting room is kept and still replays correctly; truncate; clear; non-movement steps ignored | P4 | 2 |
| 1 | `BotObservedState` | `Respawns` counts the bot's own only; `respawned` then `died` in one batch leaves it up | P4, P9 | 2 |
| 1 | `AcceptanceWalkerPolicy` recovery | from a hunt: rest, stand, trail in order, then `consider`; kills and baselines kept; from a rest, a walk and inside a `repeat`; down in a hunt, rest, walk, goal check and recovery: only waits, `CurrentPhase` unchanged, no budget spent; a down and respawn in one batch; a second death restarts recovery, keeps its budget and visit, and reports `Interrupted` once; the replay does not alter the trail; the hunt's budget is not spent; the `repeat`'s is, but is enforced only after recovery; budget exhaustion ends `BudgetExhausted` + `Respawned` and truncates the trail; a stuck control while down still leads to recovery; `seekDeath` clears the trail and is not recovered | P4, P7–P9 | 2 |
| 1 | `AcceptanceWalkerPolicy`, switch off | `Hunt_ends_on_respawn_and_waits_while_down` still passes unchanged; a rest that starts mid-fight waits the fight out | P5 | 2 |
| 1 | `PlaytestStuckDetector` | `Recover` exempt; the clock restarts after it; `Respawned` moves the current room and is not progress | P7, P10 | 2 |
| 3 | `PlaytestRunner` over the fixture world | a bot hunting the brute with recovery on, `stuckWindow: 40`: dies, returns to the pit by its own route and considers the brute again; no stuck event; spans as in output sample 3; deaths and losses in band 3; the resumed span keeps its own final outcome | P4, P7, P9 | 2 |
| 3 | `PlaytestRunner` with a stub policy | a phase interrupted, then ended `BudgetExhausted` with no further command: its span reads `BudgetExhausted` and the `budgetExhausted` finding exists; an unmet replay step's finding names the `Recover` phase | P8 | 2 |
| 1 | Committed `acceptance.yaml` | loads; one bot, recovery on, `setup` empty, all eight criteria; the onboard commands of P2; only P1's five mob and item ids; a `rest` before the Greywood and Pale Ridge walks | P1–P3 | 3 |
| 1 | Committed standards file | loads with no error; the nine metrics and bounds; with expectations emptied, saves the same text as the compiled defaults; the expectations survive a save and reload | P14 | 3 |
| 7 | `GameWorldAcceptanceGolden` | `Completed`; A1–A8 all `Passed == true`; at most 7 s | P1–P3, P15 | 3 |
| 7 | `GameWorldHubSmokeGolden`, `CommittedScenarioTests` | unchanged assertions stay green with limits present | P5, P12, P15 | 3 |
| One-time | CLI sweep, seeds 1–20 | at least 18 pass all eight; misses explained | P16 | 3 |

- **`Binding:` lines:** 1 → the one-time sweep; 2 → the golden, plus the committed-standards test for the nine limits; 3 → the Tier 3 run; 4 → the grader scope test and WP3's `hub-smoke` run; 5 → the store tests; 6 → the committed-standards test.
- **Determinism:** no new seam. Existing byte-identity tests cover the new spans.
- **Skipped:** P17, which is docs only (the doc-drift gate and code review cover it); exact report and error prose; the rest-room and help-topic choices beyond A1 passing (a missing help topic still reports `Success`, so A1 cannot catch it); measured metric values, which move with tuning.
- **Bot check:** add or extend — new `acceptance.yaml` as a per-PR golden, `b1-grind` gains recovery and turns advisory, `hub-smoke` kept green — a loop criterion (A1–A8) must not regress, and the slice changes the walker and `playtestExpectations`.

## Design notes

**Recovery is one interrupt in the walker, not a behaviour of `hunt`.** Death can land in any phase, so the check sits in `Next`, after observations are folded and before the phase is dispatched. Rejected: a branch inside `Fight`, which would miss a bot that goes down as a fight spills into `rest`. That same case is why the walker holds while down (P9): today `rest` ends `Downed` at once, and the next phase would type commands at a helpless bot. One hold ahead of everything else, rather than one per phase kind, also covers goal checks and recovery itself, and leaves `CurrentPhase` saying where the bot fell.

**The way back is the bot's own trail.** Map knowledge stays in YAML, nothing asks the world for a path, and there is no second route to update when a room moves. It relies on the respawn being in the starting room, already a harness limit ([known limits](../features/playtest/playtest-run.md#known-limits)). A later world with other respawn points can start the trail elsewhere, because the `respawned` line already carries a room name.

**An interrupted phase is two spans.** The runner closes a span whenever the phase changes, so a resumed phase opens a second one with the same `(index, visit)`. Metrics read spans by tick range and sum them, so they stay correct. `Interrupted` says why the first one ended. The report schema stays at 2, since new phase kinds and outcomes are additive.

**`recoveryTime` now averages every respawn.** The 174 s seen came from the bear's planned death alone; unplanned recoveries now count too. The spec review estimated about 180 s for one, inside the 300 s limit. WP3 records it.

**Folding `rest`'s state can change commands in one corner.** Today a rest that starts mid-fight waits one step, types `rest`, is refused, and wrongly believes it is resting. After the fold it waits the fight out. No committed scenario reaches this, because their hunts end on a kill.

**A poll is declared by the policy, not guessed by the metric.** Only the walker knows it is asking "is it there yet?". Rejected: exempting `consider` by verb in the metrics, which would also hide a genuine refusal in an onboarding step. A refused poll leaves the total too, because thousands of waits in the denominator would hide real failures.

**A limit nobody links is still graded.** `xpPerHour` and global `deathsPerHour` have no criterion to scope them, and silently ignoring a stated limit would be worse. This slice states none.

**A7 compares the ends of the ladder.** One session has a dozen Band 1 fights but one or two in Band 2, so Band 2's rate is noise. The strict three-band rule would pass a healthy run an estimated 67–84% of the time; the revised rule with both band limits, about 99%. The labels carry the three-step gradient, because they are computed rather than sampled.

**Why recovery is needed at all.** Without it, the as-built Band 1 grind survives in 17 of 20 seeds and a fresh character beats the lynx 72.5% of the time, so about 0.62 of sessions would finish. A change that re-rolls the dice would need a new seed about 4 times in 10.

**Pace evidence for a later XP slice.** In live play the first improvement takes 15–22 minutes, at about 3 kills per improvement, against about 12 in the simulator, which counts kill XP only. The completed record keeps this beside WP3's measurements.

**Resolved decisions** *(maintainer, 2026-12-21; do not relitigate)*

1. **Unplanned deaths:** the bot walks back and resumes. Rejected: pinning a seed in which it never dies.
2. **First-improvement pace:** 30-minute maximum. Rejected: a 10-minute cap that would force a balance slice first; leaving it ungraded.
3. **Shape:** one full session, not a set of partial scenarios.
4. **Goldens:** acceptance replaces `b1-grind` per PR; `hub-smoke` stays. The 10 s budget is 3 s + 7 s.
5. **Grading corrections:** P11 and P12.
6. **Limits:** the nine in the table.
7. **Sign-off:** pinned seed plus 18 of 20 seeds. Later sweeps are advisory.
8. **Closing:** this slice marks Phase 5 complete; the client-tier decision is separate work.
9. **A7 compares Band 3 with Band 1** on loss rate and keeps the labels rising. Rejected: the strict three-band rule; labels only.
10. **The bot retraces its own route.** Rejected: a return route written per hunt.

**Defaults** *(advisor and planner calls; cheap to veto before WP1)*

| Item | Default |
|---|---|
| Recovery switch | per bot, `recoverFromDeath`, off unless stated |
| Poll scope | also covers `get` retries and probes past a protected mob |
| Refused polls | left out of the total as well as the failed count |
| Help topic | `getting-started`: the general newcomer article, and it lists the commands this session uses |
| Rest rooms | Turf Ridge (`room.east_fields.far_edge`) before Greywood; Sapling Thicket (`room.greywood.west`), where the lynx fight ends, before Pale Ridge |
| Recovery budget | one C# constant (200, estimated), not a YAML field |
| Recovery that runs out | the interrupted phase ends `Respawned` rather than resuming in the wrong room |
| Way back after the bear | the 8-step `die-and-recover` route, so `recoveryTime` stays comparable with the sweeps |

## Related

- [Phase 5 program](phase-5-content-baseline-program.md) R25–R29 and [playtest program](playtest-automation-program.md) R14: the contract. Both say "dev-world", now the game world.
- [Playtest run](../features/playtest/playtest-run.md): the walker, detector, grader and sweeps this extends.
- [Content drops](phase-5-content-drops.md): B3-OQ3 (`consider` probes and `failedCommandRate`) is resolved by P11.
- [B3 record](../roadmap/completed/phase-5-content-drop-b3.md): the cold run in which the `b1-grind` golden took 5.5 s against its 3 s share, the reason for 7 s here.
- `GameWorldFixtureTests` guards the "no unreachable rooms" half of A8.

## Deviations

- WP1: a fourth existing test (`PlaytestFindingsBuilderTests`, `coinEarned` with an empty scope) also moved to an in-scope criterion.
- WP2: `Core.csproj` gained `InternalsVisibleTo Hedron.Tests`, so `BotTrail` stays `internal` and still has its Tier 1 test.
- WP2: in the runner, a recovery that issues no command leaves the phase's span running and drops the pending `Interrupted`.
- WP2: a `seekDeath` respawn that arrives after the runner ended that phase `Stuck` discards the batch, so the next phase does not read the `respawned` line.
- WP2: the trail records a move when it is typed, and replay does not wait out a fight. A refused move would leave the trail out of step; nothing in the committed scenarios refuses one.
- WP3: A7 failed on 20 of 20 seeds on the old curve. The maintainer approved an interim progression change (2026-12-21), landed separately in dmbyer/Hedron#198 (`PowerPerImprovement` 5, `ThresholdIncrement` 150). A7 and the nine limits are unchanged.
- WP3: the "seen" values and the survival estimate in this plan predate that change. Grinding now takes a median 5.5 kills per improvement, and the pace note's live-against-sim comparison was not like for like (the sim counts only the first Body improvement and omits damage-taken XP).
