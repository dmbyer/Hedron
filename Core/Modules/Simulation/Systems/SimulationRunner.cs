using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hedron.Core.Systems.Statistics;
using Hedron.Core.Modules.Abilities;
using Hedron.Core.Modules.BalanceInspection.Standards;
using Hedron.Core.Modules.Progression;
using Hedron.Core.Modules.Time;
using Hedron.Core.Systems;
using Microsoft.Extensions.Options;

namespace Hedron.Core.Modules.Simulation.Systems
{
    /// <summary>
    /// Precondition: <paramref name="scenario"/> already passed <see cref="ISimScenarioStore.Validate"/>
    /// (the run-mode/caller's job, per the Main flow) — this type does not re-validate structure.
    /// </summary>
    public sealed class SimulationRunner : ISimulationRunner
    {
        private readonly ISimCombatantFactory _combatantFactory;
        private readonly ISandboxWorldFactory _sandboxWorldFactory;
        private readonly IEnumerable<ISimCombatantPolicy> _policies;
        private readonly ISimOutcomeEvaluator _outcomeEvaluator;
        private readonly IBalanceStandardsRegistry _standardsRegistry;
        private readonly ICalibrationItemSource _calibrationItems;
        private readonly IClock _clock;
        private readonly IOptions<HeartbeatOptions> _heartbeat;
        private readonly IAbilityRegistry _abilityRegistry;

        public SimulationRunner(
            ISimCombatantFactory combatantFactory,
            ISandboxWorldFactory sandboxWorldFactory,
            IEnumerable<ISimCombatantPolicy> policies,
            ISimOutcomeEvaluator outcomeEvaluator,
            IBalanceStandardsRegistry standardsRegistry,
            ICalibrationItemSource calibrationItems,
            IClock clock,
            IOptions<HeartbeatOptions> heartbeat,
            IAbilityRegistry abilityRegistry)
        {
            _combatantFactory = combatantFactory;
            _sandboxWorldFactory = sandboxWorldFactory;
            _policies = policies;
            _outcomeEvaluator = outcomeEvaluator;
            _standardsRegistry = standardsRegistry;
            _calibrationItems = calibrationItems;
            _clock = clock;
            // .Value is read per combat batch, not here: an invalid interval must fail that run,
            // not the resolution of the runner (and never a progression run).
            _heartbeat = heartbeat;
            _abilityRegistry = abilityRegistry;
        }

        public SimulationReport Run(
            ScenarioDefinition scenario,
            int? maxParallelism = null,
            CancellationToken cancellationToken = default,
            Action? onRunCompleted = null) => scenario.Kind switch
        {
            ScenarioKind.Combat => RunCombat(scenario, maxParallelism, cancellationToken, onRunCompleted),
            ScenarioKind.ProgressionRate => RunProgressionRate(scenario, maxParallelism, cancellationToken, onRunCompleted),
            ScenarioKind.Calibration => RunCalibration(scenario, maxParallelism, cancellationToken, onRunCompleted),
            _ => throw new NotSupportedException($"scenario kind '{scenario.Kind}' has no executor."),
        };

        public int PlannedRuns(ScenarioDefinition scenario) => scenario.Kind switch
        {
            ScenarioKind.Calibration => CalibrationPlanner.Count(scenario, _standardsRegistry) * scenario.Iterations,
            _ => scenario.Iterations,
        };

        private SimulationReport RunCombat(
            ScenarioDefinition scenario,
            int? maxParallelism,
            CancellationToken cancellationToken,
            Action? onRunCompleted)
        {
            var sideASpec = scenario.Sides[0].Combatants[0];
            var sideBSpec = scenario.Sides[1].Combatants[0];

            // Pre-resolution — once per scenario, never per run (the hot path does no file/registry I/O).
            var resolvedA = _combatantFactory.Resolve(sideASpec);
            var resolvedB = _combatantFactory.Resolve(sideBSpec);

            var runRecords = RunBatch(
                resolvedA, resolvedB, PolicyById(sideASpec.PolicyId), PolicyById(sideBSpec.PolicyId),
                scenario.Seed, scenario.Iterations, scenario.MaxTicksPerRun, maxParallelism, cancellationToken, onRunCompleted);

            return ReduceCombat(scenario, resolvedA, resolvedB, runRecords);
        }

        private ISimCombatantPolicy PolicyById(string policyId)
        {
            foreach (var policy in _policies)
            {
                if (policy.PolicyId == policyId)
                    return policy;
            }
            throw new InvalidOperationException($"unknown policy id '{policyId}' (should have failed ISimScenarioStore.Validate).");
        }

