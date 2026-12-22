using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>U9 — grading never invents a threshold (Post. 9).</summary>
    public sealed class PlaytestGraderTests
    {
        private static BotMeasurements Bot(
            double? failedRate = 0.1,
            double? coinEarned = 12,
            AchievementStatus a1 = AchievementStatus.Achieved,
            double? b1LossRate = 0.2)
        {
            var global = new[]
            {
                new MetricValue(PlaytestMetricId.FailedCommandRate, failedRate),
                new MetricValue(PlaytestMetricId.CoinEarned, coinEarned),
            };
            var bands = new[]
            {
                new BandMetricValues(0, 1, new[] { new MetricValue(PlaytestMetricId.LossRate, b1LossRate) }, new List<Hedron.Core.Modules.Progression.RelativePowerLabel>()),
            };
            var achievements = new Dictionary<AcceptanceCriterion, Achievement>
            {
                [AcceptanceCriterion.A1] = new(a1, "a1 reason"),
                [AcceptanceCriterion.A5] = Achievement.Yes("sold"),
                [AcceptanceCriterion.A7] = Achievement.Yes("rises"),
                [AcceptanceCriterion.A8] = Achievement.Unavailable("PT-3"),
            };
            return new BotMeasurements(new BotId(1), "Bota", global, bands, achievements, new List<string>());
        }

        private static PlaytestExpectations Expect(
            Dictionary<PlaytestMetricId, MetricThreshold>? global = null,
            params BandPlaytestExpectations[] bands) =>
            new(global ?? new Dictionary<PlaytestMetricId, MetricThreshold>(), bands);

        private static IReadOnlyList<PlaytestVerdict> Grade(BotMeasurements bot, PlaytestExpectations expectations, params AcceptanceCriterion[] scope) =>
            new PlaytestGrader().Grade(new[] { bot }, expectations, scope);

        private static PlaytestVerdict Named(IReadOnlyList<PlaytestVerdict> verdicts, string name) => verdicts.Single(v => v.Name == name);

        [Fact]
        public void A_met_threshold_passes_and_a_missed_one_fails_quoting_value_and_bound()
        {
            var expectations = Expect(new() { [PlaytestMetricId.FailedCommandRate] = new MetricThreshold(null, 0.2) });

            var pass = Named(Grade(Bot(failedRate: 0.1), expectations, AcceptanceCriterion.A1), "failedCommandRate");
            var fail = Named(Grade(Bot(failedRate: 0.5), expectations, AcceptanceCriterion.A1), "failedCommandRate");

            Assert.True(pass.Passed);
            Assert.False(fail.Passed);
            Assert.Contains("0.5", fail.Reason);
            Assert.Contains("0.2", fail.Reason);
        }

        [Fact]
        public void A_null_value_against_a_threshold_fails_with_no_data()
        {
            var verdict = Named(Grade(Bot(coinEarned: null), Expect(new() { [PlaytestMetricId.CoinEarned] = new MetricThreshold(1, null) }), AcceptanceCriterion.A5), "coinEarned");

            Assert.False(verdict.Passed);
            Assert.Contains("no data", verdict.Reason);
        }

        [Fact]
        public void A_metric_without_a_threshold_gets_no_verdict()
        {
            var verdicts = Grade(Bot(), PlaytestExpectations.Empty, AcceptanceCriterion.A1);

            Assert.DoesNotContain(verdicts, v => v.Name == "failedCommandRate" || v.Name == "coinEarned");
        }

        [Fact]
        public void Empty_expectations_and_an_achieved_A1_give_only_criterion_verdicts_with_A1_the_one_graded()
        {
            var verdicts = Grade(Bot(), PlaytestExpectations.Empty, AcceptanceCriterion.A1);

            Assert.Equal(8, verdicts.Count);
            Assert.Equal(new[] { "A1" }, verdicts.Where(v => v.Passed is not null).Select(v => v.Name));
            Assert.True(Named(verdicts, "A1").Passed);
        }

        [Fact]
        public void Out_of_scope_and_unavailable_criteria_are_null()
        {
            var verdicts = Grade(Bot(), PlaytestExpectations.Empty, AcceptanceCriterion.A1, AcceptanceCriterion.A8);

            Assert.Null(Named(verdicts, "A5").Passed);
            Assert.Equal("not in scenario scope", Named(verdicts, "A5").Reason);
            Assert.Null(Named(verdicts, "A8").Passed);
        }

        [Fact]
        public void A_criterion_is_its_achievement_and_every_linked_threshold()
        {
            var linked = Expect(new() { [PlaytestMetricId.FailedCommandRate] = new MetricThreshold(null, 0.2) });

            Assert.True(Named(Grade(Bot(failedRate: 0.1), linked, AcceptanceCriterion.A1), "A1").Passed);
            Assert.False(Named(Grade(Bot(failedRate: 0.5), linked, AcceptanceCriterion.A1), "A1").Passed);
            Assert.False(Named(Grade(Bot(a1: AchievementStatus.NotAchieved), PlaytestExpectations.Empty, AcceptanceCriterion.A1), "A1").Passed);
        }

        [Fact]
        public void A7_links_band_thresholds_and_a_band_threshold_never_falls_back_to_global()
        {
            var band = new BandPlaytestExpectations(0, 1, new Dictionary<PlaytestMetricId, MetricThreshold> { [PlaytestMetricId.LossRate] = new(null, 0.1) });
            var verdicts = Grade(Bot(b1LossRate: 0.2), Expect(null, band), AcceptanceCriterion.A7);

            Assert.False(Named(verdicts, "lossRate[T0B1]").Passed);
            Assert.False(Named(verdicts, "A7").Passed);

            var missingBand = new BandPlaytestExpectations(0, 2, new Dictionary<PlaytestMetricId, MetricThreshold> { [PlaytestMetricId.LossRate] = new(null, 0.5) });
            Assert.Contains("no data", Named(Grade(Bot(), Expect(null, missingBand), AcceptanceCriterion.A7), "lossRate[T0B2]").Reason);
        }

        // ── P12: a stated limit is graded only when a linking criterion is in scope ──

        [Fact]
        public void A_limit_whose_criterion_is_out_of_scope_gets_no_verdict_even_with_no_data()
        {
            var expectations = Expect(new() { [PlaytestMetricId.CoinEarned] = new MetricThreshold(1, null) });

            var verdicts = Grade(Bot(coinEarned: null), expectations, AcceptanceCriterion.A1);

            Assert.DoesNotContain(verdicts, v => v.Name == "coinEarned");
        }

        [Fact]
        public void A_global_deathsPerHour_limit_is_graded_without_A7_because_A7_links_it_per_band_only()
        {
            var bot = Bot() with { Global = new[] { new MetricValue(PlaytestMetricId.DeathsPerHour, 3) } };

            var verdicts = Grade(bot, Expect(new() { [PlaytestMetricId.DeathsPerHour] = new MetricThreshold(null, 1) }));

            Assert.False(Named(verdicts, "deathsPerHour").Passed);
        }

        [Fact]
        public void A_band_lossRate_limit_is_graded_only_with_A7_in_scope()
        {
            var band = new BandPlaytestExpectations(0, 1, new Dictionary<PlaytestMetricId, MetricThreshold> { [PlaytestMetricId.LossRate] = new(null, 0.1) });

            Assert.DoesNotContain(Grade(Bot(), Expect(null, band), AcceptanceCriterion.A1), v => v.Name == "lossRate[T0B1]");
            Assert.False(Named(Grade(Bot(), Expect(null, band), AcceptanceCriterion.A7), "lossRate[T0B1]").Passed);
        }
    }
}
