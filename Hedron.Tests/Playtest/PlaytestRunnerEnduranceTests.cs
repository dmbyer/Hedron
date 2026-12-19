using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Hedron.Core.Modules.Playtest;
using Hedron.Core.Modules.Playtest.Policies;
using Hedron.Core.Modules.Playtest.Systems;
using Xunit;

namespace Hedron.Tests.Playtest
{
    /// <summary>
    /// WP1 + WP2 over the fixture world — Tier 3: the rest phase, <c>repeat</c> spans and goals, stuck detection
    /// (step order, spawn-refill exemption, the next phase starting), the schema-2 report, the content probe through
    /// <c>repeat</c> children, and the names-only policy context.
    /// </summary>
    public sealed class PlaytestRunnerEnduranceTests : IDisposable
    {
        private readonly PlaytestFixtureContent _fixture = new();
        private readonly string _temp = Path.Combine(Path.GetTempPath(), "hedron-pt-endurance-" + Guid.NewGuid().ToString("N"));

        public PlaytestRunnerEnduranceTests() => Directory.CreateDirectory(_temp);

        public void Dispose()
        {
            _fixture.Dispose();
            try { Directory.Delete(_temp, recursive: true); } catch (IOException) { }
        }

        private static string Scenario(string plan, int stuckWindow = 90, int maxTicks = 600, string criteria = "[A8]") => $"""
            schemaVersion: 1
            name: endurance
            seed: 1
            maxTicks: {maxTicks}
            stuckWindow: {stuckWindow}
            criteria: {criteria}
            bots:
              - name: Bota
                policy: acceptanceWalker
                plan:
            {Indent(plan, 6)}
            """;

        private static string Indent(string text, int spaces) =>
            string.Join("\n", text.Replace("\r\n", "\n").Split('\n').Select(l => new string(' ', spaces) + l));

        private PlaytestScenario Load(string yaml)
        {
            var path = Path.Combine(_temp, "scenario.yaml");
            File.WriteAllText(path, yaml);
            return PlaytestRunnerTests.Store().Load(path);
        }

        private Task<PlaytestReport> Run(string yaml, PlaytestRunner? runner = null)
        {
            var scenario = Load(yaml);
            return (runner ?? PlaytestRunnerTests.Runner()).RunAsync(
                scenario,
                PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration()));
        }

        private static PlaytestBotReport Bot(PlaytestReport report) => report.Bots.Single();

        private static PlaytestVerdict Verdict(PlaytestReport report, string name) => report.Verdicts.Single(v => v.Name == name);

        // ── P1–P3: a rest phase in a real world ────────────────────────────────

        [Fact]
        public async Task A_rest_phase_after_a_fight_types_rest_and_stand_and_ends_achieved()
        {
            var report = await Run(Scenario("""
                - phase: onboard
                  steps:
                    - { do: look }
                    - { do: east, expect: { movedTo: room.fx.yard } }
                - { phase: hunt, tier: 0, band: 1, target: mob.fx.wolf, kills: 1, maxTicks: 600 }
                - { phase: rest, maxTicks: 400 }
                - { phase: wait, ticks: 1 }
                """, maxTicks: 1500));

            var bot = Bot(report);
            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
            var rest = bot.Phases.Single(p => p.Kind == WalkerPhaseKind.Rest);
            Assert.Equal(PhaseOutcome.Achieved, rest.Outcome);
            var verbs = bot.ActionLog.Select(a => a.Verb).ToList();
            Assert.Contains("rest", verbs);
            Assert.Contains("stand", verbs);
            Assert.True(verbs.IndexOf("rest") < verbs.IndexOf("stand"));
            Assert.Empty(bot.StuckEvents);
            Assert.True(Verdict(report, "A8").Passed);
        }

        // ── P4 / P6: repeat spans and an unreachable goal ──────────────────────

