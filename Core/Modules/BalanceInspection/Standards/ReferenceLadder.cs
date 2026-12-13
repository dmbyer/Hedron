using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// Derives each (Tier, Band) cell's reference build (gap slice 5d, R6): the base character plus a
    /// fixed player-shaped mix (<see cref="BalanceStandardsDefaults.ReferenceStepMix"/>) that lands it
    /// at its cell's <b>floor</b> — the position the fresh character holds in (0,1) — so adjacent
    /// references within a tier are one band step apart. One pure function for the registry's dense
    /// fill, the Standards page preview and the simulator (INV-19).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Derivation.</b> Band 1 of every tier gets no bonus (so (0,1) stays the fresh character, and
    /// each tier's band-1 reference is the base build plus the tier baseline). Above band 1,
    /// <c>(band − 1) × BandStep()</c> power is split across the mix's power shares, converted into
    /// score units through the weights and <b>floored</b> (so the build never overshoots), then topped
    /// up +1 at a time on the lowest-weight mix score until <c>Estimate</c> reaches the cell's
    /// character-scale <c>TargetRange.Min</c>. The result sits at the floor, above it by less than the
    /// smallest mix weight. A zero-weight mix score is skipped and the remaining shares renormalized.
    /// </para>
    /// <para>Pure and deterministic: tunables in, bonuses out. No RNG, no clock (INV-26 moot).</para>
    /// </remarks>
    public static class ReferenceLadder
    {
        /// <summary>
        /// The derived gear-equivalent bonuses for (<paramref name="tier"/>, <paramref name="band"/>)
        /// over the compiled <see cref="BalanceStandardsDefaults.ReferenceStepMix"/>. Throws
        /// <see cref="ArgumentOutOfRangeException"/> for an out-of-table cell.
        /// </summary>
        public static IReadOnlyDictionary<ScoreId, int> Derive(PowerBudgetTunables tunables, int tier, int band)
            => Derive(tunables, BalanceStandardsDefaults.ReferenceStepMix, tier, band);

        /// <summary>
        /// <see cref="Derive(PowerBudgetTunables, int, int)"/> over an explicit mix of power shares.
        /// </summary>
        public static IReadOnlyDictionary<ScoreId, int> Derive(
            PowerBudgetTunables tunables, IReadOnlyDictionary<ScoreId, double> mix, int tier, int band)
        {
            // Validates the cell (fail-fast on out-of-table input) and gives the floor to land on.
            var floor = PowerBudgetMath.TargetRange(tunables, tier, band, PowerScale.Character).MinPower;

            var bonuses = new Dictionary<ScoreId, int>();
            if (band <= 1)
                return bonuses;

            var weighted = mix
                .Where(entry => entry.Value > 0 && Weight(tunables, entry.Key) > 0)
                .OrderBy(entry => entry.Key)
                .ToList();
            var totalShare = weighted.Sum(entry => entry.Value);
            if (weighted.Count == 0 || totalShare <= 0)
                return bonuses;

            var extraPower = (band - 1) * tunables.BandStep();
            foreach (var (score, share) in weighted)
            {
                var units = (int)Math.Floor(extraPower * (share / totalShare) / Weight(tunables, score));
                if (units > 0)
                    bonuses[score] = units;
            }

            // Top up on the cheapest mix score until the build reaches the cell floor. Each step adds
            // at least one power, so this terminates within (floor − power) iterations.
            var cheapest = weighted
                .OrderBy(entry => Weight(tunables, entry.Key))
                .ThenBy(entry => entry.Key)
                .First().Key;
            var power = Estimate(tunables, bonuses, tier);
            while (power < floor)
            {
                bonuses[cheapest] = bonuses.TryGetValue(cheapest, out var units) ? units + 1 : 1;
                power = Estimate(tunables, bonuses, tier);
            }

            return bonuses;
        }

        /// <summary>
        /// The reference snapshot for a set of gear bonuses: <c>ReferenceBaseScores + bonuses</c>.
        /// Carries no tier contribution itself — the tier enters via <c>Estimate</c>'s tier argument.
        /// </summary>
        public static PowerSnapshot Compose(PowerBudgetTunables tunables, IReadOnlyDictionary<ScoreId, int> bonuses)
        {
            var scores = new Dictionary<ScoreId, int>(tunables.ReferenceBaseScores);
            foreach (var (score, bonus) in bonuses)
                scores[score] = scores.TryGetValue(score, out var existing) ? existing + bonus : bonus;
            return new PowerSnapshot(scores);
        }

        private static int Estimate(PowerBudgetTunables tunables, IReadOnlyDictionary<ScoreId, int> bonuses, int tier)
            => PowerBudgetMath.Estimate(tunables, Compose(tunables, bonuses), tier);

        private static int Weight(PowerBudgetTunables tunables, ScoreId score)
            => tunables.Weights.TryGetValue(score, out var weight) ? weight : 0;
    }
}
