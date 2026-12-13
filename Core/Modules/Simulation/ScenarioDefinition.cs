using System.Collections.Generic;
using Hedron.Core.Modules.Stats;

namespace Hedron.Core.Modules.Simulation
{
    /// <summary>
    /// The scenario-kind seam (seed OQ, sim-2 Design notes): <see cref="Combat"/> ships in this
    /// slice; <see cref="ProgressionRate"/> is reserved for sim-4's advancement-rate sweeps on the
    /// same runner. Adding a kind means adding an executor and a report payload section — the
    /// scenario store, runner shell, and report envelope never change (kind-generic by construction).
    /// </summary>
    public enum ScenarioKind
    {
        Combat,
        ProgressionRate,

        /// <summary>
        /// Weight calibration (balance-calibration): one <see cref="CombatantSourceKind.ReferenceBuild"/>
        /// anchor, many inline-vs-inline batches on common seeds, one <see cref="CalibrationResult"/>.
        /// </summary>
        Calibration,
    }

    /// <summary>
    /// Which family a <see cref="CombatantSpec"/> resolves through. Day-one sources per the seed:
    /// an authored mob template, a sim-1 standards-registry reference build, or an inline stat
    /// block (the future procedural-generator validation entry).
    /// </summary>
    public enum CombatantSourceKind
    {
        MobTemplate,
        ReferenceBuild,
        Inline,
    }

    /// <summary>
    /// A caller-authored stat block: raw <see cref="ScoreId"/> values plus an optional ability
    /// kit, resolved as-is with no registry/catalog lookup. The entry the future procedural mob
    /// generator uses to validate a candidate before writing YAML.
    /// </summary>
    public sealed record InlineStatBlock(
        IReadOnlyDictionary<ScoreId, int> Scores,
        IReadOnlyList<string> AbilityKit);

    /// <summary>
    /// One combatant in a <see cref="ScenarioSide"/>. <see cref="Tier"/>/<see cref="Band"/> are the
    /// (Tier, Band) cell — <b>required</b> when <see cref="Source"/> is
    /// <see cref="CombatantSourceKind.ReferenceBuild"/> (they select the cell), <b>optional</b>
    /// verdict-evaluation annotations when <see cref="Source"/> is
    /// <see cref="CombatantSourceKind.Inline"/>, and ignored for
    /// <see cref="CombatantSourceKind.MobTemplate"/> (the resolved template's own
    /// <c>Tier</c>/<c>Band</c> tag is the cell, when authored &gt;= band 1).
    /// </summary>
    public sealed record CombatantSpec(
        CombatantSourceKind Source,
        string PolicyId,
        string? MobBlueprintId = null,
        int? Tier = null,
        int? Band = null,
        InlineStatBlock? Inline = null);

    /// <summary>One side of a scenario. A list from day one — 1v1 is enforced in sim-2 (exactly one combatant), N-vs-N is additive data at a later slice (seed family table).</summary>
    public sealed record ScenarioSide(IReadOnlyList<CombatantSpec> Combatants);

    /// <summary>
    /// Kind-gated settings for a <see cref="ScenarioKind.ProgressionRate"/> scenario (sim-4).
    /// <see cref="TargetTrack"/> must be one of <see cref="Progression.ProgressionConstants.CombatTracks"/>.
    /// </summary>
    public sealed record ProgressionSettings(
        ScoreId TargetTrack,
        int TargetImprovements,
        int MaxKillsPerRun,
        double? TicksPerKill = null);

    /// <summary>
    /// Kind-gated settings for a <see cref="ScenarioKind.Calibration"/> scenario (balance-calibration).
    /// <see cref="Items"/> are the item blueprint ids measured as "the anchor's reference wearing the
    /// item" (the composer lists the anchor cell's shop upgrades, so a report records exactly what it
    /// measured). <see cref="MarginalBandSteps"/> sizes each score's Δ (about half a band step at its
    /// configured weight); <see cref="OffsetGridStep"/>/<see cref="OffsetGridMax"/> span the
    /// hunting-offset grid, in band steps.
    /// </summary>
    public sealed record CalibrationSettings(
        IReadOnlyList<string> Items,
        double MarginalBandSteps = 0.5,
        double OffsetGridStep = 0.25,
        double OffsetGridMax = 2.0);

    /// <summary>
    /// The whole run recipe: kind, iteration/termination knobs, and the two sides. YAML-authorable,
    /// editor-composable (sim-3), generator-constructable (later). Validated by
    /// <see cref="Systems.ISimScenarioStore"/> before any run executes.
    /// <see cref="Progression"/> is populated only for <see cref="ScenarioKind.ProgressionRate"/>
    /// (sim-4, additive optional member — existing call sites compile unchanged), and
    /// <see cref="Calibration"/> only for <see cref="ScenarioKind.Calibration"/> (balance-calibration).
    /// </summary>
    public sealed record ScenarioDefinition(
        ScenarioKind Kind,
        string Name,
        int Seed,
        int Iterations,
        int MaxTicksPerRun,
        IReadOnlyList<ScenarioSide> Sides,
        ProgressionSettings? Progression = null,
        CalibrationSettings? Calibration = null);
}
