using System.Collections.Generic;
using System.Linq;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Core.Systems;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 1 — <see cref="SimOutcomeEvaluator"/> expected-vs-actual verdict math.</summary>
    public sealed class SimOutcomeEvaluatorTests
    {
        private static SimOutcomeEvaluator NewEvaluator() =>
            new(new BalanceStandardsRegistry(BalanceStandardsDefaults.Document));

        private static ResolvedCombatant Combatant(PowerBand? cell) =>
            new("probe", new Dictionary<ScoreId, int>(), System.Array.Empty<string>(), 0, "melee-only", cell);

        // ── Equal-cell ────────────────────────────────────────────────────────

        [Fact]
        public void Evaluate_EqualCell_WithinTolerance_Passes()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 2)), Combatant(new PowerBand(2, 2)), sideAWins: 50, sideBWins: 50, draws: 0);

            var verdict = Assert.Single(verdicts);
            Assert.Equal("equalCellWinRate", verdict.Name);
            Assert.True(verdict.Passed);
        }

        [Fact]
        public void Evaluate_EqualCell_AtToleranceBoundary_Passes()
        {
            // BalanceStandardsDefaults: EqualCellWinRate 0.5, WinRateTolerance 0.1 → 0.6 is exactly at the boundary.
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 2)), Combatant(new PowerBand(2, 2)), sideAWins: 60, sideBWins: 40, draws: 0);

            Assert.True(Assert.Single(verdicts).Passed);
        }

        [Fact]
        public void Evaluate_EqualCell_OutsideTolerance_Fails()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 2)), Combatant(new PowerBand(2, 2)), sideAWins: 90, sideBWins: 10, draws: 0);

            Assert.False(Assert.Single(verdicts).Passed);
        }

        [Fact]
        public void Evaluate_EqualCell_DrawsExcludedFromRatio()
        {
            // 40/40 decisive (50/50 split) with 20 draws — the ratio must read 0.5, not 0.4 of 100.
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 2)), Combatant(new PowerBand(2, 2)), sideAWins: 40, sideBWins: 40, draws: 20);

            Assert.True(Assert.Single(verdicts).Passed);
        }

        [Fact]
        public void Evaluate_EqualCell_NoDecisiveRuns_SkipsWithReason()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 2)), Combatant(new PowerBand(2, 2)), sideAWins: 0, sideBWins: 0, draws: 10);

            var verdict = Assert.Single(verdicts);
            Assert.Null(verdict.Passed);
            Assert.Contains("no decisive runs", verdict.Reason);
        }

        // ── +1 band ───────────────────────────────────────────────────────────

        [Fact]
        public void Evaluate_OneBandHigher_AboveFloor_Passes()
        {
            // (2,3) global index 8 vs (2,2) global index 7 — a 1-band gap; side A is higher.
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 3)), Combatant(new PowerBand(2, 2)), sideAWins: 70, sideBWins: 30, draws: 0);

            var verdict = Assert.Single(verdicts);
            Assert.Equal("higherBandWinRateFloor", verdict.Name);
            Assert.True(verdict.Passed);
        }

        [Fact]
        public void Evaluate_OneBandHigher_BelowFloor_Fails()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 3)), Combatant(new PowerBand(2, 2)), sideAWins: 50, sideBWins: 50, draws: 0);

            Assert.False(Assert.Single(verdicts).Passed);
        }

        // ── Skipped ───────────────────────────────────────────────────────────

        [Fact]
        public void Evaluate_MissingCell_SkipsWithReason()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 2)), Combatant(null), sideAWins: 10, sideBWins: 5, draws: 0);

            var verdict = Assert.Single(verdicts);
            Assert.Null(verdict.Passed);
            Assert.Contains("no (Tier, Band) cell", verdict.Reason);
        }

        [Fact]
        public void Evaluate_UndefinedBandGap_SkipsWithReason()
        {
            // Global indexes differ by 2 (e.g. tier 2 band 2 = 7 vs tier 3 band 1 = 9) — no defined tolerance.
            var evaluator = NewEvaluator();
            var verdicts = evaluator.Evaluate(Combatant(new PowerBand(2, 2)), Combatant(new PowerBand(3, 1)), sideAWins: 10, sideBWins: 5, draws: 0);

            var verdict = Assert.Single(verdicts);
            Assert.Null(verdict.Passed);
            Assert.Contains("no defined tolerance", verdict.Reason);
        }

        // ── EvaluateProgressionRate (sim-4, Postcondition 7) ─────────────────────

        [Fact]
        public void EvaluateProgressionRate_AllRunsReachedTarget_TargetReachedPasses()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.EvaluateProgressionRate(runsReachedTarget: 50, totalRuns: 50);

            Assert.Equal(2, verdicts.Count);
            var targetReached = verdicts.Single(v => v.Name == "targetReached");
            Assert.True(targetReached.Passed);
            Assert.Contains("50/50", targetReached.Reason);
        }

        [Fact]
        public void EvaluateProgressionRate_SomeRunsMissedTarget_TargetReachedFailsWithShareInReason()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.EvaluateProgressionRate(runsReachedTarget: 30, totalRuns: 50);

            var targetReached = verdicts.Single(v => v.Name == "targetReached");
            Assert.False(targetReached.Passed);
            Assert.Contains("30/50", targetReached.Reason);
            Assert.Contains("60", targetReached.Reason);
        }

        [Fact]
        public void EvaluateProgressionRate_ProgressionRateExpectation_AlwaysSkippedNamingMissingStandardsFamily()
        {
            var evaluator = NewEvaluator();
            var verdicts = evaluator.EvaluateProgressionRate(runsReachedTarget: 50, totalRuns: 50);

            var expectation = verdicts.Single(v => v.Name == "progressionRateExpectation");
            Assert.Null(expectation.Passed);
            Assert.Contains("standards", expectation.Reason);
        }
            // ── Pairing dispatch: the hunting ladder (balance-calibration WP2, Postcondition 12) ──

        private static ResolvedCombatant Reference(PowerBand? cell) =>
            new("ref", new Dictionary<ScoreId, int>(), System.Array.Empty<string>(), 0, "melee-only", cell, CombatantSourceKind.ReferenceBuild);

        private static ResolvedCombatant Mob(PowerBand? cell) =>
            new("mob", new Dictionary<ScoreId, int>(), System.Array.Empty<string>(), 0, "melee-only", cell, CombatantSourceKind.MobTemplate);

        private static ResolvedCombatant InlineSide(PowerBand? cell) =>
            new("inline", new Dictionary<ScoreId, int>(), System.Array.Empty<string>(), 0, "melee-only", cell, CombatantSourceKind.Inline);

        [Fact]
        public void Reference_vs_mob_is_graded_on_the_ladder_with_a_structured_grade()
        {
            var verdict = Assert.Single(NewEvaluator().Evaluate(
                Reference(new PowerBand(0, 1)), Mob(new PowerBand(0, 1)), sideAWins: 85, sideBWins: 15, draws: 3));

            Assert.Equal("huntingLadder", verdict.Name);
            Assert.True(verdict.Passed);
            Assert.Equal(new LadderGrade(new PowerBand(0, 1), new PowerBand(0, 1), 0, 0.85, 0.75, 0.98), verdict.Grade);
        }

        [Fact]
        public void The_mob_on_side_A_grades_the_character_side_B_win_rate()
        {
            var verdict = Assert.Single(NewEvaluator().Evaluate(
                Mob(new PowerBand(0, 2)), Reference(new PowerBand(0, 1)), sideAWins: 40, sideBWins: 60, draws: 0));

            Assert.Equal("huntingLadder", verdict.Name);
            Assert.Equal(1, verdict.Grade!.Offset);
            Assert.Equal(0.60, verdict.Grade.WinRate, precision: 9);
            Assert.True(verdict.Passed); // +1 rung 35–65%
        }

        [Fact]
        public void A_celled_inline_side_vs_a_mob_is_graded_on_the_ladder()
        {
            var verdict = Assert.Single(NewEvaluator().Evaluate(
                InlineSide(new PowerBand(0, 3)), Mob(new PowerBand(1, 1)), sideAWins: 50, sideBWins: 50, draws: 0));

            Assert.Equal("huntingLadder", verdict.Name);
            Assert.Equal(1, verdict.Grade!.Offset); // global band steps: (0,3) → (1,1)
        }

        [Fact]
        public void An_uncelled_inline_side_vs_a_mob_is_skipped_with_a_reason()
        {
            var verdict = Assert.Single(NewEvaluator().Evaluate(
                InlineSide(null), Mob(new PowerBand(0, 1)), sideAWins: 50, sideBWins: 50, draws: 0));

            Assert.Equal("huntingLadder", verdict.Name);
            Assert.Null(verdict.Passed);
            Assert.Null(verdict.Grade);
            Assert.False(string.IsNullOrWhiteSpace(verdict.Reason));
        }

        [Theory]
        // offset, wins (of 100 decisive), expected pass — inclusive window edges and just outside.
        [InlineData(0, 75, true)]
        [InlineData(0, 98, true)]
        [InlineData(0, 74, false)]
        [InlineData(0, 99, false)]
        [InlineData(1, 35, true)]
        [InlineData(1, 65, true)]
        [InlineData(1, 34, false)]
        [InlineData(1, 66, false)]
        [InlineData(-1, 95, true)]
        [InlineData(-1, 94, false)]
        [InlineData(2, 20, true)]
        [InlineData(2, 21, false)]
        public void Each_rung_passes_at_its_inclusive_edges_and_fails_just_outside(int offset, int wins, bool expected)
        {
            var mobCell = PowerBudgetTunables.Default.CellAt(3 + offset); // (1,1) is global index 3

            var verdict = Assert.Single(NewEvaluator().Evaluate(
                Reference(new PowerBand(1, 1)), Mob(mobCell), sideAWins: wins, sideBWins: 100 - wins, draws: 0));

            Assert.Equal(expected, verdict.Passed);
            Assert.Equal(offset, verdict.Grade!.Offset);
        }

        [Theory]
        [InlineData(-2)]
        [InlineData(3)]
        public void An_offset_with_no_rung_is_descriptive(int offset)
        {
            var mobCell = PowerBudgetTunables.Default.CellAt(3 + offset);

            var verdict = Assert.Single(NewEvaluator().Evaluate(
                Reference(new PowerBand(1, 1)), Mob(mobCell), sideAWins: 30, sideBWins: 70, draws: 0));

            Assert.Equal("huntingLadder", verdict.Name);
            Assert.Null(verdict.Passed);
            Assert.NotNull(verdict.Grade);
            Assert.False(verdict.Grade!.IsGraded);
            Assert.Equal(offset, verdict.Grade.Offset);
        }

        [Fact]
        public void All_draws_on_the_ladder_is_skipped()
        {
            var verdict = Assert.Single(NewEvaluator().Evaluate(
                Reference(new PowerBand(0, 1)), Mob(new PowerBand(0, 1)), sideAWins: 0, sideBWins: 0, draws: 10));

            Assert.Equal("huntingLadder", verdict.Name);
            Assert.Null(verdict.Passed);
            Assert.Null(verdict.Grade);
        }

        [Fact]
        public void Mob_vs_mob_is_skipped()
        {
            var verdict = Assert.Single(NewEvaluator().Evaluate(
                Mob(new PowerBand(0, 1)), Mob(new PowerBand(0, 1)), sideAWins: 50, sideBWins: 50, draws: 0));

            Assert.Null(verdict.Passed);
            Assert.Null(verdict.Grade);
        }

        [Fact]
        public void Reference_vs_reference_keeps_the_honesty_check_names_and_math()
        {
            var equal = Assert.Single(NewEvaluator().Evaluate(
                Reference(new PowerBand(0, 1)), Reference(new PowerBand(0, 1)), sideAWins: 55, sideBWins: 45, draws: 0));
            var higher = Assert.Single(NewEvaluator().Evaluate(
                Reference(new PowerBand(0, 2)), Reference(new PowerBand(0, 1)), sideAWins: 70, sideBWins: 30, draws: 0));

            Assert.Equal("equalCellWinRate", equal.Name);
            Assert.True(equal.Passed);
            Assert.Null(equal.Grade);
            Assert.Equal("higherBandWinRateFloor", higher.Name);
            Assert.True(higher.Passed);
        }

        [Fact]
        public void The_ladder_comes_from_the_standards_registry()
        {
            var document = BalanceStandardsDefaults.Document with
            {
                HuntingLadder = new HuntingLadder(new[] { new LadderRung(0, 0.5, 0.40, 0.60) }),
            };
            var evaluator = new SimOutcomeEvaluator(new BalanceStandardsRegistry(document));

            var verdict = Assert.Single(evaluator.Evaluate(
                Reference(new PowerBand(0, 1)), Mob(new PowerBand(0, 1)), sideAWins: 85, sideBWins: 15, draws: 0));

            Assert.False(verdict.Passed);
            Assert.Equal(0.60, verdict.Grade!.RungMax);
        }
    }
}
