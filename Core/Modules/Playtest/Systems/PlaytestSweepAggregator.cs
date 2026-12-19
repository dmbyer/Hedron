using System;
using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Systems.Statistics;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>Folds a sweep's per-seed runs into one <see cref="PlaytestSweepSummary"/> (P20, P21). Pure.</summary>
    public interface IPlaytestSweepAggregator
    {
        /// <summary>
        /// Aggregates <paramref name="runs"/> (any order: they are sorted by seed first, so a permuted input gives an identical
        /// summary). <paramref name="botCopies"/> is the <c>--bots</c> count the sweep ran with.
        /// </summary>
        PlaytestSweepSummary Aggregate(string scenario, int botCopies, IReadOnlyList<PlaytestSweepRun> runs);
    }

    /// <inheritdoc cref="IPlaytestSweepAggregator"/>
    public sealed class PlaytestSweepAggregator : IPlaytestSweepAggregator
    {
        public PlaytestSweepSummary Aggregate(string scenario, int botCopies, IReadOnlyList<PlaytestSweepRun> runs)
        {
            var ordered = runs.OrderBy(r => r.Seed).ToList();
            var done = ordered.Where(r => r.Result is not null).Select(r => (r.Seed, Result: r.Result!)).ToList();

            var criteria = new Dictionary<string, (int Achieved, int Graded)>(StringComparer.Ordinal);
            var thresholds = new Dictionary<string, (int Passed, int Total)>(StringComparer.Ordinal);
            var metrics = new Dictionary<string, List<double>>(StringComparer.Ordinal);
            var findings = new Dictionary<string, (SweepFindingRow First, int Occurrences, List<int> Seeds)>(StringComparer.Ordinal);

            foreach (var (seed, result) in done)
            {
                foreach (var verdict in result.Report.Verdicts.Where(v => v.Passed is not null))
                {
                    if (PlaytestTraceRules.IsCriterionName(verdict.Name))
                    {
                        var (achieved, graded) = criteria.GetValueOrDefault(verdict.Name);
                        criteria[verdict.Name] = (achieved + (verdict.Passed == true ? 1 : 0), graded + 1);
                    }
                    else
                    {
                        var (passed, total) = thresholds.GetValueOrDefault(verdict.Name);
                        thresholds[verdict.Name] = (passed + (verdict.Passed == true ? 1 : 0), total + 1);
                    }
                }

                foreach (var bot in result.Report.Bots)
                {
                    foreach (var metric in bot.Metrics.Where(m => m.Value is not null))
                        Add(metrics, metric.Id, metric.Value!.Value);
                    foreach (var band in bot.Bands)
                        foreach (var metric in band.Metrics.Where(m => m.Value is not null))
                            Add(metrics, $"T{band.Tier}B{band.Band}.{metric.Id}", metric.Value!.Value);
                }

                foreach (var finding in result.Findings.Findings)
                {
                    if (!findings.TryGetValue(finding.Id, out var entry))
                    {
                        entry = (new SweepFindingRow(finding.Id, finding.Category, finding.Severity, finding.Description, 0, Array.Empty<int>()), 0, new List<int>());
                        findings[finding.Id] = entry;
                    }
                    entry.Seeds.Add(seed);
                    findings[finding.Id] = (entry.First, entry.Occurrences + finding.Occurrences, entry.Seeds);
                }
            }

            return new PlaytestSweepSummary(
                PlaytestSweepSummary.CurrentSchemaVersion,
                Automated: true,
                scenario,
                ordered.Count == 0 ? 0 : ordered[0].Seed,
                ordered.Count == 0 ? 0 : ordered[^1].Seed,
                botCopies,
                ordered.Count,
                done.Count(d => d.Result.Report.Status == PlaytestRunStatus.Completed),
                done.Count(d => d.Result.Report.Status == PlaytestRunStatus.BudgetExhausted),
                ordered.Count - done.Count,
                criteria.OrderBy(c => c.Key, StringComparer.Ordinal).Select(c => new SweepCriterionRow(c.Key, c.Value.Achieved, c.Value.Graded)).ToList(),
                metrics.Select(m =>
                {
                    var stats = DoubleDistributionStats.From(m.Value);
                    return new SweepMetricRow(m.Key, m.Value.Count, Round(stats.Min), Round(stats.Median), Round(stats.Max));
                }).ToList(),
                thresholds.Select(t => new SweepThresholdRow(t.Key, t.Value.Passed, t.Value.Total)).ToList(),
                findings.Values
                    .Select(f => f.First with { Occurrences = f.Occurrences, Seeds = f.Seeds })
                    .OrderBy(f => f.Id, StringComparer.Ordinal)
                    .ToList(),
                ordered.Where(r => r.Result is null).Select(r => new SweepFailedRun(r.Seed, r.Error ?? "the run failed")).ToList());
        }

        private static void Add(Dictionary<string, List<double>> metrics, string key, double value)
        {
            if (!metrics.TryGetValue(key, out var list))
                metrics[key] = list = new List<double>();
            list.Add(value);
        }

        private static double Round(double value) => Math.Round(value, 6);
    }
}
