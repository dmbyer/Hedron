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
        /// <see cref="PowerScale.Mob"/> is the hunting offset: 1.7 band steps, measured by calibration
        /// (gap slice 5e, DevWorld seed 42, N 400 — the gap at which the reference wins the in-cell
        /// rung's 85%, plus ½ so the fitter's mob-cell midpoint lands there; 5d read 1.6 at the pre-scale
        /// stats). Declared before <see cref="Default"/>
        /// because static initializers run in textual order.
        /// </summary>
        public static readonly IReadOnlyDictionary<PowerScale, double> DefaultScaleOffsets =
            new ReadOnlyDictionary<PowerScale, double>(new Dictionary<PowerScale, double>
            {
                [PowerScale.Character] = 0.0,
                [PowerScale.Mob] = 1.7,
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
        /// complete default is what makes every merged ladder complete. Items: <c>0.5</c> — a full
        /// in-cell gear set carries half of each band's growth (gap slice 5d, decision 22). Declared before
        /// <see cref="Default"/> because static initializers run in textual order.
        /// </summary>
        public static readonly IReadOnlyDictionary<ContributionKind, double> DefaultContributionLadder =
            new ReadOnlyDictionary<ContributionKind, double>(new Dictionary<ContributionKind, double>
            {
                [ContributionKind.Item] = 0.5,
            });

        /// <summary>
        /// Per-kind ladder fraction: the share of one band step (<see cref="BandStep"/>) the kind's
        /// <b>whole budget</b> (for items, a full gear set) is worth per band level. A part with
        /// share <c>s</c> of the whole (an item's slot units ÷ a full set's) classifies on cell
        /// <c>k</c> (by <see cref="GlobalBandIndex"/>) for contributions in
        /// <c>[k·w·s·step, (k+1)·w·s·step)</c>. Optional in the constructor — <c>null</c> normalizes to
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
                // Calibrated (gap slice 5e, DevWorld seed 42, N 400, normalized to the tracked sum;
                // re-measured at the combat stat scale — 5d read AttackPower 31 / Defense 19 at the
                // pre-scale stats; Defense straddles 17.5 at N 400 — read 18.1 at 17 and 17.2 at 18 —
                // and 18 is kept): Mind/Spirit/Attunement have no combat effect yet (melee-only
                // content, R13); they rise again when spells give them one, through the same report.
                [ScoreId.Mind] = 0,
                [ScoreId.Body] = 10,
                [ScoreId.Spirit] = 0,
                [ScoreId.Attunement] = 0,
                [ScoreId.HpMax] = 2,
                [ScoreId.ManaMax] = 0,
                [ScoreId.StaminaMax] = 0,
                [ScoreId.AstraMax] = 0,
                [ScoreId.HpCurrent] = 0,
                [ScoreId.ManaCurrent] = 0,
                [ScoreId.StaminaCurrent] = 0,
                [ScoreId.AstraCurrent] = 0,
                [ScoreId.AttackPower] = 33,
                [ScoreId.Defense] = 18,
            },
            // Stat-unit anchors at the combat stat scale (gap slice 5e, ×20): BandSpan, the
            // reference base scores and the tier baseline step are absolute power/stat units;
            // everything measured in band steps (weights' ratios, ladder, offsets) is unchanged.
            BandSpan: 400,
            BandsPerTier: 3,
            ReferenceBaseScores: new Dictionary<ScoreId, int>
            {
                [ScoreId.Mind] = 200,
                [ScoreId.Body] = 200,
                [ScoreId.Spirit] = 200,
                [ScoreId.Attunement] = 200,
                [ScoreId.HpMax] = 2000,
                [ScoreId.ManaMax] = 1000,
                [ScoreId.StaminaMax] = 1000,
                [ScoreId.AstraMax] = 200,
                [ScoreId.AttackPower] = 100,
                [ScoreId.Defense] = 50,
            },
            MaxTier: 6,
            TierBaselineStep: 200,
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
