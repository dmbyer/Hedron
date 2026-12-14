using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Web.Services
{
    /// <summary>
    /// Mutable form model behind the Standards page: the <see cref="BalanceStandardsDocument"/> ↔
    /// form mapping (PT-2 WP1, extracted from <c>Standards.razor</c>'s <c>LoadForm</c>/<c>BuildDocument</c>),
    /// kept out of the page so "a save never drops a section" is unit-tested (the
    /// <see cref="ProgressionSettingsForm"/>/<see cref="CombatantForm"/> precedent). Plain data — no
    /// validation here; <see cref="IBalanceStandardsStore"/> is the single validation seam (INV-19).
    /// </summary>
    public sealed class StandardsForm
    {
        public TunablesForm Tunables { get; set; } = new();
        public Dictionary<WornSlot, double> SlotUnits { get; set; } = new(BalanceStandardsDefaults.GearSlotUnits);
        public List<RungForm> Rungs { get; set; } = new();
        public double EqualCellWinRate { get; set; }
        public double WinRateTolerance { get; set; }
        public double HigherBandWinRateFloor { get; set; }
        public int BandDriftTolerance { get; set; }
        public List<CellForm> Cells { get; set; } = new();

        /// <summary>One row per global playtest metric; a row with neither bound is descriptive (not written).</summary>
        public List<ThresholdForm> PlaytestGlobal { get; set; } = new();

        /// <summary>Authored per-band thresholds, one row per (tier, band, metric).</summary>
        public List<BandThresholdForm> PlaytestBands { get; set; } = new();

        public static StandardsForm FromDocument(BalanceStandardsDocument document)
        {
            var form = new StandardsForm
            {
                Tunables = new TunablesForm
                {
                    Weights = new Dictionary<ScoreId, int>(document.Tunables.Weights),
                    BandSpan = document.Tunables.BandSpan,
                    BandsPerTier = document.Tunables.BandsPerTier,
                    ReferenceBaseScores = new Dictionary<ScoreId, int>(document.Tunables.ReferenceBaseScores),
                    MaxTier = document.Tunables.MaxTier,
                    TierBaselineStep = document.Tunables.TierBaselineStep,
                    TrackedScores = new HashSet<ScoreId>(document.Tunables.TrackedScores),
                    ContributionLadder = new Dictionary<ContributionKind, double>(document.Tunables.ContributionLadder),
                    ScaleOffsets = new Dictionary<PowerScale, double>(document.Tunables.ScaleOffsets),
                },
                SlotUnits = new Dictionary<WornSlot, double>(document.GearSlotUnits),
                Rungs = document.HuntingLadder.Rungs
                    .OrderBy(rung => rung.Offset)
                    .Select(rung => new RungForm { Offset = rung.Offset, Target = rung.Target, Min = rung.Min, Max = rung.Max })
                    .ToList(),
                BandDriftTolerance = document.BandDriftTolerance,
                EqualCellWinRate = document.Outcomes.EqualCellWinRate,
                WinRateTolerance = document.Outcomes.WinRateTolerance,
                HigherBandWinRateFloor = document.Outcomes.HigherBandWinRateFloor,
            };

            form.Cells = form.BuildCellRows(document.Cells.ToDictionary(c => (c.Tier, c.Band)));

            var expectations = document.PlaytestExpectations;
            form.PlaytestGlobal = Enum.GetValues<PlaytestMetricId>()
                .Where(PlaytestMetrics.IsGlobal)
                .Select(metric => expectations.Global.TryGetValue(metric, out var threshold)
                    ? new ThresholdForm { Metric = metric, Min = threshold.Min, Max = threshold.Max }
                    : new ThresholdForm { Metric = metric })
                .ToList();
            form.PlaytestBands = expectations.Bands
                .OrderBy(row => row.Tier).ThenBy(row => row.Band)
                .SelectMany(row => row.Thresholds
                    .OrderBy(entry => entry.Key)
                    .Select(entry => new BandThresholdForm
                    {
                        Tier = row.Tier,
                        Band = row.Band,
                        Metric = entry.Key,
                        Min = entry.Value.Min,
                        Max = entry.Value.Max,
                    }))
                .ToList();
            return form;
        }

        public BalanceStandardsDocument ToDocument()
        {
            var tunables = Tunables.ToTunables();
            var outcomes = new OutcomeTolerances(EqualCellWinRate, WinRateTolerance, HigherBandWinRateFloor);

            var cells = new List<BalanceStandard>();
            foreach (var cell in Cells.Where(c => c.IsAuthored))
            {
                OutcomeTolerances? overrideTolerances = cell.HasOutcomesOverride
                    ? new OutcomeTolerances(cell.EqualCellWinRate, cell.WinRateTolerance, cell.HigherBandWinRateFloor)
                    : null;

                cells.Add(new BalanceStandard(
                    cell.Tier,
                    cell.Band,
                    new ReferenceBuildDefinition(cell.GearOverridden ? cell.GearBonuses : null, ParseCsv(cell.AbilityKitCsv)),
                    overrideTolerances));
            }

            var ladder = new HuntingLadder(Rungs
                .Select(rung => new LadderRung(rung.Offset, rung.Target, rung.Min, rung.Max))
                .ToList());
            return new BalanceStandardsDocument(
                tunables, BandDriftTolerance, outcomes, cells, ladder, new Dictionary<WornSlot, double>(SlotUnits),
                BuildExpectations());
        }

        /// <summary>Re-derives the dense cell rows after the tier/band grid changed, keeping authored cells.</summary>
        public void ResyncCells()
        {
            var existing = Cells.ToDictionary(c => (c.Tier, c.Band));
            Cells = BuildCellRows(
                existing.Where(kv => kv.Value.IsAuthored)
                    .ToDictionary(kv => kv.Key, kv => new BalanceStandard(
                        kv.Value.Tier, kv.Value.Band,
                        new ReferenceBuildDefinition(
                            kv.Value.GearOverridden ? kv.Value.GearBonuses : null, ParseCsv(kv.Value.AbilityKitCsv)),
                        kv.Value.HasOutcomesOverride
                            ? new OutcomeTolerances(kv.Value.EqualCellWinRate, kv.Value.WinRateTolerance, kv.Value.HigherBandWinRateFloor)
                            : null)));
        }

        public static List<string> ParseCsv(string raw) =>
            raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

        // Blank rows are descriptive and not written; band rows group by (tier, band) — a metric
        // repeated within one cell keeps its last row. Bounds are validated by the store.
        private PlaytestExpectations BuildExpectations()
        {
            var global = PlaytestGlobal
                .Where(row => row.Min is not null || row.Max is not null)
                .GroupBy(row => row.Metric)
                .ToDictionary(group => group.Key, group => new MetricThreshold(group.Last().Min, group.Last().Max));

            var bands = PlaytestBands
                .Where(row => row.Min is not null || row.Max is not null)
                .GroupBy(row => (row.Tier, row.Band))
                .OrderBy(group => group.Key.Tier).ThenBy(group => group.Key.Band)
                .Select(group => new BandPlaytestExpectations(
                    group.Key.Tier,
                    group.Key.Band,
                    group.GroupBy(row => row.Metric)
                        .ToDictionary(metric => metric.Key, metric => new MetricThreshold(metric.Last().Min, metric.Last().Max))))
                .ToList();

            return global.Count == 0 && bands.Count == 0
                ? PlaytestExpectations.Empty
                : new PlaytestExpectations(new ReadOnlyDictionary<PlaytestMetricId, MetricThreshold>(global), bands);
        }

        private List<CellForm> BuildCellRows(Dictionary<(int Tier, int Band), BalanceStandard> authored)
        {
            var rows = new List<CellForm>();
            for (var tier = 0; tier <= Tunables.MaxTier; tier++)
            {
                for (var band = 1; band <= Tunables.BandsPerTier; band++)
                {
                    if (authored.TryGetValue((tier, band), out var cell))
                    {
                        rows.Add(new CellForm
                        {
                            Tier = tier,
                            Band = band,
                            GearBonuses = cell.ReferenceBuild.GearBonuses is { } gear
                                ? new Dictionary<ScoreId, int>(gear)
                                : new Dictionary<ScoreId, int>(),
                            GearOverridden = cell.ReferenceBuild.GearBonuses is not null,
                            AbilityKitCsv = string.Join(", ", cell.ReferenceBuild.AbilityKit),
                            HasOutcomesOverride = cell.OutcomesOverride is not null,
                            EqualCellWinRate = cell.OutcomesOverride?.EqualCellWinRate ?? EqualCellWinRate,
                            WinRateTolerance = cell.OutcomesOverride?.WinRateTolerance ?? WinRateTolerance,
                            HigherBandWinRateFloor = cell.OutcomesOverride?.HigherBandWinRateFloor ?? HigherBandWinRateFloor,
                        });
                    }
                    else
                    {
                        rows.Add(new CellForm { Tier = tier, Band = band });
                    }
                }
            }
            return rows;
        }

        public sealed class TunablesForm
        {
            public Dictionary<ScoreId, int> Weights = new();
            public int BandSpan;
            public int BandsPerTier = 1;
            public Dictionary<ScoreId, int> ReferenceBaseScores = new();
            public int MaxTier;
            public int TierBaselineStep;
            public HashSet<ScoreId> TrackedScores = new();
            public Dictionary<ContributionKind, double> ContributionLadder = new();
            public Dictionary<PowerScale, double> ScaleOffsets = new(PowerBudgetTunables.DefaultScaleOffsets);

            public PowerBudgetTunables ToTunables() => new(
                Weights, BandSpan, BandsPerTier, ReferenceBaseScores, MaxTier, TierBaselineStep, TrackedScores.ToList(),
                new Dictionary<ContributionKind, double>(ContributionLadder),
                new Dictionary<PowerScale, double>(ScaleOffsets));
        }

        public sealed class CellForm
        {
            public int Tier;
            public int Band;
            public Dictionary<ScoreId, int> GearBonuses = new();
            // Presence is the override (gap slice 5d): false keeps the cell's reference derived.
            public bool GearOverridden;
            public string AbilityKitCsv = string.Empty;
            public bool HasOutcomesOverride;
            public double EqualCellWinRate;
            public double WinRateTolerance;
            public double HigherBandWinRateFloor;

            // A cell is written to the file only when it says something the derived default does not.
            public bool IsAuthored =>
                GearOverridden || HasOutcomesOverride || !string.IsNullOrWhiteSpace(AbilityKitCsv);
        }

        public sealed class RungForm
        {
            public int Offset;
            public double? Target;
            public double? Min;
            public double? Max;
        }

        public sealed class ThresholdForm
        {
            public PlaytestMetricId Metric;
            public double? Min;
            public double? Max;
        }

        public sealed class BandThresholdForm
        {
            public int Tier;
            public int Band = 1;
            public PlaytestMetricId Metric = PlaytestMetricId.LossRate;
            public double? Min;
            public double? Max;
        }
    }
}
