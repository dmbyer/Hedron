using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>Grades measurements against stated expectations and the scenario's criteria (Post. 9). Pure.</summary>
    public interface IPlaytestGrader
    {
        IReadOnlyList<PlaytestVerdict> Grade(
            IReadOnlyList<BotMeasurements> measurements,
            PlaytestExpectations expectations,
            IReadOnlyCollection<AcceptanceCriterion> scope);
    }

    /// <summary>
    /// The pure grader. A metric with a stated threshold gets a verdict; a metric without one gets none
    /// (descriptive only); the grader never invents a threshold. A threshold on a metric that criteria link at
    /// that scope (global or per band) is graded only when one of them is in the scenario's scope; a threshold on
    /// a metric none links there is always graded. Each criterion gets a verdict:
    /// <c>null</c> when out of scope or unavailable, otherwise its achievement ∧ every stated threshold on
    /// its linked metrics.
    /// </summary>
    public sealed class PlaytestGrader : IPlaytestGrader
    {
        public IReadOnlyList<PlaytestVerdict> Grade(
            IReadOnlyList<BotMeasurements> measurements,
            PlaytestExpectations expectations,
            IReadOnlyCollection<AcceptanceCriterion> scope)
        {
            var verdicts = new List<PlaytestVerdict>();
            foreach (var bot in measurements)
            {
                var metricVerdicts = MetricVerdicts(bot, expectations, scope);
                verdicts.AddRange(metricVerdicts.Select(m => m.Verdict));

                foreach (var criterion in Enum.GetValues<AcceptanceCriterion>())
                    verdicts.Add(CriterionVerdict(bot, criterion, scope, metricVerdicts));
            }
            return verdicts;
        }

        /// <summary>The metrics each criterion links to: its thresholdable numbers.</summary>
        public static IReadOnlyList<PlaytestMetricId> LinkedMetrics(AcceptanceCriterion criterion) => criterion switch
        {
            AcceptanceCriterion.A1 => new[] { PlaytestMetricId.FailedCommandRate },
            AcceptanceCriterion.A2 => new[] { PlaytestMetricId.GameTimeToFirstKill },
            AcceptanceCriterion.A3 => new[] { PlaytestMetricId.GameTimeToFirstImprovement, PlaytestMetricId.KillsToFirstImprovement, PlaytestMetricId.KillsPerImprovement },
            AcceptanceCriterion.A4 => new[] { PlaytestMetricId.CoinToFirstUpgrade },
            AcceptanceCriterion.A5 => new[] { PlaytestMetricId.CoinEarned },
            AcceptanceCriterion.A6 => new[] { PlaytestMetricId.RecoveryTime },
            AcceptanceCriterion.A7 => new[] { PlaytestMetricId.LossRate, PlaytestMetricId.DeathsPerHour },
            AcceptanceCriterion.A8 => new[] { PlaytestMetricId.StuckEvents },
            _ => Array.Empty<PlaytestMetricId>(),
        };

        /// <summary>A7 links the per-band metrics; every other criterion links global ones.</summary>
        private static bool LinksBandScope(AcceptanceCriterion criterion) => criterion == AcceptanceCriterion.A7;

        /// <summary>Whether a stated threshold applies: no criterion links the metric at this scope, or one that does is in scope.</summary>
        private static bool IsGraded(PlaytestMetricId metric, bool banded, IReadOnlyCollection<AcceptanceCriterion> scope)
        {
            var linking = Enum.GetValues<AcceptanceCriterion>()
                .Where(c => LinksBandScope(c) == banded && LinkedMetrics(c).Contains(metric))
                .ToList();
            return linking.Count == 0 || linking.Any(scope.Contains);
        }

        private static List<MetricVerdict> MetricVerdicts(
            BotMeasurements bot, PlaytestExpectations expectations, IReadOnlyCollection<AcceptanceCriterion> scope)
        {
            var result = new List<MetricVerdict>();

            foreach (var value in bot.Global)
            {
                if (expectations.ThresholdFor(value.Id, null) is { } threshold && IsGraded(value.Id, banded: false, scope))
                    result.Add(new MetricVerdict(value.Id, Banded: false, Judge(bot.Name, PlaytestMetrics.Key(value.Id), value.Value, threshold)));
            }

            foreach (var row in expectations.Bands.OrderBy(r => r.Tier).ThenBy(r => r.Band))
            {
                var cell = bot.Bands.FirstOrDefault(b => b.Tier == row.Tier && b.Band == row.Band);
                foreach (var (metric, threshold) in row.Thresholds.OrderBy(t => t.Key).Where(t => IsGraded(t.Key, banded: true, scope)))
                {
                    var value = cell?.Values.FirstOrDefault(v => v.Id == metric)?.Value;
                    var name = string.Create(CultureInfo.InvariantCulture, $"{PlaytestMetrics.Key(metric)}[T{row.Tier}B{row.Band}]");
                    result.Add(new MetricVerdict(metric, Banded: true, Judge(bot.Name, name, value, threshold)));
                }
            }

            return result;
        }

        private static PlaytestVerdict Judge(string bot, string name, double? value, MetricThreshold threshold)
        {
            if (value is not { } observed)
                return new PlaytestVerdict(bot, name, false, $"no data (expected {threshold.Describe()})");
            var shown = observed.ToString("0.###", CultureInfo.InvariantCulture);
            return threshold.IsMet(observed)
                ? new PlaytestVerdict(bot, name, true, $"{shown} within {threshold.Describe()}")
                : new PlaytestVerdict(bot, name, false, $"{shown} outside {threshold.Describe()}");
        }

        private static PlaytestVerdict CriterionVerdict(
            BotMeasurements bot, AcceptanceCriterion criterion, IReadOnlyCollection<AcceptanceCriterion> scope, List<MetricVerdict> metricVerdicts)
        {
            var name = criterion.ToString();
            if (!scope.Contains(criterion))
                return new PlaytestVerdict(bot.Name, name, null, "not in scenario scope");

            var achievement = bot.Achievements.TryGetValue(criterion, out var a) ? a : Achievement.Unavailable("not measured");
            if (achievement.Status == AchievementStatus.Unavailable)
                return new PlaytestVerdict(bot.Name, name, null, $"unavailable: {achievement.Reason}");
            if (achievement.Status == AchievementStatus.NotAchieved)
                return new PlaytestVerdict(bot.Name, name, false, achievement.Reason);

            var linked = LinkedMetrics(criterion);
            var banded = LinksBandScope(criterion);
            var missed = metricVerdicts.Where(m => m.Banded == banded && linked.Contains(m.Metric) && m.Verdict.Passed != true).ToList();
            return missed.Count == 0
                ? new PlaytestVerdict(bot.Name, name, true, achievement.Reason)
                : new PlaytestVerdict(bot.Name, name, false,
                    $"{achievement.Reason}; but {string.Join("; ", missed.Select(m => $"{m.Verdict.Name} {m.Verdict.Reason}"))}");
        }

        private sealed record MetricVerdict(PlaytestMetricId Metric, bool Banded, PlaytestVerdict Verdict);
    }
}
