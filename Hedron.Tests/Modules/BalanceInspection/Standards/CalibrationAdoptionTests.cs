using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Modules.BalanceInspection.Standards
{
    /// <summary>Tier 1 — <see cref="CalibrationAdoption"/> (balance-calibration WP2, Postcondition 19).</summary>
    public sealed class CalibrationAdoptionTests
    {
        private static readonly BalanceStandardsDocument Original = BalanceStandardsDefaults.Document;

        [Fact]
        public void Adopting_a_weight_changes_exactly_that_weight()
        {
            var adopted = CalibrationAdoption.Apply(Original, new CalibrationAdoptionChoice.Weight(ScoreId.AttackPower, 29.5));

            Assert.Equal(30, adopted.Tunables.Weights[ScoreId.AttackPower]);
            foreach (var (score, weight) in Original.Tunables.Weights)
            {
                if (score != ScoreId.AttackPower)
                    Assert.Equal(weight, adopted.Tunables.Weights[score]);
            }
            Assert.Equal(Original.Tunables.ScaleOffsets, adopted.Tunables.ScaleOffsets);
            Assert.Equal(Original.Tunables.ContributionLadder, adopted.Tunables.ContributionLadder);
            Assert.Equal(Original.Tunables with { Weights = adopted.Tunables.Weights }, adopted.Tunables);
            Assert.Equal(Original with { Tunables = adopted.Tunables }, adopted);
        }

        [Theory]
        [InlineData(2.5, 3)]
        [InlineData(2.49, 2)]
        [InlineData(-0.4, 0)]
        [InlineData(-3.0, 0)]
        public void Weight_rounds_half_away_and_never_goes_negative(double measured, int expected) =>
            Assert.Equal(expected, CalibrationAdoption.RoundWeight(measured));

        [Fact]
        public void Adopting_the_mob_offset_changes_only_the_mob_scale()
        {
            var adopted = CalibrationAdoption.Apply(Original, new CalibrationAdoptionChoice.MobOffset(1.1234));

            Assert.Equal(1.10, adopted.Tunables.ScaleOffsets[PowerScale.Mob], precision: 12);
            Assert.Equal(0.0, adopted.Tunables.ScaleOffsets[PowerScale.Character]);
            Assert.Equal(Original.Tunables with { ScaleOffsets = adopted.Tunables.ScaleOffsets }, adopted.Tunables);
        }

        [Theory]
        [InlineData(1.125, 1.15)]
        [InlineData(1.12, 1.10)]
        [InlineData(1.6, 1.60)]
        [InlineData(-0.2, 0.0)]
        public void Offset_rounds_to_the_nearest_0_05(double measured, double expected) =>
            Assert.Equal(expected, CalibrationAdoption.RoundOffset(measured), precision: 12);

        [Fact]
        public void Adopting_the_item_fraction_changes_only_the_item_rung()
        {
            var adopted = CalibrationAdoption.Apply(Original, new CalibrationAdoptionChoice.ItemFraction(0.75));

            Assert.Equal(0.75, adopted.Tunables.ContributionLadder[ContributionKind.Item]);
            Assert.Equal(Original.Tunables with { ContributionLadder = adopted.Tunables.ContributionLadder }, adopted.Tunables);
        }

        [Fact]
        public void The_input_document_is_not_mutated()
        {
            var attackBefore = Original.Tunables.Weights[ScoreId.AttackPower];
            var offsetBefore = Original.Tunables.ScaleOffsets[PowerScale.Mob];

            CalibrationAdoption.Apply(Original, new CalibrationAdoptionChoice.Weight(ScoreId.AttackPower, 99));
            CalibrationAdoption.Apply(Original, new CalibrationAdoptionChoice.MobOffset(2));

            Assert.Equal(attackBefore, Original.Tunables.Weights[ScoreId.AttackPower]);
            Assert.Equal(offsetBefore, Original.Tunables.ScaleOffsets[PowerScale.Mob]);
        }
    }
}
