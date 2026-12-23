using Hedron.Core.Systems.Statistics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Hedron.Core.ECS.Components;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Items.Templates;
using Hedron.Core.Modules.Mobs.Templates;
using Hedron.Core.Modules.Simulation;
using Hedron.Core.Modules.Simulation.Systems;
using Hedron.Core.Systems;
using Hedron.Core.Modules.Stats;
using Hedron.Tests.Harness;
using Microsoft.Extensions.Options;
using Xunit;

namespace Hedron.Tests.Simulation
{
    /// <summary>Tier 3 — <see cref="Core.Modules.Simulation.Systems.SimulationRunner"/> determinism (Postconditions 3, 5).</summary>
    public sealed class SimulationRunnerTests
    {
        [Fact]
        public void Run_SameScenarioAndSeed_ProducesIdenticalReport()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "equal-cell-repeat", seed: 42, iterations: 50, maxTicksPerRun: 100, tierA: 2, bandA: 2, tierB: 2, bandB: 2);

            var reportA = runner.Run(scenario);
            var reportB = runner.Run(scenario);

            AssertReportsEquivalent(reportA, reportB);
        }

        [Fact]
        public void Run_Parallelism1VsN_ProducesIdenticalReport()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "equal-cell-parallelism", seed: 99, iterations: 64, maxTicksPerRun: 100, tierA: 2, bandA: 2, tierB: 2, bandB: 2);

            var sequential = runner.Run(scenario, maxParallelism: 1);
            var parallel = runner.Run(scenario, maxParallelism: 8);

            AssertReportsEquivalent(sequential, parallel);
        }

        [Fact]
        public void Run_ReportCarriesSchemaVersion1()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "schema-probe", seed: 7, iterations: 10, maxTicksPerRun: 100, tierA: 2, bandA: 2, tierB: 2, bandB: 2);

            var report = runner.Run(scenario);

            Assert.Equal(1, report.SchemaVersion);
            Assert.Equal(10, report.SideAWins + report.SideBWins + report.Draws);
        }

        [Fact]
        public void Run_PreCanceledToken_ThrowsWithoutCompletingBatch()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "cancel-pre", seed: 1, iterations: 50, maxTicksPerRun: 100, tierA: 2, bandA: 2, tierB: 2, bandB: 2);
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.ThrowsAny<OperationCanceledException>(
                () => runner.Run(scenario, cancellationToken: cts.Token));
        }

        [Fact]
        public void Run_OnRunCompleted_FiresExactlyIterationsTimes()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "progress-count", seed: 3, iterations: 37, maxTicksPerRun: 100, tierA: 2, bandA: 2, tierB: 2, bandB: 2);
            var completed = 0;

            runner.Run(scenario, onRunCompleted: () => Interlocked.Increment(ref completed));

            Assert.Equal(37, completed);
        }

        [Fact]
        public void Run_WithAndWithoutCallback_ProducesEquivalentReports_DeterminismUnperturbed()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "callback-determinism", seed: 11, iterations: 40, maxTicksPerRun: 100, tierA: 2, bandA: 2, tierB: 2, bandB: 2);

            var withoutCallback = runner.Run(scenario);
            var withCallback = runner.Run(scenario, onRunCompleted: () => { });

            AssertReportsEquivalent(withoutCallback, withCallback);
        }

        /// <summary>
        /// Deep-equality helper: <see cref="SimulationReport"/>'s collection-typed fields
        /// (<c>Scenario.Sides</c>, <c>Verdicts</c>) are lists/arrays, which the record-generated
        /// <c>Equals</c> compares by reference, not by value — so a plain <c>Assert.Equal</c> on
        /// two independently-produced reports fails even when every value matches. Compare the
        /// scalar/<see cref="DistributionStats"/> fields directly and the verdicts by content.
        /// </summary>
        private static void AssertReportsEquivalent(SimulationReport a, SimulationReport b)
        {
            Assert.Equal(a.SchemaVersion, b.SchemaVersion);
            Assert.Equal(a.SideAWins, b.SideAWins);
            Assert.Equal(a.SideBWins, b.SideBWins);
            Assert.Equal(a.Draws, b.Draws);
            Assert.Equal(a.SideAWinRate, b.SideAWinRate);
            Assert.Equal(a.SideBWinRate, b.SideBWinRate);
            Assert.Equal(a.TicksToKill, b.TicksToKill);
            Assert.Equal(a.SideADamageDealt, b.SideADamageDealt);
            Assert.Equal(a.SideBDamageDealt, b.SideBDamageDealt);
            Assert.Equal(
                a.Verdicts.Select(v => (v.Name, v.Passed, v.Reason)),
                b.Verdicts.Select(v => (v.Name, v.Passed, v.Reason)));
        }

        // ── ProgressionRate (sim-4, Postconditions 5, 6) ─────────────────────────

        private static void AssertProgressionReportsEquivalent(SimulationReport a, SimulationReport b)
        {
            var pa = a.ProgressionRate!;
            var pb = b.ProgressionRate!;
            Assert.Equal(pa.TargetTrack, pb.TargetTrack);
            Assert.Equal(pa.TargetImprovements, pb.TargetImprovements);
            Assert.Equal(pa.RunsReachedTarget, pb.RunsReachedTarget);
            Assert.Equal(pa.KillsToTarget, pb.KillsToTarget);
            Assert.Equal(pa.MeanMilestoneKills, pb.MeanMilestoneKills);
            Assert.Equal(
                pa.Tracks.Select(t => (t.Track, t.Xp, t.Improvements)),
                pb.Tracks.Select(t => (t.Track, t.Xp, t.Improvements)));
            Assert.Equal(pa.TicksPerKill, pb.TicksPerKill);
            Assert.Equal(pa.TicksToTarget, pb.TicksToTarget);
        }

        [Fact]
        public void Run_ProgressionRate_SameScenarioAndSeed_ProducesIdenticalReport()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ProgressionScenario(
                "progression-repeat", seed: 42, iterations: 20, maxKillsPerRun: 200,
                targetTrack: ScoreId.Body, targetImprovements: 2,
                subjectTier: 2, subjectBand: 2, victimTier: 2, victimBand: 2);

            var reportA = runner.Run(scenario);
            var reportB = runner.Run(scenario);

            Assert.NotNull(reportA.ProgressionRate);
            Assert.NotNull(reportB.ProgressionRate);
            AssertProgressionReportsEquivalent(reportA, reportB);
        }

        [Fact]
        public void Run_ProgressionRate_Parallelism1VsN_ProducesIdenticalReport()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ProgressionScenario(
                "progression-parallelism", seed: 99, iterations: 24, maxKillsPerRun: 200,
                targetTrack: ScoreId.Body, targetImprovements: 2,
                subjectTier: 2, subjectBand: 2, victimTier: 2, victimBand: 2);

            var sequential = runner.Run(scenario, maxParallelism: 1);
            var parallel = runner.Run(scenario, maxParallelism: 8);

            AssertProgressionReportsEquivalent(sequential, parallel);
        }

        [Fact]
        public void Run_ProgressionRate_CombatScalarsAtEmptyDefaults_PayloadPopulated()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ProgressionScenario(
                "progression-payload", seed: 7, iterations: 10, maxKillsPerRun: 200,
                targetTrack: ScoreId.Body, targetImprovements: 2,
                subjectTier: 2, subjectBand: 2, victimTier: 2, victimBand: 2);

            var report = runner.Run(scenario);

            Assert.Equal(1, report.SchemaVersion);
            Assert.Equal(0, report.SideAWins);
            Assert.Equal(0, report.SideBWins);
            Assert.Equal(0, report.Draws);
            Assert.Equal(new DistributionStats(0, 0, 0, 0, 0, 0), report.TicksToKill);
            Assert.Equal(new DistributionStats(0, 0, 0, 0, 0, 0), report.SideADamageDealt);
            Assert.Equal(new DistributionStats(0, 0, 0, 0, 0, 0), report.SideBDamageDealt);

            Assert.NotNull(report.ProgressionRate);
            Assert.Equal(ScoreId.Body, report.ProgressionRate!.TargetTrack);
            Assert.Equal(2, report.ProgressionRate.TargetImprovements);
            Assert.Equal(2, report.ProgressionRate.Tracks.Count);
            Assert.Equal(2, report.ProgressionRate.MeanMilestoneKills.Count);
            Assert.Equal(2, report.Verdicts.Count);
            Assert.Contains(report.Verdicts, v => v.Name == "targetReached");
            Assert.Contains(report.Verdicts, v => v.Name == "progressionRateExpectation" && v.Passed == null);
        }

        [Fact]
        public void Run_ProgressionRate_ExtendedRunSignature_MatchesBareCallAndFiresCallbackPerIteration()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ProgressionScenario(
                "progression-extended-signature", seed: 11, iterations: 16, maxKillsPerRun: 200,
                targetTrack: ScoreId.Body, targetImprovements: 2,
                subjectTier: 2, subjectBand: 2, victimTier: 2, victimBand: 2);
            var completed = 0;

            var bare = runner.Run(scenario);
            var extended = runner.Run(scenario, cancellationToken: CancellationToken.None, onRunCompleted: () => Interlocked.Increment(ref completed));

            Assert.Equal(16, completed);
            AssertProgressionReportsEquivalent(bare, extended);
        }

        [Fact]
        public void Run_Combat_ProgressionRateFieldStaysNull()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "combat-regression-null-progression", seed: 1, iterations: 5, maxTicksPerRun: 50, tierA: 2, bandA: 2, tierB: 2, bandB: 2);

            var report = runner.Run(scenario);

            Assert.Null(report.ProgressionRate);
        }

        [Fact]
        public void Run_ProgressionRate_WithTicksPerKill_TicksToTarget_TracksKillsToTargetLinearly()
        {
            const double ticksPerKill = 12.4;
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ProgressionScenario(
                "progression-ticks-per-kill", seed: 5, iterations: 30, maxKillsPerRun: 200,
                targetTrack: ScoreId.Body, targetImprovements: 1,
                subjectTier: 2, subjectBand: 2, victimTier: 2, victimBand: 2, ticksPerKill: ticksPerKill);

            var report = runner.Run(scenario);

            var progression = report.ProgressionRate!;
            Assert.Equal(ticksPerKill, progression.TicksPerKill);
            Assert.NotNull(progression.TicksToTarget);
            // Math.Round is order-preserving for a positive multiplier, so the transformed
            // distribution's min/max must equal the transform applied to the source min/max.
            Assert.Equal(
                (int)Math.Round(progression.KillsToTarget.Min * ticksPerKill, MidpointRounding.AwayFromZero),
                progression.TicksToTarget!.Min);
            Assert.Equal(
                (int)Math.Round(progression.KillsToTarget.Max * ticksPerKill, MidpointRounding.AwayFromZero),
                progression.TicksToTarget.Max);
        }

        [Fact]
        public void Run_ProgressionRate_WithoutTicksPerKill_TicksToTargetIsNull()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ProgressionScenario(
                "progression-no-ticks-per-kill", seed: 5, iterations: 10, maxKillsPerRun: 200,
                targetTrack: ScoreId.Body, targetImprovements: 1,
                subjectTier: 2, subjectBand: 2, victimTier: 2, victimBand: 2);

            var report = runner.Run(scenario);

            Assert.Null(report.ProgressionRate!.TicksPerKill);
            Assert.Null(report.ProgressionRate.TicksToTarget);
        }
            // ── Calibration leg + ladder grading (balance-calibration WP2, Postconditions 12, 17, 18) ──

        /// <summary>Minimal tunables: only Body and HpMax are weighted (two calibration rows).</summary>
        private static BalanceStandardsDocument TwoScoreStandards() => BalanceStandardsDefaults.Document with
        {
            Tunables = PowerBudgetTunables.Default with
            {
                Weights = new Dictionary<ScoreId, int> { [ScoreId.Body] = 10, [ScoreId.HpMax] = 2 },
            },
        };

        private static SimulationTestFixtures.InMemoryContentCatalog CatalogWithShop() =>
            new SimulationTestFixtures.InMemoryContentCatalog()
                .Add(new ItemTemplate("item.test.sword") { Name = "test sword", Tier = 0, Band = 1,
                    StatBonuses = new List<EquipmentStatBonus> { new(ScoreId.Body, 2) } })
                .Add(new MobTemplate("mob.test.shop") { Name = "shopkeeper", IsShop = true,
                    ShopBaseStock = new() { new() { BlueprintId = "item.test.sword" } } })
                .Add(new MobTemplate("mob.test.prey") { Name = "prey", Tier = 0, Band = 1, Body = 8, MaxHp = 80 });

        private static ScenarioDefinition SmallCalibration(int seed = 42, params string[] items) => new(
            ScenarioKind.Calibration, "calibration.small", seed, Iterations: 20, MaxTicksPerRun: 100,
            new[] { new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 0, Band: 1) }) },
            Calibration: new CalibrationSettings(items));

        private static string Json(CalibrationResult result) => JsonSerializer.Serialize(result);

        [Fact]
        public void Calibration_is_deterministic_for_a_seed_and_independent_of_parallelism()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock(), TwoScoreStandards(), CatalogWithShop());
            var scenario = SmallCalibration(items: "item.test.sword");

            var first = runner.Run(scenario, maxParallelism: 1);
            var second = runner.Run(scenario);

            Assert.NotNull(first.Calibration);
            Assert.Equal(Json(first.Calibration!), Json(second.Calibration!));
            Assert.Equal(new[] { ScoreId.Body, ScoreId.HpMax }, first.Calibration!.Scores.Select(r => r.Score));
            Assert.Equal("item.test.sword", Assert.Single(first.Calibration.Items).BlueprintId);
            Assert.Empty(first.Verdicts);
        }

        [Fact]
        public void Calibration_on_run_completed_fires_exactly_planned_runs_times()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock(), TwoScoreStandards(), CatalogWithShop());
            var scenario = SmallCalibration(items: "item.test.sword");
            var completed = 0;

            runner.Run(scenario, onRunCompleted: () => Interlocked.Increment(ref completed));

            var registry = new BalanceStandardsRegistry(TwoScoreStandards());
            Assert.Equal(CalibrationPlanner.Count(scenario, registry) * scenario.Iterations, runner.PlannedRuns(scenario));
            Assert.Equal(runner.PlannedRuns(scenario), completed);
        }

        [Fact]
        public void Planned_runs_for_combat_is_the_iteration_count()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());
            var scenario = SimulationTestFixtures.ReferenceBuildScenario(
                "planned", seed: 1, iterations: 37, maxTicksPerRun: 100, tierA: 2, bandA: 2, tierB: 2, bandB: 2);

            Assert.Equal(37, runner.PlannedRuns(scenario));
        }

        [Fact]
        public void Calibration_with_a_canceled_token_throws()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock(), TwoScoreStandards());
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            Assert.ThrowsAny<OperationCanceledException>(() => runner.Run(SmallCalibration(), cancellationToken: cts.Token));
        }

        [Fact]
        public void A_reference_vs_mob_combat_scenario_is_graded_on_the_hunting_ladder()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock(), catalog: CatalogWithShop());
            var scenario = new ScenarioDefinition(
                ScenarioKind.Combat, "ref-vs-prey", Seed: 1234, Iterations: 100, MaxTicksPerRun: 100,
                new[]
                {
                    new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.ReferenceBuild, "melee-only", Tier: 0, Band: 1) }),
                    new ScenarioSide(new[] { new CombatantSpec(CombatantSourceKind.MobTemplate, "melee-only", MobBlueprintId: "mob.test.prey") }),
                });

            var report = runner.Run(scenario);

            var verdict = Assert.Single(report.Verdicts);
            Assert.Equal("huntingLadder", verdict.Name);
            var grade = verdict.Grade!;
            Assert.Equal(new PowerBand(0, 1), grade.ReferenceCell);
            Assert.Equal(new PowerBand(0, 1), grade.MobCell);
            Assert.Equal(0, grade.Offset);
            Assert.Equal(report.SideAWinRate, grade.WinRate);
            Assert.Equal((0.75, 0.98), (grade.RungMin!.Value, grade.RungMax!.Value));
            Assert.Equal(grade.WinRate >= 0.75 && grade.WinRate <= 0.98, verdict.Passed);
        }

        // ── Ability fidelity (sim-ability-fidelity) ─────────────────────────────

        private static ScenarioDefinition Duel(params string[] abilitiesOfA) => new(
            ScenarioKind.Combat, "duel", Seed: 1234, Iterations: 200, MaxTicksPerRun: 100,
            new[] { Fighter(abilitiesOfA), Fighter() });

        private static ScenarioSide Fighter(params string[] abilities) => new(new[]
        {
            new CombatantSpec(CombatantSourceKind.Inline, "cooldown-first", Inline: new InlineStatBlock(
                new Dictionary<ScoreId, int> { [ScoreId.Body] = 200, [ScoreId.AttackPower] = 100, [ScoreId.HpMax] = 2000 },
                abilities)),
        });

        [Fact]
        public void The_configured_round_length_moves_ability_fights_only()
        {
            var twoSeconds = SimulationTestFixtures.NewRunner(new FakeClock(), heartbeatMs: 2000);
            var oneSecond = SimulationTestFixtures.NewRunner(new FakeClock(), heartbeatMs: 1000);

            AssertReportsEquivalent(twoSeconds.Run(Duel()), oneSecond.Run(Duel()));
            Assert.NotEqual(twoSeconds.Run(Duel("kick")).SideADamageDealt, oneSecond.Run(Duel("kick")).SideADamageDealt);
        }

        [Fact]
        public void A_fighter_with_empower_wins_more_than_without_it()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock());

            Assert.True(runner.Run(Duel("empower")).SideAWins > runner.Run(Duel()).SideAWins);
        }

        private sealed class RecordingCombatantFactory : ISimCombatantFactory
        {
            private readonly ISimCombatantFactory _inner;
            public List<IReadOnlyList<string>> Kits { get; } = new();

            public RecordingCombatantFactory(ISimCombatantFactory inner) => _inner = inner;

            public ResolvedCombatant Resolve(CombatantSpec spec)
            {
                var resolved = _inner.Resolve(spec);
                Kits.Add(resolved.AbilityKit);
                return resolved;
            }

            public uint Materialize(SandboxWorld world, ResolvedCombatant resolved) => _inner.Materialize(world, resolved);
        }

        [Fact]
        public void Calibration_gives_the_ability_kit_to_every_side_but_the_hunted_mob()
        {
            var standards = TwoScoreStandards() with
            {
                Cells = new[]
                {
                    new BalanceStandard(0, 1, new ReferenceBuildDefinition(
                        new Dictionary<ScoreId, int> { [ScoreId.Body] = 200, [ScoreId.HpMax] = 2000 },
                        new List<string> { "kick" }), null),
                },
            };
            RecordingCombatantFactory? recorder = null;
            var runner = SimulationTestFixtures.NewRunner(
                new FakeClock(), standards, CatalogWithShop(),
                wrapCombatantFactory: inner => recorder = new RecordingCombatantFactory(inner));
            var scenario = SmallCalibration(items: "item.test.sword");

            runner.Run(scenario);

            var plan = CalibrationPlanner.Plan(
                scenario, new BalanceStandardsRegistry(standards),
                SimulationTestFixtures.ItemSource(CatalogWithShop(), new BalanceStandardsRegistry(standards)).Find);
            Assert.Contains(plan, m => m.Kind == CalibrationMatchupKind.OffsetGrid);
            // Sides are resolved challenger then opponent, in plan order.
            Assert.Equal(
                plan.SelectMany(m => new[] { "kick", m.Kind == CalibrationMatchupKind.OffsetGrid ? "" : "kick" }),
                recorder!.Kits.Select(kit => string.Join(",", kit)));
        }

        [Fact]
        public void A_non_positive_interval_fails_a_combat_run_and_nothing_else()
        {
            var runner = SimulationTestFixtures.NewRunner(new FakeClock(), heartbeatMs: 0);
            var progression = SimulationTestFixtures.ProgressionScenario(
                "no-heartbeat", seed: 7, iterations: 5, maxKillsPerRun: 200,
                targetTrack: ScoreId.Body, targetImprovements: 1,
                subjectTier: 2, subjectBand: 2, victimTier: 2, victimBand: 2);

            Assert.NotNull(runner.Run(progression).ProgressionRate);
            var failure = Assert.Throws<OptionsValidationException>(() => runner.Run(Duel()));
            Assert.Contains("Heartbeat:IntervalMs", failure.Message);
        }
    }
}
