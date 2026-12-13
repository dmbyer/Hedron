using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Hedron.Tests.Harness;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 1 — <see cref="CalibrationAnalysis"/> over synthetic counts (balance-calibration WP2, Postcondition 17).</summary>
    public sealed class CalibrationAnalysisTests
    {
        private const int N = 400;
        private static readonly IBalanceStandardsRegistry Registry = new BalanceStandardsRegistry(TestTunables.FrozenDocument);

        private static BatchCounts Wins(int wins) => new(wins, N - wins, 0);

        private static double L(BatchCounts c) => CalibrationAnalysis.Logit(c.Corrected);

        /// <summary>Tracked marginals at the yardstick's rate (300) so normalization is defined; everything else from <paramref name="rest"/>.</summary>
        private static Func<CalibrationMatchup, BatchCounts> WithTracked(Func<CalibrationMatchup, BatchCounts> rest) =>
            m => m.Kind == CalibrationMatchupKind.Marginal && Registry.Tunables.TrackedScores.Contains(m.Score!.Value) ? Wins(300) : rest(m);

        /// <summary>The normalization factor when both tracked marginals read the yardstick's rate: 12 ÷ (raw Body + raw HpMax).</summary>
        private static double TrackedK(IReadOnlyList<CalibrationMatchup> plan)
        {
            var y = Registry.Tunables.UniformTrackedGainBandSteps(3);
            var raw = plan.Where(m => m.Kind == CalibrationMatchupKind.Marginal && Registry.Tunables.TrackedScores.Contains(m.Score!.Value))
                .Sum(m => y * 40.0 / m.Delta);
            return 12.0 / raw;
        }

        private static (ScenarioDefinition Scenario, IReadOnlyList<CalibrationMatchup> Plan) NewPlan(params string[] items)
        {
            var scenario = CalibrationPlannerTests.Scenario(0, 1, items);
            return (scenario, CalibrationPlanner.Plan(scenario, Registry, CalibrationPlannerTests.Lookup));
        }

        /// <summary>Baseline 200, yardstick <paramref name="yardstick"/>; every other matchup from <paramref name="other"/> (default: baseline).</summary>
        private static CalibrationResult Analyze(
            IReadOnlyList<CalibrationMatchup> plan, ScenarioDefinition scenario,
            int yardstick = 300, Func<CalibrationMatchup, BatchCounts>? other = null, int baseline = 200,
            PowerBudgetTunables? tunables = null)
        {
            var counts = plan.Select(m => m.Kind switch
            {
                CalibrationMatchupKind.Baseline => Wins(baseline),
                CalibrationMatchupKind.Yardstick => Wins(yardstick),
                _ => other?.Invoke(m) ?? Wins(baseline),
            }).ToList();
            return CalibrationAnalysis.Analyze(
                scenario, plan, counts, tunables ?? Registry.Tunables, Registry.HuntingLadder, Registry.OverriddenCells,
                Registry.GearBudget.TotalUnits);
        }

        [Fact]
        public void Implied_weight_follows_the_logit_ratio_formula()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario, other: WithTracked(m => m.Score == ScoreId.AttackPower ? Wins(350) : Wins(200)));

            var row = result.Scores.Single(r => r.Score == ScoreId.AttackPower);
            var y = Registry.Tunables.UniformTrackedGainBandSteps(3);
            var expectedSteps = y * (L(Wins(350)) - L(Wins(200))) / (L(Wins(300)) - L(Wins(200)));
            var k = TrackedK(plan);

            Assert.Equal(expectedSteps, row.BandSteps!.Value, precision: 12);
            Assert.Equal(expectedSteps * 40 / row.Delta, row.RawImpliedWeight!.Value, precision: 12);
            Assert.Equal(k, result.WeightNormalization!.Value, precision: 12);
            Assert.Equal(expectedSteps * 40 / row.Delta * k, row.ImpliedWeight!.Value, precision: 12);
            Assert.Equal(row.ImpliedWeight.Value - row.ConfiguredWeight, row.Difference!.Value, precision: 12);
            Assert.False(row.NoMeasurableEffect);
        }

        [Fact]
        public void The_yardstick_size_is_read_from_the_oracle_not_recomputed()
        {
            var tunables = TestTunables.Frozen with { BandsPerTier = 4, BandSpan = 15 };
            var registry = new BalanceStandardsRegistry(TestTunables.FrozenDocument with { Tunables = tunables });
            var scenario = CalibrationPlannerTests.Scenario();
            var plan = CalibrationPlanner.Plan(scenario, registry, CalibrationPlannerTests.Lookup);

            var result = Analyze(plan, scenario, tunables: tunables);

            Assert.Equal(tunables.UniformTrackedGainBandSteps(result.Yardstick.Points), result.Yardstick.BandSteps);
        }

        [Fact]
        public void The_continuity_correction_keeps_zero_and_all_wins_finite()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario, other: WithTracked(m => m.Score switch
            {
                ScoreId.AttackPower => Wins(N),
                ScoreId.Defense => Wins(0),
                _ => Wins(200),
            }));

            Assert.True(double.IsFinite(result.Scores.Single(r => r.Score == ScoreId.AttackPower).ImpliedWeight!.Value));
            Assert.True(double.IsFinite(result.Scores.Single(r => r.Score == ScoreId.Defense).ImpliedWeight!.Value));
            Assert.Equal(0.5 / (N + 1), Wins(0).Corrected, precision: 15);
        }

        [Theory]
        [InlineData(224, true)]  // +6 points at N = 400: inside the ≈ ±7-point threshold
        [InlineData(232, false)] // +8 points: outside it
        [InlineData(176, true)]
        [InlineData(168, false)]
        public void The_noise_flag_sits_on_the_threshold(int wins, bool expectedNoise)
        {
            Assert.Equal(expectedNoise, CalibrationAnalysis.IsNoise(Wins(wins), Wins(200)));
        }

        [Fact]
        public void A_negative_implied_weight_is_shown_as_measured_and_flagged()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario, other: WithTracked(m => m.Score == ScoreId.Defense ? Wins(150) : Wins(200)));

            var row = result.Scores.Single(r => r.Score == ScoreId.Defense);
            Assert.True(row.ImpliedWeight < 0);
            Assert.True(row.NoMeasurableEffect);
        }

        [Fact]
        public void Normalized_tracked_weights_keep_their_configured_sum_so_the_band_step_holds()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario, other: WithTracked(_ => Wins(200)));

            var tracked = result.Scores.Where(r => Registry.Tunables.TrackedScores.Contains(r.Score)).ToList();
            Assert.Equal(12.0, tracked.Sum(r => r.ImpliedWeight!.Value), precision: 9); // Body 10 + HpMax 2
            Assert.True(tracked.Sum(r => r.RawImpliedWeight!.Value) > 12.0);
        }

        [Fact]
        public void A_noisy_tracked_score_leaves_no_normalization_and_no_weight_suggestion()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario, other: m => m.Score == ScoreId.AttackPower ? Wins(350) : Wins(200));

            Assert.Null(result.WeightNormalization);
            Assert.All(result.Scores, r => Assert.Null(r.ImpliedWeight));
            Assert.NotNull(result.Scores.Single(r => r.Score == ScoreId.AttackPower).RawImpliedWeight);
        }

        [Theory]
        [InlineData(390)] // p_Y above 0.95
        [InlineData(10)]  // p_Y below 0.05
        [InlineData(210)] // within noise of p₀
        public void An_unmeasurable_yardstick_makes_no_suggestions(int yardstickWins)
        {
            var (scenario, plan) = NewPlan("item.a");
            var result = Analyze(plan, scenario, yardstick: yardstickWins,
                other: m => m.Kind == CalibrationMatchupKind.OffsetGrid ? Wins(390) : Wins(300));

            Assert.False(result.Yardstick.Measurable);
            Assert.All(result.Scores, r => { Assert.Null(r.ImpliedWeight); Assert.Null(r.BandSteps); });
            Assert.Null(result.Offset.SuggestedOffset);
            Assert.Null(result.Items.Single().MeasuredBandSteps);
            Assert.Null(result.ItemFraction.GearSet!.MeasuredBandSteps);
        }

        [Fact]
        public void The_offset_crossing_is_logit_interpolated_and_h_is_g_star_plus_a_half_rounded()
        {
            var (scenario, plan) = NewPlan();
            // Grid k = 1..7 (gap 0.3·k). Rates climb; 0.85 is first crossed between k = 3 and k = 4.
            var rates = new Dictionary<int, int> { [1] = 250, [2] = 290, [3] = 320, [4] = 360, [5] = 380, [6] = 390, [7] = 395 };
            var result = Analyze(plan, scenario, other: m => m.Kind == CalibrationMatchupKind.OffsetGrid ? Wins(rates[m.Delta]) : Wins(200));

            var lt = CalibrationAnalysis.Logit(0.85);
            var (l1, l2) = (L(Wins(320)), L(Wins(360)));
            var (g1, g2) = (Registry.Tunables.UniformTrackedGainBandSteps(3), Registry.Tunables.UniformTrackedGainBandSteps(4));
            var expected = g1 + (lt - l1) * (g2 - g1) / (l2 - l1);

            Assert.Equal(expected, result.Offset.CrossingGap!.Value, precision: 12);
            Assert.Equal(CalibrationAdoption.RoundOffset(expected + 0.5), result.Offset.SuggestedOffset);
            Assert.Equal(0.85, result.Offset.Target);
            Assert.False(result.Offset.NonMonotonic);
            Assert.Equal(7, result.Offset.Grid.Count);
        }

        [Fact]
        public void A_grid_that_never_reaches_the_target_suggests_nothing()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario, other: m => m.Kind == CalibrationMatchupKind.OffsetGrid ? Wins(300) : Wins(200));

            Assert.Null(result.Offset.CrossingGap);
            Assert.Null(result.Offset.SuggestedOffset);
        }

        [Fact]
        public void A_non_monotonic_grid_is_noted()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario, other: m => m.Kind == CalibrationMatchupKind.OffsetGrid
                ? Wins(m.Delta == 4 ? 250 : 200 + 25 * m.Delta)
                : Wins(200));

            Assert.True(result.Offset.NonMonotonic);
        }

        [Fact]
        public void Items_are_measured_in_band_steps_beside_their_reading_and_the_gear_set_feeds_the_fraction_check()
        {
            var (scenario, plan) = NewPlan("item.a", "item.b");
            var result = Analyze(plan, scenario, other: m => m.Kind switch
            {
                CalibrationMatchupKind.GearSet => Wins(300), // = the yardstick → exactly y band steps
                _ => m.Item?.BlueprintId switch
                {
                    "item.a" => Wins(300), // = the yardstick → exactly y band steps
                    "item.b" => Wins(200), // = the baseline → 0 steps
                    _ => Wins(200),
                },
            });

            var y = Registry.Tunables.UniformTrackedGainBandSteps(3);
            Assert.Equal(y, result.Items[0].MeasuredBandSteps!.Value, precision: 12);
            Assert.Equal(0.0, result.Items[1].MeasuredBandSteps!.Value, precision: 12);
            Assert.Equal(0.4, result.Items[0].ReadingBandSteps, precision: 12);
            Assert.True(result.Items[1].NoMeasurableEffect);

            Assert.Equal(BalanceStandardsDefaults.GearShareOfBand, result.ItemFraction.Suggested);
            Assert.Equal(0.5, result.ItemFraction.Suggested, precision: 12);
            Assert.Equal(Registry.Tunables.ContributionLadder[ContributionKind.Item], result.ItemFraction.Current);

            // Both items are main hand: the set wears the first by id only.
            var set = result.ItemFraction.GearSet!;
            Assert.Equal(new[] { "item.a" }, set.Items);
            Assert.Equal(2.0, set.SlotUnits, precision: 12);
            Assert.Equal(8.0, set.TotalUnits, precision: 12);
            Assert.Equal(y, set.MeasuredBandSteps!.Value, precision: 12);
            Assert.Equal(0.4, set.ReadingBandSteps, precision: 12);
            Assert.Equal(1 * 0.5 * 2.0 / 8.0, set.BudgetBandSteps, precision: 12);
            Assert.False(set.NoMeasurableEffect);
        }

        [Fact]
        public void The_result_records_seed_N_anchor_and_overridden_cells()
        {
            var (scenario, plan) = NewPlan();
            var result = Analyze(plan, scenario);

            Assert.Equal(42, result.Seed);
            Assert.Equal(20, result.Iterations);
            Assert.Equal(new PowerBand(0, 1), result.Anchor);
            Assert.Equal(40, result.BandStep);
            Assert.Empty(result.OverriddenCells);
            Assert.NotNull(result.Spacing);
        }
    }
}
