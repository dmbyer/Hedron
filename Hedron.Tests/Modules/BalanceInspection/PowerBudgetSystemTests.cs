using System.Collections.Generic;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;
using Hedron.Tests.Harness;

namespace Hedron.Tests.Modules.BalanceInspection
{
    /// <summary>
    /// Tier 1 — system-unit tests for <see cref="PowerBudgetSystem"/>.
    ///
    /// Coverage contract: docs/roadmap/completed/power-model-revision.md Postconditions —
    /// two-axis Classify (tier via the retained BandAnchor/BandSpan overlap, band via the
    /// within-tier partition), the TargetRange inverse, and the recalibrated golden numbers.
    /// Supersedes the one-axis power-budget-inspector.md coverage this file used to carry.
    /// </summary>
    public sealed class PowerBudgetSystemTests
    {
        private static readonly PowerBudgetSystem System = new(TestTunables.Frozen);

        // ── Estimate — weighted sum ──────────────────────────────────────────────

        [Fact]
        public void Estimate_empty_snapshot_is_zero()
        {
            var snapshot = new PowerSnapshot(new Dictionary<ScoreId, int>());
            Assert.Equal(0, System.Estimate(snapshot));
        }

        [Fact]
        public void Estimate_unweighted_score_contributes_zero()
        {
            // ManaMax carries a zero weight in TestTunables.Frozen.Weights.
            var snapshot = new PowerSnapshot(new Dictionary<ScoreId, int> { [ScoreId.ManaMax] = 500 });
            Assert.Equal(0, System.Estimate(snapshot));
        }

        [Fact]
        public void Estimate_sums_weighted_scores_over_a_mixed_snapshot()
        {
            var snapshot = new PowerSnapshot(new Dictionary<ScoreId, int>
            {
                [ScoreId.Body] = 10,
                [ScoreId.Mind] = 10,
                [ScoreId.AttackPower] = 5,
            });

            // 10*weight(Body) + 10*weight(Mind) + 5*weight(AttackPower)
            var expected =
                10 * TestTunables.Frozen.Weights[ScoreId.Body] +
                10 * TestTunables.Frozen.Weights[ScoreId.Mind] +
                5 * TestTunables.Frozen.Weights[ScoreId.AttackPower];

            Assert.Equal(expected, System.Estimate(snapshot));
        }

        // ── Estimate — tier baseline ──────────────────────────────────────────────

        [Fact]
        public void Estimate_tier_zero_equals_snapshot_only()
        {
            var snapshot = new PowerSnapshot(new Dictionary<ScoreId, int> { [ScoreId.Body] = 10 });

            Assert.Equal(System.Estimate(snapshot), System.Estimate(snapshot, tier: 0));
        }

        [Fact]
        public void Estimate_with_tier_adds_baseline_over_tracked_scores()
        {
            var snapshot = new PowerSnapshot(new Dictionary<ScoreId, int> { [ScoreId.Body] = 10 });
            var baseline = System.Estimate(snapshot);

            var perTierStep = 0;
            foreach (var tracked in TestTunables.Frozen.TrackedScores)
                perTierStep += TestTunables.Frozen.Weights[tracked] * TestTunables.Frozen.TierBaselineStep;

            Assert.Equal(baseline + perTierStep, System.Estimate(snapshot, tier: 1));
            Assert.Equal(baseline + perTierStep * 3, System.Estimate(snapshot, tier: 3));
        }

        // ── Injection is real, not decorative (sim-1 WP-1) ────────────────────────

        [Fact]
        public void A_synthetic_tunables_record_shifts_Estimate_as_predicted()
        {
            var custom = new PowerBudgetTunables(
                Weights: new Dictionary<ScoreId, int> { [ScoreId.Body] = 3 },
                BandSpan: 1,
                BandsPerTier: 1,
                ReferenceBaseScores: new Dictionary<ScoreId, int> { [ScoreId.Body] = 0 },
                MaxTier: 1,
                TierBaselineStep: 5,
                TrackedScores: new[] { ScoreId.Body });
            var system = new PowerBudgetSystem(custom);

            var snapshot = new PowerSnapshot(new Dictionary<ScoreId, int> { [ScoreId.Body] = 10 });

            // 10 * weight(3) = 30, independent of TestTunables.Frozen (which weights
            // Body at 10) — proves the injected record, not a hardcoded constant, drives Estimate.
            Assert.Equal(30, system.Estimate(snapshot));
            Assert.NotEqual(System.Estimate(snapshot), system.Estimate(snapshot));
        }

