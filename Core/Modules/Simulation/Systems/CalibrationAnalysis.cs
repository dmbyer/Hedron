using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>One calibration batch's outcome counts: the challenger's (side A's) wins, the opponent's, and draws.</summary>
    public sealed record BatchCounts(int ChallengerWins, int OpponentWins, int Draws)
    {
        public int Decisive => ChallengerWins + OpponentWins;

        /// <summary>The raw decisive win rate (0 when every run drew).</summary>
        public double WinRate => Decisive > 0 ? (double)ChallengerWins / Decisive : 0.0;

        /// <summary>The continuity-corrected rate <c>(wins + ½) ÷ (decisive + 1)</c> — finite in logit space at 0 and N wins.</summary>
        public double Corrected => (ChallengerWins + 0.5) / (Decisive + 1.0);
    }

    /// <summary>
    /// Pure analysis of a calibration plan's batch counts (balance-calibration). Every comparison is
    /// in logit space on the continuity-corrected decisive win rate. For a matchup <c>s</c> with rate
    /// <c>p_s</c>, baseline <c>p₀</c> and yardstick <c>p_Y</c> (worth exactly <c>y</c> band steps):
    /// <c>steps_s = y × (L(p_s) − L(p₀)) ÷ (L(p_Y) − L(p₀))</c>, and a score's raw implied weight is
    /// <c>steps_s × BandStep ÷ Δ_s</c>. Raw weights are then <b>normalized</b> by one factor so the
    /// tracked scores keep their configured sum (<see cref="NormalizationFactor"/>): the tracked sum
    /// <em>defines</em> the band step, and logit effects don't add (the tracked marginals measured one
    /// at a time sum to more than the yardstick that moves them together), so adopting raw weights
    /// would grow the band step and re-inflate every weight on the next run instead of converging. <b>No measurable effect</b> when
    /// <c>|p_s − p₀| &lt; 2·√(2·p̄(1 − p̄) ÷ N)</c> (unpaired, conservative under common random
    /// numbers). An unmeasurable yardstick (<c>p_Y</c> outside [0.05, 0.95], or within noise of
    /// <c>p₀</c>) suppresses every suggestion. Negative values are reported as measured, never clamped.
    /// </summary>
    public static class CalibrationAnalysis
    {
        /// <summary>The yardstick's usable win-rate range; outside it the logit saturates.</summary>
        public const double YardstickMinRate = 0.05;
        public const double YardstickMaxRate = 0.95;


        public static CalibrationResult Analyze(
            ScenarioDefinition scenario,
            IReadOnlyList<CalibrationMatchup> plan,
            IReadOnlyList<BatchCounts> counts,
            PowerBudgetTunables tunables,
            HuntingLadder ladder,
            IReadOnlyList<PowerBand> overriddenCells,
            double totalSlotUnits)
        {
            if (plan.Count != counts.Count)
                throw new ArgumentException($"plan has {plan.Count} matchups but {counts.Count} batch counts were supplied.", nameof(counts));

            var bandStep = tunables.BandStep();
            var rows = plan.Zip(counts, (matchup, count) => (Matchup: matchup, Count: count)).ToList();

            var baseline = rows.Single(r => r.Matchup.Kind == CalibrationMatchupKind.Baseline).Count;
            var yardstickRow = rows.Single(r => r.Matchup.Kind == CalibrationMatchupKind.Yardstick);
            var yardstickCounts = yardstickRow.Count;
            var y = yardstickRow.Matchup.GapBandSteps;

            var p0 = baseline.Corrected;
            var pY = yardstickCounts.Corrected;
            var measurable = pY >= YardstickMinRate && pY <= YardstickMaxRate
                && !IsNoise(yardstickCounts, baseline);

            var l0 = Logit(p0);
            var lY = Logit(pY);

            double? Steps(BatchCounts c) => measurable ? y * (Logit(c.Corrected) - l0) / (lY - l0) : null;

            var marginals = rows
                .Where(r => r.Matchup.Kind == CalibrationMatchupKind.Marginal)
                .Select(r =>
                {
                    var steps = Steps(r.Count);
                    double? raw = steps is { } s ? s * bandStep / r.Matchup.Delta : null;
                    return (Row: r, Steps: steps, Raw: raw, Noise: IsNoise(r.Count, baseline) || raw is < 0);
                })
                .ToList();

            var normalization = NormalizationFactor(
                tunables,
                marginals.Select(m => (m.Row.Matchup.Score!.Value, m.Raw, m.Noise)).ToList());

            var scoreRows = marginals
                .Select(m =>
                {
                    var score = m.Row.Matchup.Score!.Value;
                    var configured = tunables.Weights.TryGetValue(score, out var w) ? w : 0;
                    double? implied = m.Raw is { } raw && normalization is { } k ? raw * k : null;
                    return new CalibrationScoreRow(
                        score, configured, m.Row.Matchup.Delta, m.Row.Count.WinRate, m.Steps, implied,
                        implied is { } i ? i - configured : null,
                        NoMeasurableEffect: m.Noise,
                        RawImpliedWeight: m.Raw);
                })
                .ToList();

            CalibrationSpacing? spacing = null;
            var spacingRow = rows.SingleOrDefault(r => r.Matchup.Kind == CalibrationMatchupKind.Spacing);
            if (spacingRow.Matchup is { } spacingMatchup)
            {
                spacing = new CalibrationSpacing(
                    CalibrationPlanner.Anchor(scenario), spacingMatchup.SpacingTo!.Value,
                    spacingRow.Count.WinRate, Steps(spacingRow.Count), spacingMatchup.ExpectedBandSteps);
            }

            var offset = AnalyzeOffset(rows.Where(r => r.Matchup.Kind == CalibrationMatchupKind.OffsetGrid).ToList(),
                baseline, tunables, ladder, measurable);

            var itemRows = rows
                .Where(r => r.Matchup.Kind == CalibrationMatchupKind.Item)
                .Select(r =>
                {
                    var item = r.Matchup.Item!;
                    return new CalibrationItemRow(
                        item.BlueprintId, item.Name, item.Cell, r.Count.WinRate, Steps(r.Count),
                        item.Reading.BandSteps, IsNoise(r.Count, baseline));
                })
                .ToList();

            CalibrationGearSet? gearSet = null;
            var setRow = rows.SingleOrDefault(r => r.Matchup.Kind == CalibrationMatchupKind.GearSet);
            if (setRow.Matchup is { } setMatchup)
            {
                var setItems = setMatchup.SetItems ?? Array.Empty<CalibrationItem>();
                gearSet = new CalibrationGearSet(
                    setItems.Select(i => i.BlueprintId).ToList(),
                    setMatchup.SetSlotUnits,
                    totalSlotUnits,
                    setRow.Count.WinRate,
                    Steps(setRow.Count),
                    setItems.Sum(i => i.Reading.BandSteps),
                    setMatchup.ExpectedBandSteps,
                    IsNoise(setRow.Count, baseline));
            }

            var fraction = new CalibrationItemFraction(
                tunables.ContributionLadder.TryGetValue(ContributionKind.Item, out var current) ? current : 0.0,
                BalanceStandardsDefaults.GearShareOfBand,
                gearSet);

            return new CalibrationResult(
                scenario.Seed,
                scenario.Iterations,
                CalibrationPlanner.Anchor(scenario),
                bandStep,
                baseline.WinRate,
                new CalibrationYardstick(yardstickRow.Matchup.Delta, y, yardstickCounts.WinRate, measurable),
                scoreRows,
                spacing,
                offset,
                itemRows,
                fraction,
                overriddenCells,
                normalization);
        }

        /// <summary>
        /// The factor that scales raw implied weights so the tracked scores keep their configured
        /// sum: <c>Σ_tracked configured ÷ Σ_tracked raw</c>. The tracked sum is the band step
        /// (<c>TierSpan = Σ w[tracked] × TierBaselineStep</c>), which the yardstick pins; this keeps
        /// it, so an adopted set of weights re-measures to itself (a fixed point) instead of growing
        /// each run. <see langword="null"/> — and so no weight suggestions — when any tracked score
        /// has no usable measurement (unmeasurable yardstick, noise, or a non-positive raw weight).
        /// </summary>
        public static double? NormalizationFactor(
            PowerBudgetTunables tunables,
            IReadOnlyList<(ScoreId Score, double? Raw, bool Noise)> marginals)
        {
            var configured = 0.0;
            var raw = 0.0;
            foreach (var score in tunables.TrackedScores)
            {
                var row = marginals.FirstOrDefault(m => m.Score == score);
                if (row.Raw is not { } r || row.Noise || r <= 0)
                    return null;
                configured += tunables.Weights.TryGetValue(score, out var w) ? w : 0;
                raw += r;
            }
            return raw > 0 && configured > 0 ? configured / raw : null;
        }

        /// <summary>
        /// Finds g*, the gap where the reference's win rate first crosses the in-cell rung's target
        /// (logit-interpolated between grid points; the baseline is the gap-0 point), and suggests
        /// <c>h = g* + ½</c> rounded to 0.05. No crossing, or an unmeasurable yardstick → no suggestion.
        /// </summary>
        private static CalibrationOffset AnalyzeOffset(
            IReadOnlyList<(CalibrationMatchup Matchup, BatchCounts Count)> grid,
            BatchCounts baseline,
            PowerBudgetTunables tunables,
            HuntingLadder ladder,
            bool measurable)
        {
            var target = ladder.TryGetRung(0, out var inCell) && inCell.Target is { } t ? t : double.NaN;
            var points = grid
                .Select(r => new CalibrationOffsetPoint(r.Matchup.Delta, r.Matchup.GapBandSteps, r.Count.WinRate))
                .OrderBy(p => p.GapBandSteps)
                .ToList();

            var series = new List<(double Gap, double Corrected)> { (0.0, baseline.Corrected) };
            series.AddRange(grid.OrderBy(r => r.Matchup.GapBandSteps).Select(r => (r.Matchup.GapBandSteps, r.Count.Corrected)));

            var nonMonotonic = false;
            for (var i = 1; i < series.Count; i++)
            {
                if (series[i].Corrected < series[i - 1].Corrected)
                    nonMonotonic = true;
            }

            double? crossing = null;
            if (!double.IsNaN(target))
            {
                var lt = Logit(target);
                for (var i = 1; i < series.Count && crossing is null; i++)
                {
                    var (g1, p1) = series[i - 1];
                    var (g2, p2) = series[i];
                    var l1 = Logit(p1);
                    var l2 = Logit(p2);
                    if (l1 < lt && l2 >= lt)
                        crossing = l2 == l1 ? g2 : g1 + (lt - l1) * (g2 - g1) / (l2 - l1);
                    else if (i == 1 && l1 >= lt)
                        crossing = g1; // the baseline already meets the target (degenerate; reported, not hidden)
                }
            }

            double? suggested = measurable && crossing is { } g ? CalibrationAdoption.RoundOffset(g + 0.5) : null;
            var currentOffset = tunables.ScaleOffsets.TryGetValue(PowerScale.Mob, out var h) ? h : 0.0;

            return new CalibrationOffset(target, points, crossing, suggested, currentOffset, nonMonotonic);
        }

        /// <summary>
        /// The no-measurable-effect test: <c>|p_s − p₀| &lt; 2·√(2·p̄(1 − p̄) ÷ N)</c> on corrected
        /// rates, with <c>N</c> the smaller decisive count of the two batches.
        /// </summary>
        public static bool IsNoise(BatchCounts measured, BatchCounts baseline)
        {
            var n = Math.Min(measured.Decisive, baseline.Decisive);
            if (n <= 0)
                return true;
            var ps = measured.Corrected;
            var p0 = baseline.Corrected;
            var pBar = (ps + p0) / 2.0;
            return Math.Abs(ps - p0) < 2.0 * Math.Sqrt(2.0 * pBar * (1.0 - pBar) / n);
        }

        public static double Logit(double p) => Math.Log(p / (1.0 - p));
    }
}
