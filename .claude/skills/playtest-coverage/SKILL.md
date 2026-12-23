---
name: playtest-coverage
description: Use when deciding whether a slice needs a bot check (playtest), or when adding, extending, re-pinning, running or reading a committed playtest scenario — a content drop or new band, a change to something a scenario walks (route rooms, exits, target mob/item ids or keywords, shop stock, the start room), a new-player-loop mechanic change, a playtestExpectations edit, or a maintainer request. Covers the bot-check levels, scenario YAML, the playtest CLI, reading verdicts, re-pinning the Tier 7 golden, and the agent autonomy rule. Invoke when writing a plan's Test plan "Bot check" line or when the hub-smoke golden goes red.
---

# Playtest coverage

Bot checks test a **player's path through the real game world**: scripted bots enter, act through the real command pipeline, and are graded against designer-stated expectations. They sit beside the test tiers and never replace them. This skill is the *how-to*. **When** a change gets a check, and at which level, is the [bot-check rubric](../../../docs/architecture/07-testing.md#bot-checks--when-a-change-gets-a-playtest) (cited by INV-25). Read it live; this skill carries no copy.

**Restraint first.** Most slices answer `Bot check: none — <reason>`. A check earns its place only when it is valuable, necessary or requested. Don't add a scenario to look thorough, and don't promote a scenario to a per-PR golden unless a loop criterion (A1–A8) must not regress.

## 1. Decide the level

Read the rubric's trigger table against the slice, then write one line in the plan's **Test plan**:

```
- Bot check: none — admin verb only; no scenario walks it.
- Bot check: keep green — renames mob.east_fields.rat's first keyword; hub-smoke's hunt re-pinned.
- Bot check: run and read — combat death changes; run hub-smoke, quote verdicts in the PR.
- Bot check: add or extend — B3 drop; new b3 scenario + band (0,3) expectations; advisory sweep.
```

To see what a committed scenario walks, read it: `content/world/playtest/*.yaml`. Its route steps name room ids, and its `hunt`/`collect`/`sell`/`buy` phases name mob and item ids. The walker targets a mob by its template's **first keyword** and matches it by its name.

## 2. Author or extend a scenario

- **Where:** `content/world/playtest/<name>.yaml`, beside the world. The content loader never reads `playtest/` as templates.
- **Schema, phases, `expect` forms and the walker's reactions:** [playtest run](../../../docs/features/playtest/playtest-run.md#scenario-schema). Don't restate them in the plan; name the phases you add.
- **Shape rules:**
  - **One scenario per path you care about.** Extend hub-smoke only while it stays inside its bound. The playtest goldens share one 10 s budget (each asserts its own bound, and the bounds sum to ≤ 10 s), so a new golden needs its measured time to fit the remainder; otherwise it stays advisory. A new band's walk is its own scenario.
  - **Endurance uses the generic phases.** `rest` (to an `untilHp` percent), and `repeat` over child `phases:` until a goal (`untilImprovement`, `untilCoin`, `untilAffordable`) express a grind in YAML; see `b1-grind.yaml` (and `acceptance.yaml` for a whole session). A `repeat` needs an explicit `maxTicks`. Include `A8` in `criteria:` whenever a scenario is long enough to stall; set `stuckWindow:` only if 90 steps is wrong for it.
  - **A long session that can die needs `recoverFromDeath: true`** on the bot: after a death that was not a `seekDeath`'s own it rests, retraces its route and resumes ([recovery](../../../docs/features/playtest/playtest-run.md#recovery-from-a-death)). Every movement step must then declare `movedTo`.
  - **`criteria:` lists only what this scenario is meant to prove.** Everything else reports "not in scenario scope", which is correct, not a gap.
  - **Content knowledge lives in YAML, not C#.** If the walker can't express the path, the fix is a generic phase (a harness change, tested on the final report and that a repeat run matches), never a world-specific branch in the policy (INV-33).
  - **Setup uses admin verbs only** (`setup:` lines), never ad-hoc state.
