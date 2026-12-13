using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;
using Hedron.Tests.Harness;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 1 — <see cref="CalibrationPlanner"/> (balance-calibration WP2, Postcondition 17).</summary>
    public sealed class CalibrationPlannerTests
    {
        internal static ScenarioDefinition Scenario(int tier = 0, int band = 1, params string[] items) => new(
            ScenarioKind.Calibration, "calibration.test", Seed: 42, Iterations: 20, MaxTicksPerRun: 100,
            new[] { new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: tier, Band: band) }) },
            Calibration: new CalibrationSettings(items));

        internal static CalibrationItem Item(string id, int attackPower = 2, params WornSlot[] slots) => new(
            id, id, new PowerBand(0, 1),
            new PowerSnapshot(new Dictionary<ScoreId, int> { [ScoreId.AttackPower] = attackPower }),
            new ContributionReading(attackPower * 8, attackPower * 8 / 40.0, new PowerBand(0, 1)),
            slots.Length > 0 ? slots : new[] { WornSlot.MainHand });

        internal static Func<string, CalibrationItem?> Lookup => id => Item(id);

        private static readonly IBalanceStandardsRegistry Defaults = new BalanceStandardsRegistry(TestTunables.FrozenDocument);

        [Fact]
        public void Point_count_is_three_plus_score_rows_plus_grid_points_plus_items()
        {
            var scenario = Scenario(0, 1, "item.a", "item.b");
            var plan = CalibrationPlanner.Plan(scenario, Defaults, Lookup);
            var tunables = Defaults.Tunables;
            var reference = Defaults.ReferenceSnapshot(0, 1).Scores;

            var expected = 3
                + CalibrationPlanner.MeasuredScores(tunables, reference).Count
                + CalibrationPlanner.GridPoints(tunables, scenario.Calibration!).Count
                + 2   // the items
                + 1;  // the gear set
            Assert.Equal(expected, plan.Count);
            Assert.Equal(3 + 10 + 7 + 2 + 1, plan.Count); // at the compiled defaults
            Assert.Equal(plan.Count, CalibrationPlanner.Count(scenario, Defaults));
        }

        [Fact]
        public void The_yardstick_is_the_whole_point_uniform_tracked_gain_nearest_one_band_step()
        {
            var yardstick = CalibrationPlanner.Plan(Scenario(), Defaults, Lookup).Single(m => m.Kind == CalibrationMatchupKind.Yardstick);
            var reference = Defaults.ReferenceSnapshot(0, 1).Scores;

            Assert.Equal(3, yardstick.Delta);
            Assert.Equal(Defaults.Tunables.UniformTrackedGainBandSteps(3), yardstick.GapBandSteps);
            Assert.Equal(0.9, yardstick.GapBandSteps, precision: 12);
            foreach (var score in reference.Keys)
            {
                var expected = Defaults.Tunables.TrackedScores.Contains(score) ? reference[score] + 3 : reference[score];
                Assert.Equal(expected, yardstick.Challenger[score]);
            }
        }

        [Theory]
        [InlineData(ScoreId.AttackPower, 3)] // 0.5 × 40 / 8 = 2.5 → 3
        [InlineData(ScoreId.Body, 2)]        // 0.5 × 40 / 10
        [InlineData(ScoreId.HpMax, 10)]      // 0.5 × 40 / 2
        [InlineData(ScoreId.Mind, 20)]       // weight 1
        [InlineData(ScoreId.ManaMax, 20)]    // weight 0 → half a band step of raw points
        public void Delta_is_about_half_a_band_step_at_the_configured_weight(ScoreId score, int expected) =>
            Assert.Equal(expected, CalibrationPlanner.MarginalDelta(Defaults.Tunables, score, 0.5));

        [Fact]
        public void Each_marginal_touches_exactly_one_score_and_the_current_pools_are_excluded()
        {
            var plan = CalibrationPlanner.Plan(Scenario(), Defaults, Lookup);
            var marginals = plan.Where(m => m.Kind == CalibrationMatchupKind.Marginal).ToList();

            Assert.DoesNotContain(marginals, m => m.Score!.Value.ToString().EndsWith("Current", StringComparison.Ordinal));
            foreach (var m in marginals)
            {
                var changed = m.Challenger.Where(kv => m.Opponent[kv.Key] != kv.Value).Select(kv => kv.Key).ToList();
                Assert.Equal(new[] { m.Score!.Value }, changed);
                Assert.Equal(m.Opponent[m.Score.Value] + m.Delta, m.Challenger[m.Score.Value]);
            }
        }

        [Fact]
        public void The_offset_opponent_is_the_reference_lowered_along_the_tracked_scores_and_clamped_at_one()
        {
            var tunables = TestTunables.Frozen with
            {
                ReferenceBaseScores = new Dictionary<ScoreId, int>(TestTunables.Frozen.ReferenceBaseScores) { [ScoreId.Body] = 3 },
            };
            var registry = new BalanceStandardsRegistry(TestTunables.FrozenDocument with { Tunables = tunables });
            var reference = registry.ReferenceSnapshot(0, 1).Scores;

            var grid = CalibrationPlanner.Plan(Scenario(), registry, Lookup).Where(m => m.Kind == CalibrationMatchupKind.OffsetGrid).ToList();

            Assert.Equal(CalibrationPlanner.GridPoints(tunables, Scenario().Calibration!), grid.Select(m => m.Delta));
            foreach (var m in grid)
            {
                Assert.Equal(reference, m.Challenger);
                Assert.Equal(Math.Max(1, reference[ScoreId.Body] - m.Delta), m.Opponent[ScoreId.Body]);
                Assert.Equal(Math.Max(1, reference[ScoreId.HpMax] - m.Delta), m.Opponent[ScoreId.HpMax]);
                Assert.Equal(reference[ScoreId.AttackPower], m.Opponent[ScoreId.AttackPower]);
                Assert.Equal(tunables.UniformTrackedGainBandSteps(m.Delta), m.GapBandSteps);
            }
            Assert.Contains(grid, m => m.Opponent[ScoreId.Body] == 1); // the clamp engaged
        }

        [Fact]
        public void Grid_points_are_distinct_whole_point_losses()
        {
            var points = CalibrationPlanner.GridPoints(Defaults.Tunables, new CalibrationSettings(Array.Empty<string>()));

            Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, points); // 0.25…2.0 steps at 0.3 steps per point
        }

        [Fact]
        public void Spacing_runs_the_next_cell_reference_and_is_omitted_at_the_top_cell()
        {
            var spacing = CalibrationPlanner.Plan(Scenario(0, 3), Defaults, Lookup).Single(m => m.Kind == CalibrationMatchupKind.Spacing);
            Assert.Equal(new PowerBand(1, 1), spacing.SpacingTo);
            Assert.Equal(1, spacing.ChallengerTier);
            Assert.Equal(0, spacing.OpponentTier);
            Assert.Equal(Defaults.ReferenceSnapshot(1, 1).Scores, spacing.Challenger);

            var top = Defaults.Tunables;
            var topPlan = CalibrationPlanner.Plan(Scenario(top.MaxTier, top.BandsPerTier), Defaults, Lookup);
            Assert.DoesNotContain(topPlan, m => m.Kind == CalibrationMatchupKind.Spacing);
        }

        [Fact]
        public void Item_matchups_are_the_reference_wearing_the_item()
        {
            var plan = CalibrationPlanner.Plan(Scenario(0, 1, "item.sword"), Defaults, Lookup);
            var item = plan.Single(m => m.Kind == CalibrationMatchupKind.Item);
            var reference = Defaults.ReferenceSnapshot(0, 1).Scores;

            Assert.Equal("item.sword", item.Item!.BlueprintId);
            Assert.Equal(ReferenceComposition.Wearing(reference, item.Item.Part.Scores), item.Challenger);
            Assert.Equal(reference[ScoreId.AttackPower] + 2, item.Challenger[ScoreId.AttackPower]);
        }

        [Fact]
        public void No_items_means_no_gear_set()
        {
            var plan = CalibrationPlanner.Plan(Scenario(0, 1), Defaults, Lookup);

            Assert.DoesNotContain(plan, m => m.Kind == CalibrationMatchupKind.GearSet);
            Assert.Equal(plan.Count, CalibrationPlanner.Count(Scenario(0, 1), Defaults));
        }

        [Fact]
        public void The_gear_set_wears_one_item_per_slot_first_by_id_and_carries_its_budget()
        {
            var items = new Dictionary<string, CalibrationItem>
            {
                ["item.b.club"] = Item("item.b.club", attackPower: 1, WornSlot.MainHand),
                ["item.a.sword"] = Item("item.a.sword", attackPower: 2, WornSlot.MainHand),
                ["item.c.vest"] = Item("item.c.vest", attackPower: 1, WornSlot.Chest),
                ["item.d.pole"] = Item("item.d.pole", attackPower: 5, WornSlot.MainHand, WornSlot.OffHand),
            };
            var scenario = Scenario(0, 2, items.Keys.ToArray());
            var plan = CalibrationPlanner.Plan(scenario, Defaults, id => items[id]);
            var set = plan.Single(m => m.Kind == CalibrationMatchupKind.GearSet);
            var reference = Defaults.ReferenceSnapshot(0, 2).Scores;

            // sword (first main hand by id) + vest; the club's slot is taken, the pole overlaps it.
            Assert.Equal(new[] { "item.a.sword", "item.c.vest" }, set.SetItems!.Select(i => i.BlueprintId));
            Assert.Equal(reference[ScoreId.AttackPower] + 3, set.Challenger[ScoreId.AttackPower]);
            Assert.Equal(reference, set.Opponent);
            Assert.Equal(3.5, set.SetSlotUnits, precision: 12); // main hand 2 + chest 1.5
            // (0,2) is global index 1: the rung top is (1 + 1) · 0.5 · 3.5 / 8 band steps.
            Assert.Equal(2 * 0.5 * 3.5 / 8, set.ExpectedBandSteps, precision: 12);
            Assert.Equal(plan.Count, CalibrationPlanner.Count(scenario, Defaults));
        }

        [Fact]
        public void An_unresolvable_item_fails_fast()
        {
            Assert.Throws<InvalidOperationException>(() =>
                CalibrationPlanner.Plan(Scenario(0, 1, "item.missing"), Defaults, _ => null));
        }
    }
}
