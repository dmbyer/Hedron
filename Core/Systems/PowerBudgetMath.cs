using System;

namespace Hedron.Core.Systems
{
    /// <summary>
    /// The power-budget formulas themselves, as pure statics over a caller-supplied
    /// <see cref="PowerBudgetTunables"/>. <see cref="PowerBudgetSystem"/> is a thin instance facade
    /// that supplies its constructor-injected tunables snapshot to these; this class is the one
    /// home for each formula (INV-27).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Why a pure split exists at all.</strong> The balance-standards editor previews the
    /// target range of every (Tier, Band) cell against *candidate, unsaved* tunables — not the
    /// composed DI instance's snapshot. Before this split it did that by constructing a throwaway
    /// <see cref="PowerBudgetSystem"/> per cell per render inside a Razor component: instantiating a
    /// DI-registered type in a component, and an allocation per cell. The preview needs a function of
    /// (tunables, tier, band), so that is what it now calls.
    /// </para>
    /// <para>
    /// This is deliberately <em>not</em> an <see cref="IPowerBudgetSystem"/> overload. Such a member
    /// would ignore instance state on every implementation and force a caller that has no use for the
    /// composed snapshot to inject the singleton anyway. It also leaves the composed instance's
    /// ctor-injected snapshot semantics untouched — a recorded decision (see
    /// <c>docs/roadmap/backlog.md</c> §Live balance-standards reload).
    /// </para>
    /// <para>
    /// Core-tier (INV-2) and pure: no domain import beyond the <c>ScoreId</c> vocabulary reached
    /// through <see cref="PowerSnapshot"/>/<see cref="PowerBudgetTunables"/>, no RNG, no clock
    /// (INV-26 moot).
    /// </para>
    /// </remarks>
    public static class PowerBudgetMath
    {
        /// <summary>
        /// Weighted sum over <paramref name="snapshot"/> per <see cref="PowerBudgetTunables.Weights"/>,
        /// plus the tier baseline contribution for each tracked score. See
        /// <see cref="IPowerBudgetSystem.Estimate"/> for the contract.
        /// </summary>
        public static int Estimate(PowerBudgetTunables tunables, PowerSnapshot snapshot, int tier = 0)
        {
            var total = 0;

            foreach (var (score, value) in snapshot.Scores)
            {
                if (tunables.Weights.TryGetValue(score, out var weight))
                    total += weight * value;
            }

            foreach (var tracked in tunables.TrackedScores)
            {
                if (tunables.Weights.TryGetValue(tracked, out var weight))
                    total += weight * (tunables.TierBaselineStep * tier);
            }

            return total;
        }

        /// <summary>
        /// Classifies a whole's power scalar into a (Tier, Band) cell on <paramref name="scale"/>:
        /// the character-scale classification of <c>power + ScaleShift(scale)</c>. See
        /// <see cref="IPowerBudgetSystem.Classify"/> for the contract.
        /// </summary>
        public static PowerBand Classify(PowerBudgetTunables tunables, int power, PowerScale scale)
            => ClassifyCharacter(tunables, power + tunables.ScaleShift(scale));

        private static PowerBand ClassifyCharacter(PowerBudgetTunables tunables, int power)
        {
            var tier = 0;
            for (var t = tunables.MaxTier; t >= 0; t--)
            {
                if (BandAnchor(tunables, t) <= power)
                {
                    tier = t;
                    break;
                }
            }

            return new PowerBand(tier, BandWithinTier(tunables, tier, power));
        }

        /// <summary>
        /// Inverts a (Tier, Band) cell to its target power window on <paramref name="scale"/>: the
        /// character-scale window with both bounds lowered by <c>ScaleShift(scale)</c>. See
        /// <see cref="IPowerBudgetSystem.TargetRange"/> for the contract, including the fail-fast
        /// <see cref="ArgumentOutOfRangeException"/> on an out-of-table cell.
        /// </summary>
        public static PowerRange TargetRange(PowerBudgetTunables tunables, int tier, int band, PowerScale scale)
        {
            var range = CharacterTargetRange(tunables, tier, band);
            var shift = tunables.ScaleShift(scale);
            return new PowerRange(range.MinPower - shift, range.MaxPower - shift);
        }

