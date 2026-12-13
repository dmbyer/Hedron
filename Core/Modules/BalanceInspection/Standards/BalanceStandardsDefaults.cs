using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// Compiled fallback standards document — the pre-slice constant values (band-drift tolerance,
    /// global outcome tolerances) plus <see cref="PowerBudgetTunables.Default"/>, the shipped
    /// <see cref="HuntingLadder"/> and an empty cell table (sparse-fill semantics mean "no authored
    /// cells" is a fully valid, dense-fillable document — seed OQ4). Used when no standards file is
    /// present (Postcondition 3).
    /// </summary>
    /// <remarks>
    /// Static initializers run in textual order: every member <see cref="Document"/> reads (including
    /// <see cref="HuntingLadder"/> and <see cref="GearSlotUnits"/>, which the document normalizes nulls
    /// to) is declared above it.
    /// </remarks>
    public static class BalanceStandardsDefaults
    {
        /// <summary>
        /// Global outcome-tolerance defaults (seed OQ3): equal-cell fights land near a 50% win
        /// rate within a 10-point tolerance; a one-band-higher attacker is expected to win at
        /// least 65% of the time. Since gap slice 5d they grade only reference-vs-reference
        /// matchups (the oracle honesty check).
        /// </summary>
        public static readonly OutcomeTolerances Outcomes = new(
            EqualCellWinRate: 0.5,
            WinRateTolerance: 0.1,
            HigherBandWinRateFloor: 0.65);

        /// <summary>Mirrors the pre-slice <c>BalanceAuditConstants.BandDriftTolerance</c> value.</summary>
        public const int BandDriftTolerance = 1;

        /// <summary>
        /// The shipped hunting ladder (gap slice 5d, R1): −1 band ≥ 95%; in-cell 85% (75–98%);
        /// +1 band ≈ 50% (35–65%); +2 bands ≤ 20%. Designer-editable (R3).
        /// </summary>
        public static readonly HuntingLadder HuntingLadder = new(new[]
        {
            new LadderRung(Offset: -1, Target: null, Min: 0.95, Max: null),
            new LadderRung(Offset: 0, Target: 0.85, Min: 0.75, Max: 0.98),
            new LadderRung(Offset: 1, Target: 0.50, Min: 0.35, Max: 0.65),
            new LadderRung(Offset: 2, Target: null, Min: null, Max: 0.20),
        });

        /// <summary>
        /// The fixed, player-shaped mix a derived reference build climbs by (gap slice 5d, OQ2):
        /// equal <em>power</em> shares across gear (<c>AttackPower</c>, <c>Defense</c>) and the
        /// kill-XP combat tracks (<c>Body</c>, <c>HpMax</c>). Compiled; shown read-only on the
        /// Standards page — per-cell overrides are the designer's lever (R7).
        /// </summary>
        public static readonly IReadOnlyDictionary<ScoreId, double> ReferenceStepMix =
            new ReadOnlyDictionary<ScoreId, double>(new Dictionary<ScoreId, double>
            {
                [ScoreId.AttackPower] = 0.25,
                [ScoreId.Defense] = 0.25,
                [ScoreId.Body] = 0.25,
                [ScoreId.HpMax] = 0.25,
            });

        /// <summary>
        /// The gear budget's slot units (gap slice 5d, decision 24): a full set is 8 units — main
        /// hand 2, chest 1.5, off hand 1; head, legs, feet, hands, arms and waist 0.5 each; neck,
        /// both fingers and both wrists 0.1 each. Weapons and body armor carry the most, accessories
        /// the least. Designer-editable on the Standards page; every slot must stay &gt; 0.
        /// </summary>
        public static readonly IReadOnlyDictionary<WornSlot, double> GearSlotUnits =
            new ReadOnlyDictionary<WornSlot, double>(new Dictionary<WornSlot, double>
            {
                [WornSlot.MainHand] = 2.0,
                [WornSlot.OffHand] = 1.0,
                [WornSlot.Head] = 0.5,
                [WornSlot.Chest] = 1.5,
                [WornSlot.Feet] = 0.5,
                [WornSlot.Legs] = 0.5,
                [WornSlot.Hands] = 0.5,
                [WornSlot.Arms] = 0.5,
                [WornSlot.Waist] = 0.5,
                [WornSlot.Neck] = 0.1,
                [WornSlot.Finger] = 0.1,
                [WornSlot.Finger2] = 0.1,
                [WornSlot.Wrist] = 0.1,
                [WornSlot.Wrist2] = 0.1,
            });

        /// <summary>
        /// Gear's share of each band's growth (gap slice 5d, decision 22): the gear scores'
        /// (<c>AttackPower</c>, <c>Defense</c>) share of <see cref="ReferenceStepMix"/> — ½. The
        /// item contribution fraction means this share for a full set, so calibration suggests it.
        /// </summary>
        public static double GearShareOfBand =>
            ReferenceStepMix[ScoreId.AttackPower] + ReferenceStepMix[ScoreId.Defense];

        public static readonly BalanceStandardsDocument Document = new(
            Tunables: PowerBudgetTunables.Default,
            BandDriftTolerance: BandDriftTolerance,
            Outcomes: Outcomes,
            Cells: Array.Empty<BalanceStandard>(),
            HuntingLadder: HuntingLadder,
            GearSlotUnits: GearSlotUnits);
    }
}
