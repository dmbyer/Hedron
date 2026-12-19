using System.Collections.Generic;

namespace Hedron.Core.Modules.Playtest.Systems
{
    /// <summary>Who produced a finding. PT-3 emits only <see cref="Scripted"/>; PT-4's persona agents reuse the shape unchanged.</summary>
    public enum FindingSource
    {
        Scripted,
        Persona,
    }

    /// <summary>How much a finding matters to whoever reads the file: a stalled bot or a missed criterion is <see cref="High"/>.</summary>
    public enum FindingSeverity
    {
        High,
        Medium,
        Low,
    }

    /// <summary>The scripted finding categories (decision A3: the list is open, a string, so personas can add their own).</summary>
    public static class FindingCategories
    {
        public const string Stuck = "stuck";
        public const string ExpectationUnmet = "expectationUnmet";
        public const string CriterionNotAchieved = "criterionNotAchieved";
        public const string ThresholdFailed = "thresholdFailed";
        public const string BudgetExhausted = "budgetExhausted";
        public const string TickFault = "tickFault";
        public const string BandMismatch = "bandMismatch";
        public const string GoalUnobservable = "goalUnobservable";
    }

    /// <summary>The plan node a finding is about: its pre-order index and kind.</summary>
    public sealed record PlaytestFindingPhase(int Index, WalkerPhaseKind Kind);

    /// <summary>
    /// One thing a run surfaced. <see cref="Id"/> is <c>&lt;category&gt;:&lt;botBase&gt;:&lt;phase&gt;:&lt;location&gt;</c> and
    /// names <em>where</em> in the plan, never <em>when</em> (no seed, tick or copy suffix), so the same problem
    /// has the same id across seeds and <c>--bots</c> copies. Findings with one id within a run merge: the entry keeps the
    /// first occurrence's coordinates and counts the rest in <see cref="Occurrences"/>.
    /// </summary>
    public sealed record PlaytestFinding(
        string Id,
        FindingSource Source,
        string Category,
        FindingSeverity Severity,
        string Bot,
        string BotBase,
        int Seed,
        long Tick,
        PlaytestFindingPhase? Phase,
        string? Command,
        string Location,
        string Description,
        int Occurrences,
        string Replay);

    /// <summary>
    /// A run's findings (<c>&lt;report&gt;.findings.json</c>): deterministic for one invocation, with no wall-clock or entity id. A
    /// finding's replay line carries the scenario path as it was typed, so the file is not path-free.
    /// </summary>
    public sealed record PlaytestFindingsFile(
        int SchemaVersion,
        bool Automated,
        string Scenario,
        int Seed,
        IReadOnlyList<PlaytestFinding> Findings)
    {
        public const int CurrentSchemaVersion = 1;
    }

    /// <summary>A finished run: its report and its findings.</summary>
    public sealed record PlaytestRunResult(PlaytestReport Report, PlaytestFindingsFile Findings);
}
