using System;
using System.Collections.Generic;
using Hedron.Core.Systems.Statistics;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation
{
    /// <summary>
    /// One expected-vs-actual check computed inside the engine (INV-19 — the CLI, the sim-3 editor,
    /// and the promoted CI invariants all read the same verdict rows; the math never forks per
    /// caller). <see cref="Passed"/> is <see langword="null"/> when the check was skipped (no
    /// resolvable (Tier, Band) cell, no decisive runs, or an undefined band-index gap) —
    /// <see cref="Reason"/> always explains why. <see cref="Grade"/> carries the structured grading
    /// of a <c>huntingLadder</c> verdict (balance-calibration) — consumers such as
    /// <see cref="LadderGradeSummary"/> read it, never the prose. Additive; schema stays 1.
    /// </summary>
    public sealed record SimVerdict(string Name, bool? Passed, string Reason, LadderGrade? Grade = null);

    /// <summary>
    /// One reference-vs-mob matchup graded on the standards' hunting ladder: the character side's
    /// cell, the mob's cell, the global band-index <see cref="Offset"/> (mob − reference), the
    /// character side's decisive <see cref="WinRate"/>, and the rung's window (both
    /// <see langword="null"/> when no rung covers the offset — the verdict is then descriptive).
    /// </summary>
    public sealed record LadderGrade(
        PowerBand ReferenceCell,
        PowerBand MobCell,
        int Offset,
        double WinRate,
        double? RungMin,
        double? RungMax)
    {
        /// <summary>True when a rung covered the offset (the verdict is a PASS/FAIL, not descriptive).</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsGraded => RungMin is not null || RungMax is not null;
    }

    /// <summary>One <see cref="Progression.ProgressionConstants.CombatTracks"/> row's distribution over a progression-rate batch.</summary>
    public sealed record ProgressionTrackResult(ScoreId Track, DistributionStats Xp, DistributionStats Improvements);

    /// <summary>
    /// A progression-rate batch's statistical payload (sim-4) — the additive section
    /// <see cref="SimulationReport.ProgressionRate"/> carries. <see cref="TicksToTarget"/> is
    /// <see langword="null"/> unless the scenario authored <see cref="ProgressionSettings.TicksPerKill"/>.
    /// </summary>
    public sealed record ProgressionRateResult(
        ScoreId TargetTrack,
        int TargetImprovements,
        int RunsReachedTarget,
        DistributionStats KillsToTarget,
        IReadOnlyList<double> MeanMilestoneKills,
        IReadOnlyList<ProgressionTrackResult> Tracks,
        double? TicksPerKill,
        DistributionStats? TicksToTarget);

    /// <summary>
    /// A completed batch run's statistical report — the artifact <see cref="Systems.ISimReportWriter"/>
    /// serializes to JSON. <see cref="SchemaVersion"/> starts at 1; additive fields never bump it,
    /// breaking shape changes do (seed OQ4a) — old reports stay readable. <see cref="ProgressionRate"/>
    /// is populated only for <see cref="ScenarioKind.ProgressionRate"/> runs (sim-4), and
    /// <see cref="Calibration"/> only for <see cref="ScenarioKind.Calibration"/> runs
    /// (balance-calibration); the combat scalar fields above them hold their empty defaults on such
    /// reports.
    /// </summary>
    public sealed record SimulationReport(
        int SchemaVersion,
        ScenarioDefinition Scenario,
        DateTime GeneratedAt,
        int SideAWins,
        int SideBWins,
        int Draws,
        double SideAWinRate,
        double SideBWinRate,
        DistributionStats TicksToKill,
        DistributionStats SideADamageDealt,
        DistributionStats SideBDamageDealt,
        IReadOnlyList<SimVerdict> Verdicts,
        ProgressionRateResult? ProgressionRate = null,
        CalibrationResult? Calibration = null);
}