        private static PowerRange CharacterTargetRange(PowerBudgetTunables tunables, int tier, int band)
        {
            if (tier < 0 || tier > tunables.MaxTier)
                throw new ArgumentOutOfRangeException(
                    nameof(tier), tier, $"Tier must be 0-{tunables.MaxTier}.");
            if (band < 1 || band > tunables.BandsPerTier)
                throw new ArgumentOutOfRangeException(
                    nameof(band), band, $"Band must be 1-{tunables.BandsPerTier}.");

            var tierFloor = TierReferencePower(tunables, tier);
            var span = tunables.TierSpan();
            var thirdStep = tunables.BandStep();

            var min = tierFloor + (band - 1) * thirdStep;
            var max = band == tunables.BandsPerTier
                ? tierFloor + span
                : tierFloor + band * thirdStep;

            return new PowerRange(min, max);
        }

        /// <summary>
        /// The lower power anchor for <paramref name="tier"/>. See
        /// <see cref="IPowerBudgetSystem.BandAnchor"/> for the contract.
        /// </summary>
        public static int BandAnchor(PowerBudgetTunables tunables, int tier)
            => TierReferencePower(tunables, tier) - tunables.BandSpan;

        // ── Contribution ladder (parts: items, later abilities) ──────────────────────

        /// <summary>
        /// Measures a <em>part</em> as a contribution: its own weighted sum with <b>no tier
        /// baseline</b>, the same value in band steps, and its contribution-ladder cell. See
        /// <see cref="IPowerBudgetSystem.MeasureContribution"/> for the contract. Deliberately takes
        /// no tier — a part's authored tier selects which cell's range it is judged against; it is
        /// not extra power. <paramref name="share"/> is the part's share of its kind's whole budget
        /// (an item's slot units ÷ a full set's — gap slice 5d, decision 24; <c>1</c> for a kind
        /// without slots): the rung the part is classified on is <see cref="LadderRung"/> × share.
        /// </summary>
        public static ContributionReading MeasureContribution(
            PowerBudgetTunables tunables, ContributionKind kind, PowerSnapshot part, double share)
        {
            var power = Estimate(tunables, part, tier: 0);
            return new ContributionReading(
                power,
                BandSteps(tunables, power),
                ClassifyContribution(tunables, kind, power, share));
        }

        /// <summary>
        /// Classifies a contribution on <paramref name="kind"/>'s ladder:
        /// <c>k = floor(power / (w · BandStep() · share))</c> → <see cref="PowerBudgetTunables.CellAt"/>,
        /// tier-major and monotonic across the whole table. A negative contribution floors to
        /// (0, 1); one past the top rung clamps to (<c>MaxTier</c>, <c>BandsPerTier</c>).
        /// Throws <see cref="ArgumentOutOfRangeException"/> for a kind missing from the ladder, a
        /// non-positive rung, or a share that is not a positive finite number.
        /// </summary>
        public static PowerBand ClassifyContribution(PowerBudgetTunables tunables, ContributionKind kind, int power, double share)
        {
            var unit = SharedRung(tunables, kind, share);
            return tunables.CellAt(LadderIndex(power, unit));
        }

        /// <summary>
        /// Inverts a cell to its contribution range on <paramref name="kind"/>'s ladder:
        /// <c>[ceil(k·unit), ceil((k+1)·unit))</c> for <c>k = GlobalBandIndex(tier, band)</c> and
        /// <c>unit = LadderRung × share</c>,
        /// half-open, abutting the next cell's <c>MinPower</c>. Bounds are derived so that for every
        /// integer power <c>p ∈ [Min, Max) ⇔ ClassifyContribution(p) == (tier, band)</c> even when the
        /// rung is not an integer (floating rounding cannot split them). A rung under one power leaves
        /// some cells empty (<c>Min == Max</c>): no integer power classifies there. Throws
        /// <see cref="ArgumentOutOfRangeException"/> for an out-of-table cell, a kind missing from the
        /// ladder, a non-positive rung, or a share that is not a positive finite number.
        /// </summary>
        public static PowerRange ContributionRange(PowerBudgetTunables tunables, ContributionKind kind, int tier, int band, double share)
        {
            if (tier < 0 || tier > tunables.MaxTier)
                throw new ArgumentOutOfRangeException(
                    nameof(tier), tier, $"Tier must be 0-{tunables.MaxTier}.");
            if (band < 1 || band > tunables.BandsPerTier)
                throw new ArgumentOutOfRangeException(
                    nameof(band), band, $"Band must be 1-{tunables.BandsPerTier}.");

            var unit = SharedRung(tunables, kind, share);
            var k = tunables.GlobalBandIndex(tier, band);
            return new PowerRange(RungFloor(k, unit), RungFloor(k + 1, unit));
        }

