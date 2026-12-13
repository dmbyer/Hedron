using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Hedron.Core.Modules.Stats;

namespace Hedron.Core.Systems
{
    /// <summary>
    /// Plain-data tunables for <see cref="PowerBudgetSystem"/> — the single permitted constructor
    /// input under the snapshot-only extensibility principle (see
    /// <c>docs/design/power-model.md</c>). Composed by the host (<c>BalanceInspectionModule</c>)
    /// from either <see cref="Default"/> (no standards file present) or the loaded balance-standards
    /// document; the oracle itself never gains a registry/loader/domain reference (INV-2).
    /// Replaces the former <c>PowerBudgetConstants</c> static class.
    /// </summary>
    public sealed record PowerBudgetTunables(
        IReadOnlyDictionary<ScoreId, int> Weights,
        int BandSpan,
        int BandsPerTier,
        IReadOnlyDictionary<ScoreId, int> ReferenceBaseScores,
        int MaxTier,
        int TierBaselineStep,
        IReadOnlyList<ScoreId> TrackedScores,
        IReadOnlyDictionary<ContributionKind, double>? ContributionLadder = null,
        IReadOnlyDictionary<PowerScale, double>? ScaleOffsets = null)
    {
        /// <summary>
        /// Compiled default scale offsets, in band steps: one per <see cref="PowerScale"/>. Must
        /// carry every scale (unit-tested) — the standards store merges sparsely over it.
        /// <see cref="PowerScale.Character"/> is always 0 (the reference scale).
        /// <see cref="PowerScale.Mob"/> is the hunting offset; it stays 0 (behavior-neutral) until
        /// gap slice 5d's closing pass sets the measured value. Declared before <see cref="Default"/>
        /// because static initializers run in textual order.
        /// </summary>
        public static readonly IReadOnlyDictionary<PowerScale, double> DefaultScaleOffsets =
            new ReadOnlyDictionary<PowerScale, double>(new Dictionary<PowerScale, double>
            {
                [PowerScale.Character] = 0.0,
                [PowerScale.Mob] = 0.0,
            });

        /// <summary>
        /// Per-scale offset in band steps: a whole on scale <c>s</c> is classified as if it were
        /// <see cref="ScaleShift"/>(s) power stronger on the character scale. Optional in the
        /// constructor — <c>null</c> normalizes to <see cref="DefaultScaleOffsets"/>.
        /// </summary>
        public IReadOnlyDictionary<PowerScale, double> ScaleOffsets { get; init; } =
            ScaleOffsets ?? DefaultScaleOffsets;

        /// <summary>
        /// Compiled default contribution ladder: one fraction per <see cref="ContributionKind"/>.
        /// Must carry every kind (unit-tested) — the standards store merges sparsely over it, so a
        /// complete default is what makes every merged ladder complete. Provisional: gap slice 5d
        /// (balance-calibration) re-sets these from calibrated weights. Declared before
        /// <see cref="Default"/> because static initializers run in textual order.
        /// </summary>
        public static readonly IReadOnlyDictionary<ContributionKind, double> DefaultContributionLadder =
            new ReadOnlyDictionary<ContributionKind, double>(new Dictionary<ContributionKind, double>
            {
                [ContributionKind.Item] = 0.5,
            });

        /// <summary>
        /// Per-kind ladder fraction: the share of one band step (<see cref="BandStep"/>) a single
        /// part of that kind is worth per band level. Cell <c>k</c> (by
        /// <see cref="GlobalBandIndex"/>) of kind <c>K</c> covers contributions in
        /// <c>[k·w·step, (k+1)·w·step)</c>. Optional in the constructor — <c>null</c> normalizes to
        /// <see cref="DefaultContributionLadder"/>, so pre-ladder call sites keep their meaning.
        /// </summary>
        public IReadOnlyDictionary<ContributionKind, double> ContributionLadder { get; init; } =
            ContributionLadder ?? DefaultContributionLadder;

        /// <summary>
        /// Compiled fallback — the pre-slice constant values, used when no standards file is
        /// present (Postcondition 3) and as the golden-number baseline for oracle tests.
        /// </summary>
        public static readonly PowerBudgetTunables Default = new(
            Weights: new Dictionary<ScoreId, int>
            {
                [ScoreId.Mind] = 1,
                [ScoreId.Body] = 10,
                [ScoreId.Spirit] = 1,
                [ScoreId.Attunement] = 1,
                [ScoreId.HpMax] = 2,
                [ScoreId.ManaMax] = 0,
                [ScoreId.StaminaMax] = 0,
                [ScoreId.AstraMax] = 0,
                [ScoreId.HpCurrent] = 0,
                [ScoreId.ManaCurrent] = 0,
                [ScoreId.StaminaCurrent] = 0,
                [ScoreId.AstraCurrent] = 0,
                [ScoreId.AttackPower] = 8,
                [ScoreId.Defense] = 8,
            },
            BandSpan: 20,
            BandsPerTier: 3,
            ReferenceBaseScores: new Dictionary<ScoreId, int>
            {
                [ScoreId.Mind] = 10,
                [ScoreId.Body] = 10,
                [ScoreId.Spirit] = 10,
                [ScoreId.Attunement] = 10,
                [ScoreId.HpMax] = 100,
                [ScoreId.ManaMax] = 50,
                [ScoreId.StaminaMax] = 50,
                [ScoreId.AstraMax] = 10,
                [ScoreId.AttackPower] = 5,
                [ScoreId.Defense] = 2,
            },
            MaxTier: 6,
            TierBaselineStep: 10,
            TrackedScores: new[] { ScoreId.Body, ScoreId.HpMax });

        /// <summary>
        /// Flattens a (Tier, Band) cell into a single strictly-increasing index across the whole
        /// table (tier-major, band-minor) so drift can be expressed as one integer distance
        /// regardless of whether it crosses a tier boundary. Its only input is
        /// <see cref="BandsPerTier"/> — the one home for this index math (INV-27), replacing the
        /// former <c>BalanceAuditConstants.GlobalBandIndex</c>.
        /// </summary>
        public int GlobalBandIndex(int tier, int band) => tier * BandsPerTier + (band - 1);

        /// <summary>
        /// The inverse of <see cref="GlobalBandIndex"/>: the (Tier, Band) cell at a flattened
        /// index, clamped to the table — below 0 → (0, 1), past the top → (<see cref="MaxTier"/>,
        /// <see cref="BandsPerTier"/>). Computed <c>Band</c> is never 0. One home for the inverse
        /// index math (INV-27), alongside <see cref="BandStep"/>.
        /// </summary>
        public PowerBand CellAt(int globalIndex)
        {
            var top = GlobalBandIndex(MaxTier, BandsPerTier);
            var k = Math.Clamp(globalIndex, 0, Math.Max(0, top));
            return new PowerBand(k / BandsPerTier, k % BandsPerTier + 1);
        }

        /// <summary>
        /// One band's share of a tier's power span (<see cref="TierSpan"/> / <see cref="BandsPerTier"/>,
        /// integer division) — 40 power at the defaults. The single home for this division (INV-27):
        /// <c>TargetRange</c>, the within-tier band classifier, the standards store's
        /// <c>BandSpan</c> calibration check and the contribution ladder all call it.
        /// </summary>
        public int BandStep() => TierSpan() / BandsPerTier;

        /// <summary>
        /// The power shift for <paramref name="scale"/>:
        /// <c>round-half-away-from-zero(ScaleOffsets[scale] × BandStep())</c>. The single home for the
        /// shift (INV-19/27) — every whole-block consumer reaches it through the oracle's
        /// <c>Classify</c>/<c>TargetRange</c> scale argument, never by hand. Throws
        /// <see cref="ArgumentOutOfRangeException"/> for a scale missing from the map.
        /// </summary>
        public int ScaleShift(PowerScale scale)
        {
            if (!ScaleOffsets.TryGetValue(scale, out var offset))
                throw new ArgumentOutOfRangeException(
                    nameof(scale), scale, $"Power scale '{scale}' has no offset.");
            return (int)Math.Round(offset * BandStep(), MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// The band steps that a gain of <paramref name="points"/> in <b>every</b> tracked score is
        /// worth: <c>points × BandsPerTier / TierBaselineStep</c>. Weight-independent by definition,
        /// because <see cref="TierSpan"/> is <c>Σ w[tracked] × TierBaselineStep</c> — so calibration
        /// uses it as its yardstick (gap slice 5d). The single home for that conversion, beside
        /// <see cref="BandStep"/> (INV-27). Throws <see cref="ArgumentOutOfRangeException"/> when
        /// <see cref="TierBaselineStep"/> is not positive.
        /// </summary>
        public double UniformTrackedGainBandSteps(int points)
        {
            if (TierBaselineStep <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(TierBaselineStep), TierBaselineStep, "TierBaselineStep must be > 0 to size a tracked-score gain.");
            return (double)points * BandsPerTier / TierBaselineStep;
        }

        /// <summary>
        /// The per-tier power step (Σ weight[TrackedScores] × TierBaselineStep) — constant across
        /// every tier since <see cref="PowerBudgetSystem.Estimate"/>'s tier contribution is affine
        /// in tier. This is the whole tier's power span, subdivided into <see cref="BandsPerTier"/>
        /// equal thirds. One home for the formula — both the oracle and the standards store's
        /// calibration check (<c>BandSpan &lt; TierSpan / BandsPerTier</c>) call this.
        /// </summary>
        public int TierSpan()
        {
            var total = 0;
            foreach (var tracked in TrackedScores)
                if (Weights.TryGetValue(tracked, out var weight))
                    total += weight * TierBaselineStep;
            return total;
        }
    }
}
