using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Commands;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>Tier 1 — the scripted findings (P14–P17): each category from its source, and ids that name where, not when.</summary>
    public sealed class PlaytestFindingsBuilderTests
    {
        private static readonly BotId BotA = new(1);
        private static readonly BotId BotB = new(2);

        private static WalkerPhase Phase(WalkerPhaseKind kind, string? target = null, string? item = null, PhaseGoal? goal = null, IReadOnlyList<WalkerPhase>? children = null) =>
            new(kind, Array.Empty<WalkerStep>(), kind == WalkerPhaseKind.Hunt ? 0 : null, kind == WalkerPhaseKind.Hunt ? 1 : null, target, 1, item, false, 0, 200)
            {
                Goal = goal,
                Children = children ?? Array.Empty<WalkerPhase>(),
            };

        /// <summary>
        /// Plan (pre-order): 0 hunt rat · 1 repeat untilAffordable vest { 2 hunt wolf · 3 rest } · 4 sell pebble.
        /// </summary>
        private static WalkerPlan Plan() => new(new[]
        {
            Phase(WalkerPhaseKind.Hunt, target: "mob.fx.rat"),
            Phase(WalkerPhaseKind.Repeat, goal: new PhaseGoal(PhaseGoalKind.UntilAffordable, 0, "item.fx.vest"), children: new[]
            {
                Phase(WalkerPhaseKind.Hunt, target: "mob.fx.wolf"),
                Phase(WalkerPhaseKind.Rest),
            }),
            Phase(WalkerPhaseKind.Sell, item: "item.fx.pebble"),
        });

        private static PlaytestScenario Scenario(int copies = 1, IReadOnlyList<AcceptanceCriterion>? criteria = null)
        {
            var bots = copies == 1
                ? new[] { new BotSpec("Bota", "acceptanceWalker", Plan()) }
                : Enumerable.Range(0, copies).Select(i => new BotSpec("Bota" + (char)('A' + i), "acceptanceWalker", Plan()) { BaseName = "Bota" }).ToArray();
            return new PlaytestScenario(1, "fixture", null, null, 1, 500, criteria ?? Array.Empty<AcceptanceCriterion>(), Array.Empty<string>(), bots) { StuckWindow = 90 };
        }

        private static PlaytestFindingsFile Build(
            PlaytestScenario scenario,
            IReadOnlyList<PlaytestFact> facts,
            IReadOnlyList<PhaseSpan> phases,
            IReadOnlyList<StepExpectationRecord>? expectations = null,
            PlaytestRunStatus status = PlaytestRunStatus.Completed,
            int tickFaults = 0,
            int seed = 1,
            int copies = 1,
            PlaytestExpectations? standards = null,
            string path = "content/world/playtest/fixture.yaml")
        {
            scenario = scenario with { Seed = seed };
            var bots = scenario.Bots.Select((b, i) => (new BotId(i + 1), b.Name)).ToList();
            var trace = new PlaytestRunTrace(
                new PlaytestRecord(facts.Select((f, i) => f with { Seq = i }).ToList()),
                bots,
                phases,
                expectations ?? Array.Empty<StepExpectationRecord>(),
                new PlaytestWorldInfo(1, TimeSpan.FromSeconds(2), seed, standards ?? PlaytestExpectations.Empty),
                TicksRun: 400);
            var measurements = new PlaytestMetricsSystem().Compute(trace);
            var verdicts = new PlaytestGrader().Grade(measurements, trace.Info.Expectations, scenario.Criteria);
            var report = new PlaytestReportBuilder().Build(scenario, "world", status, tickFaults, trace, measurements, verdicts);
            return new PlaytestFindingsBuilder().Build(report, trace, new PlaytestFindingsContext(scenario, path, copies));
        }

        private static PlaytestFact StuckFact(BotId bot, long tick, int phase, WalkerPhaseKind kind, string? room = "room.fx.yard") =>
            new(tick, 0, bot, FactKind.Stuck, Amount: tick - 90, BlueprintId: room, Detail: kind.ToString(), PhaseIndex: phase);

        private static PlaytestFact Command(BotId bot, long tick, string verb, string args = "") =>
            new(tick, 0, bot, FactKind.Command, Verb: verb, Args: args, Outcome: CommandOutcome.Success);

        private static PhaseSpan Span(BotId bot, int index, WalkerPhaseKind kind, long start, long end, PhaseOutcome outcome, int visit = 0, int? tier = null, int? band = null) =>
            new(bot, index, kind, tier, band, start, end, visit, outcome);

        [Fact]
        public void A_stuck_fact_becomes_a_high_severity_finding_keyed_on_the_phase_subject_with_the_last_command()
        {
            var file = Build(Scenario(),
                new[] { Command(BotA, 40, "kill", "rat"), StuckFact(BotA, 100, 0, WalkerPhaseKind.Hunt) },
                new[] { Span(BotA, 0, WalkerPhaseKind.Hunt, 1, 100, PhaseOutcome.Stuck) });

            var finding = Assert.Single(file.Findings);
            Assert.Equal("stuck:Bota:p0:mob.fx.rat", finding.Id);
            Assert.Equal(FindingSource.Scripted, finding.Source);
            Assert.Equal(FindingSeverity.High, finding.Severity);
            Assert.Equal("Bota", finding.Bot);
            Assert.Equal(100, finding.Tick);
            Assert.Equal(new PlaytestFindingPhase(0, WalkerPhaseKind.Hunt), finding.Phase);
            Assert.Equal("kill rat", finding.Command);
            Assert.Equal(1, finding.Occurrences);
        }

        [Fact]
        public void A_stuck_phase_with_no_subject_is_keyed_on_the_room_blueprint_id()
        {
            var file = Build(Scenario(),
                new[] { StuckFact(BotA, 100, 3, WalkerPhaseKind.Rest, room: "room.fx.pit") },
                new[] { Span(BotA, 3, WalkerPhaseKind.Rest, 1, 100, PhaseOutcome.Stuck) });

            Assert.Equal("stuck:Bota:p3:room.fx.pit", Assert.Single(file.Findings).Id);
        }

        [Fact]
        public void An_unmet_step_expectation_is_keyed_on_the_expected_room_or_the_issued_command()
        {
            var movedTo = new StepExpectationRecord(BotA, 5, 0, new StepExpectation(StepExpectationKind.MovedTo, "room.fx.yard"), 7);
            var succeeded = new StepExpectationRecord(BotA, 6, 0, StepExpectation.Succeeded, null);
            var facts = new[]
            {
                Command(BotA, 5, "east"),
                new PlaytestFact(6, 0, BotA, FactKind.Command, Verb: "look", Args: "", Outcome: CommandOutcome.Rejected),
            };

            var file = Build(Scenario(), facts, Array.Empty<PhaseSpan>(), new[] { movedTo, succeeded });

            Assert.Equal(
                new[] { "expectationUnmet:Bota:p0:room.fx.yard", "expectationUnmet:Bota:p0:look" },
                file.Findings.Select(f => f.Id));
            Assert.All(file.Findings, f => Assert.Equal(FindingSeverity.Medium, f.Severity));
        }

        [Fact]
        public void A_refused_poll_is_not_an_unmet_expectation()
        {
            var poll = new StepExpectationRecord(BotA, 5, 0, StepExpectation.Poll, null);
            var refused = new PlaytestFact(5, 0, BotA, FactKind.Command, Verb: "consider", Args: "rat", Outcome: CommandOutcome.Rejected);

            Assert.Empty(Build(Scenario(), new[] { refused }, Array.Empty<PhaseSpan>(), new[] { poll }).Findings);
        }

        [Fact]
        public void A_criterion_in_scope_that_was_not_achieved_is_a_finding_keyed_on_the_criterion()
        {
            var file = Build(Scenario(criteria: new[] { AcceptanceCriterion.A3 }), Array.Empty<PlaytestFact>(), Array.Empty<PhaseSpan>());

            var finding = Assert.Single(file.Findings);
            Assert.Equal("criterionNotAchieved:Bota:-:A3", finding.Id);
            Assert.Equal(FindingSeverity.High, finding.Severity);
            Assert.Null(finding.Phase);
        }

        [Fact]
        public void A_failed_threshold_verdict_is_a_finding_keyed_on_the_metric_and_an_achieved_criterion_is_not_reported_twice()
        {
            var standards = new PlaytestExpectations(
                new Dictionary<PlaytestMetricId, MetricThreshold> { [PlaytestMetricId.CoinEarned] = new MetricThreshold(100, null) },
                Array.Empty<BandPlaytestExpectations>());

            var facts = new[]
            {
                new PlaytestFact(10, 0, BotA, FactKind.PickedUp, ItemEntityId: 4),
                new PlaytestFact(20, 0, BotA, FactKind.Sold, ItemEntityId: 4, Amount: 1),
            };

            var file = Build(Scenario(criteria: new[] { AcceptanceCriterion.A5 }), facts, Array.Empty<PhaseSpan>(), standards: standards);

            var finding = Assert.Single(file.Findings);
            Assert.Equal("thresholdFailed:Bota:-:coinEarned", finding.Id);
            Assert.Equal(FindingSeverity.Medium, finding.Severity);
        }

        [Fact]
        public void An_exhausted_leaf_phase_and_an_exhausted_run_are_findings_and_a_tick_fault_is_run_level()
        {
            var file = Build(Scenario(),
                Array.Empty<PlaytestFact>(),
                new[] { Span(BotA, 4, WalkerPhaseKind.Sell, 10, 30, PhaseOutcome.BudgetExhausted) },
                status: PlaytestRunStatus.BudgetExhausted,
                tickFaults: 2);

            Assert.Equal(
                new[] { "budgetExhausted:Bota:p4:item.fx.pebble", "budgetExhausted:*:-:-", "tickFault:*:-:-" }.OrderBy(i => i, StringComparer.Ordinal),
                file.Findings.Select(f => f.Id).OrderBy(i => i, StringComparer.Ordinal));
            Assert.Equal(FindingSeverity.High, file.Findings.Single(f => f.Category == FindingCategories.TickFault).Severity);
            Assert.Equal("*", file.Findings.Single(f => f.Category == FindingCategories.TickFault).Bot);
        }

        [Fact]
        public void A_goal_that_could_not_be_observed_is_a_goalUnobservable_finding_at_the_repeat_with_the_goal_as_location()
        {
            var file = Build(Scenario(),
                Array.Empty<PlaytestFact>(),
                new[] { Span(BotA, 1, WalkerPhaseKind.Repeat, 10, 60, PhaseOutcome.GoalUnobservable) });

            var finding = Assert.Single(file.Findings);
            Assert.Equal("goalUnobservable:Bota:p1:item.fx.vest", finding.Id);
        }

        [Fact]
        public void A_kill_whose_band_differs_from_its_phase_is_a_bandMismatch_finding_keyed_on_the_mob()
        {
            var kill = new PlaytestFact(20, 0, BotA, FactKind.Killed, BlueprintId: "mob.fx.wolf", Tier: 0, Band: 2);

            var file = Build(Scenario(),
                new[] { kill },
                new[] { Span(BotA, 0, WalkerPhaseKind.Hunt, 1, 40, PhaseOutcome.Achieved, tier: 0, band: 1) });

            var finding = Assert.Single(file.Findings);
            Assert.Equal("bandMismatch:Bota:p0:mob.fx.wolf", finding.Id);
            Assert.Equal(FindingSeverity.Low, finding.Severity);
        }

        [Fact]
        public void The_same_plan_location_at_another_seed_and_tick_has_the_same_id_while_another_phase_or_target_does_not()
        {
            Assert.Equal(
                Build(Scenario(), new[] { StuckFact(BotA, 100, 0, WalkerPhaseKind.Hunt, "room.fx.yard") }, Array.Empty<PhaseSpan>(), seed: 1).Findings.Single().Id,
                Build(Scenario(), new[] { StuckFact(BotA, 233, 0, WalkerPhaseKind.Hunt, "room.fx.pit") }, Array.Empty<PhaseSpan>(), seed: 9).Findings.Single().Id);

            Assert.NotEqual(
                Build(Scenario(), new[] { StuckFact(BotA, 100, 0, WalkerPhaseKind.Hunt) }, Array.Empty<PhaseSpan>()).Findings.Single().Id,
                Build(Scenario(), new[] { StuckFact(BotA, 100, 2, WalkerPhaseKind.Hunt) }, Array.Empty<PhaseSpan>()).Findings.Single().Id);
        }

        [Fact]
        public void A_repeat_that_exhausts_has_the_same_id_across_seeds_and_rooms_with_the_goal_as_location()
        {
            string Id(int seed, long tick) => Build(
                Scenario(),
                Array.Empty<PlaytestFact>(),
                new[] { Span(BotA, 1, WalkerPhaseKind.Repeat, 5, tick, PhaseOutcome.BudgetExhausted) },
                seed: seed).Findings.Single().Id;

            Assert.Equal("budgetExhausted:Bota:p1:item.fx.vest", Id(1, 300));
            Assert.Equal(Id(1, 300), Id(7, 450));
        }

        [Fact]
        public void Copies_of_one_bot_merge_into_one_finding_with_occurrences_and_the_first_occurrences_coordinates()
        {
            var botA = new BotId(1);
            var botB = new BotId(2);

            var file = Build(
                Scenario(copies: 2),
                new[] { StuckFact(botB, 150, 0, WalkerPhaseKind.Hunt), StuckFact(botA, 100, 0, WalkerPhaseKind.Hunt) },
                Array.Empty<PhaseSpan>(),
                copies: 2);

            var finding = Assert.Single(file.Findings);
            Assert.Equal("stuck:Bota:p0:mob.fx.rat", finding.Id);
            Assert.Equal(2, finding.Occurrences);
            Assert.Equal(100, finding.Tick);
            Assert.Equal("BotaA", finding.Bot);
            Assert.Equal("Bota", finding.BotBase);
        }

        [Fact]
        public void Findings_are_ordered_by_first_tick_then_id()
        {
            var file = Build(
                Scenario(),
                new[] { StuckFact(BotA, 200, 0, WalkerPhaseKind.Hunt), StuckFact(BotA, 100, 4, WalkerPhaseKind.Sell) },
                Array.Empty<PhaseSpan>());

            Assert.Equal(new long[] { 100, 200 }, file.Findings.Select(f => f.Tick));
        }

        [Fact]
        public void The_replay_line_carries_the_seed_and_the_bot_count_only_when_expanded()
        {
            var single = Build(Scenario(), new[] { StuckFact(BotA, 100, 0, WalkerPhaseKind.Hunt) }, Array.Empty<PhaseSpan>(), seed: 7);
            var expanded = Build(Scenario(copies: 3), new[] { StuckFact(BotA, 100, 0, WalkerPhaseKind.Hunt) }, Array.Empty<PhaseSpan>(), seed: 7, copies: 3);

            Assert.Equal(
                "dotnet run --project Server -- playtest --scenario content/world/playtest/fixture.yaml --seed 7",
                single.Findings.Single().Replay);
            Assert.EndsWith("--seed 7 --bots 3", expanded.Findings.Single().Replay);
            Assert.Equal(7, single.Seed);
            Assert.True(single.Automated);
            Assert.Equal(PlaytestFindingsFile.CurrentSchemaVersion, single.SchemaVersion);
        }

        [Fact]
        public void A_clean_run_has_no_findings()
        {
            Assert.Empty(Build(Scenario(), Array.Empty<PlaytestFact>(), Array.Empty<PhaseSpan>()).Findings);
        }
    }
}