        /// <summary>
        /// One 1v1 combat batch: <paramref name="iterations"/> runs on isolated sandbox worlds, run
        /// <c>i</c> seeded by <c>DeriveRunSeed(seed, i)</c>, records in an index-keyed array so the
        /// caller's reduce is independent of scheduling. Shared by the Combat and Calibration legs.
        /// </summary>
        private RunRecord[] RunBatch(
            ResolvedCombatant resolvedA,
            ResolvedCombatant resolvedB,
            ISimCombatantPolicy policyA,
            ISimCombatantPolicy policyB,
            int seed,
            int iterations,
            int maxTicksPerRun,
            int? maxParallelism,
            CancellationToken cancellationToken,
            Action? onRunCompleted)
        {
            // Runs land in an array slot keyed by run index — the reduce is index-ordered,
            // so the report is independent of scheduling under parallelism.
            var runRecords = new RunRecord[iterations];
            // Read once, outside the loop, so a validation failure surfaces unwrapped.
            var roundLength = _heartbeat.Value.Interval;
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = maxParallelism ?? Environment.ProcessorCount,
                CancellationToken = cancellationToken,
            };

            Parallel.For(0, iterations, parallelOptions, i =>
            {
                var runSeed = SimSeeds.DeriveRunSeed(seed, i);
                var random = new SeededRandom(runSeed);
                var world = _sandboxWorldFactory.Create(random);

                var entityA = _combatantFactory.Materialize(world, resolvedA);
                var entityB = _combatantFactory.Materialize(world, resolvedB);

                var executor = new CombatScenarioExecutor(roundLength, _abilityRegistry);
                runRecords[i] = executor.ExecuteRun(world, entityA, entityB, policyA, policyB, maxTicksPerRun, i);
                onRunCompleted?.Invoke();
            });

            return runRecords;
        }

        /// <summary>
        /// The Calibration leg (balance-calibration): plan the inline matchups from the anchor's
        /// resolved reference, run each as a combat batch on the <b>scenario seed</b> (common random
        /// numbers across matchups), and analyze the counts into one <see cref="CalibrationResult"/>.
        /// Every matchup is pre-resolved before any run executes (no I/O on the hot path).
        /// </summary>
        private SimulationReport RunCalibration(
            ScenarioDefinition scenario,
            int? maxParallelism,
            CancellationToken cancellationToken,
            Action? onRunCompleted)
        {
            var anchorSpec = scenario.Sides[0].Combatants[0];
            var anchor = CalibrationPlanner.Anchor(scenario);
            var abilityKit = _standardsRegistry.Get(anchor).ReferenceBuild.AbilityKit;
            var policy = PolicyById(anchorSpec.PolicyId);

            var plan = CalibrationPlanner.Plan(scenario, _standardsRegistry, _calibrationItems.Find);
            var resolved = plan
                .Select(m => (
                    A: ResolveInline(m.Challenger, m.ChallengerTier, abilityKit, anchorSpec.PolicyId),
                    B: ResolveInline(
                        m.Opponent, m.OpponentTier, m.OpponentIsMob ? Array.Empty<string>() : abilityKit, anchorSpec.PolicyId)))
                .ToList();

            var counts = new List<BatchCounts>(plan.Count);
            foreach (var (a, b) in resolved)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var records = RunBatch(
                    a, b, policy, policy, scenario.Seed, scenario.Iterations, scenario.MaxTicksPerRun,
                    maxParallelism, cancellationToken, onRunCompleted);
                counts.Add(new BatchCounts(
                    records.Count(r => r.WinnerSide == 0),
                    records.Count(r => r.WinnerSide == 1),
                    records.Count(r => r.WinnerSide is null)));
            }

            var result = CalibrationAnalysis.Analyze(
                scenario, plan, counts, _standardsRegistry.Tunables, _standardsRegistry.HuntingLadder,
                _standardsRegistry.OverriddenCells, _standardsRegistry.GearBudget.TotalUnits);