        [Fact]
        public void A_synthetic_tunables_record_shifts_Classify_and_TargetRange_as_predicted()
        {
            var custom = new PowerBudgetTunables(
                Weights: new Dictionary<ScoreId, int> { [ScoreId.Body] = 1 },
                BandSpan: 1,
                BandsPerTier: 1,
                ReferenceBaseScores: new Dictionary<ScoreId, int> { [ScoreId.Body] = 0 },
                MaxTier: 2,
                TierBaselineStep: 10,
                TrackedScores: new[] { ScoreId.Body });
            var system = new PowerBudgetSystem(custom);

            // Tier span = weight(1) * TierBaselineStep(10) = 10; BandsPerTier = 1, so each tier
            // is one band wide. Tier 1's floor sits at BandAnchor(1) + BandSpan = anchor + 1.
            var tier1Range = system.TargetRange(1, 1, PowerScale.Character);
            Assert.Equal(1, system.Classify(tier1Range.MinPower, PowerScale.Character).Tier);

            // With TestTunables.Frozen (BandsPerTier = 3, different weights), the same
            // cell computation would throw (band 1 vs Default's own bounds are fine, but the
            // custom MaxTier of 2 rejects tier queries the Default table would accept differently) —
            // spot-check that the two instances disagree on the same input, proving independent state.
            Assert.NotEqual(System.TargetRange(0, 1, PowerScale.Character), system.TargetRange(0, 1, PowerScale.Character));
        }

        // ── Weight-table sanity ───────────────────────────────────────────────────

        [Fact]
        public void Combat_relevant_weights_exceed_pool_weights()
        {
            var poolWeights = new[]
            {
                TestTunables.Frozen.Weights[ScoreId.ManaMax],
                TestTunables.Frozen.Weights[ScoreId.StaminaMax],
                TestTunables.Frozen.Weights[ScoreId.AstraMax],
                TestTunables.Frozen.Weights[ScoreId.HpCurrent],
                TestTunables.Frozen.Weights[ScoreId.ManaCurrent],
                TestTunables.Frozen.Weights[ScoreId.StaminaCurrent],
                TestTunables.Frozen.Weights[ScoreId.AstraCurrent],
            };

            foreach (var combatScore in new[] { ScoreId.Body, ScoreId.HpMax, ScoreId.AttackPower, ScoreId.Defense })
            {
                var weight = TestTunables.Frozen.Weights[combatScore];
                Assert.True(weight > 0, $"{combatScore} weight must be positive.");
                foreach (var poolWeight in poolWeights)
                    Assert.True(weight > poolWeight, $"{combatScore} weight ({weight}) must exceed pool weight ({poolWeight}).");
            }
        }

        // ── Calibration invariant ─────────────────────────────────────────────────

        [Fact]
        public void BandSpan_is_strictly_below_a_third_of_the_tier_span()
        {
            var perTierStep = 0;
            foreach (var tracked in TestTunables.Frozen.TrackedScores)
                perTierStep += TestTunables.Frozen.Weights[tracked] * TestTunables.Frozen.TierBaselineStep;

            Assert.True(
                TestTunables.Frozen.BandSpan < perTierStep / TestTunables.Frozen.BandsPerTier,
                "BandSpan must stay below tierSpan/BandsPerTier or the 3-band subdivision stops being strictly ordered.");
        }

        // ── Classify — tier derivation (BandAnchor + overlap, unchanged shape) ────