        /// <summary>
        /// A power value expressed in band steps (<c>power / BandStep()</c>) — the shared yardstick
        /// the contribution readouts show (<c>+0.40 band</c>). Throws
        /// <see cref="ArgumentOutOfRangeException"/> when <c>BandStep()</c> is not positive.
        /// </summary>
        public static double BandSteps(PowerBudgetTunables tunables, int power)
        {
            var step = tunables.BandStep();
            if (step <= 0)
                throw new ArgumentOutOfRangeException(
                    nameof(tunables), step, "BandStep() must be > 0 to express power in band steps.");
            return (double)power / step;
        }

        /// <summary>
        /// The rung width of <paramref name="kind"/>'s contribution ladder for a <b>whole</b> budget
        /// (share 1): <c>w · BandStep()</c> (20 power for a full item set at the defaults) — the one home for the rung and its validity rule
        /// (INV-27). Throws <see cref="ArgumentOutOfRangeException"/> for a kind missing from the
        /// ladder or a rung that is not a positive finite number, so it is never divided by.
        /// </summary>
        public static double LadderRung(PowerBudgetTunables tunables, ContributionKind kind)
        {
            if (!tunables.ContributionLadder.TryGetValue(kind, out var fraction))
                throw new ArgumentOutOfRangeException(
                    nameof(kind), kind, $"Contribution kind '{kind}' has no ladder fraction.");

            var unit = fraction * tunables.BandStep();
            if (!(unit > 0) || double.IsInfinity(unit))
                throw new ArgumentOutOfRangeException(
                    nameof(kind), unit,
                    $"Contribution ladder rung for '{kind}' must be a positive finite number (fraction {fraction} × band step {tunables.BandStep()}).");
            return unit;
        }

        // The part's rung: the kind's whole-budget rung scaled by the part's share (validated here,
        // the one home for the share rule).
        private static double SharedRung(PowerBudgetTunables tunables, ContributionKind kind, double share)
        {
            if (!(share > 0) || double.IsInfinity(share))
                throw new ArgumentOutOfRangeException(
                    nameof(share), share, "A contribution share must be a positive finite number.");
            return LadderRung(tunables, kind) * share;
        }

        // floor(power / unit), saturated into int range before the cast (CellAt clamps further).
        private static int LadderIndex(int power, double unit)
        {
            var k = Math.Floor(power / unit);
            if (k <= int.MinValue) return int.MinValue;
            if (k >= int.MaxValue) return int.MaxValue;
            return (int)k;
        }

        // The smallest integer power whose ladder index is ≥ k: starts at ceil(k · unit) and nudges by
        // the classifier itself, so a range bound and the classification can never disagree.
        private static int RungFloor(int k, double unit)
        {
            var m = (int)Math.Ceiling(k * unit);
            while (LadderIndex(m - 1, unit) >= k) m--;
            while (LadderIndex(m, unit) < k) m++;
            return m;
        }

        // The reference base build's power at a tier, with no band-boundary overlap subtracted —
        // the per-tier "floor" the within-tier band subdivision partitions upward from.
        private static int TierReferencePower(PowerBudgetTunables tunables, int tier)
            => Estimate(tunables, new PowerSnapshot(tunables.ReferenceBaseScores), tier);

        private static int BandWithinTier(PowerBudgetTunables tunables, int tier, int power)
        {
            var position = power - TierReferencePower(tunables, tier);
            if (position < 0)
                return 1; // tier-boundary overlap zone — not yet at the tier's own reference power.

            var thirdStep = tunables.BandStep();
            if (thirdStep <= 0)
                return 1;

            return Math.Min(tunables.BandsPerTier, position / thirdStep + 1);
        }
    }
}
