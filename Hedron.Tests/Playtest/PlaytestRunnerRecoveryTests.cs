using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;
using Xunit.Abstractions;

namespace Hedron.Tests.Playtest
{
    /// <summary>P4, P7–P9 — recovery through the runner: the spans, the deaths and the findings.</summary>
    public sealed class PlaytestRunnerRecoveryTests : IDisposable
    {
        private readonly PlaytestFixtureContent _fixture = new();
        private readonly ITestOutputHelper _log;

        public PlaytestRunnerRecoveryTests(ITestOutputHelper log) => _log = log;

        public void Dispose() => _fixture.Dispose();

        private PlaytestRunOptions Options() => new(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration());

        private static PlaytestScenario Scenario(int maxTicks, params BotSpec[] bots) =>
            new(1, "recovery", null, null, 1, maxTicks, Array.Empty<AcceptanceCriterion>(), Array.Empty<string>(), bots)
            {
                StuckWindow = 40,
            };

        private static WalkerStep To(string line, string room) => new(line, new StepExpectation(StepExpectationKind.MovedTo, room));

        private static WalkerPhase Phase(WalkerPhaseKind kind, int maxTicks) =>
            new(kind, Array.Empty<WalkerStep>(), null, null, null, 0, null, false, 0, maxTicks);

        [Fact]
        public async Task A_hunter_that_dies_walks_back_by_its_own_route_and_resumes_without_a_stuck_event()
        {
            var walk = Phase(WalkerPhaseKind.Walk, 20) with
            {
                Steps = new[] { To("east", PlaytestFixtureContent.YardRoomId), To("east", PlaytestFixtureContent.PitRoomId) },
            };
            var hunt = Phase(WalkerPhaseKind.Hunt, 150) with { Tier = 0, Band = 3, Target = PlaytestFixtureContent.BruteId, Kills = 1 };
            var bot = new BotSpec("Bota", AcceptanceWalkerPolicy.Id, new WalkerPlan(new[] { walk, hunt })) { RecoverFromDeath = true };
            var scenario = Scenario(3000, bot);

            var report = await PlaytestRunnerTests.Runner().RunAsync(
                scenario, PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario), Options());

            var run = report.Bots.Single();
            foreach (var p in run.Phases)
                _log.WriteLine($"{p.Kind} {p.Index} visit {p.Visit} T{p.Tier}B{p.Band} ticks {p.StartTick}-{p.EndTick} {p.Outcome}");

            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            Assert.Empty(run.StuckEvents);

            var recover = run.Phases.First(p => p.Kind == WalkerPhaseKind.Recover);
            Assert.Equal((2, 0, (int?)null, (int?)null, PhaseOutcome.Achieved), (recover.Index, recover.Visit, recover.Tier, recover.Band, recover.Outcome));

            var hunts = run.Phases.Where(p => p.Kind == WalkerPhaseKind.Hunt).ToList();
            Assert.True(hunts.Count >= 2);
            Assert.All(hunts, p => Assert.Equal((1, 0), (p.Index, p.Visit)));
            Assert.Equal(PhaseOutcome.Interrupted, hunts[0].Outcome);
            Assert.NotEqual(PhaseOutcome.Interrupted, hunts[^1].Outcome); // the resumed span keeps its own end

            // Its own route back, then the probe again.
            var afterRecovery = run.ActionLog.Where(a => a.Tick >= recover.StartTick).Select(a => $"{a.Verb} {a.Args}".Trim()).ToList();
            Assert.Equal(new[] { "east", "east" }, afterRecovery.SkipWhile(a => a != "east").TakeWhile(a => a == "east"));
            Assert.Contains(afterRecovery, a => a.StartsWith("consider", StringComparison.Ordinal));

            var band = run.Bands.Single(b => b.Band == 3);
            Assert.True(band.Metrics.Single(m => m.Id == "deaths").Value >= 1);
            Assert.True(band.Metrics.Single(m => m.Id == "losses").Value >= 1);
        }

        // ── the runner's handling of an interrupted span, with a scripted policy ──

        private sealed class StubPolicy : IBotPolicy
        {
            private readonly Func<int, (PolicyPhase Phase, BotDecision Decision, PhaseEnd[] Ends)> _script;

            public StubPolicy(Func<int, (PolicyPhase, BotDecision, PhaseEnd[])> script) => _script = script;

            public string PolicyId => "stub";