        [Fact]
        public async Task A_repeat_of_one_child_yields_one_span_per_visit_and_an_unreachable_goal_exhausts_the_container()
        {
            var report = await Run(Scenario("""
                - phase: repeat
                  untilCoin: 1000000
                  maxTicks: 12
                  phases:
                    - { phase: walk, steps: [ { do: look } ] }
                """));

            var phases = Bot(report).Phases;
            var container = phases.Single(p => p.Kind == WalkerPhaseKind.Repeat);
            Assert.Equal((0, 0, PhaseOutcome.BudgetExhausted), (container.Index, container.Visit, container.Outcome));

            var visits = phases.Where(p => p.Kind == WalkerPhaseKind.Walk).ToList();
            Assert.True(visits.Count >= 3, $"expected several visits, got {visits.Count}");
            Assert.All(visits, v => Assert.Equal(1, v.Index));
            Assert.Equal(Enumerable.Range(0, visits.Count), visits.Select(v => v.Visit));
            Assert.All(visits, v => Assert.Equal(PhaseOutcome.Achieved, v.Outcome));

            // The container encloses its leaves: it runs from the first decision to the last.
            Assert.True(container.StartTick <= visits[0].StartTick);
            Assert.True(container.EndTick >= visits[^1].EndTick);
            Assert.Equal(PlaytestRunStatus.Completed, report.Status);
        }

        // ── P14–P17 (WP3): the same runs, as findings ──────────────────────────

        private Task<PlaytestRunResult> RunWithFindings(string yaml)
        {
            var scenario = Load(yaml);
            return PlaytestRunnerTests.Runner().RunWithFindingsAsync(
                scenario,
                PlaytestRunnerTests.Store().ReferencedBlueprintIds(scenario),
                new PlaytestRunOptions(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration(), ScenarioDisplayPath: "scenario.yaml"));
        }

        [Fact]
        public async Task An_unreachable_repeat_goal_becomes_a_budgetExhausted_finding_at_the_repeats_index_keyed_on_its_goal()
        {
            var result = await RunWithFindings(Scenario("""
                - phase: repeat
                  untilCoin: 1000000
                  maxTicks: 12
                  phases:
                    - { phase: walk, steps: [ { do: look } ] }
                """));

            var finding = result.Findings.Findings.Single(f => f.Category == FindingCategories.BudgetExhausted);
            Assert.Equal("budgetExhausted:Bota:p0:untilCoin", finding.Id);
            Assert.Equal(new PlaytestFindingPhase(0, WalkerPhaseKind.Repeat), finding.Phase);
        }

        [Fact]
        public async Task A_stalled_walk_becomes_a_stuck_finding_and_the_findings_equal_those_built_from_the_same_report()
        {
            var result = await RunWithFindings(Scenario("""
                - phase: walk
                  steps: [ { do: look }, { do: look }, { do: look }, { do: look }, { do: look }, { do: look } ]
                - { phase: wait, ticks: 2 }
                """, stuckWindow: 3));

            var stuck = result.Findings.Findings.Single(f => f.Category == FindingCategories.Stuck);
            Assert.Equal("stuck", stuck.Category);
            Assert.StartsWith("stuck:Bota:p0:", stuck.Id);
            Assert.Equal(result.Report.Bots.Single().StuckEvents.Single().Tick, stuck.Tick);
            Assert.Contains("--seed 1", stuck.Replay);
            Assert.StartsWith("dotnet run --project Server -- playtest --scenario scenario.yaml", stuck.Replay);
        }

        [Fact]
        public async Task RunWithFindings_returns_the_same_report_RunAsync_does()
        {
            var yaml = Scenario("""
                - phase: onboard
                  steps: [ { do: look } ]
                """);

            var withFindings = await RunWithFindings(yaml);
            var plain = await Run(yaml);

            Assert.Equal(PlaytestReportJson.Serialize(plain), PlaytestReportJson.Serialize(withFindings.Report));
        }

        // ── P10–P12: stuck detection through the runner ────────────────────────

