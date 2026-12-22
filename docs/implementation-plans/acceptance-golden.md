# Acceptance golden (Phase 5 slice 9)

- **Status:** planned (requirements + architecture brief, awaiting `/new-plan`)
- **Review path:** full (the walker, metric and grading changes are production C#)
- **Actors:** System (acceptance bot, CI), Administrator (the maintainer stating limits and reading reports), Player (simulated)
- **Module:** `Core/Modules/Playtest/` · feature: [`features/playtest/`](../features/playtest/playtest.md)

**Description.** One scripted bot plays one continuous session on the game world as a brand-new character and proves all eight functional-MVP criteria (A1–A8). The run is graded on every PR against limits the maintainer has signed off. To make that proof robust rather than one lucky seed, the bot recovers from deaths it did not plan, as a player would. Passing it closes Phase 5 and the MVP half of the [playtest program](playtest-automation-program.md).

## Requirements

*(In-flight, from the `requirements-detailing` intake of 2026-12-21. The planner absorbs this section, then deletes it.)*

### User stories

- *As the maintainer*, I want one bot session to prove the whole new-player loop, so I know a stranger can play without my walking it by hand.
- *As CI*, I want that session graded on every PR, so a change that breaks the loop fails and a change that only moves a number within its limit does not.
- *As the maintainer*, I want the pacing and danger limits stated in the world's own standards file, so the bot grades against my intent rather than numbers in a test.
- *As a (simulated) player*, when I lose a fight I did not expect to lose, I want to wake in the square, recover, walk back and carry on, so one bad fight does not end my session.

**Main scenario.** Bota is created and lands in Faen's Square. She looks around, reads her score, progress, inventory and help, looks over the store's wares and walks out through the East Gate. In the Fallen Fence she considers and kills field rats, resting between fights, until a track improves. She picks up the old bone, earns enough for the leather vest, walks back, sells the bone, and buys and wears the vest. She walks to Greywood and kills a lynx, rests, then climbs to Pale Ridge, where a hill bear kills her. She wakes in the square, rests, walks back to the fields and kills another rat.

### Scope

**In:**
- the acceptance scenario and its per-PR golden;
- the bot's recovery from unplanned deaths;
- the failed-command and limit-scoping corrections (R9, R10);
- the signed-off limits in the world's standards file;
- the sign-off sweep;
- closing Phase 5 in the roadmap.

**Out:**
- content or balance changes made to get a pass;
- persona players (PT-4) and the playtest editor page (PT-5);
- XP-curve changes: this slice supplies pace evidence only;
- the client-tier (Blazor or React) decision, which follows as its own work.

### Behavioral requirements

**The session**
- **R1.** One committed scenario in `content/world/playtest/` plays A1–A8 with one bot, one fresh character and no admin setup, in one continuous session.
- **R2.** The route follows the main scenario above, in that order. It uses only mobs and items already in the world: field rat, old bone, leather vest, a Greywood lynx and the Pale Ridge hill bear.
- **R3.** The onboarding phase issues `look`, `score`, `progress`, `inventory`, `help`, one `help <topic>` and `list`, and traverses the onboarding rooms to the Gate Pasture. No command in that phase may fail (A1).
- **R4.** The bot rests between fights and before entering a harder band.

**Unplanned death**
- **R5.** When the bot dies in a fight that is not a `seekDeath`, it recovers in the starting room, returns to where it was hunting and resumes the unfinished goal. It does this with player commands only. The way back is the route its own scenario steps already walked, so the content knowledge stays in the scenario, not in C# (INV-33). A scenario switches this on; without the switch a `hunt` ends on respawn, as today.
- **R6.** An unplanned death still counts in deaths, deaths per hour and that band's loss rate. The recovery itself is not a stuck state.
- **R7.** Repeated deaths are bounded by the existing step budgets. When a budget runs out, the phase ends `BudgetExhausted`, and the unmet criteria fail in the normal way.
- **R8.** Genuine stalls are still reported: a bot making no progress for `stuckWindow` steps outside recovery, resting or waiting fails A8 as today.

**Measuring and grading**
- **R9.** A `consider` refused because the hunted mob is absent (not yet respawned) counts as waiting, not as a failed command. The same holds for the walker's other polls: a `consider` that skips past a protected mob, and a `get` retried while a found item respawns. Every other rejected command still counts. The action log still records the refusal.
- **R10.** A limit is graded only when the scenario has in scope the criterion that metric is linked to. Otherwise the metric is reported without a verdict or a `thresholdFailed` finding. Within scope, a missing value against a limit still fails.
- **R11.** *(Revised at `/advise`.)* A7 requires a fight and a `consider` label in each of Bands 1–3; Band 3's loss rate above Band 1's; and highest labels that never drop from Band 1 to Band 3, with Band 3's above Band 1's. Band 2's loss rate is not compared.
- **R12.** The limits below are committed in `content/world/balance/standards.yaml` under `playtestExpectations`. The committed file states nothing else, so oracle, audit, `consider` and simulator behaviour stay exactly as with the compiled defaults.

**Golden and sign-off**
- **R13.** The acceptance run is a per-PR golden. It asserts that the run completed and that each of A1–A8 passed, never a metric value.
- **R14.** It replaces the `b1-grind` golden. `hub-smoke` stays per-PR. `b1-grind` and `die-and-recover` stay committed and advisory. The shared 10-second budget becomes 3 s (`hub-smoke`) + 7 s (acceptance).
- **R15.** Sign-off needs the pinned seed passing **and** a one-time `--seeds 1-20` sweep in which at least 18 seeds pass all eight criteria, with every miss explained in the completed record. Later sweeps are advisory.
- **R16.** On ship, the roadmap marks Phase 5 complete and names the client-tier decision as next. The world README's band targets point at the standards file for each number it now owns, instead of repeating it.

### Signed-off limits

Times are game time. "Seen" is as-built, from the 20-seed sweeps of 2026-12-21.

| Metric | Criterion | Seen | Limit |
|---|---|---|---|
| `gameTimeToFirstKill` | A2 | 84–116 s when the rat is hunted first | max 300 s |
| `gameTimeToFirstImprovement` | A3 | 888–1324 s | max 1800 s |
| `killsToFirstImprovement` | A3 | 4–5 | max 10 |
| `killsPerImprovement` | A3 | 2.75–3.33 | max 8 |
| `coinToFirstUpgrade` | A4 | 50–54 | max 120 (the Band 1 price target) |
| `recoveryTime` | A6 | 174 s | max 300 s |
| `failedCommandRate` | A1 | 0–0.015 in the clean runs sampled | max 0.05, after R9 |
| Band (0,1) `lossRate` | A7 | median 0 | max 0.25 |
| Band (0,3) `lossRate` | A7 | 0.5–1 | min 0.3 |

Reported, not graded: Band 2 loss rate, deaths per hour, XP per hour. One session has too few fights to judge them.

### Edge cases & failure behavior

- **Dies to the lynx:** recovers and returns to Greywood (R5). The death counts toward Band 2's loss rate.
- **Beats the bear:** `seekDeath` keeps fighting until it dies, as today. Two wins before the death give a loss rate of 0.33, still above the 0.3 minimum.
- **Dies again on the way back or while recovering:** recovery starts over, within the budget (R7).
- **Target mob not yet respawned:** the bot waits; neither stuck nor a failed command (R9).
- **Old bone not on the ground:** the bot waits for its respawn within the phase budget; A5 fails if the budget runs out.
- **A limit's metric has no data in a scenario that never exercises it:** not graded (R10).
- **The golden goes red later:** the [`playtest-coverage`](../../.claude/skills/playtest-coverage/SKILL.md) skill's steps apply. Content is never tuned to turn it green.

### Sample output

**1. A sweep over ordinary deaths** (`playtest --scenario content/world/playtest/b1-grind.yaml --seeds 1-20`).

*As-built, CLI run 2026-12-21:*

```
| A3 | 17/20 |
| A4 | 17/20 |
| A8 | 17/20 |

- `criterionNotAchieved:Bota:-:A8` ×3 (seeds 5, 11, 13): A8 not achieved: stuck at tick 238 in phase 3 (Hunt); 54 stuck event(s)
```

In all three seeds the bot lost a rat fight, respawned in the square and hunted rats there. Seed 5 ended with 2,431 of 2,451 commands being refused `consider`s.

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

**2. A single run's verdicts.**

*As-built, `hub-smoke` seed 1:*

```
| Bota | A2 | pass | tick 55: killed mob.east_fields.rat with kill XP and coin |
| Bota | A3 | — | not in scenario scope |
```

*Proposed, the acceptance run (values illustrative):*

```
| Bota | A3 | pass | first improvement at tick 444 |
| Bota | gameTimeToFirstImprovement | pass | 888 within max 1800 |
| Bota | A7 | pass | band 3 loss rate above band 1; consider labels rise B1→B3 |
```

Binding: no criterion reads "not in scenario scope"; every limit in the table has a verdict quoting its value and bound.

**3. `hub-smoke` once limits exist.** As documented today, a metric with no data fails its limit, so `coinToFirstUpgrade` would fail in a scenario that buys nothing. *Proposed:* no verdict row and no finding for it.

Binding: `hub-smoke` has no `thresholdFailed` finding from a metric whose criterion it does not list.

**4. Saved YAML** (`content/world/balance/standards.yaml`; excerpt, and the store may add its own header fields):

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

**Telnet output:** no player-visible change.

### Worked numbers

**Why the bot must recover (R5).** Without recovery, one lost fight ends the plan:

| Leg | Chance it survives | Source |
|---|---|---|
| Band 1 grind | 17/20 = 0.85 | as-built sweep |
| Greywood lynx | 0.725 | [world README](../../content/world/README.md), fresh character in the sim |
| Whole session | **about 0.62** | product |

So a change that re-rolls the dice would force a new seed roughly 4 times in 10. The vest and one improvement raise the lynx odds somewhat; that effect was not measured.

**Session size (estimate).** `b1-grind` is 1,143 steps at seed 1 and `die-and-recover` is 186. With a lynx fight and rest at about 150, the session is about 1,500 steps, or 50 minutes of game time. At the recorded 0.5 s for 1,143 steps, that is about 0.7 s of real time on the maintainer's machine. The planner measures it.

### Content & authoring needs

- The scenario is hand-written YAML, the documented exception until PT-5. Whatever it uses to describe the way back must be validated at load like the rest of the plan, with every named id probed before the bot enters.
- The limits are editable on the existing Standards page, but its save writes **every** standards value, not only the limits (see Design notes). Commit the file hand-authored.
- Living docs to update: [playtest run](../features/playtest/playtest-run.md), [testing Tier 7](../architecture/07-testing.md), the world README and the `playtest-coverage` skill.

### Grounding notes

- **Contract:** [Phase 5 program](phase-5-content-baseline-program.md) R25–R29 and the [playtest program](playtest-automation-program.md) R14. Both say "dev-world", which is now the game world.
- **Builds on:** the walker, stuck detector, grader, findings and sweeps in [playtest run](../features/playtest/playtest-run.md).
- **Supersedes in part:** the ["known limit"](../features/playtest/playtest-run.md#acceptance-walker) that a `hunt` ends on respawn with no route back, and the documented `failedCommandRate` definition that counts all `Rejected` refusals.
- **Resolves:** B3-OQ3 in the [content-drops plan](phase-5-content-drops.md) (`consider` probes and `failedCommandRate`) through R9.
- **Already covered elsewhere:** A8's "no unreachable rooms" half is guarded by `GameWorldFixtureTests`.
- **Timing risk:** the `b1-grind` golden once took 5.5 s against its 3 s share on a cold run ([B3 record](../roadmap/completed/phase-5-content-drop-b3.md)). R14's 7 s share leaves room.
- **XP-curve evidence:** first improvement at 15–22 minutes and about 3 kills per improvement in live play, against about 12 in the kill-XP-only sim.

### Resolved decisions

*(Confirmed by the maintainer, 2026-12-21. Do not relitigate.)*

1. **Unplanned deaths:** the bot walks back and resumes. Rejected: pinning a seed in which it never dies, which would have kept the slice on the light path.
2. **First-improvement pace:** 30-minute maximum. Rejected: a 10-minute cap that would force a balance slice first; leaving it ungraded.
3. **Shape:** one full session, not a set of partial scenarios.
4. **Goldens:** acceptance replaces `b1-grind` per PR; `hub-smoke` stays.
5. **Grading corrections:** R9 and R10. A7's rule was first kept unchanged, then revised at `/advise` on new evidence (see the brief's resolved decisions).
6. **Limits:** the nine in the table.
7. **Sign-off:** pinned seed plus 18 of 20 seeds.
8. **Closing:** this slice marks Phase 5 complete; the client-tier decision is separate work.

## Design notes

**Recovery is one interrupt in the walker, not a behaviour of `hunt`.** Death can land in any phase, so the check sits in the walker's `Next`, after observations are folded and before the current phase is dispatched. `BotObservedState` already folds `respawned`, so "the bot died and is back" keeps one definition (INV-19). Only `seekDeath` claims a respawn as its own success. Rejected: a branch inside `Fight`, which would miss a bot that goes down as a fight spills into `rest`.

**The way back is the bot's own trail.** The walker keeps the ordered movement steps it has issued since it last stood in the starting room, keyed by each step's `movedTo` room. Returning to a room already on the trail cuts the loop. After an unplanned respawn it replays that trail.
- The map knowledge stays in YAML, and nothing asks the world for a path (R4, INV-33).
- There is no second route to update when a room moves. Rejected: a hand-written return route per hunt.
- It relies on two things: respawn is in the starting room (already a harness limit, see [known limits](../features/playtest/playtest-run.md#known-limits)), and movement steps declare `movedTo`. The second is checked at load when recovery is on.
- A planned respawn (`seekDeath`) clears the trail, because the plan's next `walk` starts from the square.

**Recovery is its own phase kind.** A generated `Recover` phase rests to full, then replays the trail. Its span carries no tier or band, so walking back never dilutes a band's dwell time, and the death stays in the hunt where it happened (R6). It is exempt from stuck judging by kind and bounded by its own budget, the rule `rest` and `wait` already follow. Walking back visits only known rooms, so without the exemption a long rest and walk would read as no progress.

**The interrupted phase resumes; it does not restart.** Its goal baselines and spent budget carry over, and an enclosing `repeat` keeps its frame. Recovery steps spend the `repeat`'s budget but not the interrupted hunt's: a 200-step hunt could not absorb a 100-step rest. Repeated deaths stay bounded, because every new fight spends the hunt's remaining budget and the run has `maxTicks`.

**A poll is declared by the policy, not guessed by the metric.** Only the walker knows it is asking "is it there yet?". It marks those commands with a "either answer is fine" step expectation, and the metric honours the mark. The existing decision → expectation → trace path carries it, so the metric needs no list of verbs or refusal kinds. Rejected: exempting `consider` by verb in the metrics, which would also hide a genuine refusal in an onboarding step. The mark is harness-only: scenario YAML cannot use it to excuse a step.

**Scope decides what is graded, in the grader.** `LinkedMetrics` already maps criteria to metrics, so R10 filters on it there. Findings derive from verdicts and follow without their own rule. A stated limit on a metric that no criterion links (`xpPerHour`, global `deathsPerHour`) is graded in every scenario, as today: no criterion can scope it, and silently ignoring a stated limit would be worse. This slice states none.

**A7 compares the ends of the ladder, not each rung.** One session has a dozen Band 1 fights but only one or two in Band 2, so Band 2's rate is noise.

| Rule | Chance a healthy run passes (estimate) |
|---|---|
| Loss rate rises across all three bands (as built) | 67–84% |
| Band 3 above Band 1, with both band limits | about 99% |

The spread comes from the rat win rate used: 96% in the simulator, nearer 98.5% per fight in the bot sweep. The labels carry the three-step gradient, because they are computed rather than sampled.

**A partial standards file is safe to read and unsafe to re-save.** `BalanceStandardsStore` fills every omitted section from the compiled defaults, so a file holding only `playtestExpectations` changes nothing else (R12 holds). Saving from the Standards page writes the full document, which pins today's weights and ladder in the file. A later calibration adopted into the compiled defaults would then be ignored by the game world. Deferred to the [backlog](../roadmap/backlog.md#-sparse-save-for-the-balance-standards-file-surfaced-by-the-acceptance-golden).

## Architecture brief

*(In-flight; the planner folds this into Design notes.)*

**Placement.** Everything lives in `Core/Modules/Playtest/` plus content, tests and docs. No component, gameplay event, handler, command or persistence change, and no spine: this is harness, not gameplay.

| Seam | Home | Shape |
|---|---|---|
| Recovery switch | bot spec in the scenario; `PlaytestScenarioStore` validates it | new optional field, default off |
| Death interrupt, resume | `AcceptanceWalkerPolicy` run | private to the policy |
| Trail (loop-cut route) | `Policies/`, a small pure type | testable at Tier 1 without a world |
| `Recover` phase kind | `WalkerPhaseKind`; exempted in `PlaytestStuckDetector` | generated only; refused in YAML |
| Poll mark | `StepExpectationKind`; read by `PlaytestTraceRules` and `PlaytestMetricsSystem` | harness-only; refused in YAML |
| Limit scoping | `PlaytestGrader` | filter on `LinkedMetrics` |
| A7 rule | `PlaytestMetricsSystem` | rule change |

**Family and breadth.**
- **Build now:** the interrupt covers every phase kind, since general is no more code than hunt-only.
- **Shape for later:** the trail is its own type, so a world with other respawn points can start it elsewhere. That needs a way for the bot to know where it woke; the `respawned` line already carries a room name.
- **Defer:** a general "interruption" framework (ambush, forced teleport). No mob starts a fight today.

**Observers.** Metrics, findings and the report read the new span kind and mark through the existing trace. PT-4's analyst will see recovery as `recover` spans. Unplanned deaths are not findings; they show in deaths and loss rate.

**Ordering.** Within one step: fold observations → check for an unplanned respawn → dispatch the phase. Observations already in flight belong to the interrupted phase and are discarded, as `EndCurrentPhase` does now.

**Invariants in tension.**
- INV-33 and the R4 bot-perception rule: no route or blueprint id in C#, and no world read in the policy. The Tier 5 policy guard already checks the second.
- INV-19: one definition of "down" and "respawned". `rest` still tracks its own copy, which is [acknowledged walker debt](../roadmap/backlog.md#-playtest-walker-debt-acknowledged-at-pt-3). This slice touches that code, so fold it in.
- INV-25: Tier 1 tests for the trail, interrupt, stuck exemption, poll mark, grader scope and A7; Tier 3 for a scripted death and return; Tier 7 for the golden.
- INV-17 and INV-20: [Flow 34](../architecture/flows/flow-34-playtest-world.md) and the `playtest-coverage` skill change in the same PR.
- INV-31: not engaged. A run stays confined to one writer.

**Compatibility.** With recovery off, a scenario must issue exactly the commands it does today. `hub-smoke` leaves it off. `b1-grind` turns it on, so its advisory sweep stops reporting ordinary deaths as stuck.

**Resolved decisions** *(maintainer, 2026-12-21; do not relitigate)*
1. **A7 compares Band 3 with Band 1** on loss rate and keeps the labels rising. This replaces "unchanged" in the requirements. Rejected: the strict three-band rule; labels only.
2. **The bot retraces its own route.** Rejected: a return route written per hunt.

**Advisor calls** *(cheap to veto at planning)*
- Recovery is opt-in per bot, default off.
- The poll mark also covers `get` retries and probes past a protected mob (R9).
- Limits on metrics no criterion links are always graded.
- The report schema stays at 2: a new phase kind is additive.

## Open questions

- **Exact help topic, step budgets, recovery budget and pinned seed (planner, measure).** The lynx's room is settled: `room.greywood.west` is on the existing eastward route and holds one lynx.
- **Which of the walk's rooms to rest in before Greywood and Pale Ridge (planner).** R4 needs a rest before each harder band.
- **Whether the sign-off sweep meets 18 of 20 (build session, measure).** If it does not, report the misses to the maintainer. Do not loosen a limit or tune content.
