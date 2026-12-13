using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;
using Hedron.Tests.Harness;

namespace Hedron.Tests.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// Tier 1 — system-unit tests for <see cref="ReferenceLadder"/> and the registry's resolved
    /// reference (balance-calibration WP1, Postconditions 9–10): every cell's derived reference
    /// sits at its cell floor on the character scale, adjacent in-tier references are one band step
    /// apart, and an authored <c>gearBonuses</c> overrides the derivation.
    /// </summary>
    public sealed class ReferenceLadderTests
    {
        private static readonly PowerBudgetTunables Tunables = TestTunables.Frozen;

        private static int Power(PowerBudgetTunables tunables, IReadOnlyDictionary<ScoreId, int> bonuses, int tier)
            => PowerBudgetMath.Estimate(tunables, ReferenceLadder.Compose(tunables, bonuses), tier);

        [Fact]
        public void Band_one_of_every_tier_gets_no_bonus()
        {
            for (var tier = 0; tier <= Tunables.MaxTier; tier++)
                Assert.Empty(ReferenceLadder.Derive(Tunables, tier, 1));
        }

        [Fact]
        public void Every_derived_reference_classifies_into_its_cell_at_the_floor()
        {
            var largestMixWeight = BalanceStandardsDefaults.ReferenceStepMix.Keys.Max(score => Tunables.Weights[score]);

            for (var tier = 0; tier <= Tunables.MaxTier; tier++)
            {
                for (var band = 1; band <= Tunables.BandsPerTier; band++)
                {
                    var power = Power(Tunables, ReferenceLadder.Derive(Tunables, tier, band), tier);
                    var floor = PowerBudgetMath.TargetRange(Tunables, tier, band, PowerScale.Character).MinPower;

                    Assert.Equal(new PowerBand(tier, band), PowerBudgetMath.Classify(Tunables, power, PowerScale.Character));
                    Assert.InRange(power - floor, 0, largestMixWeight - 1);
                }
            }
        }

        [Fact]
        public void Adjacent_in_tier_references_are_about_one_band_step_apart()
        {
            var step = Tunables.BandStep();
            var largestMixWeight = BalanceStandardsDefaults.ReferenceStepMix.Keys.Max(score => Tunables.Weights[score]);

            for (var tier = 0; tier <= Tunables.MaxTier; tier++)
            {
                for (var band = 2; band <= Tunables.BandsPerTier; band++)
                {
                    var lower = Power(Tunables, ReferenceLadder.Derive(Tunables, tier, band - 1), tier);
                    var upper = Power(Tunables, ReferenceLadder.Derive(Tunables, tier, band), tier);
                    Assert.InRange(upper - lower, step - largestMixWeight, step + largestMixWeight);
                }
            }
        }

        [Fact]
        public void The_default_mix_spreads_one_band_step_across_gear_and_combat_tracks()
        {
            // (0,2) at the defaults: 40 power → 10 per share → AP 1, Def 1, Body 1, HpMax 5 (36),
            // then topped up on HpMax (the cheapest weight) to the floor: HpMax 7 (40).
            var bonuses = ReferenceLadder.Derive(Tunables, 0, 2);
            Assert.Equal(1, bonuses[ScoreId.AttackPower]);
            Assert.Equal(1, bonuses[ScoreId.Defense]);
            Assert.Equal(1, bonuses[ScoreId.Body]);
            Assert.Equal(7, bonuses[ScoreId.HpMax]);
            Assert.Equal(Tunables.BandStep(), Power(Tunables, bonuses, 0) - Power(Tunables, new Dictionary<ScoreId, int>(), 0));
        }

        [Fact]
        public void A_zero_weight_mix_score_is_skipped_and_the_mix_renormalized()
        {
            var weights = new Dictionary<ScoreId, int>(Tunables.Weights) { [ScoreId.Defense] = 0 };
            var tunables = Tunables with { Weights = weights };

            var bonuses = ReferenceLadder.Derive(tunables, 1, 3);

            Assert.False(bonuses.ContainsKey(ScoreId.Defense));
            var power = Power(tunables, bonuses, 1);
            Assert.Equal(new PowerBand(1, 3), PowerBudgetMath.Classify(tunables, power, PowerScale.Character));
        }

        [Fact]
        public void An_out_of_table_cell_throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => ReferenceLadder.Derive(Tunables, Tunables.MaxTier + 1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => ReferenceLadder.Derive(Tunables, 0, 0));
        }

        // ── Registry: resolved reference + override semantics ─────────────────

        private static BalanceStandardsRegistry Registry(params BalanceStandard[] cells) => new(
            new BalanceStandardsDocument(Tunables, 1, BalanceStandardsDefaults.Outcomes, cells));

        [Fact]
        public void The_registry_resolves_every_unauthored_cell_to_the_derivation()
        {
            var registry = Registry();

            for (var tier = 0; tier <= Tunables.MaxTier; tier++)
            {
                for (var band = 1; band <= Tunables.BandsPerTier; band++)
                {
                    Assert.Equal(ReferenceLadder.Derive(Tunables, tier, band), registry.ReferenceBonuses(tier, band));
                    Assert.Equal(
                        ReferenceLadder.Compose(Tunables, ReferenceLadder.Derive(Tunables, tier, band)).Scores,
                        registry.ReferenceSnapshot(tier, band).Scores);
                }
            }
            Assert.Empty(registry.OverriddenCells);
        }

        [Fact]
        public void A_present_gear_map_overrides_the_derivation_even_when_empty()
        {
            var registry = Registry(
                new BalanceStandard(0, 2, new ReferenceBuildDefinition(new Dictionary<ScoreId, int>(), Array.Empty<string>()), null),
                new BalanceStandard(2, 3, new ReferenceBuildDefinition(
                    new Dictionary<ScoreId, int> { [ScoreId.AttackPower] = 9 }, Array.Empty<string>()), null),
                // Authored for its outcomes only: gear absent → still derived.
                new BalanceStandard(1, 2, new ReferenceBuildDefinition(null, new[] { "kick" }),
                    new OutcomeTolerances(0.5, 0.2, 0.6)));

            Assert.True(registry.IsReferenceOverridden(0, 2));
            Assert.Empty(registry.ReferenceBonuses(0, 2)); // "the base build"
            Assert.True(registry.IsReferenceOverridden(2, 3));
            Assert.Equal(9, registry.ReferenceBonuses(2, 3)[ScoreId.AttackPower]);
            Assert.False(registry.IsReferenceOverridden(1, 2));
            Assert.Equal(ReferenceLadder.Derive(Tunables, 1, 2), registry.ReferenceBonuses(1, 2));
            Assert.Equal(new[] { new PowerBand(0, 2), new PowerBand(2, 3) }, registry.OverriddenCells);
        }
    }
}