        [Fact]
        public void Classify_reference_base_build_is_tier_zero_band_one()
        {
            var referenceEstimate = System.Estimate(new PowerSnapshot(TestTunables.Frozen.ReferenceBaseScores));
            var band = System.Classify(referenceEstimate, PowerScale.Character);
            Assert.Equal(0, band.Tier);
            Assert.Equal(1, band.Band);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        [InlineData(5)]
        [InlineData(6)]
        public void Classify_at_the_tier_N_anchor_returns_tier_N(int tier)
        {
            var anchor = System.BandAnchor(tier);
            Assert.Equal(tier, System.Classify(anchor, PowerScale.Character).Tier);
        }

        [Fact]
        public void Classify_below_the_lowest_anchor_floors_to_tier_zero_band_one()
        {
            var anchor0 = System.BandAnchor(0);
            var band = System.Classify(anchor0 - 1000, PowerScale.Character);
            Assert.Equal(0, band.Tier);
            Assert.Equal(1, band.Band); // computed band is never 0 — that's the authored sentinel only.
        }

        [Fact]
        public void Classify_a_value_in_the_tier_boundary_overlap_returns_the_higher_tier_at_band_one()
        {
            // anchor(1) sits BandSpan below the pure Tier-1 reference power — a value at or above
            // anchor(1) but below the pure Tier-1 estimate is "in the overlap" and must classify
            // as tier 1, band 1 (it hasn't reached the tier's own reference power yet).
            var anchor1 = System.BandAnchor(1);
            var band = System.Classify(anchor1, PowerScale.Character);
            Assert.Equal(1, band.Tier);
            Assert.Equal(1, band.Band);
        }

        [Fact]
        public void BandAnchor_equals_reference_estimate_minus_band_span()
        {
            for (var tier = 0; tier <= TestTunables.Frozen.MaxTier; tier++)
            {
                var expected = System.Estimate(new PowerSnapshot(TestTunables.Frozen.ReferenceBaseScores), tier)
                    - TestTunables.Frozen.BandSpan;
                Assert.Equal(expected, System.BandAnchor(tier));
            }
        }

        [Fact]
        public void Band_anchors_are_strictly_increasing_with_tier()
        {
            for (var tier = 1; tier <= TestTunables.Frozen.MaxTier; tier++)
                Assert.True(System.BandAnchor(tier) > System.BandAnchor(tier - 1));
        }

        // ── Classify — within-tier band partition (low/mid/high thirds) ──────────

        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        [InlineData(6)]
        public void Classify_partitions_the_tier_span_into_three_bands(int tier)
        {
            var tierFloor = System.BandAnchor(tier) + TestTunables.Frozen.BandSpan; // TierReferencePower(tier)
            var range1 = System.TargetRange(tier, 1, PowerScale.Character);
            var range2 = System.TargetRange(tier, 2, PowerScale.Character);
            var range3 = System.TargetRange(tier, 3, PowerScale.Character);

            Assert.Equal(1, System.Classify(tierFloor, PowerScale.Character).Band);
            Assert.Equal(1, System.Classify(range1.MaxPower - 1, PowerScale.Character).Band);
            Assert.Equal(2, System.Classify(range2.MinPower, PowerScale.Character).Band);
            Assert.Equal(2, System.Classify(range2.MaxPower - 1, PowerScale.Character).Band);
            Assert.Equal(3, System.Classify(range3.MinPower, PowerScale.Character).Band);

            // range3.MaxPower - 1 is deliberately NOT checked here: for tier < MaxTier, the final
            // BandSpan-wide slice of band 3 is the tier-boundary overlap zone (retained hysteresis)
            // and reclassifies into (tier + 1, band 1) — see
            // Classify_a_value_in_the_tier_boundary_overlap_returns_the_higher_tier_at_band_one.
            // Check a power safely inside band 3, below where that overlap begins.
            var safelyInsideBand3 = range3.MaxPower - 1 - TestTunables.Frozen.BandSpan;
            Assert.Equal(tier, System.Classify(safelyInsideBand3, PowerScale.Character).Tier);
            Assert.Equal(3, System.Classify(safelyInsideBand3, PowerScale.Character).Band);
        }

        // ── TargetRange — the inverse query ───────────────────────────────────────

        [Fact]
        public void TargetRange_band_one_starts_at_the_tier_reference_power()
        {
            for (var tier = 0; tier <= TestTunables.Frozen.MaxTier; tier++)
            {
                var tierFloor = System.BandAnchor(tier) + TestTunables.Frozen.BandSpan;
                Assert.Equal(tierFloor, System.TargetRange(tier, 1, PowerScale.Character).MinPower);
            }
        }

        [Fact]
        public void TargetRange_band_three_max_abuts_the_next_tiers_band_one_min()
        {
            for (var tier = 0; tier < TestTunables.Frozen.MaxTier; tier++)
            {
                var band3Max = System.TargetRange(tier, 3, PowerScale.Character).MaxPower;
                var nextBand1Min = System.TargetRange(tier + 1, 1, PowerScale.Character).MinPower;
                Assert.Equal(nextBand1Min, band3Max);
            }
        }

        [Fact]
        public void TargetRange_cells_partition_within_a_tier_with_no_gap_or_overlap()
        {
            for (var tier = 0; tier <= TestTunables.Frozen.MaxTier; tier++)
            {
                var r1 = System.TargetRange(tier, 1, PowerScale.Character);
                var r2 = System.TargetRange(tier, 2, PowerScale.Character);
                var r3 = System.TargetRange(tier, 3, PowerScale.Character);

                Assert.True(r1.MinPower < r1.MaxPower);
                Assert.Equal(r1.MaxPower, r2.MinPower);
                Assert.Equal(r2.MaxPower, r3.MinPower);
                Assert.True(r3.MinPower < r3.MaxPower);
            }
        }

        [Fact]
        public void TargetRange_cell_floors_are_strictly_increasing_across_the_whole_table()
        {
            var previous = int.MinValue;
            for (var tier = 0; tier <= TestTunables.Frozen.MaxTier; tier++)
            {
                for (var band = 1; band <= TestTunables.Frozen.BandsPerTier; band++)
                {
                    var min = System.TargetRange(tier, band, PowerScale.Character).MinPower;
                    Assert.True(min > previous, $"(tier {tier}, band {band}) floor {min} must exceed the previous cell's floor {previous}.");
                    previous = min;
                }
            }
        }

        [Theory]
        [InlineData(-1, 1)]
        [InlineData(7, 1)]
        [InlineData(0, 0)]
        [InlineData(0, 4)]
        public void TargetRange_rejects_an_out_of_range_cell(int tier, int band)
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => System.TargetRange(tier, band, PowerScale.Character));
        }

