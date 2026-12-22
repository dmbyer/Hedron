# Acceptance golden — Phase 5 slice 9 (completed)

> Implemented on branch `claude/acceptance-golden-impl-31e844`, 2026-12-21. Living docs: [playtest run](../../features/playtest/playtest-run.md) · [Flow 34](../../architecture/flows/flow-34-playtest-world.md) · [testing, Tier 7](../../architecture/07-testing.md).

## Outcome

One scripted bot plays one continuous session on the game world as a new character and proves the eight functional-MVP criteria (A1–A8) on every PR, against limits the maintainer signed off. A death the plan did not intend is recovered from as a player would: rest, then retrace the way. This closes Phase 5 and the scripted-bot half of the [playtest program](../../implementation-plans/playtest-automation-program.md).

## Behavior digest

- One bot, one fresh character, no setup: onboard, grind field rats until a track improves, pick up the old bone, earn and wear the leather vest, kill a Greywood lynx, die to a Pale Ridge hill bear, respawn, rest and kill another rat.
- With `recoverFromDeath`, a respawn that is not a `seekDeath`'s own starts a generated `recover` phase; the interrupted phase resumes with its progress kept. A downed bot issues nothing. Off, behaviour is unchanged.
- A refused walker poll is waiting, not a failed command. A stated limit is graded only when a criterion linked to it is in scope. A7 compares Band 3's loss rate with Band 1's and needs the `consider` labels to rise.
- `content/world/balance/standards.yaml` states nine limits and nothing else.

## Shipped pieces

| Surface | Location |
|---|---|
| Recovery interrupt, poll marks | `Core/Modules/Playtest/Policies/AcceptanceWalkerPolicy.cs`, `BotTrail.cs`, `BotObservedState.cs` |
| `recoverFromDeath`, `recover` phase, `interrupted` outcome | `Core/Modules/Playtest/PlaytestScenario.cs`, `PlaytestRunner.cs`, `Policies/PhaseOutcome.cs` |
| Failed-command rate, A7, limit scoping | `Core/Modules/Playtest/Systems/` |
| Acceptance scenario; recovery on the grind | `content/world/playtest/acceptance.yaml`, `b1-grind.yaml` |
| Signed-off limits | `content/world/balance/standards.yaml` |

## Tests shipped

Tier 1 for metrics, grader, store, trail, observed state, walker and stuck detector; Tier 3 runner tests for recovery over the fixture world; committed-scenario and committed-standards tests; Tier 7 `GameWorldAcceptanceGolden`, which replaces the Band 1 grind golden. `dotnet test Hedron.sln` green (2855).

**Bot check** (seeds 1–20):

| Acceptance | A1 | A2 | A3 | A4 | A5 | A6 | A7 | A8 | All eight |
|---|---|---|---|---|---|---|---|---|---|
| achieved | 20 | 19 | 20 | 20 | 20 | 20 | 20 | 20 | **19** (18 needed) |

- The one miss is seed 5: it dies to its first rat, so time to first kill is 362 s against 300 s.
- Pinned seed 1: 1842 steps (3684 s of game time), two unplanned deaths.
- Every explicit budget is at least twice the seed 1 use, so the plan's estimates were kept. The closest is the second rest loop, 97 of 200.
- Largest `recover` span 90 steps, so the 200-step budget stands. `recoveryTime` 176 s without an unplanned death, 175–179 s with one.
- Golden: about 1.3 s run alone and 2.7–3.0 s inside the suite, against 7 s.
- `b1-grind`: A3, A4 and A8 20/20.

## Decisions

- **Recovery is one interrupt in the walker, not part of `hunt`.** Death can land in any phase, so the check sits ahead of dispatch, and a single down-hold covers every phase kind.
- **The way back is the bot's own trail.** Map knowledge stays in YAML and nothing asks the world for a path.
- **A poll is declared by the policy, not guessed from the verb**, so a real refusal in onboarding still counts.
- **A limit no criterion links is always graded**, so a stated limit is never silently ignored.
- **A7 compares the ends of the ladder.** One session has too few Band 2 fights for its rate to mean anything.
- **One full session, not partial scenarios.** Sign-off is a pinned seed plus 18 of 20 seeds.
- **The progression curve changed to make A7 pass honestly.** The first sweep failed A7 on all 20 seeds: the bot found the bear *easy* after about 40 minutes, because one `Body` improvement was worth about 1.5 bands. The maintainer kept A7 and every limit, and slowed the curve in a separate PR ([#198](https://github.com/dmbyer/Hedron/pull/198); [pacing target](../../design/balance.md#pacing-target-provisional)). Rejected: loosening A7 and the Band 3 limit; strengthening the bear.
- **Pace evidence.** Live and simulated kills per improvement are not comparable: the simulator counts only the first `Body` improvement and omits damage-taken XP, which is nearly half of live XP.

## Deviations / Follow-ups

- `Core.csproj` gained `InternalsVisibleTo Hedron.Tests`, so `BotTrail` stays `internal` and still has its test.
- In the runner, a recovery that issues no command leaves the phase's span running. A `seekDeath` respawn that arrives after the runner ended that phase `stuck` discards the batch.
- The trail records a move when it is typed, and replay does not wait out a fight.
- XP-curve changes were out of scope; the change above was made as its own PR before the scenario was finished.
- Follow-ups in [`../backlog.md`](../backlog.md): sparse save for the standards file, walker debt.
- Open before much more content, noted in [the roadmap](../plan.md): how a tier's power splits between improvements, gear and skills, and whether new XP sources share a budget. The `Body` double-count on ascension is in [balance](../../design/balance.md#pacing-target-provisional).
