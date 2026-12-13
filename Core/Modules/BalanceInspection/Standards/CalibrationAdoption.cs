using System;
using System.Collections.Generic;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// One calibration-report row a designer chose to adopt (balance-calibration, R11). Carries the
    /// <b>measured</b> value; <see cref="CalibrationAdoption.Apply"/> owns the rounding.
    /// </summary>
    public abstract record CalibrationAdoptionChoice
    {
        private CalibrationAdoptionChoice() { }

        /// <summary>A score's implied weight — rounded half-away to an int, floored at 0.</summary>
        public sealed record Weight(ScoreId Score, double Value) : CalibrationAdoptionChoice;

        /// <summary>The mob scale's hunting offset in band steps — rounded to 0.05, floored at 0.</summary>
        public sealed record MobOffset(double Value) : CalibrationAdoptionChoice;

        /// <summary>The item contribution ladder's fraction — taken as given (the store validates it).</summary>
        public sealed record ItemFraction(double Value) : CalibrationAdoptionChoice;
    }

    /// <summary>
    /// Applies one adopted calibration row to a standards document, returning a <b>new</b> document
    /// with exactly that one field changed (the input is never mutated). Nothing is applied
    /// automatically: the Standards page calls this on an explicit Adopt, then saves through
    /// <see cref="IBalanceStandardsStore.SaveAsync"/> (structural validation + warnings); the change
    /// takes effect on restart. Lives beside the store because it edits only the standards document.
    /// </summary>
    public static class CalibrationAdoption
    {
        /// <summary>Offset quanta per band step: adoption rounds the mob offset to 1/20 = 0.05 steps.</summary>
        public const int OffsetQuantaPerStep = 20;

        public static BalanceStandardsDocument Apply(BalanceStandardsDocument document, CalibrationAdoptionChoice choice)
        {
            var tunables = document.Tunables;
            var adopted = choice switch
            {
                CalibrationAdoptionChoice.Weight weight => tunables with
                {
                    Weights = With(tunables.Weights, weight.Score, RoundWeight(weight.Value)),
                },
                CalibrationAdoptionChoice.MobOffset offset => tunables with
                {
                    ScaleOffsets = With(tunables.ScaleOffsets, PowerScale.Mob, RoundOffset(offset.Value)),
                },
                CalibrationAdoptionChoice.ItemFraction fraction => tunables with
                {
                    ContributionLadder = With(tunables.ContributionLadder, ContributionKind.Item, fraction.Value),
                },
                _ => throw new ArgumentOutOfRangeException(nameof(choice), choice, "unknown adoption choice."),
            };

            return document with { Tunables = adopted };
        }

        /// <summary>Half-away-from-zero to an int, never below 0 (a negative measurement is shown, not adopted as negative).</summary>
        public static int RoundWeight(double value) =>
            Math.Max(0, (int)Math.Round(value, MidpointRounding.AwayFromZero));

        /// <summary>
        /// To the nearest 0.05 (half away), never below 0. Multiplies by the integer quanta count rather
        /// than dividing by 0.05, so an exact midpoint such as 1.125 rounds up instead of falling to
        /// binary noise.
        /// </summary>
        public static double RoundOffset(double value) =>
            Math.Max(0.0, Math.Round(value * OffsetQuantaPerStep, MidpointRounding.AwayFromZero) / OffsetQuantaPerStep);

        private static IReadOnlyDictionary<TKey, TValue> With<TKey, TValue>(
            IReadOnlyDictionary<TKey, TValue> source, TKey key, TValue value) where TKey : notnull
        {
            var copy = new Dictionary<TKey, TValue>(source) { [key] = value };
            return copy;
        }
    }
}
