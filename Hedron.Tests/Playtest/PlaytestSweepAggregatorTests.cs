using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>Tier 1 — the sweep fold (P20, P21): counts, spreads, deduplicated findings, and order independence.</summary>
    public sealed class PlaytestSweepAggregatorTests
    {
        private static PlaytestSweepRun Run(
            int seed,
            bool a3 = true,
            double? ttfk = 100,
            PlaytestRunStatus status = PlaytestRunStatus.Completed,
            IReadOnlyList<PlaytestFinding>? findings = null,
            bool failedThreshold = false)
        {
            var metrics = new[]
            {
                new PlaytestMetricReport("gameTimeToFirstKill", ttfk, null),
                new PlaytestMetricReport("coinEarned", seed, null),
            };
            var band = new PlaytestBandReport(0, 1, new[] { new PlaytestMetricReport("lossRate", seed / 10.0, null) }, Array.Empty<string>());
            var bot = new PlaytestBotReport(
                "Bota", metrics, new[] { band }, Array.Empty<PlaytestAchievementReport>(),
                Array.Empty<PlaytestPhaseReport>(), Array.Empty<PlaytestStuckEventReport>(), Array.Empty<PlaytestActionLogEntry>(), Array.Empty<string>());
            var verdicts = new List<PlaytestVerdict>
            {
                new("Bota", "A3", a3, "reason"),
                new("Bota", "A4", null, "out of scope"),
                new("Bota", "failedCommandRate", !failedThreshold, "bound"),
            };
            var report = new PlaytestReport(
                PlaytestReport.CurrentSchemaVersion, true,
                new PlaytestScenarioEcho("grind", seed, "world", 100, 90, new[] { AcceptanceCriterion.A3 }, new[] { new PlaytestBotEcho("Bota", "acceptanceWalker") }),
                status, 50, 100, 0, new[] { bot }, verdicts);
            var file = new PlaytestFindingsFile(1, true, "grind", seed, findings ?? Array.Empty<PlaytestFinding>());
            return new PlaytestSweepRun(seed, new PlaytestRunResult(report, file));
        }

        private static PlaytestFinding Finding(string id, int occurrences, string description = "desc") =>
            new(id, FindingSource.Scripted, id.Split(':')[0], FindingSeverity.High, "Bota", "Bota", 1, 10, null, null, "loc", description, occurrences, "replay");

        private static PlaytestSweepSummary Summarize(params PlaytestSweepRun[] runs) =>
            new PlaytestSweepAggregator().Aggregate("grind", 1, runs);

        [Fact]
        public void Criteria_count_achieved_over_graded_bot_runs_and_skip_out_of_scope_verdicts()
        {
            var summary = Summarize(Run(1, a3: true), Run(2, a3: false), Run(3, a3: true));

            var a3 = Assert.Single(summary.Criteria);
            Assert.Equal(new SweepCriterionRow("A3", 2, 3), a3);
        }

        [Fact]
        public void Metrics_report_n_min_median_and_max_over_non_null_values_for_odd_and_even_counts()
        {
            var odd = Summarize(Run(1, ttfk: 100), Run(2, ttfk: null), Run(3, ttfk: 300), Run(4, ttfk: 200));
            var ttfkOdd = odd.Metrics.Single(m => m.Metric == "gameTimeToFirstKill");
            Assert.Equal(new SweepMetricRow("gameTimeToFirstKill", 3, 100, 200, 300), ttfkOdd);

            var even = Summarize(Run(1, ttfk: 100), Run(2, ttfk: 200), Run(3, ttfk: 400), Run(4, ttfk: 300));
            var ttfkEven = even.Metrics.Single(m => m.Metric == "gameTimeToFirstKill");
            Assert.Equal(4, ttfkEven.N);
            Assert.Equal(250, ttfkEven.Median);

            Assert.Contains(odd.Metrics, m => m.Metric == "T0B1.lossRate");
        }

        [Fact]
        public void Threshold_verdicts_count_passes_over_the_runs_judged()
        {
            var summary = Summarize(Run(1), Run(2, failedThreshold: true), Run(3));

            Assert.Equal(new SweepThresholdRow("failedCommandRate", 2, 3), Assert.Single(summary.Thresholds));
        }

        [Fact]
        public void Findings_are_deduplicated_by_id_with_summed_occurrences_and_the_seeds_they_occurred_in()
        {
            var summary = Summarize(
                Run(1, findings: new[] { Finding("stuck:Bota:p3:mob.fx.rat", 2, "first wording"), Finding("budgetExhausted:Bota:p5:x", 1) }),
                Run(2),
                Run(3, findings: new[] { Finding("stuck:Bota:p3:mob.fx.rat", 1, "later wording") }));

            var stuck = summary.Findings.Single(f => f.Id == "stuck:Bota:p3:mob.fx.rat");
            Assert.Equal(3, stuck.Occurrences);
            Assert.Equal(new[] { 1, 3 }, stuck.Seeds);
            Assert.Equal("first wording", stuck.Description);
            Assert.Equal(2, summary.Findings.Count);
            Assert.Equal(summary.Findings.Select(f => f.Id).OrderBy(i => i, StringComparer.Ordinal), summary.Findings.Select(f => f.Id));
        }

        [Fact]
        public void Failed_runs_are_counted_listed_with_their_error_and_left_out_of_every_fold()
        {
            var summary = Summarize(Run(1), new PlaytestSweepRun(2, null, "InvalidOperationException: boom"), Run(3, status: PlaytestRunStatus.BudgetExhausted));

            Assert.Equal(3, summary.Runs);
            Assert.Equal(1, summary.Completed);
            Assert.Equal(1, summary.BudgetExhausted);
            Assert.Equal(1, summary.Failed);
            Assert.Equal(new SweepFailedRun(2, "InvalidOperationException: boom"), Assert.Single(summary.FailedRuns));
            Assert.Equal(2, summary.Criteria.Single().Graded);
            Assert.Equal(1, summary.FirstSeed);
            Assert.Equal(3, summary.LastSeed);
        }

        [Fact]
        public void A_permuted_input_order_gives_an_identical_serialized_summary()
        {
            var runs = new[]
            {
                Run(1, findings: new[] { Finding("stuck:Bota:p3:x", 1) }),
                Run(2, ttfk: 250),
                Run(3, a3: false, findings: new[] { Finding("stuck:Bota:p3:x", 2), Finding("budgetExhausted:Bota:p1:y", 1) }),
                new PlaytestSweepRun(4, null, "boom"),
            };

            var forward = PlaytestSweepWriter.Serialize(new PlaytestSweepAggregator().Aggregate("grind", 1, runs));
            var reversed = PlaytestSweepWriter.Serialize(new PlaytestSweepAggregator().Aggregate("grind", 1, runs.Reverse().ToArray()));

            Assert.Equal(forward, reversed);
        }

        [Fact]
        public void The_serialized_summary_carries_no_path_timestamp_or_parallelism_and_the_markdown_lists_the_sections()
        {
            var summary = Summarize(Run(1, findings: new[] { Finding("stuck:Bota:p3:x", 1) }), Run(2));
            var json = PlaytestSweepWriter.Serialize(summary);

            foreach (var forbidden in new[] { "path", "parallel", "writtenAt", "utc", ":\\", "/tmp" })
                Assert.DoesNotContain(forbidden, json, StringComparison.OrdinalIgnoreCase);

            var markdown = PlaytestSweepWriter.Summarize(summary);
            Assert.Contains("# Sweep: grind", markdown);
            Assert.Contains("## Criteria", markdown);
            Assert.Contains("## Findings", markdown);
            Assert.Contains("stuck:Bota:p3:x", markdown);
        }
    }
}
