using System.Collections.Generic;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>
    /// Compares batch outcomes against the sim-1 balance-standards registry's expected-outcome
    /// tolerances. Pure aggregation over caller-supplied counts — no run execution, no I/O.
    /// </summary>
    public interface ISimOutcomeEvaluator
    {
        /// <summary>
        /// Dispatches on the pairing (balance-calibration). A <see cref="CombatantSourceKind.MobTemplate"/>
        /// side is mob-scale; a reference or inline side is character-scale.
        /// <list type="bullet">
        /// <item><b>Character vs mob</b> (either order): one <c>huntingLadder</c> verdict on the rung
        /// for the mob's band-index offset from the character's cell, graded on the character side's
        /// decisive win rate (inclusive window) and carrying a <see cref="LadderGrade"/>. No rung →
        /// descriptive (<c>Passed = null</c>); all draws or a missing cell → skipped.</item>
        /// <item><b>Character vs character</b> (the oracle honesty check): the equal-cell win-rate
        /// check or the +1-band floor, names and math unchanged.</item>
        /// <item><b>Mob vs mob:</b> skipped with a reason.</item>
        /// </list>
        /// </summary>
        IReadOnlyList<SimVerdict> Evaluate(
            ResolvedCombatant sideA,
            ResolvedCombatant sideB,
            int sideAWins,
            int sideBWins,
            int draws);

        /// <summary>
        /// Evaluates a progression-rate batch (sim-4): a real, standards-free <c>targetReached</c>
        /// verdict (pass = every run reached the target before <c>maxKillsPerRun</c>; reason carries
        /// the reached share) plus a <c>progressionRateExpectation</c> verdict that is always
        /// skipped, naming the not-yet-authored standards tolerance family (Design notes —
        /// descriptive-first verdict posture, confirmed by the user for this slice).
        /// </summary>
        IReadOnlyList<SimVerdict> EvaluateProgressionRate(int runsReachedTarget, int totalRuns);
    }
}
