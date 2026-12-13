using System;
using System.Collections.Generic;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Systems;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>
    /// Reads tolerances from <see cref="IBalanceStandardsRegistry"/> so the CLI summary, the sim-3
    /// editor, and the promoted CI invariants can never drift onto different expected-outcome math
    /// (INV-19).
    /// </summary>
    public sealed class SimOutcomeEvaluator : ISimOutcomeEvaluator
    {
        private readonly IBalanceStandardsRegistry _standardsRegistry;

        public SimOutcomeEvaluator(IBalanceStandardsRegistry standardsRegistry)
        {
            _standardsRegistry = standardsRegistry;
        }

        public IReadOnlyList<SimVerdict> Evaluate(
            ResolvedCombatant sideA,
            ResolvedCombatant sideB,
            int sideAWins,
            int sideBWins,
            int draws)
        {
            // Pairing dispatch (balance-calibration): each outcome family grades only its own pairing.
            // A MobTemplate side is mob-scale; a ReferenceBuild or Inline side is character-scale.
            var aIsMob = sideA.Source == CombatantSourceKind.MobTemplate;
            var bIsMob = sideB.Source == CombatantSourceKind.MobTemplate;

            if (aIsMob && bIsMob)
            {
                return new[]
                {
                    new SimVerdict("outcome", null, "skipped — mob vs mob has no hunting-ladder or honesty check"),
                };
            }

            if (aIsMob != bIsMob)
            {
                return aIsMob
                    ? new[] { HuntingLadderVerdict(character: sideB, mob: sideA, characterWins: sideBWins, decisive: sideAWins + sideBWins) }
                    : new[] { HuntingLadderVerdict(character: sideA, mob: sideB, characterWins: sideAWins, decisive: sideAWins + sideBWins) };
            }

            return HonestyVerdicts(sideA, sideB, sideAWins, sideBWins);
        }

        /// <summary>
        /// The world-design family: a character-scale side against a mob, graded on the rung for the
        /// mob's global band-index offset from the character's cell (inclusive window). An offset
        /// with no rung is descriptive (<c>Passed = null</c>), never a FAIL.
        /// </summary>
        private SimVerdict HuntingLadderVerdict(ResolvedCombatant character, ResolvedCombatant mob, int characterWins, int decisive)
        {
            if (character.Cell is not { } referenceCell)
                return new SimVerdict("huntingLadder", null, "skipped — the character side has no (Tier, Band) cell");
            if (mob.Cell is not { } mobCell)
                return new SimVerdict("huntingLadder", null, "skipped — the mob has no (Tier, Band) cell (unbanded)");
            if (decisive == 0)
                return new SimVerdict("huntingLadder", null, "skipped — no decisive runs (all draws)");

            var tunables = _standardsRegistry.Tunables;
            var offset = tunables.GlobalBandIndex(mobCell.Tier, mobCell.Band)
                - tunables.GlobalBandIndex(referenceCell.Tier, referenceCell.Band);
            var winRate = (double)characterWins / decisive;

            if (!_standardsRegistry.HuntingLadder.TryGetRung(offset, out var rung))
            {
                return new SimVerdict(
                    "huntingLadder",
                    null,
                    $"descriptive — offset {offset:+0;-0;0} has no rung; reference win rate {winRate:P1}",
                    new LadderGrade(referenceCell, mobCell, offset, winRate, null, null));
            }

            var passed = (rung.Min is not { } min || winRate >= min) && (rung.Max is not { } max || winRate <= max);
            var window = (rung.Min, rung.Max) switch
            {
                ({ } lo, { } hi) => $"{lo:P0}–{hi:P0}",
                ({ } lo, null) => $"≥ {lo:P0}",
                (null, { } hi) => $"≤ {hi:P0}",
                _ => "unbounded",
            };

            return new SimVerdict(
                "huntingLadder",
                passed,
                $"offset {offset:+0;-0;0}: reference win rate {winRate:P1} vs window {window}",
                new LadderGrade(referenceCell, mobCell, offset, winRate, rung.Min, rung.Max));
        }

        /// <summary>The engine family (oracle honesty): character vs character, unchanged names and math.</summary>
        private IReadOnlyList<SimVerdict> HonestyVerdicts(ResolvedCombatant sideA, ResolvedCombatant sideB, int sideAWins, int sideBWins)
        {
            if (sideA.Cell is not { } cellA || sideB.Cell is not { } cellB)
            {
                return new[]
                {
                    new SimVerdict("outcome", null, "skipped — one or both sides have no (Tier, Band) cell"),
                };
            }

            var tunables = _standardsRegistry.Tunables;
            var indexA = tunables.GlobalBandIndex(cellA.Tier, cellA.Band);
            var indexB = tunables.GlobalBandIndex(cellB.Tier, cellB.Band);
            var diff = Math.Abs(indexA - indexB);
            var decisive = sideAWins + sideBWins;

            if (diff == 0)
                return new[] { EqualCellVerdict(cellA, sideAWins, decisive) };

            if (diff == 1)
                return new[] { HigherBandVerdict(indexA > indexB ? cellA : cellB, indexA > indexB ? sideAWins : sideBWins, decisive) };

            return new[]
            {
                new SimVerdict("outcome", null, $"skipped — band-index gap {diff} has no defined tolerance"),
            };
        }

        private SimVerdict EqualCellVerdict(PowerBand cell, int sideAWins, int decisive)
        {
            if (decisive == 0)
                return new SimVerdict("equalCellWinRate", null, "skipped — no decisive runs (all draws)");

            var tolerances = _standardsRegistry.OutcomesFor(cell.Tier, cell.Band);
            var winRate = (double)sideAWins / decisive;
            var passed = Math.Abs(winRate - tolerances.EqualCellWinRate) <= tolerances.WinRateTolerance;

            return new SimVerdict(
                "equalCellWinRate",
                passed,
                $"side A win rate {winRate:P1} vs expected {tolerances.EqualCellWinRate:P1} ± {tolerances.WinRateTolerance:P1}");
        }

        private SimVerdict HigherBandVerdict(PowerBand higherCell, int higherSideWins, int decisive)
        {
            if (decisive == 0)
                return new SimVerdict("higherBandWinRateFloor", null, "skipped — no decisive runs (all draws)");

            var tolerances = _standardsRegistry.OutcomesFor(higherCell.Tier, higherCell.Band);
            var winRate = (double)higherSideWins / decisive;
            var passed = winRate >= tolerances.HigherBandWinRateFloor;

            return new SimVerdict(
                "higherBandWinRateFloor",
                passed,
                $"higher-band side win rate {winRate:P1} vs floor {tolerances.HigherBandWinRateFloor:P1}");
        }

        public IReadOnlyList<SimVerdict> EvaluateProgressionRate(int runsReachedTarget, int totalRuns)
        {
            var reachedShare = totalRuns > 0 ? (double)runsReachedTarget / totalRuns : 0.0;
            var passed = runsReachedTarget == totalRuns;

            var targetReached = new SimVerdict(
                "targetReached",
                passed,
                $"{runsReachedTarget}/{totalRuns} runs reached the target before the cap ({reachedShare:P1})");

            var expectation = new SimVerdict(
                "progressionRateExpectation",
                null,
                "skipped — no progression-rate tolerance family defined in the balance standards yet");

            return new[] { targetReached, expectation };
        }
    }
}
