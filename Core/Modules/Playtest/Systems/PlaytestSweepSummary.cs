using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>
    /// One seed's slot in a sweep: its run (report and findings), or, when the run threw, the error that was captured
    /// instead (<see cref="Result"/> is <c>null</c>). One failed seed never cancels or hides another.
    /// </summary>
    public sealed record PlaytestSweepRun(int Seed, PlaytestRunResult? Result, string? Error = null)
    {
        public bool Failed => Result is null;
    }

    /// <summary>A criterion's achieved count over the bot-runs that graded it.</summary>
    public sealed record SweepCriterionRow(string Criterion, int Achieved, int Graded);

    /// <summary>A metric's spread over the runs that had a value for it (<c>N</c> of them). Band metrics are keyed <c>T0B1.lossRate</c>.</summary>
    public sealed record SweepMetricRow(string Metric, int N, double Min, double Median, double Max);

    /// <summary>A threshold verdict's pass count over the bot-runs that were judged against it.</summary>
    public sealed record SweepThresholdRow(string Name, int Passed, int Total);

    /// <summary>A finding id across the sweep: summed occurrences and the seeds it occurred in, with the first seed's wording.</summary>
    public sealed record SweepFindingRow(
        string Id,
        string Category,
        FindingSeverity Severity,
        string Description,
        int Occurrences,
        IReadOnlyList<int> Seeds);

    /// <summary>A run that threw: its seed and the captured error.</summary>
    public sealed record SweepFailedRun(int Seed, string Error);

    /// <summary>
    /// A sweep's aggregate over its per-seed runs (<c>sweep.json</c>, P20). A pure fold ordered by seed: it carries no path,
    /// timestamp or parallelism value, so the same scenario, seed range, bot count and content serialize byte-identically
    /// whatever <c>--parallel</c> was.
    /// </summary>
    public sealed record PlaytestSweepSummary(
        int SchemaVersion,
        bool Automated,
        string Scenario,
        int FirstSeed,
        int LastSeed,
        int BotCopies,
        int Runs,
        int Completed,
        int BudgetExhausted,
        int Failed,
        IReadOnlyList<SweepCriterionRow> Criteria,
        IReadOnlyList<SweepMetricRow> Metrics,
        IReadOnlyList<SweepThresholdRow> Thresholds,
        IReadOnlyList<SweepFindingRow> Findings,
        IReadOnlyList<SweepFailedRun> FailedRuns)
    {
        public const int CurrentSchemaVersion = 1;
    }
}
