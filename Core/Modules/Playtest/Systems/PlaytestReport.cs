using System.Collections.Generic;
using Hedron.Core.Modules.Playtest.Policies;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>How a playtest run ended.</summary>
    public enum PlaytestRunStatus
    {
        /// <summary>Every bot's policy finished.</summary>
        Completed,

        /// <summary>The scenario's <c>maxTicks</c> ran out first.</summary>
        BudgetExhausted,
    }

    /// <summary>
    /// A playtest run's report (Post. 10). It has no wall-clock field and no entity id or display name: two
    /// runs of one scenario, seed and content serialize byte-identically. Facts appear only as the command
    /// log, blueprint ids, amounts and aggregates.
    /// </summary>
    public sealed record PlaytestReport(
        int SchemaVersion,
        bool Automated,
        PlaytestScenarioEcho Scenario,
        PlaytestRunStatus Status,
        long TicksRun,
        double GameTimeSeconds,
        int TickFaults,
        IReadOnlyList<PlaytestBotReport> Bots,
        IReadOnlyList<PlaytestVerdict> Verdicts)
    {
        /// <summary>
        /// 2 since PT-3: phase entries carry <c>visit</c> and <c>outcome</c> (several spans may share an index, and a
        /// <c>repeat</c> container span encloses its leaves), each bot carries <c>stuckEvents</c>, and the scenario
        /// echo carries <c>stuckWindow</c>. A bump, not an additive field: a reader keyed on one span per index
        /// would mis-attribute.
        /// </summary>
        public const int CurrentSchemaVersion = 2;
    }

    /// <summary>The scenario as run (its seed after any override).</summary>
    public sealed record PlaytestScenarioEcho(
        string Name,
        int Seed,
        string World,
        int MaxTicks,
        int StuckWindow,
        IReadOnlyList<AcceptanceCriterion> Criteria,
        IReadOnlyList<PlaytestBotEcho> Bots);

    public sealed record PlaytestBotEcho(string Name, string Policy);

    /// <summary>One bot's measurements, phases and command log.</summary>
    public sealed record PlaytestBotReport(
        string Name,
        IReadOnlyList<PlaytestMetricReport> Metrics,
        IReadOnlyList<PlaytestBandReport> Bands,
        IReadOnlyList<PlaytestAchievementReport> Achievements,
        IReadOnlyList<PlaytestPhaseReport> Phases,
        IReadOnlyList<PlaytestStuckEventReport> StuckEvents,
        IReadOnlyList<PlaytestActionLogEntry> ActionLog,
        IReadOnlyList<string> Warnings);

    /// <summary>A metric by its camelCase key. <see cref="Unavailable"/> carries the reason a metric is not measured yet.</summary>
    public sealed record PlaytestMetricReport(string Id, double? Value, string? Unavailable);

    public sealed record PlaytestBandReport(int Tier, int Band, IReadOnlyList<PlaytestMetricReport> Metrics, IReadOnlyList<string> ConsiderLabels);

    public sealed record PlaytestAchievementReport(AcceptanceCriterion Criterion, AchievementStatus Status, string Reason);

    /// <summary>
    /// A phase span: its pre-order <see cref="Index"/>, which <see cref="Visit"/> (0-based) of that node it was, and
    /// how it ended. A <c>repeat</c> appears as its own container entry that overlaps its leaves.
    /// </summary>
    public sealed record PlaytestPhaseReport(int Index, WalkerPhaseKind Kind, int? Tier, int? Band, long StartTick, long EndTick, int Visit, PhaseOutcome Outcome);

    /// <summary>
    /// One stuck event (R10): when, in which phase, the tick of the last progress, the room's <em>blueprint</em> id
    /// (never an entity id), and the last five commands with their outcomes.
    /// </summary>
    public sealed record PlaytestStuckEventReport(
        long Tick,
        int Phase,
        WalkerPhaseKind PhaseKind,
        long LastProgressTick,
        string? Room,
        IReadOnlyList<PlaytestActionLogEntry> LastCommands);

    /// <summary>One command the bot issued: the step tick, the verb, the argument summary and the outcome.</summary>
    public sealed record PlaytestActionLogEntry(long Tick, string Verb, string Args, string Outcome);

    /// <summary>Where a report was written.</summary>
    public sealed record PlaytestReportPaths(string JsonPath, string SummaryPath, string? FindingsPath = null);
}