        // ── PowerBudgetMath: the pure split (authoring-api-surface WP1) ───────────
        //
        // The standards editor previews target ranges for *candidate* tunables, so the formulas are
        // callable as pure statics over a supplied tunables record. These pin the two properties the
        // split has to have: parity with the composed instance for equal tunables, and no effect on
        // that instance's own ctor-injected snapshot.

        [Fact]
        public void PowerBudgetMath_TargetRange_matches_the_composed_instance_for_equal_tunables()
        {
            for (var tier = 0; tier <= TestTunables.Frozen.MaxTier; tier++)
            {
                for (var band = 1; band <= TestTunables.Frozen.BandsPerTier; band++)
                {
                    Assert.Equal(
                        System.TargetRange(tier, band, PowerScale.Character),
                        PowerBudgetMath.TargetRange(TestTunables.Frozen, tier, band, PowerScale.Character));
                }
            }
        }

        [Theory]
        [InlineData(-1, 1)]
        [InlineData(7, 1)]
        [InlineData(0, 0)]
        [InlineData(0, 4)]
        public void PowerBudgetMath_TargetRange_rejects_an_out_of_range_cell(int tier, int band)
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.TargetRange(TestTunables.Frozen, tier, band, PowerScale.Character));
        }

        [Fact]
        public void PowerBudgetMath_Estimate_and_Classify_match_the_composed_instance()
        {
            var snapshot = new PowerSnapshot(new Dictionary<ScoreId, int>
            {
                [ScoreId.Body] = 14,
                [ScoreId.HpMax] = 140,
                [ScoreId.AttackPower] = 9,
            });

            var estimate = System.Estimate(snapshot, tier: 2);
            Assert.Equal(estimate, PowerBudgetMath.Estimate(TestTunables.Frozen, snapshot, tier: 2));
            Assert.Equal(System.Classify(estimate, PowerScale.Character), PowerBudgetMath.Classify(TestTunables.Frozen, estimate, PowerScale.Character));
            Assert.Equal(System.BandAnchor(3), PowerBudgetMath.BandAnchor(TestTunables.Frozen, 3));
        }

        [Fact]
        public void PowerBudgetMath_evaluating_other_tunables_does_not_disturb_the_composed_instance()
        {
            var before = System.TargetRange(1, 2, PowerScale.Character);

            // A deliberately different candidate document — the shape the standards editor previews.
            var candidate = TestTunables.Frozen with { BandSpan = 5, TierBaselineStep = 40 };
            var candidateRange = PowerBudgetMath.TargetRange(candidate, 1, 2, PowerScale.Character);

            Assert.NotEqual(before, candidateRange);
            Assert.Equal(before, System.TargetRange(1, 2, PowerScale.Character));
        }

        // ── Contribution ladder (power-contribution-budget, gap slice 5c) ─────────────
        // Defaults: AttackPower/Defense weigh 8, TierSpan = 120, BandStep = 40, item w = 0.5 → rung 20.

        private static PowerSnapshot Part(int attackPower = 0, int defense = 0) =>
            new(new Dictionary<ScoreId, int> { [ScoreId.AttackPower] = attackPower, [ScoreId.Defense] = defense });

        [Fact]
        public void MeasureContribution_power_is_the_weighted_sum_with_no_tier_baseline()
        {
            var part = Part(attackPower: 2);

            var reading = System.MeasureContribution(ContributionKind.Item, part, 1.0);

            Assert.Equal(16, reading.Power);
            Assert.Equal(System.Estimate(part, 0), reading.Power);
            Assert.Equal(new PowerBand(0, 1), reading.Cell);
        }

        [Fact]
        public void MeasureContribution_band_steps_are_power_over_the_band_step()
        {
            Assert.Equal(0.40, System.MeasureContribution(ContributionKind.Item, Part(attackPower: 2), 1.0).BandSteps, 10);
            Assert.Equal(-0.20, System.MeasureContribution(ContributionKind.Item, Part(defense: -1), 1.0).BandSteps, 10);
        }

        [Theory]
        [InlineData(0, 0, 1)]
        [InlineData(19, 0, 1)]
        [InlineData(20, 0, 2)]
        [InlineData(59, 0, 3)]
        [InlineData(60, 1, 1)]
        [InlineData(359, 5, 3)]
        [InlineData(360, 6, 1)]
        [InlineData(399, 6, 2)]
        [InlineData(400, 6, 3)]  // the top cell (index 20) begins at 20 x 20
        public void ClassifyContribution_walks_the_ladder_tier_major(int power, int tier, int band)
        {
            Assert.Equal(new PowerBand(tier, band),
                PowerBudgetMath.ClassifyContribution(TestTunables.Frozen, ContributionKind.Item, power, 1.0));
        }

        [Fact]
        public void ClassifyContribution_is_monotonic_over_every_rung_of_the_table()
        {
            var t = TestTunables.Frozen;
            var previous = -1;
            for (var power = -40; power <= 500; power++)
            {
                var cell = PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, power, 1.0);
                var index = t.GlobalBandIndex(cell.Tier, cell.Band);
                Assert.True(index >= previous, $"Ladder went backwards at power {power}.");
                Assert.NotEqual(0, cell.Band);
                previous = index;
            }
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(-8)]
        [InlineData(int.MinValue)]
        public void ClassifyContribution_clamps_below_zero(int power)
        {
            Assert.Equal(new PowerBand(0, 1),
                PowerBudgetMath.ClassifyContribution(TestTunables.Frozen, ContributionKind.Item, power, 1.0));
        }

        [Theory]
        [InlineData(420)]  // past the top rung
        [InlineData(10_000)]
        [InlineData(int.MaxValue)]
        public void ClassifyContribution_clamps_above_the_top_rung(int power)
        {
            var t = TestTunables.Frozen;
            Assert.Equal(new PowerBand(t.MaxTier, t.BandsPerTier),
                PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, power, 1.0));
        }

        [Theory]
        [InlineData(0.5)]   // integer rung (20)
        [InlineData(0.33)]  // non-integer rung (13.2)
        [InlineData(0.07)]  // non-integer rung (2.8)
        public void ContributionRange_inverts_ClassifyContribution_for_every_cell(double fraction)
        {
            var t = TestTunables.Frozen with
            {
                ContributionLadder = new Dictionary<ContributionKind, double> { [ContributionKind.Item] = fraction },
            };

            for (var tier = 0; tier <= t.MaxTier; tier++)
            {
                for (var band = 1; band <= t.BandsPerTier; band++)
                {
                    var range = PowerBudgetMath.ContributionRange(t, ContributionKind.Item, tier, band, 1.0);
                    var cell = new PowerBand(tier, band);

                    Assert.True(range.MinPower < range.MaxPower, $"Empty range for {cell} at w={fraction}.");
                    Assert.Equal(cell, PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, range.MinPower, 1.0));
                    Assert.Equal(cell, PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, range.MaxPower - 1, 1.0));

                    var isTop = tier == t.MaxTier && band == t.BandsPerTier;
                    if (!isTop)
                    {
                        var next = band == t.BandsPerTier ? (tier + 1, 1) : (tier, band + 1);
                        var nextRange = PowerBudgetMath.ContributionRange(t, ContributionKind.Item, next.Item1, next.Item2, 1.0);
                        Assert.Equal(nextRange.MinPower, range.MaxPower);
                    }
                }
            }
        }

        [Fact]
        public void ContributionRange_matches_the_provisional_item_table()
        {
            Assert.Equal(new PowerRange(0, 20), System.ContributionRange(ContributionKind.Item, 0, 1, 1.0));
            Assert.Equal(new PowerRange(20, 40), System.ContributionRange(ContributionKind.Item, 0, 2, 1.0));
            Assert.Equal(new PowerRange(40, 60), System.ContributionRange(ContributionKind.Item, 0, 3, 1.0));
            Assert.Equal(new PowerRange(60, 80), System.ContributionRange(ContributionKind.Item, 1, 1, 1.0));
            Assert.Equal(new PowerRange(140, 160), System.ContributionRange(ContributionKind.Item, 2, 2, 1.0));
        }

        [Theory]
        [InlineData(-1, 1)]
        [InlineData(7, 1)]
        [InlineData(0, 0)]
        [InlineData(0, 4)]
        public void ContributionRange_rejects_an_out_of_table_cell(int tier, int band)
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => System.ContributionRange(ContributionKind.Item, tier, band, 1.0));
        }

        [Fact]
        public void Contribution_members_reject_a_kind_missing_from_the_ladder()
        {
            var t = TestTunables.Frozen with { ContributionLadder = new Dictionary<ContributionKind, double>() };
            var system = new PowerBudgetSystem(t);

            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => system.MeasureContribution(ContributionKind.Item, Part(attackPower: 1), 1.0));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => system.ContributionRange(ContributionKind.Item, 0, 1, 1.0));
        }

        [Fact]
        public void Contribution_statics_reject_a_non_positive_unit()
        {
            // TierBaselineStep 0 → TierSpan 0 → BandStep 0 → rung 0.
            var zeroStep = TestTunables.Frozen with { TierBaselineStep = 0 };
            Assert.Equal(0, zeroStep.BandStep());

            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.MeasureContribution(zeroStep, ContributionKind.Item, Part(attackPower: 1), 1.0));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.ClassifyContribution(zeroStep, ContributionKind.Item, 16, 1.0));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.ContributionRange(zeroStep, ContributionKind.Item, 0, 1, 1.0));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.BandSteps(zeroStep, 16));

            var zeroFraction = TestTunables.Frozen with
            {
                ContributionLadder = new Dictionary<ContributionKind, double> { [ContributionKind.Item] = 0 },
            };
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.ClassifyContribution(zeroFraction, ContributionKind.Item, 16, 1.0));
        }

        [Fact]
        public void The_ladder_scales_with_the_fraction()
        {
            var t = TestTunables.Frozen with
            {
                ContributionLadder = new Dictionary<ContributionKind, double> { [ContributionKind.Item] = 0.25 },
            };

            Assert.Equal(new PowerRange(10, 20), PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 2, 1.0));
            Assert.Equal(new PowerBand(0, 2), PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, 16, 1.0));
        }

        // ── Gear-budget share (gap slice 5d, decisions 22–24) ─────────────────────

        [Fact]
        public void The_rung_scales_with_the_share()
        {
            var t = TestTunables.Frozen; // full-set rung 20 power

            // A main hand at the default units (2 of 8) prices on a quarter rung: 5 power wide.
            Assert.Equal(new PowerRange(0, 5), PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 1, 0.25));
            Assert.Equal(new PowerRange(5, 10), PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 2, 0.25));
            // +1 attack power (8 power) is a (0,2) main hand but a (0,1) full set.
            Assert.Equal(new PowerBand(0, 2), PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, 8, 0.25));
            Assert.Equal(new PowerBand(0, 1), PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, 8, 1.0));
            Assert.Equal(new PowerBand(0, 2),
                PowerBudgetMath.MeasureContribution(t, ContributionKind.Item, Part(attackPower: 1), 0.25).Cell);
        }

        [Fact]
        public void A_full_share_reproduces_the_whole_budget_rung()
        {
            var t = TestTunables.Frozen;
            var rung = PowerBudgetMath.LadderRung(t, ContributionKind.Item);

            Assert.Equal(20, rung);
            Assert.Equal(new PowerRange(0, 20), PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 1, 1.0));
            Assert.Equal(new PowerRange(20, 40), PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 2, 1.0));
        }

        [Fact]
        public void A_rung_under_one_power_leaves_empty_cells_and_every_range_still_inverts()
        {
            var t = TestTunables.Frozen;
            const double ring = 0.1 / 8.0; // rung 0.25 power

            Assert.Equal(new PowerRange(0, 1), PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 1, ring));
            var empty = PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 2, ring);
            Assert.Equal(empty.MinPower, empty.MaxPower);

            for (var tier = 0; tier <= 1; tier++)
                for (var band = 1; band <= t.BandsPerTier; band++)
                {
                    var range = PowerBudgetMath.ContributionRange(t, ContributionKind.Item, tier, band, ring);
                    for (var power = range.MinPower; power < range.MaxPower; power++)
                        Assert.Equal(new PowerBand(tier, band), PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, power, ring));
                }
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(-0.5)]
        [InlineData(double.NaN)]
        [InlineData(double.PositiveInfinity)]
        public void A_share_that_is_not_a_positive_finite_number_throws(double share)
        {
            var t = TestTunables.Frozen;
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.ClassifyContribution(t, ContributionKind.Item, 8, share));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 0, 1, share));
            Assert.Throws<System.ArgumentOutOfRangeException>(
                () => System.MeasureContribution(ContributionKind.Item, Part(attackPower: 1), share));
        }

        [Fact]
        public void PowerBudgetMath_contribution_statics_match_the_composed_instance()
        {
            var part = Part(attackPower: 5, defense: 3);
            var t = TestTunables.Frozen;

            Assert.Equal(System.MeasureContribution(ContributionKind.Item, part, 1.0),
                PowerBudgetMath.MeasureContribution(t, ContributionKind.Item, part, 1.0));
            Assert.Equal(System.ContributionRange(ContributionKind.Item, 1, 3, 1.0),
                PowerBudgetMath.ContributionRange(t, ContributionKind.Item, 1, 3, 1.0));
        }

        [Fact]
        public void BandStep_is_tier_span_over_bands_per_tier()
        {
            var t = TestTunables.Frozen;
            Assert.Equal(40, t.BandStep());
            Assert.Equal(t.TierSpan() / t.BandsPerTier, t.BandStep());
        }

        [Theory]
        [InlineData(0, 0, 1)]
        [InlineData(2, 0, 3)]
        [InlineData(3, 1, 1)]
        [InlineData(20, 6, 3)]
        [InlineData(-5, 0, 1)]
        [InlineData(99, 6, 3)]
        public void CellAt_inverts_GlobalBandIndex_and_clamps_to_the_table(int index, int tier, int band)
        {
            var t = TestTunables.Frozen;
            Assert.Equal(new PowerBand(tier, band), t.CellAt(index));
            if (index is >= 0 and <= 20)
                Assert.Equal(index, t.GlobalBandIndex(tier, band));
        }

        [Fact]
        public void Default_ladder_carries_every_contribution_kind()
        {
            foreach (var kind in global::System.Enum.GetValues<ContributionKind>())
                Assert.True(TestTunables.Frozen.ContributionLadder.ContainsKey(kind), $"Default ladder lacks '{kind}'.");
        }

        [Fact]
        public void Omitting_the_ladder_in_the_constructor_normalizes_to_the_default_ladder()
        {
            var t = new PowerBudgetTunables(
                TestTunables.Frozen.Weights, 20, 3, TestTunables.Frozen.ReferenceBaseScores,
                6, 10, TestTunables.Frozen.TrackedScores);

            Assert.Same(PowerBudgetTunables.DefaultContributionLadder, t.ContributionLadder);
        }
            // ── Power scales (balance-calibration WP1, Postconditions 1–4) ───────────

        // The mob scale shifted by 1.1 band steps (44 power at the default 40-power band step).
        private static PowerBudgetTunables WithMobOffset(double offset) => TestTunables.Frozen with
        {
            ScaleOffsets = new Dictionary<PowerScale, double>
            {
                [PowerScale.Character] = 0.0,
                [PowerScale.Mob] = offset,
            },
        };

        [Fact]
        public void Default_scale_offsets_carry_every_scale_with_the_calibrated_mob_offset()
        {
            foreach (var scale in global::System.Enum.GetValues<PowerScale>())
                Assert.True(PowerBudgetTunables.DefaultScaleOffsets.ContainsKey(scale), $"Default offsets lack '{scale}'.");
            Assert.Equal(0.0, PowerBudgetTunables.DefaultScaleOffsets[PowerScale.Character]);
            // Shipped pin (gap slice 5e calibration, DevWorld seed 42, N 400; was 1.6 at 5d) — re-pin on adoption.
            Assert.Equal(1.7, PowerBudgetTunables.DefaultScaleOffsets[PowerScale.Mob], precision: 12);
        }

        [Fact]
        public void Omitting_scale_offsets_in_the_constructor_normalizes_to_the_defaults()
        {
            var t = new PowerBudgetTunables(
                TestTunables.Frozen.Weights, 20, 3, TestTunables.Frozen.ReferenceBaseScores,
                6, 10, TestTunables.Frozen.TrackedScores);

            Assert.Same(PowerBudgetTunables.DefaultScaleOffsets, t.ScaleOffsets);
        }

        [Fact]
        public void Mob_scale_at_offset_zero_matches_the_character_scale_for_every_cell()
        {
            var t = TestTunables.Frozen;
            for (var tier = 0; tier <= t.MaxTier; tier++)
                for (var band = 1; band <= t.BandsPerTier; band++)
                    Assert.Equal(System.TargetRange(tier, band, PowerScale.Character), System.TargetRange(tier, band, PowerScale.Mob));
            for (var power = 0; power <= 3000; power += 7)
                Assert.Equal(System.Classify(power, PowerScale.Character), System.Classify(power, PowerScale.Mob));
        }

        [Fact]
        public void Mob_classification_is_character_classification_of_the_shifted_power()
        {
            var t = WithMobOffset(1.1);
            var shift = t.ScaleShift(PowerScale.Mob);
            Assert.Equal(44, shift);

            for (var power = 0; power <= 3000; power += 7)
                Assert.Equal(
                    PowerBudgetMath.Classify(t, power + shift, PowerScale.Character),
                    PowerBudgetMath.Classify(t, power, PowerScale.Mob));
        }

        [Fact]
        public void Mob_target_range_is_the_character_range_lowered_by_the_shift_for_every_cell()
        {
            var t = WithMobOffset(1.1);
            var shift = t.ScaleShift(PowerScale.Mob);
            for (var tier = 0; tier <= t.MaxTier; tier++)
            {
                for (var band = 1; band <= t.BandsPerTier; band++)
                {
                    var character = PowerBudgetMath.TargetRange(t, tier, band, PowerScale.Character);
                    var mob = PowerBudgetMath.TargetRange(t, tier, band, PowerScale.Mob);
                    Assert.Equal(new PowerRange(character.MinPower - shift, character.MaxPower - shift), mob);
                    // Every mob-scale range classifies back into its own cell on the mob scale.
                    Assert.Equal(new PowerBand(tier, band), PowerBudgetMath.Classify(t, mob.MinPower, PowerScale.Mob));
                }
            }
        }

        [Theory]
        [InlineData(0.0125, 1)]   // 0.5 power → away from zero → 1
        [InlineData(0.0375, 2)]   // 1.5 power → 2
        [InlineData(0.01, 0)]     // 0.4 power → 0
        public void Scale_shift_rounds_half_away_from_zero(double offset, int expected)
        {
            Assert.Equal(expected, WithMobOffset(offset).ScaleShift(PowerScale.Mob));
        }

        [Fact]
        public void A_scale_missing_from_the_offsets_throws()
        {
            var t = TestTunables.Frozen with
            {
                ScaleOffsets = new Dictionary<PowerScale, double> { [PowerScale.Character] = 0.0 },
            };
            Assert.Throws<global::System.ArgumentOutOfRangeException>(() => t.ScaleShift(PowerScale.Mob));
            Assert.Throws<global::System.ArgumentOutOfRangeException>(() => PowerBudgetMath.Classify(t, 400, PowerScale.Mob));
            Assert.Throws<global::System.ArgumentOutOfRangeException>(() => new PowerBudgetSystem(t).ScaleOffset(PowerScale.Mob));
        }

        [Fact]
        public void Facade_matches_the_statics_with_scale()
        {
            var t = WithMobOffset(0.75);
            var system = new PowerBudgetSystem(t);
            foreach (var scale in global::System.Enum.GetValues<PowerScale>())
            {
                Assert.Equal(PowerBudgetMath.TargetRange(t, 1, 2, scale), system.TargetRange(1, 2, scale));
                Assert.Equal(PowerBudgetMath.Classify(t, 640, scale), system.Classify(640, scale));
                Assert.Equal(t.ScaleOffsets[scale], system.ScaleOffset(scale));
            }
            Assert.Equal(PowerBudgetMath.BandSteps(t, 30), system.BandSteps(30));
            Assert.Equal(0.75, system.BandSteps(30));
        }

        [Fact]
        public void Uniform_tracked_gain_is_weight_independent_in_band_steps()
        {
            // +d of every tracked score is worth d × BandsPerTier / TierBaselineStep band steps,
            // whatever the tracked weights are — the calibration yardstick (OQ13).
            Assert.Equal(0.9, TestTunables.Frozen.UniformTrackedGainBandSteps(3), precision: 10);

            foreach (var (body, hp) in new[] { (10, 2), (4, 7), (1, 1), (13, 0) })
            {
                var weights = new Dictionary<ScoreId, int>(TestTunables.Frozen.Weights)
                {
                    [ScoreId.Body] = body,
                    [ScoreId.HpMax] = hp,
                };
                var t = TestTunables.Frozen with { Weights = weights };
                const int d = 3;
                var gainPower = body * d + hp * d;
                Assert.Equal((double)gainPower / t.TierSpan() * t.BandsPerTier, t.UniformTrackedGainBandSteps(d), precision: 10);
            }
        }
    }
}
