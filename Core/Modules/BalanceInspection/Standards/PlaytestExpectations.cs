using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// The playtest outcome metrics (R10) a designer may put a threshold on. The vocabulary lives
    /// here because the standards document owns it; the Playtest module depends on it. YAML keys
    /// are the camelCase names (<c>gameTimeToFirstKill</c>, <c>lossRate</c>, …). Times are seconds
    /// of game time; "per hour" is per game hour; rates are 0–1.
    /// </summary>
    public enum PlaytestMetricId
    {
        GameTimeToFirstKill,
        GameTimeToFirstImprovement,
        KillsToFirstImprovement,
        KillsPerImprovement,
        XpPerHour,
        DeathsPerHour,
        RecoveryTime,
        CoinEarned,
        CoinSpent,
        CoinToFirstUpgrade,
        RoomsReached,
        FailedCommandRate,
        StuckEvents,
        Fights,
        Kills,
        Losses,
        LossRate,
        Deaths,
    }

    /// <summary>Where a metric is measured: over the whole run, per (Tier, Band), or both.</summary>
    public static class PlaytestMetrics
    {
        /// <summary>True when the metric is measured per (Tier, Band) and may appear in a band row.</summary>
        public static bool IsBandScoped(PlaytestMetricId id) => id is PlaytestMetricId.Fights
            or PlaytestMetricId.Kills
            or PlaytestMetricId.Losses
            or PlaytestMetricId.LossRate
            or PlaytestMetricId.Deaths
            or PlaytestMetricId.DeathsPerHour;

        /// <summary>True when the metric is measured over the whole run and may appear in the global section.</summary>
        public static bool IsGlobal(PlaytestMetricId id) => id is not (PlaytestMetricId.Fights
            or PlaytestMetricId.Kills
            or PlaytestMetricId.Losses
            or PlaytestMetricId.LossRate
            or PlaytestMetricId.Deaths);

        /// <summary>The metric's YAML/report key: its camelCase name.</summary>
        public static string Key(PlaytestMetricId id)
        {
            var name = id.ToString();
            return char.ToLowerInvariant(name[0]) + name[1..];
        }

        /// <summary>Parses a camelCase (or any-case) metric key.</summary>
        public static bool TryParse(string key, out PlaytestMetricId id) =>
            Enum.TryParse(key, ignoreCase: true, out id) && Enum.IsDefined(id) && !int.TryParse(key, out _);
    }

    /// <summary>A threshold on one metric: either bound may be absent, never both.</summary>
    public sealed record MetricThreshold(double? Min, double? Max)
    {
        /// <summary>Whether <paramref name="value"/> is within the stated bounds.</summary>
        public bool IsMet(double value) => (Min is not { } min || value >= min) && (Max is not { } max || value <= max);

        /// <summary>"≥ min", "≤ max" or "min–max", for verdict reasons.</summary>
        public string Describe() => (Min, Max) switch
        {
            ({ } min, { } max) => $"{Format(min)}–{Format(max)}",
            ({ } min, null) => $"≥ {Format(min)}",
            (null, { } max) => $"≤ {Format(max)}",
            _ => "unbounded",
        };

        private static string Format(double value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Thresholds for the band-scoped metrics of one (Tier, Band) cell.</summary>
    public sealed record BandPlaytestExpectations(
        int Tier,
        int Band,
        IReadOnlyDictionary<PlaytestMetricId, MetricThreshold> Thresholds);

    /// <summary>
    /// The <c>playtestExpectations</c> standards family (PT-2, R12): global thresholds keyed by
    /// metric, plus per-(Tier, Band) rows for band-scoped metrics. A metric with no threshold is
    /// reported descriptively and never graded; the compiled default is <see cref="Empty"/>, so an
    /// unstated expectation stays unstated (no fallback between scopes, no filled defaults).
    /// </summary>
    public sealed record PlaytestExpectations(
        IReadOnlyDictionary<PlaytestMetricId, MetricThreshold> Global,
        IReadOnlyList<BandPlaytestExpectations> Bands)
    {
        /// <summary>No thresholds at all: CI grades nothing numeric until a designer states a value.</summary>
        public static PlaytestExpectations Empty { get; } =
            new(ReadOnlyDictionary<PlaytestMetricId, MetricThreshold>.Empty, Array.Empty<BandPlaytestExpectations>());

        /// <summary>True when no threshold is stated anywhere.</summary>
        public bool IsEmpty => Global.Count == 0 && Bands.All(b => b.Thresholds.Count == 0);

        /// <summary>
        /// The threshold for <paramref name="metric"/>: the global one when <paramref name="band"/>
        /// is <see langword="null"/>, otherwise only that band row's. Never falls back between
        /// scopes — a band's loss rate and the run's are different measurements.
        /// </summary>
        public MetricThreshold? ThresholdFor(PlaytestMetricId metric, PowerBand? band)
        {
            if (band is not { } cell)
                return Global.TryGetValue(metric, out var global) ? global : null;
            var row = Bands.FirstOrDefault(b => b.Tier == cell.Tier && b.Band == cell.Band);
            return row is not null && row.Thresholds.TryGetValue(metric, out var scoped) ? scoped : null;
        }
    }
}
