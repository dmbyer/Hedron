using System;
using System.Collections.Generic;
using System.Linq;

namespace Hedron.Core.Systems.Statistics
{
    /// <summary>
    /// Mean/median/p10/p90/min/max over a batch of run outcomes. Pure, order-independent (sorts
    /// internally) so the same input produces the same statistics regardless of run-completion
    /// scheduling under parallelism.
    /// </summary>
    public sealed record DistributionStats(double Mean, double Median, double P10, double P90, int Min, int Max)
    {
        public static DistributionStats From(IReadOnlyList<int> values)
        {
            if (values.Count == 0)
                return new DistributionStats(0, 0, 0, 0, 0, 0);

            var sorted = values.OrderBy(v => v).ToList();
            return new DistributionStats(
                Mean: sorted.Average(),
                Median: Quantile.Interpolate(sorted, 0.5),
                P10: Quantile.Interpolate(sorted, 0.10),
                P90: Quantile.Interpolate(sorted, 0.90),
                Min: sorted[0],
                Max: sorted[^1]);
        }
    }

    /// <summary>
    /// <see cref="DistributionStats"/> for double-valued samples (a playtest sweep's metrics). It shares the one
    /// interpolating percentile with the <c>int</c> form, so there is a single median implementation (INV-19).
    /// <see cref="DistributionStats"/>'s <c>int</c> <c>Min</c>/<c>Max</c> are deliberately not retyped: Simulation's
    /// serialized report shape stays byte-identical.
    /// </summary>
    public sealed record DoubleDistributionStats(double Mean, double Median, double P10, double P90, double Min, double Max)
    {
        public static DoubleDistributionStats From(IReadOnlyList<double> values)
        {
            if (values.Count == 0)
                return new DoubleDistributionStats(0, 0, 0, 0, 0, 0);

            var sorted = values.OrderBy(v => v).ToList();
            return new DoubleDistributionStats(
                Mean: sorted.Average(),
                Median: Quantile.Interpolate(sorted, 0.5),
                P10: Quantile.Interpolate(sorted, 0.10),
                P90: Quantile.Interpolate(sorted, 0.90),
                Min: sorted[0],
                Max: sorted[^1]);
        }
    }

    /// <summary>Linear-interpolated percentile over an ascending sample.</summary>
    internal static class Quantile
    {
        public static double Interpolate(IReadOnlyList<int> sorted, double p) => Interpolate(sorted.Select(v => (double)v).ToList(), p);

        public static double Interpolate(IReadOnlyList<double> sorted, double p)
        {
            if (sorted.Count == 1)
                return sorted[0];

            var rank = p * (sorted.Count - 1);
            var lowerIndex = (int)Math.Floor(rank);
            var upperIndex = (int)Math.Ceiling(rank);
            if (lowerIndex == upperIndex)
                return sorted[lowerIndex];

            var fraction = rank - lowerIndex;
            return sorted[lowerIndex] + (sorted[upperIndex] - sorted[lowerIndex]) * fraction;
        }
    }
}
