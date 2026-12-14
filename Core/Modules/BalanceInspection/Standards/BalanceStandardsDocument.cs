using System.Collections.Generic;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// The canonical loadout a reference build at a (Tier, Band) cell carries: gear-equivalent
    /// stat bonuses (added to <see cref="PowerBudgetTunables.ReferenceBaseScores"/> to form the
    /// cell's <see cref="IBalanceStandardsRegistry.ReferenceSnapshot"/>), plus a shaped-but-inert
    /// ability-kit field (seed OQ2) — validated for shape (unknown id → load warning) but consumed
    /// by nothing until a later slice activates it, without a schema break.
    /// </summary>
    /// <remarks>
    /// <see cref="GearBonuses"/> is an <b>override</b> when present: <see langword="null"/> means the
    /// cell's reference is <b>derived</b> (<see cref="ReferenceLadder.Derive"/>); a present map —
    /// even an empty one, meaning "the base build" — replaces the derived bonuses (gap slice 5d,
    /// R7). <see cref="AbilityKit"/> is independent of the override.
    /// </remarks>
    public sealed record ReferenceBuildDefinition(
        IReadOnlyDictionary<ScoreId, int>? GearBonuses,
        IReadOnlyList<string> AbilityKit);

    /// <summary>
    /// Expected-outcome tolerances for a reference-vs-reference combat comparison — the oracle
    /// honesty check (equal cell ≈ even; one band higher wins). Player-vs-mob fights grade against
    /// the <see cref="HuntingLadder"/> instead. Global defaults live on
    /// <see cref="BalanceStandardsDocument.Outcomes"/>; a cell may optionally override via
    /// <see cref="BalanceStandard.OutcomesOverride"/>.
    /// </summary>
    public sealed record OutcomeTolerances(
        double EqualCellWinRate,
        double WinRateTolerance,
        double HigherBandWinRateFloor);

    /// <summary>
    /// One authored (Tier, Band) cell. Target power ranges are never authored here (seed OQ1) —
    /// they remain a pure derivation of <see cref="BalanceStandardsDocument.Tunables"/> via
    /// <see cref="IPowerBudgetSystem.TargetRange"/>.
    /// </summary>
    public sealed record BalanceStandard(
        int Tier,
        int Band,
        ReferenceBuildDefinition ReferenceBuild,
        OutcomeTolerances? OutcomesOverride);

    /// <summary>
    /// The balance-standards document (Spine F registry backing store): the oracle's
    /// <see cref="PowerBudgetTunables"/>, the band-drift audit tolerance (seed OQ7), the global
    /// reference-vs-reference outcome tolerances, the hunting ladder, the gear budget's slot units,
    /// the playtest expectations, and the sparse-authored cell
    /// table (dense-filled by <see cref="BalanceStandardsRegistry"/> — seed OQ4). Immutable; a save
    /// produces a new document rather than mutating this one.
    /// </summary>
    public sealed record BalanceStandardsDocument(
        PowerBudgetTunables Tunables,
        int BandDriftTolerance,
        OutcomeTolerances Outcomes,
        IReadOnlyList<BalanceStandard> Cells,
        HuntingLadder? HuntingLadder = null,
        IReadOnlyDictionary<WornSlot, double>? GearSlotUnits = null,
        PlaytestExpectations? PlaytestExpectations = null)
    {
        /// <summary>
        /// The hunting ladder (R1). Optional in the constructor — <see langword="null"/> normalizes
        /// to <see cref="BalanceStandardsDefaults.HuntingLadder"/>, so a missing section means the
        /// shipped defaults.
        /// </summary>
        public HuntingLadder HuntingLadder { get; init; } = HuntingLadder ?? BalanceStandardsDefaults.HuntingLadder;

        /// <summary>
        /// The gear budget's slot units (gap slice 5d, decision 24) — what share of a full gear set
        /// an item in each slot may claim (<see cref="GearBudget"/>). Optional in the constructor —
        /// <see langword="null"/> normalizes to <see cref="BalanceStandardsDefaults.GearSlotUnits"/>.
        /// </summary>
        public IReadOnlyDictionary<WornSlot, double> GearSlotUnits { get; init; } =
            GearSlotUnits ?? BalanceStandardsDefaults.GearSlotUnits;

        /// <summary>
        /// The playtest-expectations family (PT-2) — outcome thresholds the playtest grader reads.
        /// Optional in the constructor — <see langword="null"/> normalizes to
        /// <see cref="Standards.PlaytestExpectations.Empty"/> (nothing stated, nothing graded).
        /// </summary>
        public PlaytestExpectations PlaytestExpectations { get; init; } =
            PlaytestExpectations ?? Standards.PlaytestExpectations.Empty;
    }
}
