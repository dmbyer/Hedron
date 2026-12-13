using System.Collections.Generic;

namespace Hedron.Core.Modules.BalanceInspection.Standards
{
    /// <summary>
    /// One rung of the <see cref="HuntingLadder"/>: the melee-only win rate a cell's reference
    /// character is expected to have against a mob authored <paramref name="Offset"/> global bands
    /// from its own cell. <paramref name="Min"/>/<paramref name="Max"/> are the inclusive PASS window
    /// (either may be absent — a floor-only or ceiling-only rung — but not both);
    /// <paramref name="Target"/> is the optional designer target, inside the window.
    /// </summary>
    public sealed record LadderRung(int Offset, double? Target, double? Min, double? Max);

    /// <summary>
    /// The hunting ladder (gap slice 5d, R1–R5): what a band <em>means</em> for player-vs-mob
    /// fights, stated as outcomes. One ladder applies to every (Tier, Band) cell; offsets count in
    /// global band steps. An offset with no rung is graded descriptively, never FAIL. Distinct from
    /// <see cref="OutcomeTolerances"/>, which grades reference-vs-reference (the oracle honesty
    /// check).
    /// </summary>
    public sealed record HuntingLadder(IReadOnlyList<LadderRung> Rungs)
    {
        /// <summary>The rung for a mob <paramref name="offset"/> global bands from the reference's cell.</summary>
        public bool TryGetRung(int offset, out LadderRung rung)
        {
            foreach (var candidate in Rungs)
            {
                if (candidate.Offset == offset)
                {
                    rung = candidate;
                    return true;
                }
            }

            rung = null!;
            return false;
        }
    }
}