            public IBotPolicyRun Start(BotPolicyContext context) => new Run(_script);

            private sealed class Run : IBotPolicyRun
            {
                private readonly Func<int, (PolicyPhase Phase, BotDecision Decision, PhaseEnd[] Ends)> _script;
                private PhaseEnd[] _ended = Array.Empty<PhaseEnd>();
                private int _step;

                public Run(Func<int, (PolicyPhase, BotDecision, PhaseEnd[])> script) => _script = script;

                public PolicyPhase CurrentPhase { get; private set; } = PolicyPhase.None;

                public BotDecision Next(IReadOnlyList<Observation> observations)
                {
                    var (phase, decision, ends) = _script(_step++);
                    CurrentPhase = phase;
                    _ended = ends;
                    return decision;
                }

                public IReadOnlyList<PhaseEnd> TakeEndedPhases()
                {
                    var taken = _ended;
                    _ended = Array.Empty<PhaseEnd>();
                    return taken;
                }

                public void EndCurrentPhase(PhaseOutcome outcome) { }
            }
        }

        private async Task<PlaytestRunResult> RunStub(Func<int, (PolicyPhase, BotDecision, PhaseEnd[])> script)
        {
            var walk = Phase(WalkerPhaseKind.Walk, 20) with { Steps = new[] { new WalkerStep("look", StepExpectation.Succeeded) } };
            var scenario = Scenario(20, new BotSpec("Bota", "stub", new WalkerPlan(new[] { walk })));
            var runner = new PlaytestRunner(
                new PlaytestWorldFactory(new Hedron.Server.Playtest.PlaytestEngineComposer()),
                new IBotPolicy[] { new StubPolicy(script) },
                new PlaytestMetricsSystem(),
                new PlaytestGrader(),
                new PlaytestReportBuilder(),
                new PlaytestStuckDetector(),
                new PlaytestFindingsBuilder());
            return await runner.RunWithFindingsAsync(scenario, new[] { PlaytestFixtureContent.YardRoomId }, Options());
        }

        private static readonly PolicyPhase Leaf = new(0, WalkerPhaseKind.Walk, null, null);
        private static readonly PolicyPhase Recovering = new(1, WalkerPhaseKind.Recover, null, null);
        private static readonly PhaseEnd[] NoEnds = Array.Empty<PhaseEnd>();

        [Fact]
        public async Task A_phase_that_ends_on_resuming_without_a_command_reports_that_end_and_its_findings()
        {
            var result = await RunStub(step => step switch
            {
                0 => (Leaf, new BotDecision.Command("look"), NoEnds),
                1 => (Recovering, new BotDecision.Command("north", new StepExpectation(StepExpectationKind.MovedTo, PlaytestFixtureContent.YardRoomId)),
                    new[] { new PhaseEnd(0, 0, PhaseOutcome.Interrupted) }),
                _ => (PolicyPhase.None, BotDecision.Finished,
                    new[] { new PhaseEnd(1, 0, PhaseOutcome.BudgetExhausted), new PhaseEnd(0, 0, PhaseOutcome.BudgetExhausted) }),
            });

            var phases = result.Report.Bots.Single().Phases;
            Assert.Equal(PhaseOutcome.BudgetExhausted, phases.Single(p => p.Kind == WalkerPhaseKind.Walk).Outcome);
            var findings = result.Findings.Findings;
            Assert.Contains(findings, f => f.Category == FindingCategories.BudgetExhausted && f.Phase?.Kind == WalkerPhaseKind.Walk);
            var unmet = Assert.Single(findings, f => f.Category == FindingCategories.ExpectationUnmet);
            Assert.Equal((1, WalkerPhaseKind.Recover), (unmet.Phase!.Index, unmet.Phase.Kind));
        }

        [Fact]
        public async Task A_recovery_that_issued_nothing_leaves_the_running_span_uninterrupted()
        {
            var result = await RunStub(step => step switch
            {
                0 => (Leaf, new BotDecision.Command("look"), NoEnds),
                1 => (Leaf, new BotDecision.Command("look"), new[] { new PhaseEnd(0, 0, PhaseOutcome.Interrupted) }),
                _ => (PolicyPhase.None, BotDecision.Finished, NoEnds),
            });

            Assert.Equal(PhaseOutcome.Unfinished, result.Report.Bots.Single().Phases.Single().Outcome);
        }
    }
}