- **Expectations** are graded only when a criterion linking the metric at that scope is in `criteria:`. Thresholds go in the world's `playtestExpectations` (the [Standards source](../../../docs/features/playtest/playtest-run.md#standards-source)), edited by hand in `content/world/balance/standards.yaml` (the Standards page saves every value, which would pin the compiled defaults there). A metric with no threshold is reported, not graded. Don't invent thresholds to make a verdict appear; the maintainer states them as each band lands.

## 3. Run and read

```powershell
dotnet run --project Server -- playtest --scenario content/world/playtest/hub-smoke.yaml
```

- `--seed N` overrides the scenario seed. The same scenario, seed and content give a byte-identical report.
- Reports go to `data/playtest/reports/` (gitignored) as `.json`, `.summary.md` and `.findings.json`, and the console prints the summary. The findings file lists what the run surfaced (stuck bots, unmet steps, criteria not achieved, exhausted phases…) with a stable id, the command where it surfaced and a replay line.
- **Sweeps:** `--seeds A-B` runs one world per seed (`--parallel N` bounds how many at once, default `min(processors, 4)`), and `--bots N` runs N copies of each bot in the same world to see contention. A sweep writes a directory of per-seed reports, summaries and findings plus `sweep.json` and `sweep.summary.md` (criteria achieved counts, metric min/median/max, threshold pass counts, deduplicated findings with the seeds they hit). It is advisory: exit `0` whatever the verdicts, `1` only if every run failed. Read the sweep summary first, then open the per-seed report of a seed named in a finding and use its replay line.
- Exit `2` means missing or wrong-kind content or invalid standards; the message lists every miss.
- **Read in this order:** run status (`completed` or `budgetExhausted`) → criterion verdicts (A8 failing means a `stuckEvents[]` entry: its phase, last-progress tick, room and last five commands) → each phase span's `outcome` (`Stuck`, `BudgetExhausted`, `Refused`, `GoalUnobservable`, `Respawned` say why a phase ended; `Interrupted` marks a phase an unplanned death cut into, followed by a `recover` span) → per-bot warnings and unmet step expectations → the action log around the failing tick (`(tick, verb, args, outcome)`) → metrics, which are descriptive unless a threshold grades them.
- **In the PR**, quote the scenario, seed, status and verdicts, and name anything surprising, with the tick. Don't paste whole reports.

## 4. When the golden goes red

`GameWorldHubSmokeGolden` and `GameWorldAcceptanceGolden` (Tier 7, [07-testing.md](../../../docs/architecture/07-testing.md#tier-7--playtest-golden)) assert verdicts only.

1. Run the scenario through the CLI and find the failing phase in the action log.
2. **Find the cause first.** Did a change break the new-player path (a real regression: fix the code or content), or did it legitimately move what the scenario walks (a renamed keyword, a moved exit, a re-routed hub)?
3. Only in the second case, **re-pin the scenario**: route steps, ids, seed. Do it in the same PR, and say why in the PR. A maintainer-approved balance change that alters how a run unfolds (a bot now dies, say) may also move the seed: sweep the scenario before and after, and quote both counts in the PR.
4. **Never** tune content or balance to turn a verdict green, and never loosen `criteria:` to drop a failing criterion.

## Autonomy

Agents may launch playtest runs and the sweeps they need, and report. Every tuning, content or code change a finding implies is decided by the maintainer ([Agent autonomy](../../../docs/design/balance.md#agent-autonomy)). A re-pin under step 4 is part of the slice the maintainer asked for. A finding outside that slice is reported, not acted on.

## Not yet (extends with the program)

- **PT-4:** persona agents, calibration and the analyst's findings ledger.

Each slice that ships one of these updates this skill in the same PR (INV-20). Program plan: [playtest automation](../../../docs/implementation-plans/playtest-automation-program.md).

## Related

- **add-tests** — C# tests at every tier, including the playtest-world harness and the Tier 7 golden's mechanics.
- **balance-tuning** — when a balance change calls for a run and read.
- **write-world-prose** — keyword edits can move what a scenario walks.