        [Fact]
        public async Task A_stalled_walk_records_one_stuck_event_ends_the_phase_and_the_next_one_starts()
        {
            var report = await Run(Scenario("""
                - phase: walk
                  steps: [ { do: look }, { do: look }, { do: look }, { do: look }, { do: look }, { do: look } ]
                - { phase: wait, ticks: 2 }
                """, stuckWindow: 3));

            var bot = Bot(report);
            var stuck = Assert.Single(bot.StuckEvents);
            Assert.Equal((3L, 0, WalkerPhaseKind.Walk, 0L), (stuck.Tick, stuck.Phase, stuck.PhaseKind, stuck.LastProgressTick));
            Assert.Equal("room.fx.start", stuck.Room); // a room blueprint id, never an entity id
            Assert.Equal(new[] { "look", "look", "look" }, stuck.LastCommands.Select(c => c.Verb));

            var walk = bot.Phases.Single(p => p.Kind == WalkerPhaseKind.Walk);
            Assert.Equal((PhaseOutcome.Stuck, 1L, 3L), (walk.Outcome, walk.StartTick, walk.EndTick));
            var wait = bot.Phases.Single(p => p.Kind == WalkerPhaseKind.Wait);
            Assert.Equal((4L, PhaseOutcome.Achieved), (wait.StartTick, wait.Outcome)); // starts on the next decision

            Assert.Equal(1, bot.Metrics.Single(m => m.Id == "stuckEvents").Value);
            var a8 = Verdict(report, "A8");
            Assert.False(a8.Passed);
            Assert.Contains("tick 3", a8.Reason);
        }

        [Fact]
        public async Task Progress_stamped_at_the_tick_the_window_would_expire_prevents_the_verdict()
        {
            // Window 3 from entry at tick 0: a bare `look` at tick 3 is stuck; a `get pebble` at tick 3 is progress
            // stamped the same tick, and the verdict for tick 3 must see it (step order, P11).
            var withProgress = await Run(Scenario("""
                - phase: walk
                  steps: [ { do: look }, { do: look }, { do: get pebble }, { do: look } ]
                """, stuckWindow: 3));
            var without = await Run(Scenario("""
                - phase: walk
                  steps: [ { do: look }, { do: look }, { do: look }, { do: look } ]
                """, stuckWindow: 3));

            Assert.Empty(Bot(withProgress).StuckEvents);
            Assert.Equal(3L, Assert.Single(Bot(without).StuckEvents).Tick);
        }

        [Fact]
        public async Task A_hunt_whose_target_slot_is_refilling_is_waiting_and_a_room_with_no_rule_for_it_is_stuck()
        {
            // Only the rat in the yard, with a respawn far longer than the window: once it is dead the hunt waits on the refill.
            File.WriteAllText(Path.Combine(_fixture.Directory, "rooms", "room.fx.yard.yaml"), """
                schemaVersion:
                id: room.fx.yard
                name: Yard
                description: The fixture yard.
                areaId: area.fx
                x: 1
                y: 0
                z: 0
                exits:
                  West: room.fx.start
                  East: room.fx.pit
                spawnRules:
                - id: mob.fx.rat
                  blueprintId: mob.fx.rat
                  count: 1
                  respawnDelaySeconds: 600
                """);

            var refilling = await Run(Scenario("""
                - phase: onboard
                  steps: [ { do: east, expect: { movedTo: room.fx.yard } } ]
                - { phase: hunt, tier: 0, band: 1, target: mob.fx.rat, kills: 2, maxTicks: 150 }
                """, stuckWindow: 40, maxTicks: 400));
            var hunt = Bot(refilling).Phases.Single(p => p.Kind == WalkerPhaseKind.Hunt);
            Assert.Empty(Bot(refilling).StuckEvents);
            Assert.Equal(PhaseOutcome.BudgetExhausted, hunt.Outcome); // it waited out its own budget instead

            // The brute has no rule in the start room: nothing will ever refill, so the bot is stuck.
            var noRule = await Run(Scenario("""
                - { phase: hunt, tier: 0, band: 3, target: mob.fx.brute, kills: 1, maxTicks: 100 }
                """, stuckWindow: 5));
            var stuck = Assert.Single(Bot(noRule).StuckEvents);
            Assert.Equal((WalkerPhaseKind.Hunt, "room.fx.start"), (stuck.PhaseKind, stuck.Room));
        }

        // ── P13: schema 2 ──────────────────────────────────────────────────────

