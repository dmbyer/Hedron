using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Systems;

namespace Hedron.Web.Services
{
    /// <summary>The committed (non-calibration) scenarios, plus a line per file that failed to load.</summary>
    public sealed record CommittedScenarios(IReadOnlyList<ScenarioDefinition> Scenarios, IReadOnlyList<string> Problems);

    /// <summary>
    /// What adopting one calibration row would do to the oracle, before it is saved: the band step
    /// before and after, and the largest move of any cell's anchor (the floor of its target range)
    /// on each scale, in power. Weights move <c>BandStep</c>; the mob offset moves only the mob
    /// anchors; the item fraction moves neither.
    /// </summary>
    public sealed record AdoptPreview(int BandStepBefore, int BandStepAfter, int CharacterAnchorShift, int MobAnchorShift);

    /// <summary>
    /// The Standards page's calibration and ladder-grading helpers (balance-calibration WP3) —
    /// selection and preview only. Every number shown comes from Core: the report's
    /// <see cref="CalibrationResult"/>, <see cref="LadderGradeSummary"/>, <see cref="CalibrationAdoption"/>
    /// and <see cref="PowerBudgetMath"/> (INV-19). Pure statics over their inputs, like
    /// <see cref="BaselineSweep"/>.
    /// </summary>
    public static class StandardsCalibration
    {
        /// <summary>
        /// The newest readable report that carries a calibration section, or <c>null</c>.
        /// <paramref name="newestFirst"/> is <see cref="ISimReportReader.List"/>'s order.
        /// </summary>
        public static SimulationReport? LatestCalibration(
            IEnumerable<SimReportSummary> newestFirst, Func<string, SimulationReport> read)
        {
            foreach (var summary in newestFirst.Where(s => s.Readable))
            {
                var report = TryRead(read, summary.Path);
                if (report?.Calibration is not null)
                    return report;
            }

            return null;
        }

        /// <summary>
        /// The newest readable report for each name in <paramref name="scenarioNames"/> (a scenario
        /// never run is simply absent) — the input to <see cref="LadderGradeSummary.From"/>.
        /// </summary>
        public static IReadOnlyList<SimulationReport> LatestPerScenario(
            IEnumerable<SimReportSummary> newestFirst, Func<string, SimulationReport> read, IEnumerable<string> scenarioNames)
        {
            var wanted = new HashSet<string>(scenarioNames, StringComparer.Ordinal);
            var reports = new List<SimulationReport>();
            foreach (var summary in newestFirst.Where(s => s.Readable && s.ScenarioName is not null))
            {
                if (!wanted.Contains(summary.ScenarioName!))
                    continue;

                var report = TryRead(read, summary.Path);
                if (report is null)
                    continue;

                wanted.Remove(summary.ScenarioName!);
                reports.Add(report);
            }

            return reports;
        }

        /// <summary>
        /// Every combat/progression scenario in the store's directory (what <c>simulate --all</c>
        /// runs); calibration files are skipped and an invalid file is named, not thrown.
        /// </summary>
        public static CommittedScenarios LoadCommitted(ISimScenarioStore store)
        {
            var scenarios = new List<ScenarioDefinition>();
            var problems = new List<string>();
            foreach (var file in store.List())
            {
                try
                {
                    var scenario = store.Load(file.Path);
                    if (scenario.Kind != ScenarioKind.Calibration)
                        scenarios.Add(scenario);
                }
                catch (Exception ex)
                {
                    problems.Add($"{file.FileName}: {ex.Message}");
                }
            }

            return new CommittedScenarios(scenarios, problems);
        }

        /// <summary>The effect of moving from <paramref name="before"/> to <paramref name="after"/> on the oracle.</summary>
        public static AdoptPreview Preview(BalanceStandardsDocument before, BalanceStandardsDocument after) => new(
            before.Tunables.BandStep(),
            after.Tunables.BandStep(),
            MaxAnchorShift(before.Tunables, after.Tunables, PowerScale.Character),
            MaxAnchorShift(before.Tunables, after.Tunables, PowerScale.Mob));