            var empty = DistributionStats.From(Array.Empty<int>());
            return new SimulationReport(
                SchemaVersion: 1,
                Scenario: scenario,
                GeneratedAt: _clock.UtcNow,
                SideAWins: 0,
                SideBWins: 0,
                Draws: 0,
                SideAWinRate: 0.0,
                SideBWinRate: 0.0,
                TicksToKill: empty,
                SideADamageDealt: empty,
                SideBDamageDealt: empty,
                Verdicts: Array.Empty<SimVerdict>(),
                Calibration: result);
        }

        private ResolvedCombatant ResolveInline(
            IReadOnlyDictionary<Stats.ScoreId, int> scores, int tier, IReadOnlyList<string> abilityKit, string policyId) =>
            _combatantFactory.Resolve(new CombatantSpec(
                CombatantSourceKind.Inline, policyId, Tier: tier,
                Inline: new InlineStatBlock(scores, abilityKit)));

        private SimulationReport ReduceCombat(
            ScenarioDefinition scenario, ResolvedCombatant resolvedA, ResolvedCombatant resolvedB, RunRecord[] runRecords)
        {
            var sideAWins = 0;
            var sideBWins = 0;
            var draws = 0;
            var ticks = new List<int>(runRecords.Length);
            var damageA = new List<int>(runRecords.Length);
            var damageB = new List<int>(runRecords.Length);

            foreach (var record in runRecords)
            {
                if (record.WinnerSide == 0) sideAWins++;
                else if (record.WinnerSide == 1) sideBWins++;
                else draws++;

                ticks.Add(record.Ticks);
                damageA.Add(record.SideADamageDealt);
                damageB.Add(record.SideBDamageDealt);
            }

            var decisive = sideAWins + sideBWins;
            var sideAWinRate = decisive > 0 ? (double)sideAWins / decisive : 0.0;
            var sideBWinRate = decisive > 0 ? (double)sideBWins / decisive : 0.0;

            var verdicts = _outcomeEvaluator.Evaluate(resolvedA, resolvedB, sideAWins, sideBWins, draws);

            return new SimulationReport(
                SchemaVersion: 1,
                Scenario: scenario,
                GeneratedAt: _clock.UtcNow,
                SideAWins: sideAWins,
                SideBWins: sideBWins,
                Draws: draws,
                SideAWinRate: sideAWinRate,
                SideBWinRate: sideBWinRate,
                TicksToKill: DistributionStats.From(ticks),
                SideADamageDealt: DistributionStats.From(damageA),
                SideBDamageDealt: DistributionStats.From(damageB),
                Verdicts: verdicts);
        }

        private SimulationReport RunProgressionRate(
            ScenarioDefinition scenario,
            int? maxParallelism,
            CancellationToken cancellationToken,
            Action? onRunCompleted)
        {
            var settings = scenario.Progression
                ?? throw new InvalidOperationException("progressionRate scenario has no 'progression' section (should have failed ISimScenarioStore.Validate).");

            var subjectSpec = scenario.Sides[0].Combatants[0];
            var victimSpec = scenario.Sides[1].Combatants[0];

            // Pre-resolution — once per scenario, never per run (the hot path does no file/registry I/O).
            var resolvedSubject = _combatantFactory.Resolve(subjectSpec);
            var resolvedVictim = _combatantFactory.Resolve(victimSpec);

            var runRecords = new ProgressionRunRecord[scenario.Iterations];
            var parallelOptions = new ParallelOptions
            {
                MaxDegreeOfParallelism = maxParallelism ?? Environment.ProcessorCount,
                CancellationToken = cancellationToken,
            };

            Parallel.For(0, scenario.Iterations, parallelOptions, i =>
            {
                var runSeed = SimSeeds.DeriveRunSeed(scenario.Seed, i);
                var random = new SeededRandom(runSeed);
                var world = _sandboxWorldFactory.Create(random);

                var subjectId = _combatantFactory.Materialize(world, resolvedSubject);
                var victimId = _combatantFactory.Materialize(world, resolvedVictim);

                var executor = new ProgressionScenarioExecutor();
                runRecords[i] = executor.ExecuteRun(world, subjectId, victimId, settings, i);
                onRunCompleted?.Invoke();
            });

            return ReduceProgression(scenario, settings, runRecords);
        }

        private SimulationReport ReduceProgression(
            ScenarioDefinition scenario, ProgressionSettings settings, ProgressionRunRecord[] runRecords)
        {
            var reached = runRecords.Where(r => r.ReachedTarget).ToList();

            var killsToTarget = DistributionStats.From(reached.Select(r => r.Kills).ToList());

            // Per milestone index, average over whichever runs actually reached that milestone —
            // early milestones have more data than the final one (fewer runs make it that far).
            var meanMilestoneKills = new List<double>(settings.TargetImprovements);
            for (var m = 0; m < settings.TargetImprovements; m++)
            {
                var atMilestone = runRecords.Where(r => r.MilestoneKills.Count > m).Select(r => (double)r.MilestoneKills[m]).ToList();
                meanMilestoneKills.Add(atMilestone.Count > 0 ? atMilestone.Average() : 0.0);
            }

            var trackResults = ProgressionConstants.CombatTracks.Select(track => new ProgressionTrackResult(
                track,
                DistributionStats.From(runRecords.Select(r => r.FinalXp[track]).ToList()),
                DistributionStats.From(runRecords.Select(r => r.FinalImprovements[track]).ToList()))).ToList();

            DistributionStats? ticksToTarget = settings.TicksPerKill is { } ticksPerKill
                ? DistributionStats.From(reached.Select(r => (int)Math.Round(r.Kills * ticksPerKill, MidpointRounding.AwayFromZero)).ToList())
                : null;

            var progressionResult = new ProgressionRateResult(
                settings.TargetTrack,
                settings.TargetImprovements,
                reached.Count,
                killsToTarget,
                meanMilestoneKills,
                trackResults,
                settings.TicksPerKill,
                ticksToTarget);

            var verdicts = _outcomeEvaluator.EvaluateProgressionRate(reached.Count, runRecords.Length);
            var empty = DistributionStats.From(Array.Empty<int>());

            return new SimulationReport(
                SchemaVersion: 1,
                Scenario: scenario,
                GeneratedAt: _clock.UtcNow,
                SideAWins: 0,
                SideBWins: 0,
                Draws: 0,
                SideAWinRate: 0.0,
                SideBWinRate: 0.0,
                TicksToKill: empty,
                SideADamageDealt: empty,
                SideBDamageDealt: empty,
                Verdicts: verdicts,
                ProgressionRate: progressionResult);
        }
    }
}