        [Fact]
        public async Task The_report_is_schema_2_with_the_echoed_window_and_names_no_entity_id()
        {
            var report = await Run(Scenario("""
                - phase: walk
                  steps: [ { do: look }, { do: look }, { do: look }, { do: look } ]
                """, stuckWindow: 3));

            Assert.Equal(2, report.SchemaVersion);
            Assert.Equal(3, report.Scenario.StuckWindow);

            var json = PlaytestReportJson.Serialize(report);
            Assert.Contains("\"schemaVersion\": 2", json);
            Assert.Contains("\"stuckEvents\"", json);
            Assert.Contains("\"visit\"", json);
            Assert.Contains("\"outcome\"", json);
            // A room is named by blueprint id; no field in the body carries a bare number in a room slot.
            Assert.DoesNotMatch(new Regex("\"(room|entityId|roomEntityId)\"\\s*:\\s*\\d"), json);
        }

        // ── P7: the content probe walks repeat children and goal items ─────────

        [Fact]
        public async Task A_missing_id_inside_a_repeat_child_and_an_untilAffordable_naming_a_mob_fail_validation()
        {
            var scenario = Load(Scenario("""
                - phase: repeat
                  untilAffordable: mob.fx.rat
                  maxTicks: 20
                  phases:
                    - { phase: hunt, target: mob.does.not.exist, kills: 1 }
                    - { phase: collect, item: item.does.not.exist }
                """));

            var ex = await Assert.ThrowsAsync<PlaytestScenarioContentException>(() =>
                PlaytestRunnerTests.Runner().ValidateAsync(
                    scenario,
                    Array.Empty<string>(), // the runner probes the plan's own ids too
                    new PlaytestRunOptions(_fixture.Directory, BaseConfiguration: PlaytestHarness.BaseConfiguration())));

            Assert.Contains(ex.Misses, m => m.Contains("mob.does.not.exist"));
            Assert.Contains(ex.Misses, m => m.Contains("item.does.not.exist"));
            Assert.Contains(ex.Misses, m => m.Contains("'mob.fx.rat' is a mob, not a item"));
        }

        // ── P7a: policies see names only ───────────────────────────────────────

        [Fact]
        public async Task A_policy_receives_names_only_while_the_runner_still_matches_movedTo_through_its_own_probe()
        {
            var capture = new CapturingPolicy();
            var runner = new PlaytestRunner(
                new PlaytestWorldFactory(new Hedron.Server.Playtest.PlaytestEngineComposer()),
                new IBotPolicy[] { capture },
                new PlaytestMetricsSystem(),
                new PlaytestGrader(),
                new PlaytestReportBuilder(),
                new PlaytestStuckDetector(),
                new PlaytestFindingsBuilder());

            var report = await Run(Scenario("""
                - phase: onboard
                  steps: [ { do: east, expect: { movedTo: room.fx.yard } } ]
                - { phase: hunt, tier: 0, band: 1, target: mob.fx.rat, kills: 1, maxTicks: 100 }
                """, criteria: "[A1]"), runner);

            var context = Assert.IsType<BotPolicyContext>(capture.Context);
            var rat = context.Resolved["mob.fx.rat"];
            Assert.Equal((DefinitionKind.Mob, "a training rat", "rat", 0, 1), (rat.Kind, rat.Name, rat.Keyword, rat.Tier, rat.Band));
            Assert.DoesNotContain(typeof(PolicyDefinition).GetProperties(), p => p.PropertyType == typeof(uint) || p.PropertyType == typeof(uint?));
            Assert.Equal(DefinitionKind.Room, context.Resolved[PlaytestFixtureContent.YardRoomId].Kind);
            Assert.True(Verdict(report, "A1").Passed, Verdict(report, "A1").Reason); // matched through DefinitionProbe.RoomEntityId
        }

        private sealed class CapturingPolicy : IBotPolicy
        {
            private readonly AcceptanceWalkerPolicy _inner = new();

            public BotPolicyContext? Context { get; private set; }

            public string PolicyId => AcceptanceWalkerPolicy.Id;

            public IBotPolicyRun Start(BotPolicyContext context)
            {
                Context = context;
                return _inner.Start(context);
            }
        }
    }
}