        /// <summary>
        /// The adoption choices a calibration result offers, in report order: each measurable
        /// score's implied weight where it differs from the configured one once rounded, the
        /// suggested mob offset where it differs, and the suggested item fraction where it differs and
        /// at least one in-cell item was measured.
        /// Nothing is offered from an unmeasurable yardstick (the result then carries no suggestion).
        /// </summary>
        public static IReadOnlyList<CalibrationAdoptionChoice> Offers(CalibrationResult result)
        {
            var offers = new List<CalibrationAdoptionChoice>();
            foreach (var row in result.Scores)
            {
                if (row.NoMeasurableEffect || row.ImpliedWeight is not double implied)
                    continue;
                if (CalibrationAdoption.RoundWeight(implied) != row.ConfiguredWeight)
                    offers.Add(new CalibrationAdoptionChoice.Weight(row.Score, implied));
            }

            if (result.Offset.SuggestedOffset is double offset &&
                CalibrationAdoption.RoundOffset(offset) != CalibrationAdoption.RoundOffset(result.Offset.CurrentOffset))
                offers.Add(new CalibrationAdoptionChoice.MobOffset(offset));

            // Only with evidence: the fraction's meaning is fixed (gear's share of a band), so without
            // a measured gear set there is nothing to say it is wrong.
            if (result.ItemFraction.GearSet?.MeasuredBandSteps is not null &&
                result.ItemFraction.Suggested != result.ItemFraction.Current)
                offers.Add(new CalibrationAdoptionChoice.ItemFraction(result.ItemFraction.Suggested));

            return offers;
        }

        /// <summary>
        /// True when <paramref name="document"/> already holds the value <paramref name="choice"/>
        /// would adopt (as <see cref="CalibrationAdoption.Apply"/> rounds it) — the report still
        /// offers it, because the report measured the standards the host started with.
        /// </summary>
        public static bool IsAdopted(BalanceStandardsDocument document, CalibrationAdoptionChoice choice) => choice switch
        {
            CalibrationAdoptionChoice.Weight w =>
                document.Tunables.Weights.TryGetValue(w.Score, out var weight) && weight == CalibrationAdoption.RoundWeight(w.Value),
            CalibrationAdoptionChoice.MobOffset o =>
                document.Tunables.ScaleOffsets.TryGetValue(PowerScale.Mob, out var offset) && offset == CalibrationAdoption.RoundOffset(o.Value),
            CalibrationAdoptionChoice.ItemFraction f =>
                document.Tunables.ContributionLadder.TryGetValue(ContributionKind.Item, out var fraction) && fraction == f.Value,
            _ => false,
        };

        /// <summary>
        /// The one-line summary of a calibration report the Simulation page's history shows: anchor,
        /// yardstick, how many weights it would change, and the suggested mob offset.
        /// </summary>
        public static string Headline(CalibrationResult result)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var anchor = $"calibration ({result.Anchor.Tier},{result.Anchor.Band}), seed {result.Seed}, {result.Iterations}/point";
            if (!result.Yardstick.Measurable)
                return $"{anchor}: yardstick unmeasurable, no suggestions";

            var weights = Offers(result).OfType<CalibrationAdoptionChoice.Weight>().Count();
            var offset = result.Offset.SuggestedOffset is double h
                ? $"mob offset {CalibrationAdoption.RoundOffset(h).ToString("0.00", inv)} (now {result.Offset.CurrentOffset.ToString("0.00", inv)})"
                : "mob offset not reached";
            return $"{anchor}: {weights} weight(s) differ, {offset}";
        }

        private static int MaxAnchorShift(PowerBudgetTunables before, PowerBudgetTunables after, PowerScale scale)
        {
            var shift = 0;
            for (var tier = 0; tier <= Math.Min(before.MaxTier, after.MaxTier); tier++)
            {
                for (var band = 1; band <= Math.Min(before.BandsPerTier, after.BandsPerTier); band++)
                {
                    var moved = Math.Abs(
                        PowerBudgetMath.TargetRange(after, tier, band, scale).MinPower -
                        PowerBudgetMath.TargetRange(before, tier, band, scale).MinPower);
                    shift = Math.Max(shift, moved);
                }
            }

            return shift;
        }

        private static SimulationReport? TryRead(Func<string, SimulationReport> read, string path)
        {
            try
            {
                return read(path);
            }
            catch (Exception ex) when (ex is System.IO.IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
