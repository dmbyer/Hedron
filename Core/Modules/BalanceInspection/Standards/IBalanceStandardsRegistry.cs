using System.Collections.Generic;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// The loaded, dense-filled balance-standards table — the criteria seam every consumer
    /// (oracle-tunables composition, <see cref="Systems.IBalanceAuditSystem"/>, <c>powerband</c>,
    /// both editors' mismatch flags, and the sim-2 engine) reads. Every (Tier, Band) cell in
    /// <c>[0, Tunables.MaxTier] × [1, Tunables.BandsPerTier]</c> resolves — sparse-authored cells
    /// fill with a derived reference build (<see cref="ReferenceLadder"/>) and the global outcome
    /// tolerances (seed OQ4).
    /// </summary>
    public interface IBalanceStandardsRegistry : IRegistry<PowerBand, BalanceStandard>
    {
        /// <summary>The oracle tunables this document carries (composed into <see cref="PowerBudgetSystem"/>).</summary>
        PowerBudgetTunables Tunables { get; }

        /// <summary>The band-drift audit tolerance (seed OQ7) — replaces the former compiled constant.</summary>
        int BandDriftTolerance { get; }

        /// <summary>
        /// The expected-outcome tolerances for a (Tier, Band) cell: the cell's
        /// <see cref="BalanceStandard.OutcomesOverride"/> if authored, else the document's global
        /// <see cref="BalanceStandardsDocument.Outcomes"/>.
        /// </summary>
        OutcomeTolerances OutcomesFor(int tier, int band);

        /// <summary>The hunting ladder (gap slice 5d, R1) — what player-vs-mob outcomes a band means.</summary>
        HuntingLadder HuntingLadder { get; }

        /// <summary>
        /// The gear budget (gap slice 5d, decision 24): the document's slot units, and the one home
        /// that turns an item's worn slots into its contribution share.
        /// </summary>
        GearBudget GearBudget { get; }

        /// <summary>
        /// The playtest-expectations family (PT-2, R12): thresholds the playtest grader compares
        /// metrics against. <see cref="Standards.PlaytestExpectations.Empty"/> when none are stated.
        /// </summary>
        PlaytestExpectations PlaytestExpectations { get; }

        /// <summary>
        /// The cell's <b>resolved</b> reference bonuses: the authored override when the cell's
        /// <c>GearBonuses</c> is present, else <see cref="ReferenceLadder.Derive"/> over
        /// <see cref="Tunables"/>.
        /// </summary>
        IReadOnlyDictionary<ScoreId, int> ReferenceBonuses(int tier, int band);

        /// <summary>Whether the cell's reference build is an authored override (R7).</summary>
        bool IsReferenceOverridden(int tier, int band);

        /// <summary>Every overridden cell, tier-major, band-minor.</summary>
        IReadOnlyList<PowerBand> OverriddenCells { get; }

        /// <summary>
        /// The reference build's score snapshot at a (Tier, Band) cell:
        /// <c>Tunables.ReferenceBaseScores + </c><see cref="ReferenceBonuses"/>. The tier baseline
        /// enters via <see cref="IPowerBudgetSystem.Estimate"/>'s tier argument, exactly as live
        /// snapshots do — this snapshot carries no tier contribution itself.
        /// </summary>
        PowerSnapshot ReferenceSnapshot(int tier, int band);
    }
}
